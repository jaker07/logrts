using LogRts.Sim;

namespace LogRts.SimTests;

// What passes between the campaign and a battle (PHASE5.md, A1): the new fields of the setup and the result.
public static partial class Tests
{
    /// <summary>Two headquarters with nobody playing the enemy, and only the supply lines that a test lists.</summary>
    static BattleSetup Paired()
    {
        var setup = Setup("base_vs_base");
        setup.Commanders.Clear();
        setup.Forces.Clear();
        setup.Economy = null;
        return SmallMap(setup);
    }

    /// <summary>A small map with nothing in the ground, which is quick to make.</summary>
    static BattleSetup SmallMap(BattleSetup setup)
    {
        setup.Region.Size = 128;
        setup.Region.Deposits.Clear();
        setup.Region.ExactDeposits = true;
        return setup;
    }

    public static void ASetupWithoutTheNewFieldsPlaysAsBefore()
    {
        foreach (string id in new[] { "sandbox", "skirmish", "base_vs_base" })
        {
            var setup = Setup(id);
            Check(setup.EnemyTech == null && setup.Structures.Count == 0 && setup.Roads.Count == 0 && !setup.PlayerRaided && setup.Region.RoadLevel == null && setup.Region.RailLevel == null
                && setup.StrategicSupply.All(l => l.Total == 0 && l.Source == ""), $"{id} has something in a new field");
        }

        // A line with a source comes on top of what is rolled, and changes none of it.
        BattleSetup Small() => SmallMap(Setup("sandbox"));
        var sim = BattleSim.New(Data, Small());
        var plain = sim.State.Setup.StrategicSupply;
        Check(sim.State.Structures.Count == 0 && sim.State.RoadsLaid.Count == 0, "something of the new kind stands there");
        var more = Small();
        more.StrategicSupply.Add(new SupplySpec { EntryPoint = "west_road", Good = "parts", PerMinute = 9, Total = 50, Source = "bought" });
        var lines = BattleSim.New(Data, more).State.Setup.StrategicSupply;
        Check(lines.Count == plain.Count + 1 && lines[0].Source == "bought"
            && lines.Skip(1).Zip(plain).All(p => p.First.EntryPoint == p.Second.EntryPoint && p.First.Good == p.Second.Good && p.First.PerMinute == p.Second.PerMinute), "the rolled lines changed");
    }

    public static void GoodsAreConservedInTheResult()
    {
        var setup = Paired();
        setup.Forces.Add(new ForceSpec { Owner = Owners.Player, Unit = "fuel_tanker" });
        setup.StrategicSupply.Add(new SupplySpec { EntryPoint = "west_road", Good = "steel", PerMinute = 60, Total = 10, Source = "bought" });
        setup.StrategicSupply.Add(new SupplySpec { EntryPoint = "east_road", Good = "steel", PerMinute = 30 });
        setup.Structures.Add(new StructureSpec { Type = "machine_shop", Tag = "facility:machine_shop", Side = 0.04f });
        var sim = BattleSim.New(Data, setup);
        sim.FullCoverage = true;
        Damaged(sim, "machine_shop", 1, HqCell(sim) - 9);
        Run(sim, 30);

        var result = sim.Result();
        float Of(Dictionary<string, float> goods, string good) => goods.GetValueOrDefault(good);
        Near(Of(result.Goods.Arrived, "steel"), 10, 0.01f, "the line stops at its total");
        Near(Of(result.EnemyGoods.Arrived, "steel"), 15, 0.1f, "what arrived for the enemy");
        var bought = result.Arrivals.Single(a => a.Source == "bought");
        Check(bought is { EntryPoint: "west_road", Good: "steel", Owner: Owners.Player } && Math.Abs(bought.Amount - 10) < 0.01f, "arrivals by line");
        Near(Of(result.Goods.Started, "fuel"), setup.StartingGoods["fuel"] + 150, 0.1f, "what the tanker carries is part of the start");

        var parts = Data.Recipes.Single(r => r.Id == "make_parts");
        float perPart = parts.Inputs["steel"] / parts.Outputs["parts"];
        // The player's shop was paid for in this battle; the enemy's stood there when it began.
        float price = Data.Buildings[Data.Building("machine_shop")].Cost["steel"];
        foreach (var (side, who, paid) in new[] { (result.Goods, "the player", price), (result.EnemyGoods, "the enemy", 0f) })
        {
            float made = Of(side.Produced, "parts");
            Check(made > 0, $"{who} made no parts");
            // Nothing else takes steel: what went is the price paid, what was turned into parts, and the cycle in hand.
            float used = Of(side.Used, "steel") - paid;
            Check(used >= made * perPart - 0.1f && used <= made * perPart + parts.Inputs["steel"] + 0.1f, $"{who} used {used} steel for {made} parts");
            foreach (string good in Data.Goods.Select(g => g.Id))
                Near(Of(side.Used, good), Of(side.Started, good) + Of(side.Arrived, good) + Of(side.Produced, good) + Of(side.Granted, good) - Of(side.Left, good), 0.05f, $"{who}'s {good}");
        }

        var loaded = SaveGame.Read(SaveGame.Write(sim), Data);
        Check(loaded.Result().ToJson() == result.ToJson(), "the counts are lost in the save");

        // What comes back from a building nobody paid for in this battle came from nowhere.
        int shop = sim.State.Structures[0].Id;
        float buffered = sim.FindBuilding(shop)!.Stock[Data.Good("steel")];
        Check(sim.Demolish(shop, Owners.Enemy) == null, "can't demolish");
        var after = sim.Result().EnemyGoods;
        Near(Of(after.Granted, "steel"), MathF.Floor(Data.Buildings[Data.Building("machine_shop")].Cost["steel"] * Data.Rules.DemolishReturn), 0.01f, "given back");
        // What the shop still held goes with it; what is given back makes nothing count as unused.
        Near(Of(after.Used, "steel"), Of(result.EnemyGoods.Used, "steel") + buffered, 0.1f, "used after demolishing");
    }

