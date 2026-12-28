using LogRts.Campaign;

namespace LogRts.SimTests;

// CROSSINGS_AND_RAIL.md, R1: one stock for all regions joined to home by rail, and goods by road for the others.
public static partial class Tests
{
    static readonly int Steel = Data.Good("steel");

    /// <summary>A line of regions of the west's by rail: Cadmere, where it comes in, Brackenford, Merrow Plain and Tarn Crossing. Home has this much steel.</summary>
    static CampaignSim RailLine(float steel)
    {
        var sim = Quiet();
        OnlyHolds(sim, "cadmere", "brackenford", "merrow", "tarn");
        Rails(sim, ("cadmere", 3), ("brackenford", 3), ("merrow", 2), ("tarn", 1));
        sim.State.Nations[West].Goods[Steel] = steel;
        Check(new[] { "cadmere", "brackenford", "merrow", "tarn" }.All(r => sim.View(West).OnGrid(At(r))), "the line isn't on the grid");
        return sim;
    }

    static float InAll(CampaignSim sim, int good) =>
        AllGoods(sim)[good] + sim.State.OnTheWay.Where(t => t.Good == good).Sum(t => t.Amount);

    public static void AGapInTheRailCutsOffWhatLiesBehindIt()
    {
        var sim = RailLine(8000);
        var view = sim.View(West);
        var gap = sim.State.Regions[At("brackenford")];
        Near(view.Storage(At("tarn")), 15000 + 4 * 5000, 0, "home's room, and that of each region on the grid");
        Check(view.StandingOf(At("tarn")) is { Way: SupplyWay.Grid, Off: OffGrid.None } && view.StockOf(At("tarn"))[Steel] == 8000, "Tarn Crossing doesn't share the stock");
        Check(view.Stocks.SequenceEqual(new[] { CampaignSim.Home }) && view.Total()[Steel] == 8000, "the stock is counted more than once");

        // Each region takes its share, the same as home and the others have.
        gap.Rail = 0;
        sim.Settle();
        foreach (string r in new[] { "brackenford", "merrow", "tarn" }) Near(sim.State.Regions[At(r)].Stock[Steel], 1600, 0.1f, $"what {r} takes along");
        Near(Home(sim, "steel"), 8000 - 3 * 1600, 0.1f, "what home and Cadmere have left");
        Check(view.OnGrid(At("cadmere")) && view.StandingOf(At("brackenford")) is { Way: SupplyWay.Road, Off: OffGrid.NoRail } && view.StandingOf(At("tarn")) is { Way: SupplyWay.Road, Off: OffGrid.Gap },
            "the reasons");
        Near(view.StandingOf(At("brackenford"))!.Room, Campaign.Rules.Links.Road[2], 1, "a level 2 road leads there");
        Near(view.Storage(At("tarn")), 5000, 0, "a region's own room");
        Check(view.JoinsWithRail(At("brackenford")).Order().SequenceEqual(new[] { At("brackenford"), At("merrow"), At("tarn") }.Order()) && view.JoinsWithRail(At("tarn")).Count == 0, "what a railway would join");

        gap.Rail = 1;
        sim.Settle();
        Near(Home(sim, "steel"), 8000, 0.1f, "all of it is together again");
        Check(sim.State.Regions.All(r => r.Stock[Steel] == 0), "some is left behind");

        // Fallen bridges do the same, and leave a quarter of the road.
        gap.BridgesOut = true;
        sim.Settle();
        Check(view.StandingOf(At("brackenford")) is { Way: SupplyWay.Road, Off: OffGrid.Bridges } && view.StandingOf(At("tarn")) is { Off: OffGrid.Gap }, "the bridges aren't the reason");
        Near(view.StandingOf(At("brackenford"))!.Room, Campaign.Rules.Links.Road[2] / 4, 1, "what gets across without bridges");
        Check(view.JoinsWithBridges(At("brackenford")).Count == 3 && view.JoinsWithRail(At("brackenford")).Count == 0, "what new bridges would join");

        // Nobody carries off more than a region can hold.
        var rich = RailLine(33000);
        rich.State.Regions[At("brackenford")].Rail = 0;
        rich.Settle();
        Near(rich.State.Regions[At("tarn")].Stock[Steel], 5000, 0.1f, "the most a region takes along");
        Near(InAll(rich, Steel), 33000, 1, "and nothing is lost");
    }

