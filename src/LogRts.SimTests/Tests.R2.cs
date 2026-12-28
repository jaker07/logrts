using LogRts.Campaign;

namespace LogRts.SimTests;

// CROSSINGS_AND_RAIL.md, R2: who comes first when a good doesn't reach.
public static partial class Tests
{
    static readonly SupplyUse[] SteelUses = { SupplyUse.Repairs, SupplyUse.Factories, SupplyUse.Construction, SupplyUse.Plants };

    /// <summary>A grid with one of everything that takes steel: damage to mend, a machine shop, a mill being built and tank lines at home.</summary>
    static CampaignSim SteelTakers()
    {
        var sim = RailLine(10000);
        int shop = Data.Building("machine_shop"), mill = Data.Building("steel_mill"), plant = Data.Building("vehicle_plant");
        var nation = sim.State.Nations[West];
        foreach (var (good, i) in Data.Goods.Select((g, i) => (g.Id, i)))
            if (good != "steel") nation.Goods[i] = 10000;
        var merrow = sim.State.Regions[At("merrow")];
        merrow.Facilities[shop] = 1;
        merrow.Facilities[mill] = 1;
        merrow.Priorities[mill] = Priority.Off; // only there to be mended
        merrow.Damage[mill] = 0.2f;
        nation.Facilities[plant] = 2;
        nation.Manpower = 100000;
        sim.State.Lines.Add(new ProductionLine { Nation = West, Place = CampaignSim.Home, Unit = Data.Unit("main_battle_tank"), Share = 1 });
        sim.State.Projects.Add(new Project { Nation = West, Id = ++sim.State.LastId, Place = At("tarn"), Kind = ProjectKind.Facility, Building = mill, TurnsLeft = 4, Level = 1 });
        return sim;
    }

    static float Asked(CampaignSim sim, int good, SupplyUse use) => sim.View(West).Account()[good].Uses.Single(u => u.Use == use).Asks;
    static float Got(CampaignSim sim, int good, SupplyUse use) => sim.View(West).Account()[good].Uses.Single(u => u.Use == use).Gets;

    static void Ranked(CampaignSim sim, int good, params SupplyUse[] first) =>
        sim.State.Nations[West].UseOrder[good] = first.Concat(CampaignSim.DefaultUseOrder.Except(first)).ToArray();

    public static void TheUsesOfAShortGoodAreServedInItsOrder()
    {
        var sim = SteelTakers();
        var asks = SteelUses.ToDictionary(u => u, u => Asked(sim, Steel, u));
        Check(asks.Values.All(a => a > 1), $"not all of them want steel: {string.Join(" ", asks)}");
        Check(CampaignSim.DefaultUseOrder.SequenceEqual(new[] { SupplyUse.Operation, SupplyUse.Forces, SupplyUse.Repairs, SupplyUse.Factories, SupplyUse.Construction, SupplyUse.Plants }), "the usual order");

        foreach (var a in SteelUses)
            foreach (var b in SteelUses.Where(b => b != a))
            {
                // Enough for the two that are first, whatever comes after them.
                sim.State.Nations[West].Goods[Steel] = asks[a] + asks[b] + 0.5f;
                Ranked(sim, Steel, a, b);
                var account = sim.View(West).Account()[Steel];
                foreach (var use in account.Uses.Where(u => u.Asks > 0))
                    Near(use.Gets, use.Use == a || use.Use == b ? asks[use.Use] : 0, 2, $"{use.Use} when {a} and {b} come first");
                Check(account.Short, "it isn't called short");
            }
    }

    public static void TheUsesOfFuelAreServedInItsOrderToo()
    {
        var sim = SteelTakers();
        int fuel = Good("fuel");
        var army = Army(sim, West, "tarn", 10);
        Check(sim.Give(West, new PlanOperation { Kind = OperationKind.Offensive, From = army.Region, Target = At("mallow"), Forces = new[] { army.Id } }) == null, "the attack is refused");
        sim.State.Nations[West].Goods[Steel] = 10000;
        SupplyUse[] uses = { SupplyUse.Operation, SupplyUse.Forces, SupplyUse.Factories, SupplyUse.Plants };
        var asks = uses.ToDictionary(u => u, u => Asked(sim, fuel, u));
        Check(asks.Values.All(a => a > 1), $"not all of them want fuel: {string.Join(" ", asks)}");

        foreach (var first in uses)
        {
            sim.State.Nations[West].Goods[fuel] = asks[first] + 0.5f;
            Ranked(sim, fuel, first);
            foreach (var use in uses) Near(Got(sim, fuel, use), use == first ? asks[use] : 0, 2, $"{use} when {first} comes first");
        }
    }

