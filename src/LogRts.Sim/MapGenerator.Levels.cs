using System.Numerics;

namespace LogRts.Sim;

// What the levels of a region's roads and rail put on its map. It comes after the ground, uses none of its random numbers and
// touches neither heights, water nor deposits, so that a new road doesn't move a hill, nor a base that was saved there.
public static partial class MapGenerator
{
    /// <summary>The road level that the ground is made with.</summary>
    const int PlainRoads = 2;

    /// <summary>Changes the roads of a map that has none of its levels yet, and lays its rail line.</summary>
    public static void Develop(MapState map, RegionSpec region)
    {
        if (region.RoadLevel is { } road && road != PlainRoads)
        {
            // An even map stays about as fair as its ground is.
            float worst = region.Layout == "even" ? MathF.Max(1.3f, Unfairness(map)) : float.MaxValue;
            if (road < PlainRoads) ThinRoads(map, road, worst);
            else AddRoads(map, worst);
        }
        if (region.RailLevel is > 0 and var rail) LayRails(map, rail);
        map.RebuildCosts();
    }

    /// <summary>A cost for each cell, worked out when it is first asked for: a search asks several times.</summary>
    static Func<int, float> Once(MapState map, Func<int, float> cost)
    {
        var known = new float[map.Size * map.Size];
        Array.Fill(known, float.NaN);
        return c => float.IsNaN(known[c]) ? known[c] = cost(c) : known[c];
    }

    static int Gate(MapState map, int owner) => owner == Owners.Player ? map.Index(map.StartX, map.StartZ + 2) : map.Index(map.EnemyX, map.EnemyZ + 2);

    /// <summary>The farthest of the two distances along the axes from a cell to a headquarters, the nearer one.</summary>
    static int FromHeadquarters(MapState map, int x, int z) => Math.Min(
        Math.Max(Math.Abs(x - map.StartX), Math.Abs(z - map.StartZ)), Math.Max(Math.Abs(x - map.EnemyX), Math.Abs(z - map.EnemyZ)));

    /// <summary>How many times as far one side drives as the other, at worst: to its own entry points and deposits against the other's
    /// like them, to what lies in the middle, and to the crossings of a river.</summary>
    static float Unfairness(MapState map)
    {
        map.RebuildCosts();
        var homes = new[] { map.Index(map.StartX, map.StartZ), map.Index(map.EnemyX, map.EnemyZ) };
        var fields = homes.Select(h => { var f = new FlowField(); f.Build(map, h); return f; }).ToArray();
        float worst = 1;
        void Compare(int first, int second)
        {
            if (!fields[0].Reaches(first) || !fields[1].Reaches(second)) { worst = float.MaxValue; return; }
            float a = fields[0].Meters(map, first), b = fields[1].Meters(map, second);
            worst = MathF.Max(worst, MathF.Max(a, b) / MathF.Max(1, MathF.Min(a, b)));
        }
        foreach (var kind in map.EntryPoints.GroupBy(e => e.Kind))
            foreach (var (mine, theirs) in kind.Where(e => e.Owner == Owners.Player).Zip(kind.Where(e => e.Owner != Owners.Player)))
                Compare(map.Index(mine.X, mine.Z), map.Index(theirs.X, theirs.Z));
        // A deposit clearly nearer one side is that side's; they are matched by how near they are.
        const float middle = 14.5f * MapState.CellSize;
        foreach (var good in Patches(map).GroupBy(p => map.DepositGood[p[0]]))
        {
            var places = good.Select(p => map.CellAt(p.Aggregate(Vector2.Zero, (s, c) => s + map.Center(c)) / p.Count)).ToList();
            float Far(int place, int side) => Vector2.Distance(map.Center(place), map.Center(homes[side]));
            var own = new[] { 0, 1 }.Select(side => places.Where(p => Far(p, side) < Far(p, 1 - side) - middle).OrderBy(p => Far(p, side)).ToList()).ToArray();
            foreach (var (mine, theirs) in own[0].Zip(own[1])) Compare(mine, theirs);
            foreach (int shared in places.Except(own[0]).Except(own[1])) Compare(shared, shared);
        }
        return MathF.Max(worst, CrossingUnfairness(map, fields));
    }

    // ---- Roads ----