    public static void WithBothEntriesLostThereIsNoGrid()
    {
        var sim = Quiet();
        var view = sim.View(West);
        Rails(sim, ("merrow", 2), ("tarn", 1));
        sim.State.Nations[West].Goods[Steel] = 9000;
        Check(view.OnGrid(At("merrow")) && view.OnGrid(At("averil")), "both entries join it to home");
        sim.Take(At("cadmere"), East);
        Check(view.OnGrid(At("averil")) && view.OnGrid(At("merrow")), "one entry is enough");
        sim.Take(At("averil"), East);
        var held = Enumerable.Range(0, sim.State.Regions.Count).Where(r => sim.State.Regions[r].Controller == West).ToList();
        Check(held.Count > 4 && held.All(r => !view.OnGrid(r) && view.StandingOf(r) is { Way: SupplyWay.CutOff, Cut: Severed.Land }), "something still gets through");
        Check(sim.State.Regions[At("merrow")].Stock[Steel] > 500 && Home(sim, "steel") > 500, "each has its share");
        Near(InAll(sim, Steel), 9000, 1, "and together they have what there was");
        // Land that is open, but with no road.
        sim.Take(At("cadmere"), West);
        ByRoad(sim, "norvale");
        sim.State.Regions[At("norvale")].Road = 0;
        Check(view.StandingOf(At("norvale")) is { Way: SupplyWay.CutOff, Cut: Severed.Roads }, "the roads aren't the reason");
    }

    public static void NoGoodAppearsOrVanishesWhateverHappensToTheGrid()
    {
        var sim = NewCampaign();
        var goods = Enumerable.Range(0, Data.Goods.Count).ToList();
        var rng = new Random(4);
        int splits = 0, sent = 0;
        void Same(string what, Action step)
        {
            var before = goods.Select(g => InAll(sim, g)).ToList();
            step();
            foreach (int g in goods) Near(InAll(sim, g), before[g], Math.Max(1, before[g] * 1e-4f), $"turn {sim.State.Turn}, {what}: {Data.Goods[g].Id}");
            Check(sim.State.Regions.All(r => r.Stock.All(v => v >= -0.01f)) && sim.State.Nations.All(n => n.Goods.All(v => v >= -0.01f)), $"{what}: less than nothing");
        }
        for (int turn = 0; turn < 20; turn++)
        {
            sim.Produce();
            Same("supply", sim.Supply);
            sent += sim.State.OnTheWay.Count;
            // While goods are on the road, a region changes hands and rails and bridges come and go.
            int region = rng.Next(sim.State.Regions.Count), other = rng.Next(sim.State.Regions.Count);
            Same("a region taken", () => sim.Take(region, rng.Next(2) == 0 ? West : East));
            int grid = sim.State.Regions.Count(r => r.Grid >= 0);
            sim.State.Regions[other].BridgesOut ^= true;
            sim.State.Regions[rng.Next(sim.State.Regions.Count)].Rail = rng.Next(3);
            Same("the grid changed", sim.Settle);
            if (sim.State.Regions.Count(r => r.Grid >= 0) != grid) splits++;
            Same("arrival", sim.Arrive);
            Check(sim.State.OnTheWay.Count == 0 && sim.State.Regions.All(r => r.Grid < 0 || r.Stock.Sum() == 0 && r.Grid == r.Controller), "a region on the grid has a stock of its own");
        }
        Check(splits > 4 && sent > 100, $"the case is too quiet: {splits} changes, {sent} loads");
        var loaded = CampaignSave.Read(CampaignSave.Write(sim), Campaign);
        Check(loaded.State.Regions.Select(r => r.Grid).SequenceEqual(sim.State.Regions.Select(r => r.Grid)), "a loaded campaign has another grid");
    }

