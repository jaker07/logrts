using System.Numerics;

namespace LogRts.Sim;

// Where a river can be crossed: three bridges, spread out, and a ford between them that nothing can destroy (CROSSINGS_AND_RAIL.md, C1).
public static partial class MapGenerator
{
    /// <summary>How many bridges cross a river, and how many cells wide its ford is.</summary>
    public const int RiverBridges = 3, FordWidth = 5;
    /// <summary>Cells between the middles of a ford and of the nearest bridge, at least.</summary>
    const int FordApart = 24;
    /// <summary>How deep a ford is, in meters: enough to be water, and little enough to drive through.</summary>
    const float FordDepth = 0.4f;
    /// <summary>One side may have so many times as far to a crossing as the other to its like.</summary>
    const float CrossingLimit = 4 / 3f;

    /// <summary>Cells between the middles of two bridges, at least: a quarter of the map.</summary>
    public static int BridgesApart(int size) => size / 4;

    /// <summary>The bridges of a map, or its fords, each as the cell nearest to its middle.</summary>
    internal static List<int> Crossings(MapState map, bool fords)
    {
        int n = map.Size;
        var found = new List<int>();
        var seen = new HashSet<int>();
        bool Part(int c) => fords ? map.GroundAt(c) == Ground.Ford : map.Deck[c] != MapState.NoDeck;
        for (int start = 0; start < n * n; start++)
        {
            if (!Part(start) || !seen.Add(start)) continue;
            var cells = new List<int> { start };
            for (int k = 0; k < cells.Count; k++)
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int x = cells[k] % n + dx, z = cells[k] / n + dz;
                        if (map.InBounds(x, z) && Part(map.Index(x, z)) && seen.Add(map.Index(x, z))) cells.Add(map.Index(x, z));
                    }
            var mean = cells.Aggregate(Vector2.Zero, (sum, c) => sum + map.Center(c)) / cells.Count;
            found.Add(cells.MinBy(c => Vector2.DistanceSquared(map.Center(c), mean)));
        }
        return found;
    }

    static float Ratio(float a, float b) => MathF.Max(a, b) / MathF.Max(1, MathF.Min(a, b));

    /// <summary>How many times as far one side has to the crossings as the other, at worst. Bridges are matched by how near they
    /// are, the nearest of one side with the nearest of the other; the ford is there for both.</summary>
    static float CrossingUnfairness(MapState map, FlowField[] fields)
    {
        float worst = 1;
        void Compare(int first, int second)
        {
            if (!fields[0].Reaches(first) || !fields[1].Reaches(second)) worst = float.MaxValue;
            else worst = MathF.Max(worst, Ratio(fields[0].Meters(map, first), fields[1].Meters(map, second)));
        }
        var bridges = Crossings(map, fords: false);
        var near = fields.Select(f => bridges.OrderBy(b => f.Meters(map, b)).ToList()).ToArray();
        for (int k = 0; k < bridges.Count; k++) Compare(near[0][k], near[1][k]);
        foreach (int ford in Crossings(map, fords: true)) Compare(ford, ford);
        return worst;
    }

    sealed partial class Builder
    {
        /// <summary>The middle of the river by the row or column it crosses; empty without one.</summary>
        float[] _river = Array.Empty<float>();
        bool _riverRunsDown;
        /// <summary>The two ends of the road over each bridge, the player's and the enemy's, the main road's bridge first.</summary>
        readonly List<(int Home, int Away)> _bridges = new();

        /// <summary>The ford and the cells round it, where a road would raise its bed.</summary>
        readonly HashSet<int> _fordside = new();

        /// <summary>A place to cross: the first and the last cell of water at right angles to the river, how far each side has to its
        /// own end, and whether the player's is the first.</summary>
        readonly record struct Place(int T, int From, int To, float First, float Second, float Rough, bool HomeFirst);

        int RiverCell(int t, int s) => _riverRunsDown ? _m.Index(s, t) : _m.Index(t, s);

        /// <summary>The water at right angles to the river, or null where it is filled in or runs into a lake.</summary>
        (int From, int To)? WaterAt(int t)
        {
            const int longest = 20;
            int middle = Math.Clamp((int)_river[t], 1, _n - 2);
            bool Wet(int s) => s >= 0 && s < _n && _m.GroundAt(RiverCell(t, s)) == Ground.Water;
            if (!Wet(middle)) return null;
            int from = middle, to = middle;
            while (Wet(from - 1) && to - from < longest) from--;
            while (Wet(to + 1) && to - from < longest) to++;
            return to - from is >= 2 and < longest && from > 8 && to < _n - 9 ? (from, to) : null;
        }

        /// <summary>Whether there is firm, open ground on both banks for so many cells to either side of the middle; null if not,
        /// otherwise how rough it is.</summary>
        float? Banks(int t, int from, int to, int half)
        {
            const int ashore = 4;
            float rough = 0;
            for (int dt = -half; dt <= half; dt++)
            {
                if (WaterAt(t + dt) is not { } w || Math.Abs(w.From - from) > half + 2 || Math.Abs(w.To - to) > half + 2) return null;
                for (int k = 1; k <= ashore; k++)
                    foreach (int s in new[] { w.From - k, w.To + k })
                    {
                        int c = RiverCell(t + dt, s);
                        if (_m.Blocked[c] != 0 || _m.DepositGood[c] != 0 || _m.GroundAt(c) is Ground.Rock or Ground.Water) return null;
                        if (FromHeadquarters(_m, c % _n, c / _n) < 8 || _m.EntryPoints.Any(e => Math.Abs(c % _n - e.X) < 5 && Math.Abs(c / _n - e.Z) < 5)) return null;
                        rough += _m.Steepness(c % _n, c / _n);
                    }
            }
            return rough / (ashore * 2 * (2 * half + 1));
        }

        /// <summary>The last resort for a frontier with no room for them on any variation: as many bridges as its roads make.</summary>
        public bool AnyCrossings { get; init; }

        /// <summary>Lays out the crossings once the ground is known, before the roads. A map without room for them is given up.</summary>
        void PlaceCrossings()
        {
            if (_river.Length == 0 || AnyCrossings) return;
            _m.RebuildCosts();
            var fields = new[] { new FlowField(), new FlowField() };
            fields[0].Build(_m, _m.Index(_m.StartX, _m.StartZ));
            fields[1].Build(_m, _m.Index(_m.EnemyX, _m.EnemyZ));
            List<Place> Places(int half)
            {
                var places = new List<Place>();
                for (int t = 12; t < _n - 12; t += 2)
                {
                    if (WaterAt(t) is not { } w || Banks(t, w.From, w.To, half) is not { } rough) continue;
                    int[] ends = { RiverCell(t, w.From - 1), RiverCell(t, w.To + 1) };
                    // One end for each side, reached without crossing.
                    float Far(int side, int end) => fields[side].Reaches(ends[end]) ? fields[side].Meters(_m, ends[end]) : float.PositiveInfinity;
                    bool homeFirst = Far(0, 0) + Far(1, 1) <= Far(0, 1) + Far(1, 0);
                    float first = Far(0, homeFirst ? 0 : 1), second = Far(1, homeFirst ? 1 : 0), across = (w.To - w.From + 1) * MapState.CellSize / 2;
                    if (float.IsFinite(first + second)) places.Add(new Place(t, w.From, w.To, first + across, second + across, rough, homeFirst));
                }
                return places;
            }
            var bridges = Places(1);
            var fords = Places(FordWidth / 2);
            int apart = BridgesApart(_n);
            (float Score, Place[] Bridges, Place Ford)? best = null;
            // Fairness first, then easy banks and a wide spread.
            float Uneven(float a, float b) => Even ? MathF.Max(0, Ratio(a, b) - 1.1f) * 10 : 0;
            foreach (var ford in fords)
            {
                float fordScore = Uneven(ford.First, ford.Second) + ford.Rough * 0.1f;
                if (best is { } b0 && fordScore - 1 >= b0.Score) continue;
                var clear = bridges.Where(b => Math.Abs(b.T - ford.T) >= FordApart).ToList();
                for (int i = 0; i < clear.Count; i++)
                    for (int j = i + 1; j < clear.Count; j++)
                    {
                        if (clear[j].T - clear[i].T < apart) continue;
                        for (int k = j + 1; k < clear.Count; k++)
                        {
                            if (clear[k].T - clear[j].T < apart) continue;
                            var (a, b, c) = (clear[i], clear[j], clear[k]);
                            var (a1, b1, c1) = Sorted(a.First, b.First, c.First);
                            var (a2, b2, c2) = Sorted(a.Second, b.Second, c.Second);
                            float score = fordScore + MathF.Max(Uneven(a1, a2), MathF.Max(Uneven(b1, b2), Uneven(c1, c2)))
                                + (a.Rough + b.Rough + c.Rough) * 0.05f - (c.T - a.T) / (float)_n;
                            if (best == null || score < best.Value.Score) best = (score, new[] { a, b, c }, ford);
                        }
                    }
            }
            if (best is not { } found) throw new InvalidDataException($"Seed {_r.Seed}: no room for the crossings");
            // What a better seed would have to mend anyway is given up before the roads are laid.
            if (Even && MathF.Max(Ratio(found.Ford.First, found.Ford.Second), SideBySide(found.Bridges)) > CrossingLimit * 1.1f)
                throw new InvalidDataException($"Seed {_r.Seed}: the crossings are nearer to one side");
            LayFord(found.Ford);
            // The main road takes the shortest way.
            foreach (var place in found.Bridges.OrderBy(b => b.First + b.Second)) LayBridge(place);
            _m.RebuildCosts();
        }

        static float SideBySide(Place[] bridges) => bridges.Select(b => b.First).Order().Zip(bridges.Select(b => b.Second).Order(), Ratio).Max();

        static (float, float, float) Sorted(float a, float b, float c)
        {
            float low = MathF.Min(a, MathF.Min(b, c)), high = MathF.Max(a, MathF.Max(b, c));
            return (low, a + b + c - low - high, high);
        }

        void LayFord(Place place)
        {
            const int half = FordWidth / 2;
            var rows = Enumerable.Range(place.T - half, FordWidth).Select(t => (T: t, Water: WaterAt(t)!.Value)).ToList();
            foreach (var (t, (from, to)) in rows)
                for (int s = from; s <= to; s++)
                {
                    int c = RiverCell(t, s), x = c % _n, z = c / _n;
                    _m.GroundCells[c] = (byte)Ground.Ford;
                    for (int k = 0; k < 9; k++) _fordside.Add(_m.Index(x + k % 3 - 1, z + k / 3 - 1));
                    for (int v = 0; v < 4; v++)
                    {
                        ref float h = ref _m.Heights[(z + v / 2) * _w + x + v % 2];
                        h = MathF.Max(h, MapState.WaterLevel - FordDepth);
                    }
                }
            foreach (var (t, (from, to)) in rows)
            {
                // Along the banks the bed now rises out of the water.
                for (int s = from; s <= to; s++)
                    if (_m.HeightAt(_m.Center(RiverCell(t, s))) > MapState.WaterLevel - 0.1f) _m.GroundCells[RiverCell(t, s)] = (byte)Ground.Dirt;
                // No trees on the way down to it.
                for (int s = from - 6; s <= to + 6; s++) _reserved[RiverCell(t, s)] = true;
            }
        }

        void LayBridge(Place place)
        {
            var cells = Enumerable.Range(place.From - 2, place.To - place.From + 5).Select(s => RiverCell(place.T, s)).ToArray();
            foreach (int c in cells) _m.SetRoad(c, RoadKind.Existing);
            _bridges.Add(place.HomeFirst ? (cells[0], cells[^1]) : (cells[^1], cells[0]));
        }

        /// <summary>Roads from the headquarters to the main bridge, and from the others to the nearest road of each side's, so that
        /// every bridge joins the two by itself.</summary>
        void JoinBridges(int home, int away)
        {
            foreach (var (near, far) in _bridges)
            {
                LayRoad(near, Connected(home, bank: true), bank: true);
                LayRoad(far, Connected(away, bank: true), bank: true);
            }
        }

        /// <summary>Whether, with every bridge down, the headquarters reach each other over the ford and no other way: a place that was
        /// leveled can have filled a stretch of the river.</summary>
        public bool OnlyTheFordHolds()
        {
            if (_river.Length == 0 || _bridges.Count == 0) return true;
            var standing = (byte[])_m.Deck.Clone();
            for (int c = 0; c < standing.Length; c++) if (standing[c] != MapState.NoDeck) _m.Deck[c] = MapState.FallenDeck;
            _m.RebuildCosts();
            var field = new FlowField();
            field.Build(_m, RoadStart);
            bool holds = field.Reaches(EnemyRoadStart);
            var ground = (byte[])_m.GroundCells.Clone();
            for (int c = 0; c < ground.Length; c++) if (_m.GroundAt(c) == Ground.Ford) _m.GroundCells[c] = (byte)Ground.Water;
            _m.RebuildCosts();
            field.Build(_m, RoadStart);
            holds &= !field.Reaches(EnemyRoadStart);
            (_m.GroundCells, _m.Deck) = (ground, standing);
            _m.RebuildCosts();
            return holds;
        }
    }
}
