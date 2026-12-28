using System.Numerics;
using LogRts.Sim;
using LogRts.Sim.Ai;

namespace LogRts.SimTests;

// The computer opponent at a river whose bridges have fallen (AI_OPPONENT.md, section 9).
public static partial class Tests
{
    /// <summary>The even battle of <see cref="Mustering"/> on open ground, with a river of 40 m right across it between the two
    /// headquarters and three of the map's bridges over it: the first on the straight way, the others at both sides of it.</summary>
    static (BattleSim Sim, List<Bridge> Bridges) AcrossTheRiver()
    {
        var sim = Hauling();
        var map = sim.Map;
        int n = map.Size, x = (map.StartX + map.EnemyX) / 2;
        for (int c = 0; c < n * n; c++)
        {
            bool river = c % n >= x - 2 && c % n <= x + 2;
            if (!river && map.Occupant[c] != 0) continue;
            Check(map.Occupant[c] == 0, "something stands in the river");
            if (river || map.Deck[c] != MapState.NoDeck || map.GroundAt(c) is Ground.Water or Ground.Ford) map.RoadCells[c] = 0;
            map.GroundCells[c] = (byte)(river ? Ground.Water : Ground.Grass);
            map.Blocked[c] = 0;
            map.Deck[c] = MapState.NoDeck;
        }
        sim.State.Bridges.Clear();
        int middle = (map.StartZ + map.EnemyZ) / 2;
        var rows = new[] { middle, middle - 70, middle + 70 };
        foreach (int z in rows)
            for (int cx = x - 4; cx <= x + 4; cx++) map.SetRoad(map.Index(cx, z), RoadKind.Existing);
        map.DeckVersion++;
        map.RebuildCosts();
        Destroy(sim, sim.State.Units.Take(sim.State.UnitCount)
            .Where(u => sim.IsArmed(u) || u.Owner == Owners.Enemy && !sim.StatsOf(u).IsTruck && Data.Units[u.Type].Role != "engineer").Select(u => u.Id).ToList());
        Run(sim, 1.1f);
        CommanderOf(sim).Losses.Clear();
        var bridges = rows.Select(z => sim.BridgeAt(map.Index(x, z)) ?? throw new Exception("no bridge")).ToList();
        Check(sim.State.Bridges.Count == 3 && bridges.All(b => b.Kind == BridgeKind.Steel), $"{sim.State.Bridges.Count} bridges");
        return (sim, bridges);
    }

    /// <summary>Has a bridge fall, with someone of the enemy's there to see it or not.</summary>
    static void Fell(BattleSim sim, Bridge bridge, bool seen = true)
    {
        (bridge.Health, bridge.Down) = (0, true);
        foreach (int c in bridge.Cells) { sim.Map.Deck[c] = MapState.FallenDeck; sim.Map.RefreshCost(c); }
        if (!seen) return;
        int scout = Add(sim, "recon_vehicle", Owners.Enemy, Open(sim, sim.BridgeCenter(bridge) + new Vector2(50, 0)));
        Run(sim, 1);
        Destroy(sim, new[] { scout });
        Run(sim, 0.2f);
        CommanderOf(sim).Losses.Clear();
        Check(sim.State.Memory(Owners.Enemy).Bridges.Single(b => b.Id == bridge.Id).Down, "didn't see that it is down");
    }

    static float River(BattleSim sim) => sim.BridgeCenter(sim.State.Bridges[0]).X;
    static int Over(BattleSim sim, IEnumerable<int> group) => group.Count(id => sim.UnitIndex(id) >= 0 && Get(sim, id).Pos.X < River(sim) - 20);
    static List<Unit> EngineersOf(BattleSim sim) => sim.State.Units.Take(sim.State.UnitCount).Where(u => u.Owner == Owners.Enemy && Data.Units[u.Type].Role == "engineer").ToList();
    static List<int> CrossingGroup(BattleSim sim) => MainGroup(sim, 4, Before(sim, Owners.Enemy, 70), 4, "armed_robot", "armed_robot", "mobile_command_post");
    static Building AcrossDepot(BattleSim sim, float share = 0.3f)
    {
        var from = HomeOf(sim, Owners.Player);
        var depot = PlayerDepot(sim, from + (HomeOf(sim, Owners.Enemy) - from) * share);
        Show(sim, depot);
        return depot;
    }

