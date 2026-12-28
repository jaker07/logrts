using System.Numerics;
using LogRts.Sim;

namespace LogRts.SimTests;

// Bridges that engineers build, and the traffic on them.
public static partial class Tests
{
    /// <summary>An empty map with open ground round the headquarters and a river right across it, with no bridge. X is the middle of the river.</summary>
    static (BattleSim Sim, int X, int Z) WideRiver(int cells = 5)
    {
        var sim = Bare();
        Fill(sim);
        var map = sim.Map;
        int x = map.StartX + 24, z = map.StartZ;
        for (int cz = 0; cz < map.Size; cz++)
            for (int cx = x - 40; cx <= x + 60; cx++)
            {
                if (!map.InBounds(cx, cz)) continue;
                int i = map.Index(cx, cz);
                bool river = cx > x - (cells + 1) / 2 && cx <= x + cells / 2;
                if (!river && map.Occupant[i] != 0) continue;
                map.GroundCells[i] = (byte)(river ? Ground.Water : Ground.Grass);
                map.Blocked[i] = 0;
                map.RoadCells[i] = 0;
                map.Deck[i] = MapState.NoDeck;
            }
        // The map's own bridges elsewhere go too.
        for (int i = 0; i < map.Deck.Length; i++)
        {
            if (map.Deck[i] != MapState.NoDeck) map.RoadCells[i] = 0;
            map.Deck[i] = MapState.NoDeck;
        }
        map.DeckVersion++;
        sim.State.Bridges.Clear();
        map.RebuildCosts();
        sim.Tick();
        return (sim, x, z);
    }

    /// <summary>Has a bridge there at once, without engineers.</summary>
    static Bridge Span(BattleSim sim, BridgeKind kind, int x, int z, int owner = Owners.Player)
    {
        var plan = sim.PlanBridge(kind, sim.Map.Center(sim.Map.Index(x, z)), owner);
        Check(plan.Refusal == null, $"no {kind}: {plan.Refusal}");
        Check(sim.BuildBridge(kind, plan.From, plan.To, owner) == null, "refused what was planned");
        var work = sim.State.BridgeWorks[^1];
        work.Progress = 0.9999f;
        int engineer = Add(sim, "engineering_vehicle", owner, sim.Map.Center(plan.From) - new Vector2(8, 0));
        sim.AssignBuild(new[] { engineer }, work.Id, owner);
        sim.Tick();
        sim.State.Units[sim.UnitIndex(engineer)].Health = 0;
        sim.Tick();
        return sim.BridgeAt(plan.Line[1]) ?? throw new Exception("not built");
    }