    /// <summary>Level 1 leaves the main roads: from the entry points to each headquarters and from one to the other. Level 0 leaves
    /// the first, and one road that joins them to both ends of each bridge. Streets, bridges with the ends of their roads, and ways cut through rock stay: without them parts of the map would be cut off.</summary>
    static void ThinRoads(MapState map, int level, float worst)
    {
        int n = map.Size;
        var keep = new HashSet<int>();
        var search = new GridSearch();
        void Keep(int from, int to)
        {
            if (search.Find(n, new[] { from }, new[] { to }, c => map.RoadCells[c] != 0 && map.Cost[c] != 0 ? 1 : -1, diagonals: true, corner: map.Passable) is { } path) keep.UnionWith(path);
        }
        foreach (var e in map.EntryPoints) Keep(map.Index(e.X, e.Z + 2), Gate(map, e.Owner));
        if (level > 0) Keep(Gate(map, Owners.Player), Gate(map, Owners.Enemy));
        foreach (var end in BridgeEnds(map))
        {
            // From each end along its own bank: at level 1 all the way to a headquarters, at level 0 to the nearest road that stays.
            var gates = new[] { Gate(map, Owners.Player), Gate(map, Owners.Enemy) };
            ICollection<int> goals = level > 0 ? gates : keep.Concat(gates).ToHashSet();
            int[]? Along(bool bank) => search.Find(n, new[] { end }, goals, c => map.RoadCells[c] != 0 && map.Cost[c] != 0 && !(bank && map.Deck[c] != MapState.NoDeck) ? 1 : -1, diagonals: true, corner: map.Passable);
            if ((Along(true) ?? Along(false)) is { } path) keep.UnionWith(path);
        }
        bool Needed(int c)
        {
            if (map.GroundAt(c) is Ground.Urban or Ground.Rock) return true;
            for (int dz = -2; dz <= 2; dz++)
                for (int dx = -2; dx <= 2; dx++)
                    if (map.InBounds(c % n + dx, c / n + dz) && map.GroundAt(map.Index(c % n + dx, c / n + dz)) == Ground.Water) return true;
            return false;
        }
        var gone = new HashSet<int>();
        for (int c = 0; c < n * n; c++)
            if (map.RoadCells[c] != 0 && !keep.Contains(c) && !Needed(c)) { map.RoadCells[c] = (byte)RoadKind.None; gone.Add(c); }
        // Where one side would miss them more than the other, the longest come back until it doesn't.
        if (worst == float.MaxValue || Unfairness(map) <= worst) return;
        foreach (var run in RoadGeometry.Runs(n, gone.Contains).OrderByDescending(r => r.Count))
        {
            foreach (int c in run) map.RoadCells[c] = (byte)RoadKind.Existing;
            if (Unfairness(map) <= worst) return;
        }
    }

    /// <summary>Level 3: a second main road between the headquarters, and one to every deposit outside their reach. They follow the
    /// ground as it is and use the bridges there are.</summary>
    static void AddRoads(MapState map, float worst)
    {
        int n = map.Size;
        var search = new GridSearch();
        var roads = Enumerable.Range(0, n * n).Where(c => map.RoadCells[c] != 0).ToHashSet();
        var laid = new List<List<int>>();
        // What a new road costs on a cell; -1 where none can go. Roads that are there have a price of their own in each search.
        var open = Once(map, c =>
        {
            int x = c % n, z = c / n;
            if (x < 2 || z < 2 || x >= n - 2 || z >= n - 2 || map.Cost[c] == 0 || FromHeadquarters(map, x, z) <= 2 || map.DepositGood[c] != 0) return -1;
            if (map.EntryPoints.Any(e => Math.Abs(x - e.X) <= 1 && Math.Abs(z - e.Z) <= 1)) return -1;
            if (map.GroundAt(c) is Ground.Water or Ground.Ford || map.HeightAt(map.Center(c)) < MapState.WaterLevel + 1) return -1;
            return (map.GroundAt(c) == Ground.Forest ? 1.4f : 1) + map.Steepness(x, z) * 0.4f;
        });
        float Cost(int c, float existing)
        {
            if (map.RoadCells[c] == 0) return open(c);
            return map.Cost[c] == 0 || map.DepositGood[c] != 0 || FromHeadquarters(map, c % n, c / n) <= 2 ? -1 : existing;
        }
        void Lay(int from, ICollection<int> to, float existing)
        {
            if (search.Find(n, new[] { from }, to, c => Cost(c, existing), diagonals: true, corner: map.Passable) is not { } path) return;
            laid.Add(path.Where(c => map.RoadCells[c] == 0).ToList());
            foreach (int c in laid[^1]) { map.RoadCells[c] = (byte)RoadKind.Existing; roads.Add(c); }
        }
        Lay(Gate(map, Owners.Enemy), new[] { Gate(map, Owners.Player) }, 2.5f);
        foreach (var patch in Patches(map))
        {
            int x = patch.Sum(c => c % n) / patch.Count, z = patch.Sum(c => c / n) / patch.Count;
            if (FromHeadquarters(map, x, z) < 18) continue;
            int beside = map.Nearest(map.Index(x, z), 8, c => Cost(c, 1) >= 0);
            if (beside >= 0) Lay(beside, roads, 0.25f);
        }
        if (worst == float.MaxValue || Unfairness(map) <= worst) return;
        // One by one, without those that would help one side more than the other.
        foreach (var road in laid)
            foreach (int c in road) map.RoadCells[c] = (byte)RoadKind.None;
        foreach (var road in laid)
        {
            foreach (int c in road) map.RoadCells[c] = (byte)RoadKind.Existing;
            if (Unfairness(map) <= worst) continue;
            foreach (int c in road) map.RoadCells[c] = (byte)RoadKind.None;
        }
    }

