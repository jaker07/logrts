using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>
/// Where to build (AI_OPPONENT.md, section 7). It scores legal spots by a few rules rather than drawing a plan:
/// plants close to their base, stores and generators behind it, mines where they are most on the deposit, depots
/// beside deposits or on the way to the enemy. Every building keeps a free cell round it, and whatever makes
/// vehicles keeps a way to the road.
/// </summary>
public sealed class BasePlanner : IBuildSites
{
    readonly SideView _view;
    readonly Func<MapAnalysis> _map;
    readonly CommanderLog _log;
    readonly Strength? _strength;
    // The same question is asked several times in a turn: whether a thing could be built at all, then where.
    readonly Dictionary<(int Type, Vector2? Near), (int X, int Z)?> _asked = new();
    long _askedAt = -1;

    public BasePlanner(SideView view, Func<MapAnalysis> map, CommanderLog log, Strength? strength = null)
    {
        _view = view;
        _map = map;
        _log = log;
        _strength = strength;
    }

    /// <summary>The strength of the force that a depot asked for at a place is for, or 0: an assault's forward depot
    /// is wanted where its force can clear what has been seen there.</summary>
    public Func<Vector2, float>? Guards { get; set; }

    AiRules.PlannerRules Rules => _view.Rules.Planner;
    int N => _view.MapSize;
    float Cell => _view.CellSize;

    public (int X, int Z)? Site(int type, Vector2? near)
    {
        if (_askedAt != _view.Tick) { _asked.Clear(); _askedAt = _view.Tick; }
        if (_asked.TryGetValue((type, near), out var known)) return known;
        var def = _view.Data.Buildings[type];
        var found = def.Recipe != null && _view.Data.Recipe(def.Recipe).Deposit is { } good ? Mine(type, _view.Data.Good(good), near)
            : def.Hub != null ? Depot(type, near, near is { } at ? Guards?.Invoke(at) ?? 0 : 0) : AtBase(type, near);
        if (found == null) _log.Again($"No place for a {def.Name.ToLowerInvariant()}", near);
        return _asked[(type, near)] = found;
    }

    Vector2 Middle(int type, int x, int z)
    {
        var size = _view.Data.Buildings[type].Size;
        return new Vector2(x + size[0] * 0.5f, z + size[1] * 0.5f) * Cell;
    }

    /// <summary>
    /// No enemy building known close by, and no armed enemy seen there lately; or, for a place a force will guard,
    /// none that the force isn't strong enough to clear away.
    /// </summary>
    bool Safe(Vector2 at, float guard = 0)
    {
        float reach = Rules.SafeMeters;
        foreach (var b in _view.EnemyBuildings)
            if (Vector2.Distance(b.Center, at) < reach) return false;
        var armed = _view.Contacts.Where(c => _view.Stats.Units[c.Type].Range > 0 && _view.SecondsSince(c.SeenAt) < 180 && Vector2.Distance(c.Pos, at) < reach).ToList();
        if (armed.Count == 0) return true;
        return guard > 0 && _strength != null && _strength.Of(armed) * _view.Rules.Assaults.Odds <= guard;
    }

    /// <summary>A free cell all round, so that neighbors never wall each other in.</summary>
    bool Clear(int type, int x, int z)
    {
        var size = _view.Data.Buildings[type].Size;
        int w = size[0], h = size[1];
        if (x < 2 || z < 2 || x + w >= N - 2 || z + h >= N - 2) return false;
        foreach (var b in _view.OwnBuildings)
            if (x <= b.X + b.W && b.X <= x + w && z <= b.Z + b.H && b.Z <= z + h) return false;
        for (int rz = z - 1; rz <= z + h; rz++)
            for (int rx = x - 1; rx <= x + w; rx++)
                if (!_view.Crossable(rz * N + rx)) return false;
        return true;
    }

    // ---- Mines ----

