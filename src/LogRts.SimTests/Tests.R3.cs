using LogRts.Campaign;

namespace LogRts.SimTests;

// CROSSINGS_AND_RAIL.md, R3: the start has rail in six regions only, the two majors' mirror pairs among them.
public static partial class Tests
{
    /// <summary>The rail of every region before R3, for a test that needs the whole old network (a long war).</summary>
    static readonly (string Region, int Level)[] RailBeforeR3 =
    {
        ("cadmere", 3), ("averil", 1), ("norvale", 1), ("brackenford", 3), ("ironmoor", 2), ("merrow", 2), ("tarn", 1),
        ("dunmarrow", 3), ("ysolde", 1), ("eskar", 1), ("vantor", 3), ("corvin", 2), ("ashfields", 2), ("mallow", 1),
        ("pinewold", 1), ("vessle", 1), ("takenami", 1), ("oruhama", 1), ("valdoro", 2), ("castrel", 1), ("montrova", 1),
    };

    public static void TheStartHasRailOnlyInTheSixRegionsOnTheirNationsGrids()
    {
        var sim = NewCampaign();
        var railed = Enumerable.Range(0, sim.State.Regions.Count).Where(r => sim.State.Regions[r].Rail > 0).Select(r => Campaign.Theater.Regions[r].Def.Id).Order().ToList();
        Check(railed.SequenceEqual(new[] { "averil", "brackenford", "cadmere", "dunmarrow", "vantor", "ysolde" }), $"rail at the start: {string.Join(", ", railed)}");

        // The mirror pairs match: Cadmere and Dunmarrow, Port Averil and Port Ysolde, Brackenford and Vantor.
        foreach (var (west, east) in new[] { ("cadmere", "dunmarrow"), ("averil", "ysolde"), ("brackenford", "vantor") })
            Check(sim.State.Regions[At(west)].Rail == 1 && sim.State.Regions[At(east)].Rail == sim.State.Regions[At(west)].Rail, $"{west} and {east} don't mirror each other");

        // The three of each side are on their nation's grid.
        var westView = sim.View(West);
        Check(new[] { "cadmere", "averil", "brackenford" }.All(r => westView.OnGrid(At(r))), "a western region with rail isn't on the western grid");
        var eastView = sim.View(East);
        Check(new[] { "dunmarrow", "ysolde", "vantor" }.All(r => eastView.OnGrid(At(r))), "an eastern region with rail isn't on the eastern grid");
    }
}