    public static void AMineOffTheGridFeedsAMillOnIt()
    {
        var sim = Quiet();
        ByRoad(sim, "norvale");
        int norvale = At("norvale");
        sim.State.Regions[norvale].Facilities[Data.Building("iron_mine")] = 1;
        Mill(sim, "ironmoor");
        Give(sim, CampaignSim.Home, ("fuel", 3000));
        var steel = new List<float>();
        for (int turn = 0; turn < 4; turn++)
        {
            sim.EndTurn();
            steel.Add(Home(sim, "steel"));
        }
        // Fuel for the mine in the first turn, ore in the second, steel in the third.
        Check(steel[1] == 0 && steel[2] > 500 && steel[3] > steel[2] + 500, $"steel turn by turn: {string.Join(", ", steel)}");
        Check(sim.State.Regions[norvale].Stock[Good("fuel")] > 0, "nobody sends the mine its fuel");

        // By sea it is the same.
        var port = Quiet();
        OnlyHolds(port, "averil", "gullstrand");
        port.State.Regions[At("gullstrand")].Road = 0;
        port.State.Regions[At("gullstrand")].Facilities[Data.Building("oil_well")] = 1;
        Give(port, CampaignSim.Home, ("fuel", 3000));
        Check(port.View(West).StandingOf(At("gullstrand")) is { Way: SupplyWay.Road, BySea: true }, "no ships go there");
        for (int turn = 0; turn < 3; turn++) port.EndTurn();
        Check(Home(port, "crude_oil") > 500, "no oil comes by sea");
    }

    public static void ARegionLosesOnlyItsShareOfTheStock()
    {
        // Raided: a part of that region's share burns.
        var raided = RailLine(10000);
        raided.Apply(new OperationResult
        {
            Kind = OperationKind.Raid, Outcome = FightOutcome.Win, From = At("ashfields"), Target = At("merrow"), Holder = West, Attacker = new SideResult { Nation = East },
            StockLost = Campaign.Rules.Operations.Raid.Stock, Damage = new float[Data.Buildings.Count], VehiclesCaptured = new int[Data.Units.Count],
        });
        Near(Home(raided, "steel"), 10000 - 2000 * Campaign.Rules.Operations.Raid.Stock, 0.5f, "what a raid leaves");

        // Taken: the share goes to the taker, and what lay behind it leaves with its own.
        var taken = RailLine(10000);
        taken.Take(At("merrow"), Campaign.Nation("local_c"));
        Near(taken.State.Regions[At("merrow")].Stock[Steel], 2000, 0.5f, "what the taker finds");
        Near(taken.State.Regions[At("tarn")].Stock[Steel], 2000, 0.5f, "what a region has that was cut off by it");
        Near(Home(taken, "steel"), 6000, 0.5f, "what is left on the grid");
        Check(taken.View(West).StandingOf(At("tarn")) is { Way: SupplyWay.CutOff, Cut: Severed.Land }, "it isn't cut off");

        // The same through a battle: the defender has paid for what it used, and the taker gets his part of the region's share.
        var sim = Plenty(grid: true);
        int target = sim.BattleOperation!.Target, regions = sim.State.Regions.Count(r => r.Grid == East);
        Check(sim.OnGrid(target) && regions > 5, "the case isn't on the grid");
        var (ours, theirs) = (sim.SupplyOfBattle(true), sim.SupplyOfBattle(false));
        Check(theirs.RateFree.Sum() + theirs.StartFree.Sum() == 0 && theirs.Reserved.All(r => r.Place == CampaignSim.Home), "a battle on the grid is supplied from elsewhere");
        var (attacker, defender) = (Had(ours, 20, 0), Had(theirs, 20, 0));
        var before = AllGoods(sim);
        float[] east = (float[])sim.State.Nations[East].Goods.Clone(), used = UsedBy(defender);
        Settle(sim, true, attacker, defender);
        var share = east.Select((v, g) => Math.Min((v - used[g]) / (regions + 1), Campaign.Rules.Storage.Region)).ToArray();
        SameGoods(AllGoods(sim), before.Select((v, g) => v - used[g] - UsedBy(attacker)[g] - share[g] * (1 - CaptureShare)).ToArray(), "what is left of everything");
        SameGoods(sim.State.Nations[East].Goods, east.Select((v, g) => v - used[g] - share[g]).ToArray(), "what the loser has left");
        Check(sim.State.Regions[target].Grid == West && sim.State.Regions[target].Stock.Sum() == 0, "a region taken with its rail joins the taker's grid");
    }