    public static void ABridgePlanSaysWhatItTakesOrWhyNot()
    {
        var (sim, x, z) = WideRiver();
        var map = sim.Map;
        int steel = Data.Good("steel"), fuel = Data.Good("fuel"), parts = Data.Good("parts");
        var spot = map.Center(map.Index(x, z + 10));
        var pontoon = sim.PlanBridge(BridgeKind.Pontoon, spot);
        Check(pontoon.Refusal == null && pontoon.Line.Length == 7 && map.GroundAt(pontoon.From) == Ground.Grass && map.GroundAt(pontoon.To) == Ground.Grass, $"{pontoon.Refusal} {pontoon.Line.Length} cells");
        Near(pontoon.Meters, 40, 0.01f, "the width");
        Near(pontoon.Cost[steel], 20, 0.01f, "steel for 40 of 60 m");
        Near(pontoon.Cost[fuel], 7, 0.01f, "fuel for 40 of 60 m");
        Near(pontoon.Seconds, 25 * 40 / 60f, 0.01f, "time for 40 of 60 m");
        var lasting = sim.PlanBridge(BridgeKind.Built, spot);
        Check(lasting.Refusal == null && lasting.Cost[steel] == 75 && lasting.Cost[parts] == 25 && lasting.Seconds == 50, "a permanent bridge of 40 m");
        // The same from two places on land, however far from the bank they are.
        var between = sim.PlanBridge(BridgeKind.Pontoon, map.Index(x - 9, z + 10), map.Index(x + 9, z + 10));
        Check(between.Refusal == null && between.Line.Order().SequenceEqual(pontoon.Line.Order()), "another bridge between the banks");

        string? Why(BridgeKind kind, int cx, int cz) => sim.PlanBridge(kind, map.Center(map.Index(cx, cz))).Refusal;
        Check(Why(BridgeKind.Pontoon, x - 15, z + 10)!.Contains("no water"), "a bridge over land");
        Check(sim.PlanBridge(BridgeKind.Built, map.Index(x - 9, z + 10), map.Index(x, z + 10)).Refusal!.Contains("other bank"), "a bridge that ends in the water");
        Hq(sim).Stock[steel] = 19;
        Check(Why(BridgeKind.Pontoon, x, z + 10)!.Contains("steel"), "no word of the steel");
        Check(sim.BuildBridge(BridgeKind.Pontoon, pontoon.From, pontoon.To, Owners.Player) != null && sim.State.BridgeWorks.Count == 0 && Hq(sim).Stock[steel] == 19, "ordered without the steel");
        Fill(sim);
        Check(sim.BuildBridge(BridgeKind.Pontoon, pontoon.From, pontoon.To, Owners.Player) == null, "refused");
        Check(Why(BridgeKind.Pontoon, x, z + 11)!.Contains("on order"), "one on top of another");
        map.GroundCells[map.Index(x, z - 10)] = (byte)Ground.Ford;
        Check(Why(BridgeKind.Built, x, z - 10)!.Contains("ford"), "a bridge over a ford");
        for (int c = x - 2; c <= x + 2; c++) map.GroundCells[map.Index(c, z - 10)] = (byte)Ground.Ford;
        map.RebuildCosts();
        Check(sim.PlanRoad(map.Index(x - 6, z - 10), map.Index(x + 6, z - 10)) == null, "a road through a ford");

        (sim, x, z) = WideRiver(9);
        map = sim.Map;
        Check(Why(BridgeKind.Pontoon, x, z)!.Contains("too wide") && Why(BridgeKind.Built, x, z) == null, "72 m of water");
        (sim, x, z) = WideRiver(21);
        map = sim.Map;
        Check(Why(BridgeKind.Built, x, z)!.Contains("too wide"), "168 m of water");
    }

    public static void EngineersBuildThePontoonThatWasOrdered()
    {
        var (sim, x, z) = WideRiver();
        var map = sim.Map;
        var hq = Hq(sim);
        int steel = Data.Good("steel"), mid = map.Index(x, z + 10);
        var plan = sim.PlanBridge(BridgeKind.Pontoon, map.Center(mid));
        float before = hq.Stock[steel];
        Check(sim.BuildBridge(plan.Kind, plan.From, plan.To, Owners.Player) == null, "refused");
        Near(hq.Stock[steel], before - 20, 0.01f, "paid when ordered");
        sim.CancelBridge(sim.State.BridgeWorks[0].Id, Owners.Player);
        Check(hq.Stock[steel] == before && sim.State.BridgeWorks.Count == 0, "not all of it came back");

        Check(sim.BuildBridge(plan.Kind, plan.From, plan.To, Owners.Player) == null, "refused");
        // One that stands on the far bank by the nearer end goes to work too, and a free one goes by itself.
        Add(sim, "engineering_vehicle", Owners.Player, map.Center(map.Index(x - 6, z + 10)));
        Run(sim, plan.Seconds / 2);
        Check(sim.State.BridgeWorks[0].Progress is > 0.2f and < 0.8f && !map.Passable(mid), "usable before it is finished, or nobody works");
        sim = SaveGame.Read(SaveGame.Write(sim), Data);
        map = sim.Map;
        Run(sim, plan.Seconds * 0.8f);
        var bridge = sim.BridgeAt(mid)!;
        Check(sim.State.BridgeWorks.Count == 0 && map.Passable(mid) && bridge.Kind == BridgeKind.Pontoon && sim.VehiclesAtOnce(bridge) == 2, "not finished");
        Check(plan.Line.All(c => map.RoadCells[c] != 0) && sim.State.Units.Take(sim.State.UnitCount).All(u => u.BuildJob == 0), "no road over it, or still at work");
        // Hurt, it is mended for less than a new one costs.
        bridge.Health = 0.01f;
        Check(sim.RepairCost(bridge) is > 0 and < 20, $"mending costs {sim.RepairCost(bridge)}");
        Check(sim.AssignBuild(Engineers(sim), bridge.Id, Owners.Player) == null, "can't be mended");
        Run(sim, plan.Seconds);
        Check(bridge.Health == 1, "not mended");
        var lasting = sim.PlanBridge(BridgeKind.Built, map.Center(map.Index(x, z + 25)));
        Check(5 * Data.Rules.Bridge.RepairSteelPerCell < lasting.Cost[steel] && 5 * Data.Rules.Bridge.RepairSecondsPerCell < lasting.Seconds, "mending a bridge is no cheaper than building it");
    }