    public static void AProjectMarkedFirstIsBuiltBeforeAnother()
    {
        var sim = RailLine(0);
        int mill = Data.Building("steel_mill");
        foreach (var (_, i) in Data.Goods.Select((g, i) => (g.Id, i))) sim.State.Nations[West].Goods[i] = 10000;
        foreach (string region in new[] { "merrow", "tarn" })
            sim.State.Projects.Add(new Project { Nation = West, Id = ++sim.State.LastId, Place = At(region), Kind = ProjectKind.Facility, Building = mill, TurnsLeft = 4, Level = 1 });
        var (older, newer) = (sim.State.Projects[0], sim.State.Projects[1]);
        // Steel for one instalment.
        sim.State.Nations[West].Goods[Steel] = sim.Instalment(older)[Steel] + 1;
        Check(sim.Give(West, new SetProjectPriority { Project = newer.Id, Priority = Priority.High }) == null, "refused");
        Check(sim.View(West).ProjectPriority(newer.Id) == Priority.High, "the waiting order isn't shown");
        sim.EndTurn();
        Check(newer.TurnsLeft == 3 && older.TurnsLeft == 4, $"the one marked first waited: {older.TurnsLeft} and {newer.TurnsLeft}");

        // Last does the same from the other side.
        sim.State.Nations[West].Goods[Steel] = sim.Instalment(older)[Steel] + 1;
        sim.Give(West, new SetProjectPriority { Project = newer.Id, Priority = Priority.Low });
        sim.EndTurn();
        Check(older.TurnsLeft == 3 && newer.TurnsLeft == 3, "the one marked last went first");
        Check(sim.Give(West, new SetProjectPriority { Project = newer.Id, Priority = Priority.Off }) != null
            && sim.Give(West, new SetProjectPriority { Project = 9999, Priority = Priority.High }) != null, "nonsense is taken");
    }

    public static void AVehiclePlantMarkedFirstTakesTheGoodsFirst()
    {
        int plant = Data.Building("vehicle_plant"), tank = Data.Unit("main_battle_tank");
        float[] Made(Priority region)
        {
            var sim = RailLine(0);
            var nation = sim.State.Nations[West];
            foreach (var (_, i) in Data.Goods.Select((g, i) => (g.Id, i))) nation.Goods[i] = 10000;
            nation.Goods[Steel] = 300;
            nation.Manpower = 100000;
            nation.Facilities[plant] = 1;
            sim.State.Regions[At("merrow")].Facilities[plant] = 1;
            foreach (int place in new[] { CampaignSim.Home, At("merrow") })
                sim.State.Lines.Add(new ProductionLine { Nation = West, Place = place, Unit = tank, Share = 1 });
            sim.State.Regions[At("merrow")].Priorities[plant] = region;
            sim.EndTurn();
            return new[] { CampaignSim.Home, At("merrow") }
                .Select(p => sim.State.Lines.Single(l => l.Nation == West && l.Place == p && l.Unit == tank).Progress).ToArray();
        }
        float[] usual = Made(Priority.Normal), first = Made(Priority.High);
        Check(usual[0] > usual[1] && first[1] > first[0], $"home {usual[0]} and {usual[1]} as usual, {first[0]} and {first[1]} with the region first");
    }

    public static void WithEnoughOfEverythingTheOrderOfUsesChangesNothing()
    {
        var sim = SteelTakers();
        var usual = sim.View(West).Account();
        foreach (var (_, g) in Data.Goods.Select((v, i) => (v.Id, i))) sim.State.Nations[West].UseOrder[g] = CampaignSim.DefaultUseOrder.Reverse().ToArray();
        var turned = sim.View(West).Account();
        for (int g = 0; g < usual.Count; g++)
        {
            Check(!usual[g].Short && !turned[g].Short, $"{Data.Goods[g].Id} is short");
            Near(turned[g].Used, usual[g].Used, 0.5f, $"{Data.Goods[g].Id} used");
            Near(turned[g].Made, usual[g].Made, 0.5f, $"{Data.Goods[g].Id} made");
        }
    }