    public static void DestroyedStructuresAreReportedByTag()
    {
        var setup = Paired();
        setup.Goal = new GoalSpec { Raid = 1 };
        setup.Buildings.Add(new BuildingSpec { Owner = Owners.Enemy, Type = "depot", At = 0.7f });
        setup.Structures.Add(new StructureSpec { Owner = Owners.Player, Type = "steel_mill", Tag = "facility:steel_mill", At = 0.05f, Side = 0.05f, Health = 0.5f });
        setup.Structures.Add(new StructureSpec { Type = "machine_shop", Tag = "facility:machine_shop", Side = 0.05f });
        var found = BattleSim.New(Data, setup).State.Structures[1];
        // Given its place, it stands exactly there.
        (setup.Structures[1].X, setup.Structures[1].Z) = (found.X, found.Z);
        var sim = BattleSim.New(Data, setup);
        Building Stands(int k) => sim.FindBuilding(sim.State.Structures[k].Id)!;
        Check(Stands(0) is { Health: 0.5f, Owner: Owners.Player, Complete: true } && Stands(1) is { Owner: Owners.Enemy } s && (s.X, s.Z) == (found.X, found.Z), "not as the setup has them");
        Check(sim.State.RaidTargets == 1, $"{sim.State.RaidTargets} raid targets: structures aren't bases");

        Stands(0).Health = 0.25f;
        Destroy(sim, Stands(1));
        var result = sim.Result();
        Check(result.Structures.Count == 2 && result.Structures[0] is { Tag: "facility:steel_mill", Owner: Owners.Player, StartHealth: 0.5f, Health: 0.25f }, "the damaged one");
        Check(result.Structures[1] is { Tag: "facility:machine_shop", Type: "machine_shop", Owner: Owners.Enemy, StartHealth: 1, Health: 0 } gone && (gone.X, gone.Z) == (found.X, found.Z), "the destroyed one");
        Check(result.EnemyBuildingsLost.GetValueOrDefault("machine_shop") == 1 && result.BuildingsLost.Count == 0, "the enemy's losses");
        Check(result.BuildingsBuilt.Count == 0, "a structure counted as built");
        var loaded = SaveGame.Read(SaveGame.Write(sim), Data);
        Check(loaded.Result().ToJson() == result.ToJson(), "lost in the save");
    }

    public static void BuiltRoadsAreReportedWithPlaces()
    {
        var sim = Bare();
        Fill(sim);
        var road = Road(sim, 3, 9, 5, 0);
        var planned = road.Queue.ToList();
        Add(sim, "engineering_vehicle", Owners.Player, sim.Map.Center(planned[0]));
        Run(sim, 30);
        var result = sim.Result();
        Check(Left(sim, road) == 0 && result.Roads.Count == result.RoadCellsBuilt && result.Roads.All(c => c.Owner == Owners.Player)
            && result.Roads.Select(c => sim.Map.Index(c.X, c.Z)).OrderBy(c => c).SequenceEqual(planned.OrderBy(c => c)), $"{result.Roads.Count} of {planned.Count} cells reported");
        Check(SaveGame.Read(SaveGame.Write(sim), Data).Result().ToJson() == result.ToJson(), "lost in the save");

        // The next battle there has them from the start, with a bridge wherever they cross water.
        var setup = Setup("sandbox");
        setup.Forces.Clear();
        setup.Region.ExactDeposits = true;
        var map = sim.Map;
        int water = Enumerable.Range(0, map.GroundCells.Length).First(i => map.GroundAt(i) == Ground.Water && i % map.Size > 8 && i % map.Size < map.Size - 8 && map.Deck[i] == MapState.NoDeck);
        setup.Roads = result.Roads.Select(c => new CellSpec { X = c.X, Z = c.Z }).Append(new CellSpec { X = water % map.Size, Z = water / map.Size }).ToList();
        var next = BattleSim.New(Data, setup);
        Check(planned.All(c => next.Map.RoadCells[c] == (byte)RoadKind.Built && next.KnownRoad(c)), "the road isn't there");
        var again = next.Result();
        Check(again.Roads.Count == 0 && again.Bridges.Any(b => b.Built && !b.Down && b.Health == 1 && Math.Abs(b.X - water % map.Size) <= 2 && Math.Abs(b.Z - water / map.Size) <= 2), "the bridge isn't there, or counts as new");
    }

    public static void ACampaignBattleReportsWhatPassedThroughIt()
    {
        var setup = AtBattle().BattleSetup();
        var battle = BattleSim.New(Data, setup);
        Run(battle, 2);
        var result = battle.Result();
        Check(result.Goods.Started.GetValueOrDefault("steel") > 0 && result.EnemyGoods.Started.GetValueOrDefault("steel") > 0, "nobody started with anything");
        Check(result.Arrivals.Select(a => a.Owner).Distinct().Count() == 2 && result.Arrivals.Any(a => a.Amount > 0), "nothing arrived");
        Check(SaveGame.Read(SaveGame.Write(battle), Data).Result().ToJson() == result.ToJson(), "lost in the save");
    }
}