    /// <summary>The vehicles on a bridge's deck.</summary>
    static int OnDeck(BattleSim sim, Bridge bridge) =>
        Enumerable.Range(0, sim.State.UnitCount).Count(i => sim.State.Units[i].Mode != UnitMode.Docked && bridge.Cells.Contains(sim.Map.CellAt(sim.State.Units[i].Pos)));

    public static void ThirtyVehiclesFromBothEndsCrossAPontoonTwoAtATime()
    {
        var (sim, x, z) = WideRiver();
        var map = sim.Map;
        var bridge = Span(sim, BridgeKind.Pontoon, x, z + 12);
        var west = new List<int>();
        var east = new List<int>();
        string[] types = { "main_battle_tank", "recon_vehicle", "supply_truck" };
        for (int k = 0; k < 15; k++)
        {
            west.Add(Add(sim, types[k % 3], Owners.Player, map.Center(map.Index(x - 12 - k % 5 * 2, z + 6 + k / 5 * 3))));
            east.Add(Add(sim, types[k % 3], Owners.Player, map.Center(map.Index(x + 12 + k % 5 * 2, z + 6 + k / 5 * 3))));
        }
        Check(sim.MoveUnits(west, map.Center(map.Index(x + 30, z + 12)), Owners.Player) == null, "west");
        Check(sim.MoveUnits(east, map.Center(map.Index(x - 18, z + 12)), Owners.Player) == null, "east");
        int most = 0, turns = 0, side = -1, seconds = 0;
        bool Over(int id, bool eastward) => eastward ? Get(sim, id).Pos.X > map.Center(map.Index(x + 3, 0)).X : Get(sim, id).Pos.X < map.Center(map.Index(x - 3, 0)).X;
        for (int t = 0; t < 3000 && !(west.All(i => Over(i, true)) && east.All(i => Over(i, false))); t++)
        {
            sim.Tick();
            most = Math.Max(most, OnDeck(sim, bridge));
            if (bridge.Side != side) { side = bridge.Side; turns++; }
            seconds = t / 10;
            // Halfway through, everything goes on from a save as it was.
            if (t == 300) { sim = SaveGame.Read(SaveGame.Write(sim), Data); sim.FullCoverage = true; map = sim.Map; bridge = sim.State.Bridges.Single(b => b.Id == bridge.Id); }
        }
        Check(most == 2, $"{most} on it at once");
        Check(west.All(i => Over(i, true)) && east.All(i => Over(i, false)), $"after {seconds} s {west.Count(i => Over(i, true))} of 15 are over from the west and {east.Count(i => Over(i, false))} from the east");
        Check(turns >= 4, $"the ends took turns only {turns} times");
        Check(seconds < 200, $"it took {seconds} s");
        Run(sim, 20);
        Check(OnDeck(sim, bridge) == 0, "somebody stopped on it");
    }

