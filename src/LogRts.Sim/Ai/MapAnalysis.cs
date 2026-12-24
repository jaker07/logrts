using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>A deposit or an entry point, and how far it is to drive from each start.</summary>
/// <param name="Good">The good in the ground, or -1 for an entry point.</param>
/// <param name="Cells">The deposit's cells; empty for an entry point.</param>
public sealed record Site(int Good, Vector2 Center, IReadOnlyList<int> Cells, float FromHome, float FromEnemy)
{
    public bool IsDeposit => Good >= 0;
}

/// <summary>A way from this side's headquarters to the other's.</summary>
public sealed record Approach(IReadOnlyList<Vector2> Points, float Length, IReadOnlyList<Vector2> Crossings, IReadOnlyList<Vector2> Staging)
{
    /// <summary>The place a share of the way along.</summary>
    public Vector2 At(float share) => Points[Math.Clamp((int)(share * (Points.Count - 1)), 0, Points.Count - 1)];
}

/// <summary>
/// The ground as anyone with a map knows it, and the deposits this side has found (AI_OPPONENT.md, section 10): the ways between the two headquarters,
/// the bridges on them, places to gather, and where the deposits and entry points are. Worked out from what doesn't
/// change in a battle and what the side has explored, so it isn't saved: a loaded battle arrives at the same.
/// </summary>
public sealed class MapAnalysis
{
    const float Penalty = 3, PenaltyCells = 12, FreeCells = 30, LongestShare = 1.8f, MostShared = 0.6f;
    const float StagingRoom = 60, TreesAhead = 150;
    const int StagingSearch = 14;

    readonly SideView _view;
    readonly float[] _fromHome, _fromEnemy;

    public IReadOnlyList<Approach> Routes { get; }
    /// <summary>The entry points and the deposits it knows of, worked out again when it has found more.</summary>
    public IReadOnlyList<Site> Sites
    {
        get
        {
            if (_view.KnownDepositCells is var known && known != _sitesFor) (_sites, _sitesFor) = (FindSites(), known);
            return _sites!;
        }
    }
    List<Site>? _sites;
    int _sitesFor = -1;
    /// <summary>The old roads from each of the enemy's entry points to its headquarters: what home sends it comes that way.</summary>
    public IReadOnlyList<IReadOnlyList<Vector2>> SupplyRoads { get; }

    public MapAnalysis(SideView view)
    {
        _view = view;
        int home = Open(view.Home), enemy = Open(view.EnemyHome);
        _fromHome = Distances(home);
        _fromEnemy = Distances(enemy);
        Routes = FindRoutes(home, enemy);
        SupplyRoads = FindSupplyRoads();
    }

    /// <summary>Meters to drive from a start to a place, or a very large number.</summary>
    public float FromHome(Vector2 at) => _fromHome[_view.CellAt(at)];
    public float FromEnemy(Vector2 at) => _fromEnemy[_view.CellAt(at)];
    public bool Reachable(Vector2 at) => FromHome(at) < float.MaxValue;

    int Open(Vector2 at) => _view.Nearest(_view.CellAt(at), 12, _view.Crossable);

    static readonly int[] Dx = { 1, -1, 0, 0, 1, 1, -1, -1 };
    static readonly int[] Dz = { 0, 0, 1, -1, 1, -1, 1, -1 };

    /// <summary>Meters by the quickest way from one cell to every other.</summary>
    float[] Distances(int from)
    {
        int n = _view.MapSize;
        var time = new float[n * n];
        var meters = new float[n * n];
        Array.Fill(time, float.MaxValue);
        Array.Fill(meters, float.MaxValue);
        if (from < 0) return meters;
        var open = new PriorityQueue<int, float>();
        time[from] = meters[from] = 0;
        open.Enqueue(from, 0);
        while (open.TryDequeue(out int c, out float t))
        {
            if (t > time[c]) continue;
            int x = c % n, z = c / n;
            for (int k = 0; k < 8; k++)
            {
                int nx = x + Dx[k], nz = z + Dz[k];
                if ((uint)nx >= (uint)n || (uint)nz >= (uint)n) continue;
                int next = nz * n + nx;
                if (!_view.Crossable(next) || k >= 4 && !(_view.Crossable(z * n + nx) && _view.Crossable(nz * n + x))) continue;
                float length = k < 4 ? 1 : 1.4142f, cost = t + length * _view.GroundCost(next);
                if (cost >= time[next]) continue;
                time[next] = cost;
                meters[next] = meters[c] + length * _view.CellSize;
                open.Enqueue(next, cost);
            }
        }
        return meters;
    }

