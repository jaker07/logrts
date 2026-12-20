using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>
/// Raids (AI_OPPONENT.md, section 9): a raider group goes after the enemy's convoys, remote mines and depots. It
/// gathers, goes by one of the map's ways, waits beside a road or falls on a building, and leaves when the job is
/// done or the defense is too much.
/// </summary>
public sealed class RaidHandler : IOperationHandler
{
    readonly CommanderState _state;
    readonly SideView _view;
    readonly Orders _orders;
    readonly Squads _squads;
    readonly Strength _strength;
    readonly Scouts _scouts;
    readonly Func<MapAnalysis> _map;
    readonly OperationRunner _runner;

    public RaidHandler(CommanderState state, SideView view, Orders orders, Squads squads, Strength strength, Scouts scouts, Func<MapAnalysis> map, OperationRunner runner)
    {
        _state = state;
        _view = view;
        _orders = orders;
        _squads = squads;
        _strength = strength;
        _scouts = scouts;
        _map = map;
        _runner = runner;
    }

    AiRules.RaidRules Rules => _view.Rules.Raids;
    public OperationKind Kind => OperationKind.Raid;

    bool Haulage(int type) => !_squads.Armed(type) && _view.Data.Units[type].Role is "logistics" or "tanker" or "ammo";

    /// <summary>Notes where enemy trucks are seen.</summary>
    public void Watch()
    {
        _state.Trucks.RemoveAll(t => _view.SecondsSince(t.Tick) > Rules.RememberSeconds);
        foreach (var c in _view.Contacts)
        {
            if (!c.Live || !Haulage(c.Type)) continue;
            if (_state.Trucks.Find(t => Vector2.Distance(t.At, c.Pos) < Rules.Same) is { } old) old.Tick = _view.Tick;
            else _state.Trucks.Add(new TargetSeen { At = c.Pos, Tick = _view.Tick });
        }
    }

    record struct Target(Vector2 At, int Building, float Value, string What);

    IEnumerable<Target> Targets()
    {
        foreach (var t in _state.Trucks) yield return new Target(t.At, 0, Rules.TruckValue, "trucks seen there");
        foreach (var b in _view.EnemyBuildings)
        {
            var def = _view.Data.Buildings[b.Type];
            if (def.Hub != null && def.Id != "headquarters") yield return new Target(b.Center, b.Id, Rules.DepotValue, $"a {def.Name.ToLowerInvariant()}");
            else if (def.Recipe != null && _view.Data.Recipe(def.Recipe).Deposit != null && Vector2.Distance(b.Center, _view.EnemyHome) > Rules.RemoteMeters)
                yield return new Target(b.Center, b.Id, Rules.MineValue, $"a remote {def.Name.ToLowerInvariant()}");
        }
        // Whatever comes from home has to come up the road from the edge of the map.
        foreach (var e in _view.EntryPoints.Where(e => e.Owner != _view.Owner))
        {
            var on = Vector2.Lerp(_view.Center(e.Z * _view.MapSize + e.X), _view.EnemyHome, Rules.AlongSupplyRoad);
            int road = _view.Nearest(_view.CellAt(on), 30, _view.Road);
            if (road >= 0) yield return new Target(_view.Center(road), 0, Rules.GuessValue, "their supply road");
        }
    }

    float Guards(Vector2 at, out bool looked)
    {
        looked = _view.InSight(_view.CellAt(at))
            || _state.Places.Exists(p => p.SeenAt > 0 && Vector2.Distance(p.At, at) < Rules.GuardReach && _view.SecondsSince(p.SeenAt) < Rules.LookSeconds);
        float strength = _strength.Of(_view.Contacts.Where(c => Vector2.Distance(c.Pos, at) <= Rules.GuardReach));
        return looked ? strength : strength * (1 + Rules.Unseen);
    }

    /// <summary>Those of a group that can fight and have the fuel to get there.</summary>
    List<Unit> Fit(int company) => _squads.Free(company).Where(u => _squads.Armed(u) && _squads.FuelShare(u) >= Rules.FuelToGo).ToList();

    /// <summary>A raider group that is up to strength and has nothing to do, or 0.</summary>
    int ReadyGroup()
    {
        foreach (var group in _view.Rules.Forces.Groups.Where(g => g.Purpose == "raid"))
        {
            if (_state.Operations.Exists(o => o.Kind != OperationKind.Scout && (o.Company == group.Company || o.Companies.Contains(group.Company)))) continue;
            var units = Fit(group.Company);
            if (units.Count >= Rules.FewestVehicles && _squads.AmmoShare(units) >= 0.5f) return group.Company;
        }
        return 0;
    }