    public static void PontoonsOnNaturalRiversDontJam()
    {
        int tried = 0;
        foreach (int seed in new[] { 10, 18, 30 })
        {
            var setup = Setup("sandbox");
            setup.Forces.Clear();
            setup.Region.Seed = seed;
            var sim = BattleSim.New(Data, setup);
            sim.FullCoverage = true;
            Fill(sim, 5000);
            var map = sim.Map;
            // The first place with room for a crowd at both ends.
            List<Vector2> Crowd(Vector2 bank, Vector2 off) => Enumerable.Range(0, 200).Select(k => bank + off * 70 + new Vector2(k % 14 - 7, k / 14 - 7) * 9)
                .Where(p => map.PassableAt(p) && map.LineClear(p, bank) && Vector2.Distance(p, bank) > 24).Take(12).ToList();
            foreach (int c in Enumerable.Range(0, map.GroundCells.Length).Where(c => c % 37 == 0 && map.GroundAt(c) == Ground.Water))
            {
                var plan = sim.PlanBridge(BridgeKind.Pontoon, map.Center(c));
                if (plan.Refusal != null || plan.Meters < 30) continue;
                // Only where the way round is long: otherwise they rightly take that.
                var round = new FlowField();
                round.Build(map, plan.To);
                if (round.Reaches(plan.From) && round.CostFrom(plan.From) < 3000) continue;
                Vector2 a = map.Center(plan.From), b = map.Center(plan.To), way = Vector2.Normalize(b - a);
                List<Vector2> here = Crowd(a, -way), there = Crowd(b, way);
                if (here.Count < 12 || there.Count < 12) continue;
                Check(sim.PlanBridge(plan.Kind, plan.From, plan.To).Line.SequenceEqual(plan.Line), $"seed {seed}: the same banks give another bridge");
                var bridge = Span(sim, BridgeKind.Pontoon, c % map.Size, c / map.Size);
                var units = here.Concat(there).Select(p => Add(sim, "main_battle_tank", Owners.Player, p)).ToList();
                sim.MoveUnits(units.Take(12).ToList(), b + way * 70, Owners.Player);
                sim.MoveUnits(units.Skip(12).ToList(), a - way * 70, Owners.Player);
                int most = 0;
                for (int t = 0; t < 2500 && units.Any(i => Get(sim, i).Mode == UnitMode.Moving); t++) { sim.Tick(); most = Math.Max(most, OnDeck(sim, bridge)); }
                Check(most <= 2, $"seed {seed}: {most} on it at once");
                for (int k = 0; k < 24; k++) Check(Vector2.Dot(Get(sim, units[k]).Pos - (a + b) / 2, way) * (k < 12 ? 1 : -1) > 0, $"seed {seed}: vehicle {k} didn't get over");
                tried++;
                break;
            }
        }
        Check(tried >= 2, $"only {tried} places to try");
    }

    public static void NobodyStopsOrTurnsRoundOnAPontoon()
    {
        var (sim, x, z) = WideRiver();
        var map = sim.Map;
        var bridge = Span(sim, BridgeKind.Pontoon, x, z + 12);
        int tank = Add(sim, "main_battle_tank", Owners.Player, map.Center(map.Index(x - 8, z + 12)));
        // Told to go to the middle of it, to stop there, and to turn back there: each time it ends up on land.
        Check(sim.MoveUnits(new[] { tank }, map.Center(map.Index(x, z + 12)), Owners.Player) == null, "refused");
        Run(sim, 25);
        Check(map.GroundAt(map.CellAt(Get(sim, tank).Pos)) != Ground.Water, "stands on the deck");
        Check(sim.MoveUnits(new[] { tank }, map.Center(map.Index(x - 12, z + 12)), Owners.Player) == null, "refused");
        for (int t = 0; t < 600 && OnDeck(sim, bridge) == 0; t++) sim.Tick();
        int waiting = Add(sim, "main_battle_tank", Owners.Player, map.Center(map.Index(x - 7, z + 12)));
        Check(sim.MoveUnits(new[] { waiting }, map.Center(map.Index(x + 12, z + 12)), Owners.Player) == null && OnDeck(sim, bridge) == 1, "nobody on it");
        sim.StopUnits(new[] { tank }, Owners.Player);
        Run(sim, 40);
        Check(OnDeck(sim, bridge) == 0 && Get(sim, waiting).Pos.X > map.Center(map.Index(x + 6, 0)).X, "one that was stopped on it blocks it");
    }