    // ---- Sites ----

    List<Site> FindSites()
    {
        var sites = new List<Site>();
        int n = _view.MapSize;
        var done = new bool[n * n];
        for (int start = 0; start < n * n; start++)
        {
            int good = _view.Deposit(start);
            if (good < 0 || done[start]) continue;
            var cells = new List<int> { start };
            done[start] = true;
            for (int k = 0; k < cells.Count; k++)
                foreach (int step in new[] { 1, -1, n, -n })
                {
                    int next = cells[k] + step;
                    if ((uint)next >= (uint)(n * n) || done[next] || _view.Deposit(next) != good) continue;
                    done[next] = true;
                    cells.Add(next);
                }
            var mean = cells.Aggregate(Vector2.Zero, (sum, c) => sum + _view.Center(c)) / cells.Count;
            int at = _view.Nearest(_view.CellAt(mean), 8, _view.Crossable);
            sites.Add(new Site(good, mean, cells, at < 0 ? float.MaxValue : _fromHome[at], at < 0 ? float.MaxValue : _fromEnemy[at]));
        }
        foreach (var e in _view.EntryPoints)
        {
            var center = _view.Center(e.Z * n + e.X);
            int at = Open(center);
            sites.Add(new Site(-1, center, Array.Empty<int>(), at < 0 ? float.MaxValue : _fromHome[at], at < 0 ? float.MaxValue : _fromEnemy[at]));
        }
        return sites;
    }

    // ---- Routes ----