    [Long]
    public static void WithEveryBridgeDownTheAttackCrossesOnAPontoon()
    {
        var (sim, bridges) = AcrossTheRiver();
        foreach (var b in bridges) Fell(sim, b);
        var depot = AcrossDepot(sim);
        var group = CrossingGroup(sim);
        Run(sim, 5);
        var op = AssaultOn(sim, depot, 4);
        Check(op.Pontoon != null, $"plans no pontoon: {OpText(sim, op)}");
        float nearest = float.MaxValue;
        bool Laying() => sim.State.BridgeWorks.Exists(w => w.Owner == Owners.Enemy && w.Kind == BridgeKind.Pontoon);
        for (int i = 0; i < 900 && !Laying(); i++) Run(sim, 1);
        Check(Laying(), $"never laid one: {OpText(sim, op)}");
        // The engineers come last: the fighting vehicles stand at the bank when the work begins.
        var bank = sim.Map.Center(op.Pontoon!.From);
        nearest = group.Where(id => sim.UnitIndex(id) >= 0).Min(id => Vector2.Distance(Get(sim, id).Pos, bank));
        Check(nearest < 120, $"work began with the nearest tank {nearest:0} m off");
        var along = EngineersOf(sim).Where(u => u.Company == 4).ToList();
        Check(along.Count is 1 or 2, $"{along.Count} engineers along");
        Check(along.Min(u => Vector2.Distance(u.Pos, bank)) > nearest, "the engineers were there before the tanks");
        // Saved while they work, it goes on from there.
        var loaded = SaveGame.Read(SaveGame.Write(sim), Data);
        var again = loaded.State.Commanders.Single(c => c.Owner == Owners.Enemy).Operations.Single(o => o.Id == op.Id);
        Check(again.Pontoon?.Work == op.Pontoon.Work && again.Over.SequenceEqual(op.Over), "the crossing was lost in the save");
        Until(loaded, 600, () => again.Phase >= OperationPhase.Strike, $"never went in: {OpText(loaded, again)}");
        Check(again.Phase == OperationPhase.Strike && Over(loaded, group) >= 4, $"{Over(loaded, group)} got over: {OpText(loaded, again)}");
        // Once it is over they work at home again.
        again.Phase = OperationPhase.Done;
        Run(loaded, 5);
        Check(EngineersOf(loaded).All(u => u.Company == 0), "an engineer stayed in the company");
    }

    [Long]
    public static void WithTwoBridgesDownTheAttackTakesTheThird()
    {
        var (sim, bridges) = AcrossTheRiver();
        var depot = AcrossDepot(sim);
        var group = CrossingGroup(sim);
        Run(sim, 5);
        // One is known to be down before it goes, and one falls while it is on its way, where it can't see it.
        Fell(sim, bridges[1]);
        var op = AssaultOn(sim, depot, 4);
        Check(op.Pontoon == null && op.Over.Count == 1 && bridges[0].Cells.Contains(op.Over[0]), $"doesn't take the straight way: {OpText(sim, op)}");
        op.NoEngineers = true;
        Until(sim, 600, () => op.Phase == OperationPhase.Approach, $"never left: {OpText(sim, op)}");
        Fell(sim, bridges[0], seen: false);
        Run(sim, 3);
        Check(bridges[0].Cells.Contains(op.Over[0]) && !sim.Commanders[0].Crossings.Cut(op), "knew of a fall that nobody saw");
        Until(sim, 300, () => op.Over.Count == 1 && bridges[2].Cells.Contains(op.Over[0]), $"didn't take the other bridge: {OpText(sim, op)}");
        Check(sim.State.Memory(Owners.Enemy).Bridges.Single(b => b.Id == bridges[0].Id).Down, "turned round without having seen it");
        // Its look-out may be on this side of the water, so that it crosses as it goes in.
        Until(sim, 900, () => op.Phase > OperationPhase.Strike || Over(sim, group) >= 4, $"{Over(sim, group)} got over: {OpText(sim, op)}");
        Check(op.Phase is OperationPhase.Approach or OperationPhase.Strike, $"gave up: {OpText(sim, op)}");
        Check(sim.State.BridgeWorks.Count == 0 && sim.State.Bridges.Count == 3, "built a bridge it had no need of");
    }

    [Long]
    public static void AnAttackBreaksOffWhenItsLastBridgeFallsInFrontOfIt()
    {
        var (sim, bridges) = AcrossTheRiver();
        var depot = AcrossDepot(sim, 0.42f);
        var group = CrossingGroup(sim);
        Run(sim, 5);
        var op = AssaultOn(sim, depot, 4);
        op.NoEngineers = true;
        Until(sim, 900, () => op.Phase == OperationPhase.Strike, $"never went in: {OpText(sim, op)}");
        Check(Over(sim, group) == 0, "this needs a look-out on the near side");
        foreach (var b in bridges) Fell(sim, b, seen: false);
        // It drives up, sees that the way is shut, and goes home instead of standing there.
        Until(sim, 240, () => op.Phase >= OperationPhase.Withdraw, $"stands at a dead end: {OpText(sim, op)}");
        Check(LogText(sim).Contains("no way on") && CommanderOf(sim).Assaults[^1].Outcome == AssaultOutcome.NotReady, OpText(sim, op));
    }

