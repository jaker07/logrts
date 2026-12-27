using LogRts.Campaign;

namespace LogRts.SimTests;

public static partial class Tests
{
    public static void ReservesNextTurnIsWhatTheTurnThenMakes()
    {
        var sim = CampaignSim.New(Campaign, 1, "west", "normal");
        int me = Campaign.Nation("west"), tank = Data.Unit("main_battle_tank");
        List<(int, int, int)> Made() => sim.State.Reports.Where(r => r.Nation == me && r.Kind == ReportKind.Built)
            .GroupBy(r => (r.Region, r.Item)).Select(g => (g.Key.Region, g.Key.Item, (int)g.Sum(r => r.Amount))).Order().ToList();

        bool built = false;
        for (int turn = 0; turn < 8; turn++)
        {
            // An order that waits counts: more of the plant for tanks from the third turn.
            if (turn == 2) sim.Give(me, new SetLine { Region = CampaignSim.Home, Unit = tank, Share = 40 });
            var before = CampaignSave.Write(sim);
            var next = sim.View(me).NextVehicles();
            Check(before.SequenceEqual(CampaignSave.Write(sim)), "asking changes nothing");
            sim.EndTurn();
            var said = next.Where(n => n.Count > 0).Select(n => (n.Place, n.Unit, n.Count)).Order().ToList();
            Check(said.SequenceEqual(Made()), $"turn {turn + 1}: said {string.Join(" ", said)}, made {string.Join(" ", Made())}");
            built |= said.Count > 0;
            if (sim.State.Battle != null) sim.EndBattle(null);
        }
        Check(built, "nothing was ever finished");
    }

    public static void ReservesSayWhatHoldsALineUp()
    {
        var sim = CampaignSim.New(Campaign, 1, "west", "normal");
        int me = Campaign.Nation("west");
        var nation = sim.State.Nations[me];
        IReadOnlyList<NextLine> Next() => sim.View(me).NextVehicles().Where(n => n.Place == CampaignSim.Home).ToList();

        Check(Next().Count > 0, "home has lines at work");
        // With more than enough of everything, a line with a tiny part of its plant is only slow.
        int tank = Data.Unit("main_battle_tank");
        Array.Fill(nation.Goods, 100000f);
        sim.Give(me, new SetLine { Region = CampaignSim.Home, Unit = tank, Share = 100000 });
        Check(Next().Any(n => n.Unit != tank && n.Count == 0 && n.Hold == LineHold.Building && n.Turns > 1), $"slow: {string.Join(" ", Next())}");
        sim.State.Orders.Clear();

        float manpower = nation.Manpower;
        nation.Manpower = -100000; // nobody to crew them, even with the turn's recruits
        Check(Next().Any(n => n.Hold == LineHold.NoCrews && n.Count == 0), $"no crews: {string.Join(" ", Next())}");
        nation.Manpower = manpower;
        Array.Clear(nation.Goods);
        foreach (var keep in new[] { nation.Keep }) Array.Fill(keep, 100000f);
        Check(Next().Any(n => n.Hold == LineHold.Short && n.Good >= 0), $"no goods: {string.Join(" ", Next())}");
    }
}