    /// <summary>Picks the most worthwhile target and sends a group. False if there is no group or nothing worth it.</summary>
    public bool Start()
    {
        int company = ReadyGroup();
        if (company == 0) return false;
        var units = Fit(company);
        float strength = _strength.Of(units);
        var from = Squads.Centre(units);
        Target? best = null;
        float bestScore = float.MinValue;
        foreach (var target in Targets())
        {
            float guards = Guards(target.At, out _);
            if (guards * Rules.Odds > strength) continue;
            var visit = _state.Raided.FindLast(r => Vector2.Distance(r.At, target.At) < Rules.Same * 2);
            float since = visit == null ? Rules.StaleSeconds : MathF.Min(Rules.StaleSeconds, _view.SecondsSince(visit.Tick));
            float score = target.Value + since * Rules.PerSecondUnvisited - Vector2.Distance(from, target.At) * Rules.PerMeter - guards * 0.5f;
            if (score > bestScore) { bestScore = score; best = target; }
        }
        if (best is not { } chosen) return false;
        Guards(chosen.At, out bool looked);
        if (!looked) _scouts.Request(chosen.At, "to look before a raid");
        var op = new Operation
        {
            Kind = OperationKind.Raid, Company = company, Target = chosen.At, TargetBuilding = chosen.Building,
            Units = units.Select(u => u.Id).ToList(), StrengthAtStart = strength, Why = chosen.What,
        };
        Plan(op, from);
        _state.Raided.Add(new TargetSeen { At = chosen.At, Tick = _view.Tick });
        if (_state.Raided.Count > 20) _state.Raided.RemoveAt(0);
        _runner.Start(op);
        Order(op, () => _orders.Move(op.Units, op.Staging));
        return true;
    }

    /// <summary>Where it gathers, the way it goes, and where it waits.</summary>
    void Plan(Operation op, Vector2 from)
    {
        var target = op.Target;
        // A road is watched from beside it, out of the trees for choice.
        var wait = target;
        if (op.TargetBuilding == 0)
        {
            float best = float.MaxValue;
            for (int k = 0; k < 16; k++)
                for (float meters = 60; meters <= Rules.AmbushMeters; meters += 30)
                {
                    float angle = k * MathF.Tau / 16;
                    var at = _squads.Inside(target + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * meters);
                    int cell = _view.CellAt(at);
                    if (!_view.Crossable(cell) || _view.Road(cell)) continue;
                    float score = meters + (_view.GroundAt(cell) == Ground.Forest ? 0 : 1000) + Vector2.Distance(at, from) * 0.1f;
                    if (score < best) { best = score; wait = at; }
                }
        }
        var route = _map().Routes.OrderBy(r => r.Points.Min(p => Vector2.DistanceSquared(p, target))).FirstOrDefault();
        op.Staging = _squads.Post(1);
        if (route != null)
        {
            int closest = 0;
            for (int i = 1; i < route.Points.Count; i++)
                if (Vector2.DistanceSquared(route.Points[i], target) < Vector2.DistanceSquared(route.Points[closest], target)) closest = i;
            if (route.Staging.Count > 0 && closest > route.Points.Count / 3) op.Staging = route.Staging[0];
            int stride = Math.Max(1, (int)(Rules.WaypointMeters / _view.CellSize));
            float out_ = Vector2.Distance(op.Staging, _view.Home);
            for (int i = 0; i <= closest; i += stride)
                if (Vector2.Distance(route.Points[i], op.Staging) > Rules.WaypointMeters && Vector2.Distance(route.Points[i], _view.Home) > out_)
                    op.Waypoints.Add(route.Points[i]);
        }
        op.Waypoints.Add(wait);
    }