    public static void AFordIsAWayOverWhenTheBridgesAreDown()
    {
        var (sim, bridges) = AcrossTheRiver();
        var map = sim.Map;
        int x = map.CellAt(sim.BridgeCenter(bridges[0])) % map.Size, z = map.CellAt(sim.BridgeCenter(bridges[0])) / map.Size;
        for (int dz = 12; dz < 18; dz++)
            for (int cx = x - 2; cx <= x + 2; cx++) map.GroundCells[map.Index(cx, z + dz)] = (byte)Ground.Ford;
        map.RebuildCosts();
        foreach (var b in bridges) Fell(sim, b);
        var crossings = sim.Commanders[0].Crossings;
        var way = crossings.Plan(HomeOf(sim, Owners.Enemy), HomeOf(sim, Owners.Player), _ => 0, true);
        Check(way is { Bank: -1 } && way.Points.Exists(p => map.GroundAt(map.CellAt(p)) == Ground.Ford), "doesn't take the ford close by");
        // With nothing to cross by and no engineers there is no way, and it says so.
        for (int c = 0; c < map.GroundCells.Length; c++) if (map.GroundAt(c) == Ground.Ford) map.GroundCells[c] = (byte)Ground.Water;
        map.RebuildCosts();
        Check(crossings.Plan(HomeOf(sim, Owners.Enemy), HomeOf(sim, Owners.Player), _ => 0, false) == null, "found a way where there is none");
        Check(crossings.Plan(HomeOf(sim, Owners.Enemy), HomeOf(sim, Owners.Player), _ => 0, true) is { Bank: >= 0 }, "no pontoon");
    }

    [Long]
    public static void EngineersArentSentUnderFireAtOneCrossingAgain()
    {
        var (sim, bridges) = AcrossTheRiver();
        foreach (var b in bridges) Fell(sim, b);
        var depot = AcrossDepot(sim);
        CrossingGroup(sim);
        Several(sim, "engineering_vehicle", 6, Before(sim, Owners.Enemy, 100));
        Run(sim, 5);
        // Whoever comes to the water to work is hit, from nowhere it can see.
        var hits = new List<(long Tick, Vector2 At)>();
        for (int attack = 0; attack < 3; attack++)
        {
            var op = AssaultOn(sim, depot, 4);
            for (int i = 0; i < 700 && op.Phase < OperationPhase.Withdraw; i++)
            {
                Run(sim, 1);
                foreach (var u in EngineersOf(sim).Where(u => Math.Abs(u.Pos.X - River(sim)) < 60))
                {
                    hits.Add((sim.State.Tick, u.Pos));
                    Destroy(sim, new[] { u.Id });
                    break;
                }
            }
            op.Phase = OperationPhase.Done;
            Run(sim, 5);
            if (hits.Count > 0) Check(!sim.Commanders[0].Crossings.Safe(hits[^1].At), "holds the place for safe right after a loss there");
        }
        Check(hits.Count > 0, $"no engineer ever came: {LogText(sim)}");
        // The two that came together may both be hit there, and nobody after them.
        foreach (var h in hits)
            Check(hits.Count(o => Vector2.Distance(o.At, h.At) < Data.AiRules.Crossings.FailedMeters / 2) <= 2, $"sent to one place again and again: {string.Join(", ", hits.Select(o => $"{o.At} at {o.Tick / 10}"))}");
        Check(!sim.State.BridgeWorks.Exists(w => w.Owner == Owners.Enemy && w.Kind == BridgeKind.Pontoon), "left a bridge on order for nobody");
        // An enemy that shoots, in sight at the crossing, keeps them away from the start.
        var at = hits[^1].At + new Vector2(0, 900);
        var crossings = sim.Commanders[0].Crossings;
        at = Open(sim, new Vector2(at.X, Math.Clamp(at.Y, 100, sim.Map.WorldSize - 100)));
        bool before = crossings.Safe(at);
        Add(sim, "main_battle_tank", Owners.Player, at);
        Add(sim, "recon_vehicle", Owners.Enemy, Open(sim, at + new Vector2(80, 0)));
        Run(sim, 3);
        Check(before && !crossings.Safe(at), $"safe before {before}, and with a tank there {crossings.Safe(at)}");
    }
}