    /// <summary>The cells of road where each bridge comes ashore.</summary>
    internal static List<int> BridgeEnds(MapState map)
    {
        int n = map.Size;
        bool Bridge(int c) => map.RoadCells[c] != 0 && map.GroundAt(c) == Ground.Water;
        return Enumerable.Range(0, n * n).Where(c => map.RoadCells[c] != 0 && !Bridge(c) && c % n > 0 && c % n < n - 1 && c / n > 0 && c / n < n - 1
            && new[] { 1, -1, n, -n }.Any(d => Bridge(c + d))).ToList();
    }

    /// <summary>The deposits, each as its cells.</summary>
    internal static List<List<int>> Patches(MapState map)
    {
        int n = map.Size;
        var patches = new List<List<int>>();
        var done = new bool[n * n];
        for (int start = 0; start < n * n; start++)
        {
            if (map.DepositGood[start] == 0 || done[start]) continue;
            var cells = new List<int> { start };
            done[start] = true;
            for (int k = 0; k < cells.Count; k++)
                foreach (int step in new[] { 1, -1, n, -n })
                {
                    int next = cells[k] + step;
                    if ((uint)next >= (uint)(n * n) || done[next] || map.DepositGood[next] != map.DepositGood[start]) continue;
                    done[next] = true;
                    cells.Add(next);
                }
            patches.Add(cells);
        }
        return patches;
    }

    // ---- Rail ----

    /// <summary>
    /// A line from one side's rail head to the other's and on to the edges of the map: a single track at level 1, a double one from
    /// level 2, and sidings by the rail heads at level 3. It is scenery, which can be driven over and built on. Its bridges carry
    /// trains only: nothing can cross water there that couldn't before.
    /// </summary>
    static void LayRails(MapState map, int level)
    {
        int n = map.Size;
        var heads = map.EntryPoints.Where(e => e.Kind == "rail").OrderBy(e => e.Owner).ToList();
        if (heads.Count < 2) return;
        // Past the rail head, on the side away from the road that leaves it.
        int Beside(EntryPointState e) => map.Index(e.X + 2, e.Z);
        var costs = Once(map, c =>
        {
            int x = c % n, z = c / n;
            if (x < 2 || z < 2 || x >= n - 2 || z >= n - 2 || map.Blocked[c] != 0 || FromHeadquarters(map, x, z) <= 4) return -1;
            if (heads.Exists(e => Math.Abs(x - e.X) <= 1 && Math.Abs(z - e.Z) <= 1)) return -1;
            float cost = map.GroundAt(c) switch { Ground.Water => 5, Ground.Rock => 12, _ => 1 + map.Steepness(x, z) * 0.6f };
            if (map.RoadCells[c] != 0) cost += 1.5f; // across a road, but not along it
            if (map.DepositGood[c] != 0) cost += 20;
            if (map.GroundAt(c) == Ground.Ford || map.Deck[c] != MapState.NoDeck) cost += 60; // clear of the fords and the road's bridges
            return FromHeadquarters(map, x, z) <= 16 ? cost * 6 : cost; // round a base, not through it
        });
        var path = new GridSearch().Find(n, new[] { Beside(heads[0]) }, new[] { Beside(heads[1]) }, costs, diagonals: true, corner: c => map.Blocked[c] == 0);
        if (path == null) return;
        var line = path.ToHashSet();
        foreach (var e in heads)
        {
            int step = e.Z < n / 2 ? -1 : 1;
            for (int z = e.Z; z >= 0 && z < n && map.Blocked[map.Index(e.X + 2, z)] == 0; z += step) line.Add(map.Index(e.X + 2, z));
        }
        foreach (int c in line.OrderBy(c => c))
            map.Neutrals.Add(new NeutralStructure { Kind = level > 1 ? "railway_double" : "railway", X = c % n, Z = c / n, Height = 0.4f });
        if (level < 3) return;
        foreach (var e in heads)
            for (int row = -1; row <= 1; row++)
                for (int x = e.X + 5; x < e.X + 19; x++)
                {
                    if (!map.InBounds(x, e.Z + row)) continue;
                    int c = map.Index(x, e.Z + row);
                    if (map.Blocked[c] == 0 && map.RoadCells[c] == 0 && map.DepositGood[c] == 0 && !line.Contains(c) && map.GroundAt(c) is not (Ground.Water or Ground.Ford or Ground.Rock))
                        map.Neutrals.Add(new NeutralStructure { Kind = "rail", X = x, Z = e.Z + row, Height = 0.4f });
                }
    }
}