    public static void ALauncherThatHoldsBackDoesntTakeAPontoon()
    {
        var (sim, x, z) = WideRiver();
        var map = sim.Map;
        var bridge = Span(sim, BridgeKind.Pontoon, x, z + 12);
        Vector2 At(int dx, int dz) => map.Center(map.Index(x + dx, z + dz));
        int launcher = Add(sim, "drone_launcher", Owners.Player, At(-7, 12));
        sim.State.Units[sim.UnitIndex(launcher)].Drones = 0;
        Add(sim, "recon_vehicle", Owners.Player, At(50, 24));
        Add(sim, "mobile_command_post", Owners.Player, At(25, 24));
        int enemy = Add(sim, "supply_truck", Owners.Enemy, At(52, 12));
        sim.AttackMove(new[] { launcher }, At(52, 12), Owners.Player);
        bool held = false;
        for (int t = 0; t < 300 && sim.UnitIndex(enemy) >= 0; t++)
        {
            sim.Tick();
            held |= Get(sim, launcher).HoldsBack;
            Check(OnDeck(sim, bridge) == 0, "drove onto the bridge with an enemy in its drones' reach");
        }
        Check(held, "never held back");
    }

    public static void ConvoysAndTanksShareAPontoon()
    {
        var (sim, x, z) = WideRiver();
        var map = sim.Map;
        var east = Place(sim, "depot", map.Index(x + 26, z), 40);
        var bridge = Span(sim, BridgeKind.Pontoon, x, z + 8);
        int west = bridge.Line.MinBy(c => c % map.Size), over = bridge.Line.MaxBy(c => c % map.Size);
        (east.Complete, east.Progress) = (true, 1);
        foreach (var (a, b) in new[] { (map.Index(map.StartX, map.StartZ + 2), west), (over, map.Index(east.X + 1, east.Z + east.H)) })
            foreach (int c in sim.PlanRoad(a, b)!) map.SetRoad(c, RoadKind.Built);
        sim = SaveGame.Read(SaveGame.Write(sim), Data);
        sim.FullCoverage = true;
        map = sim.Map;
        bridge = sim.State.Bridges.Single();
        east = sim.FindBuilding(east.Id)!;
        Fill(sim, 2000);
        int steel = Data.Good("steel");
        for (int k = 0; k < 6; k++) sim.QueueUnit(Hq(sim).Id, Data.Unit("cargo_truck"), Owners.Player);
        for (int k = 0; k < 6; k++) { int i = sim.UnitIndex(Add(sim, "cargo_truck", Owners.Player, Hq(sim).Center)); sim.State.Units[i].Mode = UnitMode.Docked; sim.State.Units[i].Dock = Hq(sim).Id; }
        Check(sim.CreateRoute(Hq(sim).Id, east.Id, steel, 6, Owners.Player) == null, "no line");
        var tanks = Enumerable.Range(0, 8).Select(k => Add(sim, "main_battle_tank", Owners.Player, map.Center(map.Index(x + 8 + k % 4 * 2, z + 14 + k / 4 * 2)))).ToList();
        Check(sim.MoveUnits(tanks, map.Center(map.Index(x - 16, z + 16)), Owners.Player) == null, "refused");
        int most = 0;
        for (int t = 0; t < 2400; t++) { sim.Tick(); most = Math.Max(most, OnDeck(sim, bridge)); }
        Check(most <= 2, $"{most} on it at once");
        Check(tanks.All(i => Get(sim, i).Pos.X < map.Center(map.Index(x - 3, 0)).X), "tanks are left behind");
        Check(sim.State.Routes[0].Delivered > 200, $"only {sim.State.Routes[0].Delivered:0} steel came over");
        // Its path is lost while a truck is on the deck, as when the roads change.
        east.Stock[steel] = 0;
        bool TruckOnIt() => sim.State.Units.Take(sim.State.UnitCount).Any(u => u.Mode == UnitMode.Road && bridge.Cells.Contains(map.CellAt(u.Pos)));
        for (int t = 0; t < 1200 && !TruckOnIt(); t++) sim.Tick();
        Check(TruckOnIt(), "no truck comes");
        for (int i = 0; i < sim.State.UnitCount; i++) if (sim.State.Units[i].Mode == UnitMode.Road) sim.State.Units[i].Path = null;
        float had = sim.State.Routes[0].Delivered;
        for (int k = 0; k < 10; k++) { east.Stock[steel] = 0; Run(sim, 15); }
        Check(sim.State.Routes[0].Delivered > had + 100, $"only {sim.State.Routes[0].Delivered - had:0} steel came over afterwards");
    }

