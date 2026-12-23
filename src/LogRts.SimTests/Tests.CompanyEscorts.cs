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
}
