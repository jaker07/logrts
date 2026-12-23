using System.Numerics;

namespace LogRts.Sim;

/// <summary>
/// Finds room for buildings that stand together when a battle begins, such as a region's industry: mines where they are most on
/// their deposit, a forward operating base that reaches them, and everything else round it. The same map always gives the same
/// places, and it goes round whatever stands already.
/// </summary>
sealed class SitePlanner
{
    /// <summary>How far from the place asked for it looks, in cells, and how near a headquarters it may build.</summary>
    const int Search = 60, HeadquartersRoom = 12;
    const float Uneven = 5;

    readonly GameData _data;
    readonly MapState _map;
    readonly FlowField _reach;
    readonly bool[] _rail;
    readonly int _owner;
    readonly List<(int X, int Z, int W, int H)> _taken = new();

    /// <param name="reach">From the player's headquarters: nothing goes where it can't be driven to.</param>
    public SitePlanner(GameData data, MapState map, FlowField reach, int owner)
    {
        _data = data; _map = map; _reach = reach; _owner = owner;
        _rail = new bool[map.Size * map.Size];
        foreach (var s in map.Neutrals)
            if (s.Kind.StartsWith("rail")) _rail[map.Index(s.X, s.Z)] = true;
    }

    /// <summary>The lowest corners of the buildings, in their order; null for one there is no room for.</summary>
    /// <param name="at">How far along the line between the headquarters: mines go to the deposit that is nearest to that.</param>
    /// <param name="near">The place itself, for a site without mines.</param>
    public List<(int X, int Z)?> Plan(IReadOnlyList<int> types, float at, Vector2 near)
    {
        var places = new (int X, int Z)?[types.Count];
        var mines = Enumerable.Range(0, types.Count).Where(i => Digs(types[i]) >= 0).ToList();
        foreach (var kind in mines.GroupBy(i => types[i])) PlaceMines(kind.Key, kind.ToList(), at, places);
        var dug = mines.Where(i => places[i] != null).Select(i => Middle(types[i], places[i]!.Value)).ToList();
        var anchor = dug.Count > 0 ? dug.Aggregate(Vector2.Zero, (s, p) => s + p) / dug.Count : near;

        var rest = Enumerable.Range(0, types.Count).Except(mines).ToList();
        int hub = rest.FindIndex(i => Def(types[i]).Hub != null);
        if (hub >= 0)
        {
            hub = rest[hub];
            rest.Remove(hub);
            // The largest first, while there is room.
            rest = rest.OrderByDescending(i => Def(types[i]).Size[0] * Def(types[i]).Size[1]).ThenBy(i => i).ToList();
            PlaceRound(types, hub, rest, dug, anchor, places);
        }
        foreach (int i in Enumerable.Range(0, types.Count).Where(i => places[i] == null))
        {
            var size = Def(types[i]).Size;
            int cell = _map.Nearest(_map.CellAt(anchor), Search, c => Free(types[i], c % _map.Size - size[0] / 2, c / _map.Size - size[1] / 2));
            if (cell >= 0) Take(i, types[i], (cell % _map.Size - size[0] / 2, cell / _map.Size - size[1] / 2), places);
        }
        return places.ToList();
    }

    BuildingDef Def(int type) => _data.Buildings[type];
    int Digs(int type) => Def(type).Recipe is { } r && _data.Recipe(r).Deposit is { } good ? _data.Good(good) : -1;
    Vector2 Middle(int type, (int X, int Z) at) => new Vector2(at.X + Def(type).Size[0] * 0.5f, at.Z + Def(type).Size[1] * 0.5f) * MapState.CellSize;

    void Take(int i, int type, (int X, int Z) at, (int X, int Z)?[] places)
    {
        places[i] = at;
        _taken.Add((at.X, at.Z, Def(type).Size[0], Def(type).Size[1]));
    }

