using System.Numerics;
using LogRts.Sim;

namespace LogRts.SimTests;

// A line that loses its vehicles frees them: a tanker waiting at an entry point is free for the next line, and one with
// nothing to do drives home to the nearest base.
public static partial class Tests
{
    /// <summary>Whether a vehicle stands in a base's reach, or is docked at one.</summary>
    static bool AtBase(BattleSim sim, Unit u)
    {
        var pos = u.Pos;
        return sim.Hubs.Any(h => h.Owner == u.Owner && h.Complete && h.EntryPoint == null && Vector2.Distance(h.Center, pos) <= sim.StatsOf(h).HubRadius);
    }

    public static void DeletedLineFreesItsTankersWaitingAtAnEntryPoint()
    {
        var sim = Sandbox();
        var entry = sim.Hubs.First(h => h.EntryPoint == "west_road");
        int fuel = Data.Good("fuel"), tanker = Data.Unit("fuel_tanker");
        entry.Stock[fuel] = 400;
        for (int i = 0; i < 2; i++) sim.AddUnit(tanker, Owners.Player, Hq(sim).Center, 0);
        Check(sim.CreateRoute(entry.Id, Hq(sim).Id, fuel, 0, Owners.Player) == null, "no route");
        var line = sim.State.Routes[0];
        Check(sim.SetDesign(line.Id, tanker, 2, Owners.Player) == null, "couldn't design in two tankers");
        Check(sim.AddConvoy(line.Id, Owners.Player) == null, "no convoy");
        var freed = new List<int>();
        for (int t = 0; t < 3000 && freed.Count == 0; t++)
        {
            sim.Tick();
            freed = Members(sim, line).Where(u => u.Mode == UnitMode.Docked && u.Dock == entry.Id).Select(u => u.Id).ToList();
        }
        Check(freed.Count > 0, "no tanker started loading at the entry point");

        sim.DeleteRoute(line.Id, Owners.Player);
        Check(sim.State.Units.Take(sim.State.UnitCount).Where(u => freed.Contains(u.Id)).All(u => u.Route == 0), "a freed tanker is still in the deleted line");

        // A new line for the same entry point takes the freed tankers, once they have driven home if they had nothing to do.
        Check(sim.CreateRoute(entry.Id, Hq(sim).Id, fuel, 0, Owners.Player) == null, "no new route");
        var next = sim.State.Routes[^1];
        Check(sim.SetDesign(next.Id, tanker, 2, Owners.Player) == null, "couldn't design the new line");
        int free = 0;
        for (int t = 0; t < 6000 && free < 2; t++)
        {
            sim.Tick();
            free = sim.FreeCount(next, tanker);
        }
        Check(free >= 2, $"only {free} of 2 freed tankers are free for the new line");
        Check(sim.AddConvoy(next.Id, Owners.Player) == null, "the new line couldn't take them");
        Check(Members(sim, next).Count >= 2, $"the new line took {Members(sim, next).Count} tankers");
    }

    public static void TankersWithNothingToDoDriveHomeToTheNearestBase()
    {
        var sim = Sandbox();
        var entry = sim.Hubs.First(h => h.EntryPoint == "west_road");
        int fuel = Data.Good("fuel"), tanker = Data.Unit("fuel_tanker");
        entry.Stock[fuel] = 400;
        for (int i = 0; i < 2; i++) sim.AddUnit(tanker, Owners.Player, Hq(sim).Center, 0);
        Check(sim.CreateRoute(entry.Id, Hq(sim).Id, fuel, 0, Owners.Player) == null, "no route");
        var line = sim.State.Routes[0];
        Check(sim.SetDesign(line.Id, tanker, 2, Owners.Player) == null && sim.AddConvoy(line.Id, Owners.Player) == null, "no convoy");
        for (int t = 0; t < 3000 && !Members(sim, line).Any(u => u.Mode == UnitMode.Docked && u.Dock == entry.Id); t++) sim.Tick();
        // Taking both places out of the line frees the two tankers while they wait at the entry point.
        var ids = Members(sim, line).Select(u => u.Id).ToList();
        Check(ids.Count >= 2, $"only {ids.Count} tankers in the line before the places go");
        Check(sim.RemovePlace(line.Id, 0, Owners.Player) == null, "couldn't take a place out");
        Check(sim.RemovePlace(line.Id, 0, Owners.Player) == null, "couldn't take the second place out");
        Check(Members(sim, line).Count == 0, "tankers still in the line");
        bool home = false;
        for (int t = 0; t < 6000 && !home; t++)
        {
            sim.Tick();
            home = Enumerable.Range(0, sim.State.UnitCount).Select(i => sim.State.Units[i]).Where(u => ids.Contains(u.Id)).All(u => AtBase(sim, u));
        }
        Check(home, "freed tankers did not drive home to a base");
    }

    public static void AFreedVehicleObeysAndStandsOutsideWithItsLoadDelivered()
    {
        var sim = Sandbox();
        sim.FullCoverage = true;
        var entry = sim.Hubs.First(h => h.EntryPoint == "west_road");
        int fuel = Data.Good("fuel"), tanker = Data.Unit("fuel_tanker");
        entry.Stock[fuel] = 400;
        for (int i = 0; i < 2; i++) sim.AddUnit(tanker, Owners.Player, Hq(sim).Center, 0);
        sim.CreateRoute(entry.Id, Hq(sim).Id, fuel, 0, Owners.Player);
        var line = sim.State.Routes[0];
        Check(sim.SetDesign(line.Id, tanker, 2, Owners.Player) == null && sim.AddConvoy(line.Id, Owners.Player) == null, "no convoy");
        for (int t = 0; t < 4000 && Members(sim, line).Count(u => u.Cargo > 5) < 2; t++) sim.Tick();
        var ids = Members(sim, line).Where(u => u.Cargo > 5).Select(u => u.Id).Take(2).ToList();
        Check(ids.Count == 2, "they didn't load");
        sim.DeleteRoute(line.Id, Owners.Player);
        Run(sim, 3);
        // One is ordered elsewhere on its way home, and stays there.
        var to = Open(sim, entry.Center + new Vector2(120, 60));
        Check(ids.All(id => Get(sim, id).Job == TruckJob.ToHub) && sim.MoveUnits(new[] { ids[0] }, to, Owners.Player) == null, "not on their way home, or an order is refused");
        for (int t = 0; t < 6000 && Get(sim, ids[1]).Job == TruckJob.ToHub; t++) sim.Tick();
        Run(sim, 5);
        Check(Vector2.Distance(Get(sim, ids[0]).Pos, to) < 20 && Get(sim, ids[0]).Job == TruckJob.None, "it drove home against its order");
        var home = Get(sim, ids[1]);
        Check(AtBase(sim, home) && home.Mode != UnitMode.Docked && home.Cargo <= 0, $"home it is {home.Mode} with {home.Cargo:0} aboard");
    }
}