    public static void ACompanyGoesRoundWhenThatIsQuickerThanAPontoonsQueue()
    {
        var (sim, x, z) = WideRiver();
        var map = sim.Map;
        var pontoon = Span(sim, BridgeKind.Pontoon, x, z);
        var steel = Span(sim, BridgeKind.Built, x, z + 24);
        int Crossed(int count)
        {
            var units = Enumerable.Range(0, count).Select(k => Add(sim, "main_battle_tank", Owners.Player, map.Center(map.Index(x - 10 - k % 4 * 2, z + 4 + k / 4 * 2)))).ToList();
            Check(sim.MoveUnits(units, map.Center(map.Index(x + 16, z)), Owners.Player) == null, "refused");
            var byPontoon = new HashSet<int>();
            for (int t = 0; t < 1500 && units.Any(i => Get(sim, i).Mode == UnitMode.Moving); t++)
            {
                sim.Tick();
                foreach (int i in units) if (pontoon.Cells.Contains(map.CellAt(Get(sim, i).Pos))) byPontoon.Add(i);
            }
            Check(units.All(i => Get(sim, i).Pos.X > map.Center(map.Index(x + 3, 0)).X), $"not all {count} are over");
            foreach (int i in units) sim.State.Units[sim.UnitIndex(i)].Health = 0;
            sim.Tick();
            return byPontoon.Count;
        }
        Check(Crossed(1) == 1, "one tank went round");
        Check(Crossed(16) <= 4, "sixteen queued at the pontoon");
    }

    public static void APontoonFallsToAFewShotsAndIsGone()
    {
        var (sim, x, z) = WideRiver();
        var map = sim.Map;
        sim.State.Setup.EqualSides = true;
        var pontoon = Span(sim, BridgeKind.Pontoon, x, z + 12);
        var lasting = Span(sim, BridgeKind.Built, x, z - 12);
        int enemy = Add(sim, "main_battle_tank", Owners.Enemy, map.Center(map.Index(x + 150 / 8, z + 90)));
        // The other side doesn't know of a new bridge until it has seen it.
        Check(!sim.KnowsBridge(pontoon, Owners.Enemy) && sim.Attack(new[] { enemy }, pontoon.Id, Owners.Enemy) != null, "found unseen");
        sim.State.Units[sim.UnitIndex(enemy)].Pos = map.Center(map.Index(x + 12, z + 12));
        Run(sim, 2);
        Check(sim.KnowsBridge(pontoon, Owners.Enemy), "not found in plain sight");
        var result = sim.Result();
        Check(result.Bridges.Count == 1 && result.Bridges[0].Built && result.Roads.Count == lasting.Line.Count, "a pontoon stays, or a permanent bridge doesn't");
        Check(sim.Attack(new[] { enemy }, pontoon.Id, Owners.Enemy) == null, "can't be shot at");
        int seconds = 0;
        for (; seconds < 60 && sim.FindBridge(pontoon.Id) != null; seconds++) Run(sim, 1);
        Check(seconds < 30, $"one tank took {seconds} s");
        Check(!map.Passable(map.Index(x, z + 12)) && map.RoadCells[map.Index(x, z + 12)] == 0 && sim.State.Bridges.Count == 1, "something is left of it");
        Check(sim.PlanBridge(BridgeKind.Pontoon, map.Center(map.Index(x, z + 12))).Refusal == null, "no new one can be laid");
    }