    /// <summary>Open, fairly level ground with a way all round it, off the roads and rails, and on no deposit but its own.</summary>
    bool Free(int type, int x0, int z0)
    {
        int w = Def(type).Size[0], h = Def(type).Size[1], good = Digs(type) + 1;
        if (x0 < 3 || z0 < 3 || x0 + w > _map.Size - 3 || z0 + h > _map.Size - 3 || !_reach.Reaches(_map.Index(x0 + w / 2, z0 + h / 2))) return false;
        foreach (var (hx, hz) in new[] { (_map.StartX, _map.StartZ), (_map.EnemyX, _map.EnemyZ) })
            if (Math.Max(Math.Abs(x0 + w / 2 - hx), Math.Abs(z0 + h / 2 - hz)) < HeadquartersRoom) return false;
        foreach (var t in _taken)
            if (x0 <= t.X + t.W && t.X <= x0 + w && z0 <= t.Z + t.H && t.Z <= z0 + h) return false;
        float low = float.MaxValue, high = float.MinValue;
        for (int z = z0 - 1; z <= z0 + h; z++)
            for (int x = x0 - 1; x <= x0 + w; x++)
            {
                int c = _map.Index(x, z);
                if (!_map.Passable(c) || _map.RoadCells[c] != 0) return false;
                if (x < x0 || z < z0 || x == x0 + w || z == z0 + h) continue;
                if (_rail[c] || _map.DepositGood[c] != 0 && _map.DepositGood[c] != good) return false;
                float height = _map.HeightAt(_map.Center(c));
                low = MathF.Min(low, height); high = MathF.Max(high, height);
            }
        return high - low <= Uneven;
    }

    /// <summary>Mines of one kind, on the deposit nearest to a share of the way between the headquarters, and on the next when
    /// that is full, but not on the other side's while there is one that isn't. Together they cover as much of it as they can.</summary>
    void PlaceMines(int type, List<int> mines, float at, (int X, int Z)?[] places)
    {
        int n = _map.Size, w = Def(type).Size[0], h = Def(type).Size[1], good = Digs(type) + 1;
        var home = _map.Center(_map.Index(_map.StartX, _map.StartZ));
        var line = _map.Center(_map.Index(_map.EnemyX, _map.EnemyZ)) - home;
        float Along(List<int> patch) => patch.Average(c => Vector2.Dot(_map.Center(c) - home, line)) / line.LengthSquared();
        bool Theirs(List<int> patch) => _owner == Owners.Player ? Along(patch) > 0.6f : Along(patch) < 0.4f;
        int next = 0;
        foreach (var patch in MapGenerator.Patches(_map).Where(p => _map.DepositGood[p[0]] == good).OrderBy(Theirs).ThenBy(p => MathF.Abs(Along(p) - at)))
        {
            if (next == mines.Count) return;
            var spots = new List<(int X, int Z, int On)>();
            var tried = new HashSet<int>();
            foreach (int c in patch)
                for (int dz = 0; dz < h; dz++)
                    for (int dx = 0; dx < w; dx++)
                    {
                        int x0 = c % n - dx, z0 = c / n - dz, on = 0;
                        if (!tried.Add(z0 * n + x0) || !Free(type, x0, z0)) continue;
                        for (int z = z0; z < z0 + h; z++)
                            for (int x = x0; x < x0 + w; x++)
                                if (_map.DepositGood[_map.Index(x, z)] == good) on++;
                        spots.Add((x0, z0, on));
                    }
            spots = spots.OrderByDescending(s => s.On).ThenBy(s => s.Z).ThenBy(s => s.X).ToList();
            // One after another, each on the best spot the others leave; and that for every place the first can have.
            var best = new List<(int X, int Z, int On)>();
            foreach (var first in spots)
            {
                var set = new List<(int X, int Z, int On)> { first };
                foreach (var s in spots)
                    if (set.Count < mines.Count - next && set.All(o => s.X > o.X + w || o.X > s.X + w || s.Z > o.Z + h || o.Z > s.Z + h)) set.Add(s);
                if (set.Count > best.Count || set.Count == best.Count && set.Sum(s => s.On) > best.Sum(s => s.On)) best = set;
            }
            foreach (var s in best) Take(mines[next++], type, (s.X, s.Z), places);
        }
    }