    public void Tick(Operation op)
    {
        var units = _squads.Living(op.Units).Where(u => u.Company == op.Company).ToList();
        var ids = units.Select(u => u.Id).ToList();
        float seconds = _view.SecondsSince(op.PhaseSince);
        if (units.Count == 0) { _runner.Advance(op, OperationPhase.Done, "the group is lost"); return; }
        var centre = Squads.Centre(units);
        if (op.Phase == OperationPhase.Gather) { Gather(op, units, seconds); return; }
        if (op.Phase == OperationPhase.Withdraw)
        {
            if (seconds > Rules.HomeSeconds || _view.BaseCovering(centre) != null) _runner.Advance(op, OperationPhase.Done, "home again");
            else if (units.All(u => u.Mode != UnitMode.Moving) && _view.SecondsSince(op.OrderedAt) > 10) Order(op, () => _orders.Move(ids, _squads.NearestPost(centre)));
            return;
        }
        if (Reason(op, units, centre) is { } why)
        {
            _runner.Advance(op, OperationPhase.Withdraw, why);
            Order(op, () => _orders.Move(ids, _squads.NearestPost(centre)));
            return;
        }
        bool idle = units.All(u => u.Mode != UnitMode.Moving && !u.Engaged);
        if (op.Phase == OperationPhase.Approach)
        {
            var next = op.Waypoints[Math.Min(op.NextWaypoint, op.Waypoints.Count - 1)];
            if (Vector2.Distance(centre, next) <= Rules.Reached || idle && _view.SecondsSince(op.OrderedAt) > 15)
            {
                if (++op.NextWaypoint >= op.Waypoints.Count) _runner.Advance(op, OperationPhase.Strike, "in place");
                else Order(op, () => _orders.AttackMove(ids, op.Waypoints[op.NextWaypoint]));
            }
            else if (seconds > Rules.ApproachSeconds) _runner.Advance(op, OperationPhase.Strike, "close enough");
            return;
        }

        // Strike: trucks in reach are gone after, a building is shot up, and otherwise it lies in wait.
        if (_view.SecondsSince(op.OrderedAt) < 4) return;
        var prey = _view.Contacts.Where(c => c.Live && Haulage(c.Type) && Vector2.Distance(c.Pos, op.Target) <= Rules.ChaseMeters)
            .OrderBy(c => Vector2.DistanceSquared(c.Pos, centre)).ThenBy(c => c.Id).Take(1).ToList();
        if (prey.Count > 0)
        {
            op.SeenAt = _view.Tick;
            Order(op, () => _orders.Attack(ids, prey[0].Id));
        }
        else if (op.TargetBuilding != 0)
        {
            if (_view.EnemyBuildings.Any(b => b.Id == op.TargetBuilding && b.Live)) Order(op, () => _orders.Attack(ids, op.TargetBuilding));
            else if (idle) Order(op, () => _orders.AttackMove(ids, op.Target));
        }
        else if (idle && Vector2.Distance(centre, op.Waypoints[^1]) > Rules.Reached) Order(op, () => _orders.AttackMove(ids, op.Waypoints[^1]));
    }

    void Order(Operation op, Func<string?> give)
    {
        op.OrderedAt = _view.Tick;
        give();
    }

    void Gather(Operation op, List<Unit> units, float seconds)
    {
        float there = Squads.Gathered(units, op.Staging, Rules.GatherMeters);
        if (there >= Rules.GatherShare || seconds >= Rules.GatherSeconds && there >= Rules.LateShare)
        {
            // Stragglers stay behind for the next one.
            var going = units.Where(u => Vector2.Distance(u.Pos, op.Staging) <= Rules.GatherMeters).ToList();
            op.Units = going.Select(u => u.Id).ToList();
            op.StrengthAtStart = _strength.Of(going);
            op.NextWaypoint = 0;
            _runner.Advance(op, OperationPhase.Approach, $"{going.Count} set out");
            Order(op, () => _orders.AttackMove(op.Units, op.Waypoints[0]));
        }
        else if (seconds >= Rules.GatherSeconds * 2) _runner.Advance(op, OperationPhase.Done, $"couldn't gather: {there:P0} of {units.Count} there");
        else if (units.All(u => u.Mode != UnitMode.Moving) && _view.SecondsSince(op.OrderedAt) > 10) Order(op, () => _orders.Move(op.Units, op.Staging));
    }

    /// <summary>Why it should leave, or null.</summary>
    string? Reason(Operation op, List<Unit> units, Vector2 centre)
    {
        float strength = _strength.Of(units);
        float enemy = _strength.Of(_view.Contacts.Where(c => c.Live && Vector2.Distance(c.Pos, centre) <= Rules.GuardReach));
        if (enemy > 0 && enemy >= strength) return "a defense as strong as itself";
        if (strength < op.StrengthAtStart * Rules.LeaveBelow) return "too few are left";
        if (_squads.AmmoShare(units) < Rules.LowAmmo) return "low on ammunition";
        if (op.Phase != OperationPhase.Strike) return null;
        if (op.TargetBuilding != 0 && !_view.EnemyBuildings.Any(b => b.Id == op.TargetBuilding)) return "the target is gone";
        // Trucks there were and are no more, and time enough for another to have come.
        if (op.SeenAt > 0 && _view.SecondsSince(op.SeenAt) > Rules.AfterSeconds) return "the trucks are dealt with";
        if (_view.SecondsSince(op.PhaseSince) > Rules.WaitSeconds) return "nothing more is coming";
        return null;
    }
}