    public static void TenTanksNeedAboutHalfAMinuteForABridge()
    {
        var (sim, bridge, x, z) = River();
        var tanks = Enumerable.Range(0, 10).Select(k => Add(sim, "main_battle_tank", Owners.Player, sim.Map.Center(sim.Map.Index(x - 7 + k / 5 * 2, z - 6 + k % 5 * 3)))).ToList();
        Check(sim.Attack(tanks, bridge.Id, Owners.Player) == null, "refused");
        int t = 0;
        for (; t < 1200 && !bridge.Down; t++) sim.Tick();
        Check(t is > 200 and < 500, $"it took {t / 10} s");
    }

    public static void ARoadStopsAtTheWaterUnlessBridgesAreBuiltWithIt()
    {
        var (sim, x, z) = WideRiver();
        var map = sim.Map;
        int from = map.Index(x - 10, z + 5), to = map.Index(x + 10, z + 8), steel = Data.Good("steel");
        Check(sim.BuildRoad(from, to, Owners.Player) is { } why && why.Contains("bridge") && !sim.Roads(Owners.Player).Any(), "a road crossed the water");
        // A commander's road brings its bridge, at the price of a permanent one, and one engineer does all of it.
        var path = sim.PlanRoad(from, to, Owners.Player, bridges: true)!;
        float cost = sim.RoadCost(path)[steel], before = Hq(sim).Stock[steel];
        Check(cost is >= 75 and < 105, $"the road and its bridge cost {cost} steel");
        Add(sim, "engineering_vehicle", Owners.Player, map.Center(map.Index(x - 12, z + 5)));
        Check(sim.BuildRoad(from, to, Owners.Player, bridges: true) == null, "refused");
        for (int t = 0; t < 2000 && (sim.State.BridgeWorks.Count > 0 || sim.State.RoadWorks.Count > 0); t++) sim.Tick();
        Check(sim.State.BridgeWorks.Count == 0 && sim.State.RoadWorks.Count == 0 && map.RoadCells[to] != 0, "not finished");
        Check(sim.State.Bridges.Single().Kind == BridgeKind.Built, "no permanent bridge");
        Near(before - Hq(sim).Stock[steel], cost, 3, "what it cost in the end");
        Check(sim.PlanRoad(from, to) is { } joined && joined.Any(c => map.GroundAt(c) == Ground.Water), "a road can't use the bridge there is");
    }

    public static void AFordIsCrossedSlowly()
    {
        var (sim, x, z) = WideRiver();
        var map = sim.Map;
        for (int c = x - 2; c <= x + 2; c++)
            for (int dz = -2; dz <= 2; dz++) map.GroundCells[map.Index(c, z + 12 + dz)] = (byte)Ground.Ford;
        map.RebuildCosts();
        int tank = Add(sim, "main_battle_tank", Owners.Player, map.Center(map.Index(x - 10, z + 12)));
        Check(sim.MoveUnits(new[] { tank }, map.Center(map.Index(x + 12, z + 12)), Owners.Player) == null, "refused");
        float wet = 0;
        for (int t = 0; t < 1200 && Get(sim, tank).Mode == UnitMode.Moving; t++)
        {
            sim.Tick();
            if (map.GroundAt(map.CellAt(Get(sim, tank).Pos)) == Ground.Ford) wet += 0.1f;
        }
        ref readonly var s = ref sim.StatsOf(Get(sim, tank));
        Check(Get(sim, tank).Pos.X > map.Center(map.Index(x + 3, 0)).X, "not over");
        Near(40 / wet / (s.Speed * s.OffRoadFactor), Data.Rules.FordSpeed, 0.08f, "its speed in the ford");
    }
}
