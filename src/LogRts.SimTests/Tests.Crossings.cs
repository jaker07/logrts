using System.Collections.Concurrent;
using System.Numerics;
using LogRts.Sim;

namespace LogRts.SimTests;

// Crossings and rail, C1: every river has three bridges, spread out, and a ford that nothing can destroy.
public static partial class Tests
{
    /// <summary>The cells of each stretch that passes a test, corner to corner counted as joined.</summary>
    static List<List<int>> Stretches(MapState map, Func<int, bool> part)
    {
        var found = new List<List<int>>();
        var seen = new HashSet<int>();
        for (int start = 0; start < map.Cost.Length; start++)
        {
            if (!part(start) || !seen.Add(start)) continue;
            var cells = new List<int> { start };
            for (int k = 0; k < cells.Count; k++)
                for (int step = 0; step < 9; step++)
                {
                    int x = cells[k] % map.Size + step % 3 - 1, z = cells[k] / map.Size + step / 3 - 1;
                    if (map.InBounds(x, z) && part(map.Index(x, z)) && seen.Add(map.Index(x, z))) cells.Add(map.Index(x, z));
                }
            found.Add(cells);
        }
        return found;
    }

    static Vector2 Middle(MapState map, List<int> cells) => cells.Aggregate(Vector2.Zero, (sum, c) => sum + map.Center(c)) / cells.Count;

    /// <summary>What is wrong with a map's crossings.</summary>
    static void CheckCrossings(MapState map, string name, ConcurrentBag<string> bad)
    {
        var bridges = Stretches(map, c => map.Deck[c] != MapState.NoDeck);
        var fords = Stretches(map, c => map.GroundAt(c) == Ground.Ford);
        if (bridges.Count < 3) bad.Add($"{name}: {bridges.Count} bridges");
        if (fords.Count != 1) { bad.Add($"{name}: {fords.Count} fords"); return; }
        var middles = bridges.Select(b => Middle(map, b)).ToList();
        float quarter = map.WorldSize / 4;
        for (int i = 0; i < middles.Count; i++)
            for (int j = 0; j < i; j++)
                if (Vector2.Distance(middles[i], middles[j]) < quarter) bad.Add($"{name}: two bridges {Vector2.Distance(middles[i], middles[j]):0} m apart");
        var ford = Middle(map, fords[0]);
        if (middles.Any(m => Vector2.Distance(m, ford) < 150)) bad.Add($"{name}: the ford is {middles.Min(m => Vector2.Distance(m, ford)):0} m from a bridge");
        int across = Math.Min(fords[0].GroupBy(c => c % map.Size).Count(), fords[0].GroupBy(c => c / map.Size).Count());
        if (across * MapState.CellSize < 32) bad.Add($"{name}: the ford is {across} cells across");
        if (fords[0].Any(c => map.RoadCells[c] != 0 || map.Deck[c] != 0 || map.Blocked[c] != 0 || map.DepositGood[c] != 0)) bad.Add($"{name}: something is in the ford");
        var depths = fords[0].Select(c => -map.HeightAt(map.Center(c))).ToList();
        if (depths.Min() <= 0 || depths.Max() > 1) bad.Add($"{name}: the ford is {depths.Min():0.00} to {depths.Max():0.00} m deep");
        if (map.Neutrals.Any(s => map.GroundAt(map.Index(s.X, s.Z)) == Ground.Ford)) bad.Add($"{name}: scenery in the ford");

        // Roads lead to both ends of each bridge, from the headquarters, without using another bridge for one end and not the other.
        var gates = new[] { (map.StartX, map.StartZ), (map.EnemyX, map.EnemyZ) }.Select(h => map.Nearest(map.Index(h.Item1, h.Item2 + 2), 3, c => map.RoadCells[c] != 0)).ToArray();
        var search = new GridSearch();
        foreach (var bridge in bridges)
        {
            var others = bridges.Where(b => b != bridge).SelectMany(b => b).ToHashSet();
            if (search.Find(map.Size, new[] { gates[0] }, new[] { gates[1] }, c => map.RoadCells[c] != 0 && !others.Contains(c) ? 1 : -1, diagonals: true, corner: map.Passable) == null)
                bad.Add($"{name}: no road from one headquarters to the other over the bridge at {Middle(map, bridge) / MapState.CellSize:0}");
        }

        // With all bridges down, vehicles still get across.
        var cost = (byte[])map.Cost.Clone();
        foreach (int c in bridges.SelectMany(b => b)) cost[c] = 0;
        var down = new MapState(map.Size) { Cost = cost };
        var field = new FlowField();
        field.Build(down, gates[0]);
        if (!field.Reaches(gates[1])) bad.Add($"{name}: with all bridges down the headquarters are cut off");
        // And over the ford only: the river isn't filled in anywhere.
        foreach (int c in fords[0]) cost[c] = 0;
        field.Build(down, gates[0]);
        if (field.Reaches(gates[1])) bad.Add($"{name}: there is a way over the river besides the bridges and the ford");
    }

    static void CheckFairCrossings(MapState map, string name, ConcurrentBag<string> bad)
    {
        var fields = new[] { new FlowField(), new FlowField() };
        fields[0].Build(map, map.Index(map.StartX, map.StartZ));
        fields[1].Build(map, map.Index(map.EnemyX, map.EnemyZ));
        int Cell(List<int> cells) => cells.MinBy(c => Vector2.DistanceSquared(map.Center(c), Middle(map, cells)));
        var bridges = Stretches(map, c => map.Deck[c] != MapState.NoDeck).Select(Cell).ToList();
        var far = fields.Select(f => bridges.Select(b => f.Meters(map, b)).Order().ToList()).ToArray();
        int ford = Cell(Stretches(map, c => map.GroundAt(c) == Ground.Ford)[0]);
        void Level(string what, float a, float b) { if (MathF.Max(a, b) > MathF.Min(a, b) * 1.34f) bad.Add($"{name}: {what} {a:0} m against {b:0} m"); }
        for (int k = 0; k < bridges.Count; k++) Level($"bridge {k + 1}", far[0][k], far[1][k]);
        Level("ford", fields[0].Meters(map, ford), fields[1].Meters(map, ford));
    }