    (int X, int Z)? Mine(int type, int good, Vector2? near)
    {
        var patches = _map().Sites.Where(s => s.Good == good && s.FromHome < float.MaxValue).ToList();
        // Without a place asked for: only what isn't nearer the enemy, those inside a base first. Where even its own patch is
        // a longer drive for it than for the enemy, that one: without the good its opening would never end.
        var ours = patches.Where(s => s.FromHome <= s.FromEnemy * 1.15f).ToList();
        if (ours.Count == 0) ours = patches.OrderBy(s => s.FromHome / s.FromEnemy).Take(1).ToList();
        var ordered = near is { } wanted
            ? patches.Where(s => Vector2.Distance(s.Center, wanted) < 150).OrderBy(s => Vector2.DistanceSquared(s.Center, wanted))
            : ours.OrderBy(s => _view.BaseCovering(s.Center) == null).ThenBy(s => s.FromHome);
        var size = _view.Data.Buildings[type].Size;
        foreach (var patch in ordered)
        {
            if (!Safe(patch.Center)) continue;
            var spots = new List<(float Score, int X, int Z)>();
            var tried = new HashSet<int>();
            foreach (int c in patch.Cells)
                for (int dz = 0; dz < size[1]; dz++)
                    for (int dx = 0; dx < size[0]; dx++)
                    {
                        int x = c % N - dx, z = c / N - dz;
                        if (x < 0 || z < 0 || !tried.Add(z * N + x) || tried.Count > Rules.Candidates) continue;
                        if (!Clear(type, x, z) || !_view.Fits(type, x, z)) continue;
                        float share = Share(good, x, z, size[0], size[1]);
                        if (share < Rules.MinDepositShare) continue;
                        spots.Add((share * Rules.Deposit - Vector2.Distance(Middle(type, x, z), _view.Home) * Rules.Near, x, z));
                    }
            if (First(type, spots) is { } spot) return spot;
        }
        return null;
    }

    float Share(int good, int x, int z, int w, int h)
    {
        int on = 0;
        for (int rz = z; rz < z + h; rz++)
            for (int rx = x; rx < x + w; rx++)
                if (_view.Deposit(rz * N + rx) == good) on++;
        return on / (float)(w * h);
    }

    // ---- Depots ----

    /// <summary>Where a depot for a force of this strength would go by a place, without the log: for choosing among
    /// places before asking for one.</summary>
    public (int X, int Z)? GuardedDepot(int type, Vector2 near, float guard) => Depot(type, near, guard);

