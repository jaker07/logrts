using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>What the parts that move groups about all need: who is in one, where it is, and where it can stand.</summary>
public sealed class Squads
{
    readonly SideView _view;

    public Squads(SideView view) => _view = view;

    public bool Armed(in Unit u) => Armed(u.Type);
    /// <summary>Whether a type fights at all, whoever has it.</summary>
    public bool Armed(int type) => _view.Data.Units[type].Weapon != null || _view.Data.Units[type].Drones != null;

    /// <summary>A group's vehicles, those away on its supply line included.</summary>
    public List<Unit> Members(int company) => _view.Own.Where(u => u.Company == company).ToList();
    /// <summary>Away from its place for a while: at a Vehicle Repair Depot, or fetching something from a support vehicle. Any
    /// order breaks that off, so orders given again and again leave these out, and nobody waits for them to stand.</summary>
    public static bool Away(in Unit u) => u.RepairAt != 0 || u.SupplyNeed != SupplyNeed.None;
    public static List<Unit> Present(IEnumerable<Unit> units) => units.Where(u => !Away(u)).ToList();

    /// <summary>Those of a group that take orders: not the ones hauling on its supply line.</summary>
    public List<Unit> Free(int company) => _view.Own.Where(u => u.Company == company && TakesOrders(u)).ToList();
    bool TakesOrders(in Unit u) => u.Route == 0 && (u.Linked || !_view.StatsOf(u).Autonomous);
    public List<Unit> Living(IEnumerable<int> ids)
    {
        var wanted = ids.ToHashSet();
        return _view.Own.Where(u => wanted.Contains(u.Id) && TakesOrders(u)).ToList();
    }

    /// <summary>Whether a group's own tanker and supply truck are there to follow it: its supply line has them run
    /// out to wherever it is as soon as anyone gets low.</summary>
    public bool Supplied(int company)
    {
        if (_view.OwnRoutes.FirstOrDefault(r => r.Company == company) is not { Convoys.Count: > 0 } line) return false;
        bool Carried(string good) => _view.Own.Any(u => u.Company == company && u.Route == line.Id && _view.Data.Units[u.Type].Tender?.Good == good);
        return Carried("fuel") && Carried("ammunition");
    }

    public static Vector2 Centre(IReadOnlyList<Unit> units) =>
        units.Count == 0 ? default : units.Aggregate(Vector2.Zero, (sum, u) => sum + u.Pos) / units.Count;

    /// <summary>Share of them within so far of a place.</summary>
    public static float Gathered(IReadOnlyList<Unit> units, Vector2 at, float meters) =>
        units.Count == 0 ? 0 : units.Count(u => Vector2.Distance(u.Pos, at) <= meters) / (float)units.Count;

    /// <summary>How full its tank is, or its battery.</summary>
    public float FuelShare(in Unit u) => _view.StatsOf(u) is { ChargeCapacity: > 0 } e ? u.Charge / e.ChargeCapacity : _view.StatsOf(u).FuelCapacity <= 0 ? 1 : u.Fuel / _view.StatsOf(u).FuelCapacity;
    /// <summary>Whether what is in its tank or battery takes it so far.</summary>
    public bool Reaches(in Unit u, float meters) => _view.StatsOf(u) switch
    {
        { ChargeCapacity: > 0, ChargePerKm: > 0 } e => u.Charge / e.ChargePerKm * 1000 >= meters,
        { FuelCapacity: > 0, FuelPerKm: > 0 } s => u.Fuel / s.FuelPerKm * 1000 >= meters,
        _ => true,
    };

    /// <summary>Average share of a full load of ammunition among those that shoot with it.</summary>
    public float AmmoShare(IReadOnlyList<Unit> units)
    {
        var shooting = units.Where(u => _view.StatsOf(u).AmmoCapacity > 0).ToList();
        return shooting.Count == 0 ? 1 : shooting.Average(u => u.Ammo / _view.StatsOf(u).AmmoCapacity);
    }

    /// <summary>The nearest open ground to a place that is neither road nor under or beside a building.</summary>
    /// <param name="room">Cells all round it that are to be free of roads as well, if there is such a place.</param>
    public Vector2 OffRoad(Vector2 at, int room = 0)
    {
        bool Good(int c)
        {
            if (!_view.Crossable(c) || _view.Road(c)) return false;
            int x = c % _view.MapSize, z = c / _view.MapSize;
            for (int dz = -room; dz <= room; dz++)
                for (int dx = -room; dx <= room; dx++)
                    if ((uint)(x + dx) < (uint)_view.MapSize && (uint)(z + dz) < (uint)_view.MapSize && _view.Road((z + dz) * _view.MapSize + x + dx)) return false;
            foreach (var b in _view.OwnBuildings)
                if (x >= b.X - 1 && x <= b.X + b.W && z >= b.Z - 1 && z <= b.Z + b.H) return false;
            return true;
        }
        int cell = _view.Nearest(_view.CellAt(Inside(at)), 16, Good);
        if (cell < 0 && room > 0) return OffRoad(at);
        return cell < 0 ? Inside(at) : _view.Center(cell);
    }

    public Vector2 Inside(Vector2 at) => Vector2.Clamp(at, new Vector2(8), new Vector2(_view.MapSize * _view.CellSize - 8));

    /// <summary>Where a group waits by a base: in front of it, toward the enemy, the groups side by side.</summary>
    public Vector2 Post(int index, Building? from = null)
    {
        var at = from?.Center ?? _view.BaseNear(_view.Home)?.Center ?? _view.Home;
        var forward = Vector2.Normalize(_view.EnemyHome - at);
        var side = new Vector2(-forward.Y, forward.X);
        float across = (index % 2 == 0 ? 1 : -1) * ((index + 1) / 2) * _view.Rules.Forces.PostSpacing;
        return OffRoad(at + forward * _view.Rules.Forces.PostMeters + side * across, room: 2);
    }

    /// <summary>The place to wait by the base nearest to somewhere.</summary>
    public Vector2 NearestPost(Vector2 at) => Post(0, _view.BaseNear(at));
}