    List<Approach> FindRoutes(int home, int enemy)
    {
        var routes = new List<Approach>();
        if (home < 0 || enemy < 0) return routes;
        int n = _view.MapSize;
        var search = new GridSearch();
        var dear = new bool[n * n];
        var found = new List<HashSet<int>>();
        float first = 0;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            var path = search.Find(n, new[] { home }, new[] { enemy },
                c => _view.Crossable(c) ? _view.GroundCost(c) * (dear[c] ? Penalty : 1) : -1, diagonals: true, corner: _view.Crossable);
            if (path == null) break;
            float length = Length(path);
            var cells = path.ToHashSet();
            if (attempt == 0) first = length;
            if (attempt == 0 || length <= first * LongestShare && found.All(other => cells.Count(other.Contains) <= cells.Count * MostShared))
            {
                found.Add(cells);
                routes.Add(Describe(path, length, home, enemy));
            }
            // The next one is to find another way, but both ends of every way are the same.
            foreach (int c in path)
            {
                var at = _view.Center(c);
                if (Vector2.Distance(at, _view.Center(home)) <= FreeCells * _view.CellSize || Vector2.Distance(at, _view.Center(enemy)) <= FreeCells * _view.CellSize) continue;
                int reach = (int)PenaltyCells, x = c % n, z = c / n;
                for (int dz = -reach; dz <= reach; dz++)
                    for (int dx = -reach; dx <= reach; dx++)
                        if ((uint)(x + dx) < (uint)n && (uint)(z + dz) < (uint)n && dx * dx + dz * dz <= reach * reach) dear[(z + dz) * n + x + dx] = true;
            }
        }
        return routes;
    }

    List<IReadOnlyList<Vector2>> FindSupplyRoads()
    {
        var roads = new List<IReadOnlyList<Vector2>>();
        var search = new GridSearch();
        int gate = _view.Nearest(_view.CellAt(_view.EnemyHome), 30, _view.OldRoad);
        foreach (var e in _view.EntryPoints.Where(e => e.Owner != _view.Owner))
        {
            int start = _view.Nearest(e.Z * _view.MapSize + e.X, 12, _view.OldRoad);
            if (gate < 0 || start < 0) continue;
            // Along the roads, over whatever short gaps there are between them.
            if (search.Find(_view.MapSize, new[] { start }, new[] { gate }, c => _view.OldRoad(c) || _view.Bridged(c) ? 1 : _view.Crossable(c) ? 20 : -1,
                    diagonals: true, corner: _view.Crossable) is { } path)
                roads.Add(path.Select(_view.Center).ToList());
        }
        return roads;
    }

    /// <summary>A way across country that keeps clear of danger: <paramref name="danger"/> is how much dearer a place
    /// is than safe ground, 0 for not at all. Null if there is none.</summary>
    public IReadOnlyList<Vector2>? QuietWay(Vector2 from, Vector2 to, Func<Vector2, float> danger)
    {
        int start = Open(from), goal = Open(to);
        if (start < 0 || goal < 0) return null;
        var costs = new float[_view.MapSize * _view.MapSize];
        float Cost(int c)
        {
            if (costs[c] == 0) costs[c] = _view.Crossable(c) ? _view.GroundCost(c) * (1 + danger(_view.Center(c))) : -1;
            return costs[c];
        }
        return new GridSearch().Find(_view.MapSize, new[] { start }, new[] { goal }, Cost, diagonals: true, corner: _view.Crossable)?.Select(_view.Center).ToList();
    }

    float Length(int[] path)
    {
        float length = 0;
        for (int i = 1; i < path.Length; i++) length += Vector2.Distance(_view.Center(path[i - 1]), _view.Center(path[i]));
        return length;
    }

    Approach Describe(int[] path, float length, int home, int enemy)
    {
        var points = path.Select(_view.Center).ToList();
        var crossings = new List<Vector2>();
        for (int i = 0; i < path.Length; i++)
        {
            if (!_view.Bridged(path[i])) continue;
            int from = i;
            while (i + 1 < path.Length && _view.Bridged(path[i + 1])) i++;
            crossings.Add(points[(from + i) / 2]);
        }
        var staging = new List<Vector2>();
        foreach (float share in new[] { 1 / 3f, 2 / 3f })
            if (StagingNear(path[(int)(share * (path.Length - 1))]) is { } at) staging.Add(at);
        return new Approach(points, length, crossings, staging);
    }

    /// <summary>Open ground off the road with room for a company, with trees toward the enemy for choice.</summary>
    Vector2? StagingNear(int cell)
    {
        int n = _view.MapSize, cx = cell % n, cz = cell / n;
        bool Free(int c) => _view.Crossable(c) && !_view.OldRoad(c) && _fromHome[c] < float.MaxValue && _fromEnemy[c] < float.MaxValue;
        int Room(Vector2 at)
        {
            int count = 0, reach = (int)(StagingRoom / _view.CellSize), mid = _view.CellAt(at);
            for (int dz = -reach; dz <= reach; dz++)
                for (int dx = -reach; dx <= reach; dx++)
                {
                    int x = mid % n + dx, z = mid / n + dz;
                    if ((uint)x < (uint)n && (uint)z < (uint)n && dx * dx + dz * dz <= reach * reach && Free(z * n + x)) count++;
                }
            return count;
        }
        Vector2? best = null;
        float bestScore = float.MinValue;
        for (int dz = -StagingSearch; dz <= StagingSearch; dz += 2)
            for (int dx = -StagingSearch; dx <= StagingSearch; dx += 2)
            {
                int x = cx + dx, z = cz + dz;
                if ((uint)x >= (uint)n || (uint)z >= (uint)n || !Free(z * n + x)) continue;
                var at = _view.Center(z * n + x);
                // Fifteen vehicles want some ninety cells.
                if (Room(at) < 90) continue;
                var toward = Vector2.Normalize(_view.EnemyHome - at);
                int trees = 0;
                for (float d = _view.CellSize; d <= TreesAhead; d += _view.CellSize)
                    if (_view.GroundAt(_view.CellAt(at + toward * d)) is Ground.Forest or Ground.Urban) trees++;
                float score = trees * 3 - MathF.Sqrt(dx * dx + dz * dz);
                if (score > bestScore) { bestScore = score; best = at; }
            }
        return best;
    }
}