    (int X, int Z)? Depot(int type, Vector2? near, float guard)
    {
        foreach (var place in near is { } wanted ? new[] { wanted } : DepotPlaces().ToArray())
        {
            if (!Safe(place, guard)) continue;
            var spots = new List<(float Score, int X, int Z)>();
            int cell = _view.CellAt(place), tried = 0;
            for (int ring = 1; ring <= 14 && tried < Rules.Candidates; ring++)
                for (int dz = -ring; dz <= ring; dz++)
                    for (int dx = -ring; dx <= ring; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring || ((dx + dz) & 1) != 0 || tried >= Rules.Candidates) continue;
                        int x = cell % N + dx, z = cell / N + dz;
                        // Not so close to a deposit that it crowds out the mine.
                        if (!Clear(type, x, z) || NearDeposit(type, x, z)) continue;
                        tried++;
                        if (!_view.Fits(type, x, z)) continue;
                        // Close to what it serves, and among trees if there are any.
                        var at = Middle(type, x, z);
                        // It has to reach what it was wanted for.
                        if (Vector2.Distance(at, place) > _view.Stats.Buildings[type].HubRadius) continue;
                        spots.Add((Trees(at) * 4 - Vector2.Distance(at, place) * Rules.Near, x, z));
                    }
            if (First(type, spots) is { } spot) return spot;
        }
        return null;
    }

    bool NearDeposit(int type, int x, int z)
    {
        const int Margin = 2;
        var size = _view.Data.Buildings[type].Size;
        for (int rz = Math.Max(0, z - Margin); rz < Math.Min(N, z + size[1] + Margin); rz++)
            for (int rx = Math.Max(0, x - Margin); rx < Math.Min(N, x + size[0] + Margin); rx++)
                if (_view.Deposit(rz * N + rx) >= 0) return true;
        return false;
    }

    /// <summary>Deposits no base reaches, ours and then the contested ones, then the way to the enemy.</summary>
    IEnumerable<Vector2> DepotPlaces()
    {
        var map = _map();
        foreach (var s in map.Sites.Where(s => s.IsDeposit && s.FromHome < float.MaxValue && s.FromHome <= s.FromEnemy * 1.25f && _view.BaseCovering(s.Center) == null)
                     .OrderBy(s => s.FromHome))
            yield return s.Center;
        if (map.Routes.Count > 0) yield return map.Routes[0].At(0.3f);
    }

    int Trees(Vector2 at)
    {
        int trees = 0, mid = _view.CellAt(at);
        for (int dz = -3; dz <= 3; dz++)
            for (int dx = -3; dx <= 3; dx++)
            {
                int x = mid % N + dx, z = mid / N + dz;
                if ((uint)x < (uint)N && (uint)z < (uint)N && _view.GroundAt(z * N + x) == Ground.Forest) trees++;
            }
        return trees;
    }

    // ---- Plants, stores and generators ----

    (int X, int Z)? AtBase(int type, Vector2? near)
    {
        var from = near ?? _view.Home;
        var def = _view.Data.Buildings[type];
        bool backfield = def.Recipe == null && def.Produces.Count == 0;
        var away = _view.Home - _view.EnemyHome;
        away = away.LengthSquared() < 1 ? Vector2.UnitY : Vector2.Normalize(away);
        foreach (var hub in _view.Bases.OrderBy(b => Vector2.DistanceSquared(b.Center, from)))
        {
            var corridor = GateWay(hub);
            float radius = _view.Stats.Buildings[hub.Type].HubRadius;
            int reach = (int)(radius / Cell) + 1, mid = _view.CellAt(hub.Center);
            var cells = new List<(int X, int Z)>();
            for (int dz = -reach; dz <= reach; dz++)
                for (int dx = -reach; dx <= reach; dx++)
                {
                    int x = mid % N + dx, z = mid / N + dz;
                    if (((x + z) & 1) == 0 && (uint)x < (uint)N && (uint)z < (uint)N && Vector2.Distance(Middle(type, x, z), hub.Center) <= radius) cells.Add((x, z));
                }
            var spots = new List<(float Score, int X, int Z)>();
            int tried = 0;
            foreach (var (x, z) in cells.OrderBy(c => Vector2.DistanceSquared(Middle(type, c.X, c.Z), hub.Center)))
            {
                if (tried >= Rules.Candidates) break;
                if (!Clear(type, x, z) || Crosses(type, x, z, corridor)) continue;
                tried++;
                if (!_view.Fits(type, x, z)) continue;
                var at = Middle(type, x, z);
                float distance = Vector2.Distance(at, hub.Center);
                spots.Add((backfield ? Vector2.Dot(at - hub.Center, away) * Rules.Behind - distance * 0.3f * Rules.Near : -distance * Rules.Near, x, z));
            }
            if (First(type, spots) is { } spot) return spot;
        }
        return null;
    }

    /// <summary>Just below a base: where its road starts.</summary>
    int Gate(Building hub) => _view.Nearest(Math.Min(N - 1, hub.Z + hub.H) * N + hub.X + hub.W / 2, 6, _view.Crossable);

    /// <summary>The cells of the straight line from a base's gate to the nearest road, which are kept free.</summary>
    List<int> GateWay(Building hub)
    {
        var way = new List<int>();
        int gate = Gate(hub);
        if (gate < 0) return way;
        int road = _view.Nearest(gate, 16, _view.Road);
        way.Add(gate);
        if (road < 0) return way;
        var a = _view.Center(gate);
        var b = _view.Center(road);
        int steps = (int)(Vector2.Distance(a, b) / (Cell * 0.5f)) + 1;
        for (int i = 1; i <= steps; i++) way.Add(_view.CellAt(Vector2.Lerp(a, b, i / (float)steps)));
        return way;
    }

    bool Crosses(int type, int x, int z, List<int> way)
    {
        var size = _view.Data.Buildings[type].Size;
        foreach (int c in way)
            if (c % N >= x && c % N < x + size[0] && c / N >= z && c / N < z + size[1]) return true;
        return false;
    }

    // ---- Choosing ----

    /// <summary>The best spot that leaves every vehicle maker its way out.</summary>
    (int X, int Z)? First(int type, List<(float Score, int X, int Z)> spots)
    {
        foreach (var s in spots.OrderByDescending(s => s.Score).ThenBy(s => s.Z).ThenBy(s => s.X).Take(Rules.Checks))
            if (LeavesAWayOut(type, s.X, s.Z)) return (s.X, s.Z);
        return null;
    }

    /// <summary>
    /// With the building put there, can every plant nearby, and the new one, still get out to open country? Flooded
    /// from the edge of the area round it, so that nothing is walled into a pocket.
    /// </summary>
    bool LeavesAWayOut(int type, int x, int z)
    {
        const int Around = 24;
        var def = _view.Data.Buildings[type];
        int w = def.Size[0], h = def.Size[1];
        int x0 = Math.Max(0, x - Around), z0 = Math.Max(0, z - Around), x1 = Math.Min(N - 1, x + w + Around), z1 = Math.Min(N - 1, z + h + Around);
        int width = x1 - x0 + 1, height = z1 - z0 + 1;
        var closed = new bool[width * height];
        for (int rz = z0; rz <= z1; rz++)
            for (int rx = x0; rx <= x1; rx++)
                if (!_view.Crossable(rz * N + rx)) closed[(rz - z0) * width + rx - x0] = true;
        void Block(int bx, int bz, int bw, int bh)
        {
            for (int rz = Math.Max(z0, bz); rz < Math.Min(z1 + 1, bz + bh); rz++)
                for (int rx = Math.Max(x0, bx); rx < Math.Min(x1 + 1, bx + bw); rx++) closed[(rz - z0) * width + rx - x0] = true;
        }
        foreach (var b in _view.OwnBuildings) Block(b.X, b.Z, b.W, b.H);
        Block(x, z, w, h);

        var reached = new bool[closed.Length];
        var queue = new Queue<int>();
        void Add(int i)
        {
            if (closed[i] || reached[i]) return;
            reached[i] = true;
            queue.Enqueue(i);
        }
        for (int i = 0; i < width; i++) { Add(i); Add((height - 1) * width + i); }
        for (int i = 0; i < height; i++) { Add(i * width); Add(i * width + width - 1); }
        while (queue.TryDequeue(out int c))
        {
            if (c % width > 0) Add(c - 1);
            if (c % width < width - 1) Add(c + 1);
            if (c >= width) Add(c - width);
            if (c < width * (height - 1)) Add(c + width);
        }
        bool Out(int bx, int bz, int bw, int bh)
        {
            for (int rz = bz - 1; rz <= bz + bh; rz++)
                for (int rx = bx - 1; rx <= bx + bw; rx++)
                    if (rx >= x0 && rx <= x1 && rz >= z0 && rz <= z1 && reached[(rz - z0) * width + rx - x0]) return true;
            return false;
        }
        if (!Out(x, z, w, h)) return false;
        foreach (var b in _view.OwnBuildings)
            if (_view.Data.Buildings[b.Type].Produces.Count > 0 && b.X >= x0 && b.X <= x1 && b.Z >= z0 && b.Z <= z1 && !Out(b.X, b.Z, b.W, b.H)) return false;
        return true;
    }
}