    public static void EveryRegionHasThreeBridgesAndAFord()
    {
        var bad = new ConcurrentBag<string>();
        Parallel.ForEach(AllRegions, region =>
        {
            var ground = BattleIn(region).Region;
            for (int level = 0; level <= 3; level++)
            {
                string name = $"{Campaign.Theater.Regions[region].Def.Name} with roads {level}";
                CheckCrossings(Developed(ground, level, level), name, bad);
                CheckFairCrossings(Developed(ground, level, level), name, bad);
            }
        });
        Check(bad.IsEmpty, $"{bad.Count} problems: " + string.Join("; ", bad.OrderBy(b => b).Take(40)));
    }

    /// <summary>A headquarters' surroundings laid flat, with a ford across them that is so many cells wide.</summary>
    static (BattleSim Sim, int X, int Z) Ford(int width)
    {
        var sim = Bare();
        var map = sim.Map;
        int x = map.StartX + 14, z = map.StartZ;
        for (int cz = z - 12; cz <= z + 12; cz++)
            for (int cx = x - 8; cx <= x + width + 8; cx++)
            {
                int c = map.Index(cx, cz);
                map.GroundCells[c] = (byte)(cx >= x && cx < x + width ? Ground.Ford : Ground.Grass);
                (map.RoadCells[c], map.Blocked[c], map.Deck[c], map.DepositGood[c]) = (0, 0, 0, 0);
            }
        map.RebuildCosts();
        sim.Tick();
        return (sim, x, z);
    }

    public static void AFordIsCrossedAtAThirdOfTheSpeed()
    {
        var (sim, x, z) = Ford(16);
        var map = sim.Map;
        int tank = Put(sim, "main_battle_tank", map.Center(map.Index(x - 7, z)));
        sim.MoveUnits(new[] { tank }, map.Center(map.Index(x + 16 + 6, z)), Owners.Player);
        float dry = 0, wet = 0;
        for (int t = 0; t < 1200 && Get(sim, tank).Mode == UnitMode.Moving; t++)
        {
            sim.Tick();
            var u = Get(sim, tank);
            if (map.GroundAt(map.CellAt(u.Pos)) == Ground.Ford) { if (map.CellAt(u.Pos) % map.Size is var at && at > x + 2 && at < x + 13) wet = MathF.Max(wet, u.Speed); }
            else dry = MathF.Max(dry, u.Speed);
        }
        Check(map.CellAt(Get(sim, tank).Pos) % map.Size >= x + 16, "it never got across");
        Near(wet / dry, 0.33f, 0.04f, $"{wet:0.0} m/s in the ford against {dry:0.0}");
    }

    public static void NothingIsBuiltOnAFord()
    {
        var (sim, x, z) = Ford(8);
        Fill(sim);
        int type = Data.Building("diesel_generator");
        var (w, h) = Data.Buildings[type].Footprint(1, 0);
        Check(sim.CheckPlacement(type, x - 2 - w, z, Owners.Player) == null, $"not beside it either: {sim.CheckPlacement(type, x - 2 - w, z, Owners.Player)}");
        foreach (int at in new[] { x - 1, x + 2 }) Check(sim.CheckPlacement(type, at, z, Owners.Player) == "Can't build on a ford", $"at {at - x}: {sim.CheckPlacement(type, at, z, Owners.Player)}");
    }

    /// <summary>Corner to corner through a ford is the dearest step there is: the way across it has to be the cheapest all the same.</summary>
    public static void TheWayThroughAFordIsTheCheapest()
    {
        var map = new MapState(64);
        for (int c = 0; c < map.GroundCells.Length; c++) map.GroundCells[c] = (byte)(c % 64 is >= 20 and < 40 ? Ground.Ford : Ground.Grass);
        map.RebuildCosts();
        var field = new FlowField();
        field.Build(map, map.Index(50, 50));
        int Price(int from)
        {
            int sum = 0;
            for (int c = from, steps = 0; c != field.Goal && steps < 200; c = field.Next[c], steps++)
            {
                int n = field.Next[c], step = (map.Cost[c] + map.Cost[n]) / 2;
                sum += c % 64 != n % 64 && c / 64 != n / 64 ? step * 14 / 10 : step;
            }
            return sum;
        }
        foreach (int from in new[] { map.Index(5, 5), map.Index(30, 10), map.Index(10, 60) })
        {
            // Straight across it and slantwise on the dry ground.
            int slant = Math.Min(Math.Abs(from / 64 - 50), 50 - from % 64), straight = Math.Max(Math.Abs(from / 64 - 50), 50 - from % 64) - slant;
            Check(field.Reaches(from) && Price(from) <= 42 * slant + 30 * straight, $"{Price(from)} from {from % 64},{from / 64}");
        }
        Check(Enumerable.Range(0, 64 * 64).All(field.Reaches), "some of it isn't reached");
    }

    public static void TheSetupsMapsHaveCrossingsToo()
    {
        var bad = new ConcurrentBag<string>();
        Parallel.ForEach(new[] { "sandbox", "base_vs_base", "skirmish", "stress_1000" }, id => CheckCrossings(ReadOnlyMap(Setup(id).Region, Data), id, bad));
        Check(bad.IsEmpty, string.Join("; ", bad.OrderBy(b => b)));
    }
}
