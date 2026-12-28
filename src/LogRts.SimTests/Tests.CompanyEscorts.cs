using System.Numerics;
using LogRts.Sim;

namespace LogRts.SimTests;

// A company's supply line: its tanks lead and trail the tenders, as an ordinary line's escorts do.
public static partial class Tests
{
    public static void CompanyEscortsLeadAndTrailItsLine()
    {
        var sim = Sandbox();
        Fill(sim, 500);
        List<int> Of(string type) => Enumerable.Range(0, sim.State.UnitCount)
            .Where(i => sim.State.Units[i].Type == Data.Unit(type)).Select(i => sim.State.Units[i].Id).ToList();
        int tank = Data.Unit("main_battle_tank");
        var members = Of("main_battle_tank").Take(2).Concat(Of("fuel_tanker").Take(1)).Concat(Of("supply_truck").Take(1)).ToList();
        Check(sim.FormCompany(1, members, Owners.Player) && sim.CompanyMembers(1, Owners.Player).Count == 4, "no company");
        Run(sim, 2);
        var line = sim.CompanyLine(1);
        Check(line != null, "no company line");
        string? design = sim.SetDesign(line!.Id, Data.Unit("fuel_tanker"), 1, Owners.Player) ?? sim.SetDesign(line.Id, Data.Unit("supply_truck"), 1, Owners.Player)
            ?? sim.SetDesign(line.Id, tank, 2, Owners.Player);
        Check(design == null, $"the design is refused: {design}");
        var order = sim.DrivingOrder(line);
        string shape = string.Concat(order.Select(i => line.Places[i].Type == tank ? "E" : "C"));
        Check(shape.Length == line.Places.Count && shape[0] == 'E' && shape[^1] == 'E', $"the company's tanks don't lead and trail: {shape}");
    }

    public static void CompanyEscortsLeadAndTrailWhileItsConvoyDrives()
    {
        var sim = Sandbox();
        Fill(sim, 500);
        List<int> Of(string type) => Enumerable.Range(0, sim.State.UnitCount)
            .Where(i => sim.State.Units[i].Type == Data.Unit(type)).Select(i => sim.State.Units[i].Id).ToList();
        var tanks = Of("main_battle_tank").Take(3).ToList();
        var members = tanks.Concat(Of("fuel_tanker").Take(1)).Concat(Of("supply_truck").Take(1)).Concat(Of("recon_vehicle").Take(2)).ToList();
        Check(sim.FormCompany(1, members, Owners.Player), "no company");
        Run(sim, 2);
        var line = sim.CompanyLine(1)!;
        // Out in the field and running low, so that the convoy has somewhere to go.
        var field = Open(sim, Hq(sim).Center + new Vector2(-450, 0));
        for (int k = 0; k < members.Count; k++)
        {
            ref var u = ref sim.State.Units[sim.UnitIndex(members[k])];
            u.Pos = u.PrevPos = Open(sim, field + new Vector2(k % 3 * 20, k / 3 * 20));
            if (tanks.Contains(members[k])) { u.Fuel *= 0.2f; u.Ammo *= 0.2f; }
        }
        foreach (var (type, count) in new[] { ("fuel_tanker", 1), ("supply_truck", 1), ("recon_vehicle", 2) })
            Check(sim.SetDesign(line.Id, Data.Unit(type), count, Owners.Player) == null, $"couldn't design in {type}");
        Check(sim.AddConvoy(line.Id, Owners.Player) == null, "no convoy");
        var order = sim.DrivingOrder(line);
        var seen = new Dictionary<ConvoyPhase, (int Ticks, int Right)>();
        var phases = new HashSet<ConvoyPhase>();
        for (int t = 0; t < 6000 && !(phases.Contains(ConvoyPhase.Back) && line.Convoys[0].Phase == ConvoyPhase.AtBase); t++)
        {
            sim.Tick();
            var phase = line.Convoys[0].Phase;
            phases.Add(phase);
            if (phase is not (ConvoyPhase.Out or ConvoyPhase.Back)) continue;
            var way = Vector2.Normalize(phase == ConvoyPhase.Out ? field - Hq(sim).Center : Hq(sim).Center - field);
            var along = order.Select(p => sim.ConvoyMembers(line, line.Convoys[0]).Select(id => Get(sim, id)).First(u => u.Place == p))
                .Select(u => Vector2.Dot(u.Pos, way)).ToList();
            // On the open stretch: once all have left the yard and before the front one is there.
            var centre = Hq(sim).Center;
            float start = Vector2.Dot(phase == ConvoyPhase.Out ? centre : field, way), length = Vector2.Distance(field, centre);
            if (along.Min() < start + length * 0.3f || along.Max() > start + length * 0.7f) continue;
            var (ticks, right) = seen.GetValueOrDefault(phase);
            seen[phase] = (ticks + 1, right + (along[0] >= along.Max() - 1 && along[^1] <= along.Min() + 1 ? 1 : 0));
        }
        string found = string.Join(", ", seen.Select(s => $"{s.Key}: {s.Value.Right} of {s.Value.Ticks} ticks"));
        Check(seen.ContainsKey(ConvoyPhase.Out) && seen.ContainsKey(ConvoyPhase.Back) && seen.Values.All(s => s.Right >= s.Ticks * 0.9f),
            $"the escorts don't lead and trail on the way ({found}; went through {string.Join(", ", phases)})");
    }
}