    /// <summary>A base as near as it can be with every mine in its reach and room for the others round it; or else for as many as
    /// can be.</summary>
    void PlaceRound(IReadOnlyList<int> types, int hub, List<int> rest, List<Vector2> dug, Vector2 anchor, (int X, int Z)?[] places)
    {
        int n = _map.Size, type = types[hub], w = Def(type).Size[0], h = Def(type).Size[1];
        // A little inside its reach, as technologies may change that.
        float reach = Def(type).Hub!.Radius - 2;
        int cells = (int)(reach / MapState.CellSize) + 1, middle = _map.CellAt(anchor), before = _taken.Count;
        var round = (from dz in Enumerable.Range(-cells, cells * 2 + 1) from dx in Enumerable.Range(-cells, cells * 2 + 1) orderby dx * dx + dz * dz, dz, dx select (X: dx, Z: dz)).ToList();
        (int Served, (int X, int Z) At, List<(int X, int Z)?> Others) best = (-1, default, new());
        for (int ring = 0; ring <= Search && best.Served < dug.Count + rest.Count; ring++)
            for (int dz = -ring; dz <= ring && best.Served < dug.Count + rest.Count; dz++)
                for (int dx = -ring; dx <= ring; dx += Math.Abs(dz) == ring ? 1 : Math.Max(1, 2 * ring))
                {
                    var at = (X: middle % n + dx - w / 2, Z: middle / n + dz - h / 2);
                    if (!Free(type, at.X, at.Z)) continue;
                    var center = Middle(type, at);
                    int served = dug.Count(d => Vector2.Distance(d, center) <= reach);
                    if (served + rest.Count <= best.Served) continue;
                    _taken.Add((at.X, at.Z, w, h));
                    var others = new List<(int X, int Z)?>();
                    foreach (int i in rest)
                    {
                        (int X, int Z)? found = null;
                        foreach (var (ox, oz) in round)
                        {
                            var spot = (X: at.X + ox, Z: at.Z + oz);
                            if (Vector2.Distance(Middle(types[i], spot), center) > reach || !Free(types[i], spot.X, spot.Z)) continue;
                            found = spot;
                            break;
                        }
                        others.Add(found);
                        if (found is not { } f) continue;
                        served++;
                        _taken.Add((f.X, f.Z, Def(types[i]).Size[0], Def(types[i]).Size[1]));
                    }
                    _taken.RemoveRange(before, _taken.Count - before);
                    if (served > best.Served) best = (served, at, others);
                    if (served == dug.Count + rest.Count) break;
                }
        if (best.Served < 0) return;
        Take(hub, type, best.At, places);
        foreach (var (i, spot) in rest.Zip(best.Others))
            if (spot is { } s) Take(i, types[i], s, places);
    }

    /// <summary>A road from a base to the nearest the map has, on the ground as it is. Returns its cells.</summary>
    public static List<int> LayRoad(MapState map, Building hub)
    {
        int n = map.Size;
        var laid = new List<int>();
        float Cost(int c)
        {
            if (!map.Passable(c) || map.DepositGood[c] != 0) return -1;
            return map.RoadCells[c] != 0 ? 0.25f : (map.GroundAt(c) == Ground.Forest ? 1.4f : 1) + map.Steepness(c % n, c / n) * 0.4f;
        }
        var beside = new List<int>();
        for (int x = hub.X; x < hub.X + hub.W; x++) { beside.Add(map.Index(x, hub.Z + hub.H)); beside.Add(map.Index(x, hub.Z - 1)); }
        for (int z = hub.Z; z < hub.Z + hub.H; z++) { beside.Add(map.Index(hub.X - 1, z)); beside.Add(map.Index(hub.X + hub.W, z)); }
        var roads = Enumerable.Range(0, n * n).Where(c => map.RoadCells[c] == (byte)RoadKind.Existing && map.Passable(c)).ToHashSet();
        if (roads.Count == 0 || new GridSearch().Find(n, beside.Where(c => Cost(c) >= 0), roads, Cost, diagonals: true, corner: map.Passable) is not { } path) return laid;
        foreach (int c in path)
        {
            if (map.RoadCells[c] != 0) continue;
            map.RoadCells[c] = (byte)RoadKind.Existing;
            laid.Add(c);
        }
        map.RoadVersion++;
        return laid;
    }
}
