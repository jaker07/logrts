using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.SimTests;

// CROSSINGS_AND_RAIL.md, R6: the map's own bridges stay as a battle left them; all of them down cuts a region off the rail grid.
public static partial class Tests
{
    static int Parts => Data.Good("parts");

    /// <summary>The line of <see cref="RailLine"/> with goods enough to rebuild anything, and the enemy come to Brackenford.</summary>
    static CampaignSim BridgeLine()
    {
        var sim = RailLine(8000);
        sim.State.Nations[West].Goods[Parts] = 2000;
        // OnlyHolds has left the enemy nowhere to come from.
        sim.State.Regions[At("ashfields")].Controller = East;
        Army(sim, East, "ashfields", 20);
        return EnemyComes(sim, "brackenford");
    }

    static List<Bridge> Own(BattleSim battle) => battle.State.Bridges.Where(b => b.Kind == BridgeKind.Steel).ToList();

    /// <summary>Plays the battle the turn has stopped for, with this many of the map's bridges shot down and the rest untouched.</summary>
    static void Shoot(CampaignSim sim, int down, string outcome = "victory")
    {
        var battle = BattleSim.New(Data, sim.BattleSetup());
        var own = Own(battle);
        Check(own.Count >= 3, $"{own.Count} bridges on the map");
        for (int i = 0; i < own.Count; i++) (own[i].Down, own[i].Health) = i < down ? (true, 0) : (false, 1);
        var result = battle.Result();
        result.Outcome = outcome;
        sim.EndBattle(result);
    }

    static Build Rebuild(string region) => new() { Region = At(region), Kind = ProjectKind.Bridges };

    public static void AllBridgesDownCutTheRegionAndWhatLiesBehindUntilTheyAreRebuilt()
    {
        var sim = BridgeLine();
        var view = sim.View(West);
        var region = sim.State.Regions[At("brackenford")];
        Check(view.Refusal(Rebuild("brackenford")) != null, "standing bridges can be rebuilt");
        Shoot(sim, 99);

        Check(region.BridgesOut && view.BridgesOut(At("brackenford")) && region.Bridges.Count >= 3, "the fall isn't kept");
        Check(view.StandingOf(At("brackenford")) is { Way: SupplyWay.Road, Off: OffGrid.Bridges }, "the region stays on the grid");
        Check(!view.OnGrid(At("merrow")) && !view.OnGrid(At("tarn")) && view.OnGrid(At("cadmere")), "what lies behind it, and only that, is off too");
        var told = sim.View(West).Reports.Where(r => r.Kind == ReportKind.OffTheGrid).Select(r => r.Region).Order().ToArray();
        Check(told.SequenceEqual(new[] { At("brackenford"), At("merrow"), At("tarn") }.Order()), "the summary doesn't say who was cut off");
        Near(region.TransportDamage, Campaign.Rules.Operations.Played.Bridges, 0.01f, "the damage to its roads");

        // It never mends by itself, however much steel there is.
        region.Stock[Steel] = 3000;
        float damage = region.TransportDamage;
        Turns(sim, 3);
        Check(region.BridgesOut && region.TransportDamage == damage, "it mended without an order");

        Check(view.Refusal(Rebuild("brackenford")) == null && view.JoinsWithBridges(At("brackenford")).Count == 3, view.Refusal(Rebuild("brackenford")) ?? "nothing would join");
        Near(Campaign.Rules.Construction.Bridges.Turns, 2, 0, "done at the end of the next turn");
        Check(sim.Give(West, Rebuild("brackenford")) == null, "refused");
        sim.EndTurn();
        Check(region.BridgesOut && view.Refusal(Rebuild("brackenford")) != null, "done too soon, or can be ordered twice");

        // Saved and loaded halfway, it comes out the same.
        var loaded = CampaignSave.Read(CampaignSave.Write(sim), Campaign);
        sim.EndTurn();
        loaded.EndTurn();
        Check(CampaignSave.Write(loaded).SequenceEqual(CampaignSave.Write(sim)), "a save halfway changes what happens");
        Check(!region.BridgesOut && region.Bridges.Count == 0 && region.TransportDamage == 0, "not rebuilt");
        Check(view.OnGrid(At("brackenford")) && view.OnGrid(At("merrow")) && view.OnGrid(At("tarn")), "not on the grid again");

        // Called off, nothing is rebuilt.
        var again = BridgeLine();
        Shoot(again, 99);
        again.Give(West, Rebuild("brackenford"));
        again.EndTurn();
        Check(again.Give(West, new CancelProject { Project = again.State.Projects.Single().Id }) == null, "can't be called off");
        Turns(again, 3);
        Check(again.State.Regions[At("brackenford")].BridgesOut, "rebuilt after being called off");
    }

