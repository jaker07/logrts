using LogRts.Campaign;

namespace LogRts.SimTests;

// CROSSINGS_AND_RAIL.md, R4: the build window says when a work is finished and what holds it up.
public static partial class Tests
{
    public static void AWorkIsForecastAsTheTurnsThenBuildIt()
    {
        var sim = SteelTakers();
        var nation = sim.State.Nations[West];
        nation.Goods[Steel] = 100000;
        var view = sim.View(West);
        var project = sim.State.Projects.Single();
        var outlook = view.WorkOutlooks(project.Place).Single(o => o.Id == project.Id);
        Check(outlook.Turns == project.TurnsLeft && outlook.Waits < 0, $"with steel enough: {outlook}");
        Check(sim.State.Projects.Single().TurnsLeft == 4 && nation.Goods[Steel] == 100000, "asking changed the campaign");

        // Without any, it waits for steel and says so, ordered or not.
        nation.Goods[Steel] = 0;
        foreach (var region in sim.State.Regions) region.Facilities[Data.Building("steel_mill")] = 0;
        nation.Facilities[Data.Building("steel_mill")] = 0;
        view = sim.View(West);
        outlook = view.WorkOutlooks(project.Place).Single(o => o.Id == project.Id);
        Check(outlook.Waits == Steel && outlook.Turns == 0, $"with no steel: {outlook}");
        var order = new Build { Region = At("tarn"), Kind = ProjectKind.Road };
        var road = view.OutlookIf(order);
        Check(road is { Turns: 0 } && road.Waits == Steel, $"a road not yet ordered: {road}");
        Check(!view.Waiting.Any() && sim.State.Projects.Count == 1, "asking ordered something");

        // Only steel is short: what goes without its parts for want of steel doesn't make parts short.
        var account = view.Account();
        int parts = Data.Good("parts");
        Check(account[Steel].Short && !account[parts].Short, $"parts: {string.Join(" ", account[parts].Uses)}");
    }
}