    public static void TheAccountOfAGoodAddsUpToWhatTheTurnLeaves()
    {
        var sim = SteelTakers();
        sim.State.Nations[West].Goods[Steel] = 400;
        sim.State.Nations[West].Money = 100000;
        Army(sim, West, "merrow", 10);
        int parts = Good("parts");
        Check(sim.Give(West, new BuyGoods { Good = parts, Amount = 100 }) == null, "nothing can be bought");
        var account = sim.View(West).Account();
        Near(account[parts].Bought, 100, 0.01f, "what is bought");
        Check(account[parts].Made > 0 && account[Good("fuel")].Used > 0 && account[Steel].Short, "there is nothing to add up");
        sim.EndTurn();
        foreach (var good in account)
        {
            Near(sim.View(West).Total()[good.Good], good.Stock + good.Made + good.Bought - good.Used, 1, $"{Data.Goods[good.Good].Id} after the turn");
            Near(good.Used, good.Uses.Sum(u => u.Gets), 0.5f, "used by its uses");
            Check(good.Uses.Count == CampaignSim.DefaultUseOrder.Count && good.Uses.All(u => u.Gets <= u.Asks + 0.5f), "a use got more than it asked");
        }
    }

    public static void AnOrderOfUsesStaysUntilItIsPutBackAndIsSaved()
    {
        var sim = Quiet();
        var turned = CampaignSim.DefaultUseOrder.Reverse().ToArray();
        Check(sim.Give(West, new SetUseOrder { Good = Steel, Order = turned }) == null, "refused");
        Check(sim.View(West).UseOrderOf(Steel).SequenceEqual(turned), "the waiting order isn't shown");
        Check(sim.Give(West, new SetUseOrder { Good = Steel, Order = new[] { SupplyUse.Forces } }) != null
            && sim.Give(West, new SetUseOrder { Good = Steel, Order = Enumerable.Repeat(SupplyUse.Plants, 6).ToArray() }) != null, "half an order is taken");
        sim.EndTurn();
        sim.EndTurn();
        var loaded = CampaignSave.Read(CampaignSave.Write(sim), Campaign);
        Check(loaded.View(West).UseOrderOf(Steel).SequenceEqual(turned) && loaded.View(West).UseOrderOf(Good("parts")).SequenceEqual(CampaignSim.DefaultUseOrder), "lost in the save");
        Check(loaded.Give(West, new SetUseOrder { Good = Steel }) == null, "it can't be put back");
        loaded.EndTurn();
        Check(loaded.State.Nations[West].UseOrder.Count == 0 && loaded.View(West).UseOrderOf(Steel).SequenceEqual(CampaignSim.DefaultUseOrder), "not back to the usual");
    }

    public static void WhatARegionOffTheGridDoesNotNeedComesBack()
    {
        var sim = Quiet();
        ByRoad(sim, "norvale");
        sim.State.Regions[At("norvale")].Stock[Steel] = 700;
        sim.EndTurn();
        Near(sim.State.Regions[At("norvale")].Stock[Steel], 0, 0.5f, "left behind");
        Near(Home(sim, "steel"), 700, 0.5f, "arrived home");
    }

    public static void GoodsGoByRoadInTheOrderOfTheirUses()
    {
        float Sent(params SupplyUse[] first)
        {
            var sim = RailLine(0);
            ByRoad(sim, "tarn");
            int plant = Data.Building("vehicle_plant"), mill = Data.Building("steel_mill");
            var nation = sim.State.Nations[West];
            nation.Manpower = 100000;
            nation.Facilities[plant] = 2;
            sim.State.Lines.Add(new ProductionLine { Nation = West, Place = CampaignSim.Home, Unit = Data.Unit("main_battle_tank"), Share = 1 });
            foreach (var (_, i) in Data.Goods.Select((g, i) => (g.Id, i))) nation.Goods[i] = 10000;
            nation.Goods[Steel] = 500;
            sim.State.Projects.Add(new Project { Nation = West, Id = ++sim.State.LastId, Place = At("tarn"), Kind = ProjectKind.Facility, Building = mill, TurnsLeft = 4, Level = 1 });
            Ranked(sim, Steel, first);
            sim.Settle();
            sim.Supply();
            return sim.State.OnTheWay.Where(t => t.Good == Steel && t.To == At("tarn")).Sum(t => t.Amount);
        }
        float usual = Sent(), after = Sent(SupplyUse.Plants);
        Check(usual > 100 && after < 1, $"a work off the grid gets {usual}, and {after} when the plants at home come first");
    }
}