    public static void TheNextBattleStartsWithTheBridgesAsTheyWereLeft()
    {
        var sim = BridgeLine();
        Shoot(sim, 99);
        var next = BattleSim.New(Data, EnemyComes(sim, "brackenford").BattleSetup());
        var own = Own(next);
        Check(own.All(b => b.Down && b.Cells.All(c => next.Map.Deck[c] == MapState.FallenDeck)), "a fallen bridge is back");
        foreach (int owner in new[] { Owners.Player, Owners.Enemy })
            Check(next.State.Memory(owner).Bridges.Count(m => m.Down) == own.Count, $"side {owner} doesn't know");

        // Fought again with nothing more broken, no damage is added; with one mended the region is back on the grid.
        var region = sim.State.Regions[At("brackenford")];
        float damage = region.TransportDamage;
        sim.State.Reports.Clear(); // the battles here are not led up to by a turn, which would have done it
        Shoot(sim, 99);
        Near(region.TransportDamage, damage, 0.01f, "the same bridges are counted twice");
        Check(!sim.View(West).Reports.Any(r => r.Kind == ReportKind.BridgesWrecked), "old damage is told as new");
        Shoot(EnemyComes(sim, "brackenford"), own.Count - 1);
        Check(!region.BridgesOut && sim.View(West).OnGrid(At("tarn")) && region.TransportDamage < damage, "a bridge mended in the battle doesn't count");
    }

    public static void WithOneBridgeStandingTheOthersAreMendedOverTheTurns()
    {
        var sim = BridgeLine();
        var region = sim.State.Regions[At("brackenford")];
        var battle = BattleSim.New(Data, sim.BattleSetup());
        int count = Own(battle).Count;
        Shoot(sim, count - 1);
        Check(!region.BridgesOut && sim.View(West).OnGrid(At("tarn")) && region.Bridges.Count == count - 1, "one standing bridge doesn't hold");
        float damage = region.TransportDamage;
        sim.EndTurn();
        Check(region.TransportDamage < damage && region.Bridges.All(b => b.Down && b.Health > 0), "not mended by a part");
        Turns(sim, 4);
        Check(region.TransportDamage == 0 && region.Bridges.Count == 0, "not all mended");
    }

    public static void ARegionTakenWithItsBridgesDownStaysOffForTheTaker()
    {
        var sim = BridgeLine();
        var region = sim.State.Regions[At("brackenford")];
        region.Rail = 3;
        Shoot(sim, 99, "defeat");
        Check(region.Controller == East && region.BridgesOut && !sim.View(East).OnGrid(At("brackenford")), "taken, its bridges are back");
        Check(sim.View(West).Refusal(Rebuild("brackenford")) != null && sim.View(East).Refusal(Rebuild("brackenford")) == null, "who may rebuild them");
        Check(sim.View(West).Reports.Where(r => r.Kind == ReportKind.OffTheGrid).All(r => r.Region == At("brackenford")), "what its loss cuts off is blamed on the bridges");
    }

    public static void AFightThatIsWorkedOutNeverFellsTheBridges()
    {
        var sim = BridgeLine();
        foreach (var kind in new[] { OperationKind.Offensive, OperationKind.Raid })
            for (ulong seed = 1; seed <= 6; seed++)
            {
                var copy = CampaignSave.Read(CampaignSave.Write(sim), Campaign);
                copy.State.Rng = new Rng(seed);
                EnemyComes(copy, "brackenford", kind).EndBattle(null);
                Check(copy.State.Regions[At("brackenford")] is { BridgesOut: false, Bridges.Count: 0 }, $"{kind}, seed {seed}");
            }

        // A map with no bridges of its own can't be cut off this way.
        var dry = BridgeLine();
        var result = new BattleResult { Outcome = "victory", Seconds = 600 };
        dry.EndBattle(result);
        Check(!dry.State.Regions[At("brackenford")].BridgesOut, "cut off without a bridge");
    }

    [Long]
    public static void AStoredFallenBridgeIsFoundAgainInEveryRegion()
    {
        var failed = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(Enumerable.Range(0, Campaign.Theater.Regions.Count), r =>
        {
            var sim = AtBattle();
            // The same battle, moved: only the ground is another.
            sim.BattleOperation!.Target = r;
            var region = sim.State.Regions[r];
            region.Controller = East;
            foreach (var f in sim.State.Forces.Where(f => f.Nation == East).ToList()) f.Region = r;
            (region.Road, region.Rail) = (0, 0);
            var battle = BattleSim.New(Data, sim.BattleSetup());
            var own = Own(battle);
            foreach (var bridge in own) (bridge.Down, bridge.Health) = (true, 0);
            region.Bridges = battle.Result().Bridges.Where(b => !b.Built).Select(b => new BridgeSpec { X = b.X, Z = b.Z, Down = true, Health = 0 }).ToList();
            // Roads and rails laid since then don't move the river or its crossings.
            (region.Road, region.Rail) = (3, 3);
            var later = Own(BattleSim.New(Data, sim.BattleSetup()));
            if (region.Bridges.Count != own.Count || later.Count != own.Count || later.Any(b => !b.Down))
                failed.Add($"{Campaign.Theater.Regions[r].Def.Name}: {own.Count} bridges, {region.Bridges.Count} kept, {later.Count(b => b.Down)} of {later.Count} down later");
        });
        Check(failed.IsEmpty, string.Join("; ", failed));
    }
}