    public static void TheForecastOfSupplyIsWhatTheTurnGives()
    {
        foreach (bool grid in new[] { true, false })
            foreach (float there in new[] { 0f, 150, 400, 9000 })
            {
                var sim = NewCampaign();
                sim.PlayBattles = true;
                int from = At("merrow"), fuel = Good("fuel");
                if (!grid) ByRoad(sim, "merrow");
                // With nothing that makes fuel or burns it by the way.
                foreach (var nation in sim.State.Nations) Array.Clear(nation.Facilities);
                foreach (var region in sim.State.Regions) Array.Clear(region.Facilities);
                sim.State.Lines.Clear();
                foreach (var region in sim.State.Regions.Where(r => r.Controller == West)) region.Stock[fuel] = 0;
                Give(sim, CampaignSim.Home, ("fuel", there), ("ammunition", 9000), ("strike_drones", 9000));
                Give(sim, from, ("fuel", there), ("ammunition", 4000), ("strike_drones", 4000));
                var forces = sim.View(West).ForcesIn(from).ToList();
                float expected = sim.View(West).SupplyExpected(OperationKind.Offensive, from, forces);
                Check(sim.Give(West, new PlanOperation { Kind = OperationKind.Offensive, From = from, Target = At("ashfields"), Forces = forces.Select(f => f.Id).ToArray() }) == null, "refused");
                sim.EndTurn();
                float got = Math.Min(forces[0].Fuel, sim.StockAt(West, from)[fuel] / sim.BattleOperation!.Goods[fuel]);
                Near(Math.Min(1, got), expected, 0.01f, $"{there} fuel, {(grid ? "by rail" : "by road")}");
                if (there == 9000) Check(expected > 0.99f, "plenty isn't enough");
                if (there == 0) Check(expected == 0, "nothing is enough");
            }
    }

    public static void TheFirstRailIsCheapAndJoinsTheGrid()
    {
        var sim = Quiet();
        int stonefell = At("stonefell"), norvale = At("norvale"), parts = Good("parts");
        var view = sim.View(West);
        Rails(sim, ("norvale", 1));
        (float Steel, float Parts, int Turns) Price(int region)
        {
            var project = view.AsProject(new Build { Region = region, Kind = ProjectKind.Rail });
            return (view.Instalment(project)[Steel] * project.TurnsLeft, view.Instalment(project)[parts] * project.TurnsLeft, project.TurnsLeft);
        }
        Check(Price(stonefell) == (400, 100, 2) && Price(norvale) == (800, 200, 4), $"{Price(stonefell)} and {Price(norvale)}");
        Check(view.JoinsWithRail(stonefell).SequenceEqual(new[] { stonefell }), "rail would join it");

        sim.State.Regions[stonefell].Stock[Good("copper")] = 700;
        Give(sim, stonefell, ("steel", 400), ("parts", 100));
        Check(sim.Give(West, new Build { Region = stonefell, Kind = ProjectKind.Rail }) == null, "refused");
        // A second level ordered with it has the usual price.
        Check(sim.Give(West, new Build { Region = stonefell, Kind = ProjectKind.Rail }) == null, "the second level is refused");
        Carry(sim);
        Check(sim.State.Projects.Select(p => p.TurnsLeft).SequenceEqual(new[] { 2, 4 }), "the turns of two levels");
        sim.State.Projects.RemoveAt(1);
        sim.Upkeep();
        Check(!view.OnGrid(stonefell), "it is on the grid too soon");
        sim.Upkeep();
        Check(sim.State.Regions[stonefell].Rail == 1 && view.OnGrid(stonefell), "the rail doesn't join it");
        Near(Home(sim, "copper"), 700, 0.1f, "what it had goes into the shared stock");
        Near(Home(sim, "steel"), 0, 0.1f, "and the rail took no more than its price");
    }
}
