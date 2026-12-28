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
    readonly DangerMap _danger;
    readonly CommanderLog _log;
    readonly Repairs _repairs;
    readonly ElectronicWarfare _electronic;
    readonly Crossings _crossings;

    public RaidHandler(CommanderState state, SideView view, Orders orders, CommanderLog log, Squads squads, Strength strength, Scouts scouts, Func<MapAnalysis> map,
        OperationRunner runner, DangerMap danger, Repairs repairs, ElectronicWarfare electronic, Crossings crossings)
    {
        _crossings = crossings;
        _electronic = electronic;
        _repairs = repairs;
        _log = log;
        _danger = danger;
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

    bool Haulage(int type) => !_squads.Armed(type) && _view.Data.Units[type].Role is "logistics" or "tanker" or "ammo" or "battery" or "maintenance";

    /// <summary>Notes where enemy trucks are seen.</summary>
    public void Watch()
    {
        _state.Trucks.RemoveAll(t => _view.SecondsSince(t.Tick) > Rules.RememberSeconds);
        foreach (var c in _view.Reacted)
        {
            if (!c.Live || !Haulage(c.Type)) continue;
            // One seen in a base or crossing a field says nothing of where the next will pass.
            if (_view.Nearest(_view.CellAt(c.Pos), (int)(Rules.OnRoadMeters / _view.CellSize), _view.Road) < 0) continue;
            if (_state.Trucks.Find(t => Vector2.Distance(t.At, c.Pos) < Rules.Same) is { } old) old.Tick = _view.Tick;
            else _state.Trucks.Add(new TargetSeen { At = c.Pos, Tick = _view.Tick });
        }
    }

    record struct Target(Vector2 At, int Building, float Value, string What, int Signal = 0);

    IEnumerable<Target> Targets()
    {
        foreach (var t in _state.Trucks) yield return new Target(t.At, 0, Rules.TruckValue, "trucks seen there");
        foreach (var s in _electronic.Located(_view.Rules.Electronic.RaidError))
            yield return new Target(s.Pos, 0, _view.Rules.Electronic.RaidValue, "a transmitter", s.Number);
        foreach (var b in _view.ReactedBuildings)
        {
            var def = _view.Data.Buildings[b.Type];
            if (!def.Buildable) continue;
            if (def.Hub != null && def.Id != "headquarters") yield return new Target(b.Center, b.Id, Rules.DepotValue, $"a {def.Name.ToLowerInvariant()}");
            else if (def.Recipe != null && _view.Data.Recipe(def.Recipe).Deposit != null && Vector2.Distance(b.Center, _view.EnemyHome) > Rules.RemoteMeters)
                yield return new Target(b.Center, b.Id, Rules.MineValue, $"a remote {def.Name.ToLowerInvariant()}");
        }
        // Whatever comes from home has to come up the road from the edge of the map.
        int step = Math.Max(1, (int)(Rules.SupplyRoadStep / _view.CellSize));
        foreach (var road in _map().SupplyRoads)
            for (int i = step / 2; i < road.Count; i += step) yield return new Target(road[i], 0, Rules.GuessValue, "their supply road");
    }

    /// <summary>Whether it knows of enemy convoys or remote mines and depots to go after, and which.</summary>
    public bool KnowsConvoys(out string what)
    {
        int remote = Targets().Count(t => t.Building != 0);
        if (_state.Trucks.Count == 0 && remote == 0 && _electronic.Located(_view.Rules.Electronic.RaidError).Count is > 0 and var located)
        {
            what = $"{located} of their transmitters are located";
            return true;
        }
        what = _state.Trucks.Count > 0 ? $"enemy trucks were seen in {_state.Trucks.Count} place(s)" : $"{remote} of their forward operating bases or remote mines are known";
        return _state.Trucks.Count > 0 || remote > 0;
    }

    /// <summary>Whether it can drive so far on what it has: a tank's full load lasts 3 km, a recon vehicle's nearly 5.</summary>
    bool Reaches(in Unit u, float meters) => _squads.Reaches(u, meters);

    float Guards(Vector2 at, out bool looked)
    {
        looked = _view.InSight(_view.CellAt(at))
            || _state.Places.Exists(p => p.SeenAt > 0 && Vector2.Distance(p.At, at) < Rules.GuardReach && _view.SecondsSince(p.SeenAt) < Rules.LookSeconds);
        float strength = _strength.Of(_view.Reacted.Where(c => Vector2.Distance(c.Pos, at) <= Rules.GuardReach));
        return looked ? strength : strength * (1 + Rules.Unseen);
    }

    /// <summary>Those of a group that can fight, have the fuel to get there and don't have to be repaired first.</summary>
    List<Unit> Fit(int company) => Squads.Present(_squads.Free(company)).Where(u => _squads.Armed(u) && !_repairs.First(u) && _squads.FuelShare(u) >= Rules.FuelToGo).ToList();

    /// <summary>A raider group that is up to strength and has nothing to do, or 0.</summary>
    public int ReadyGroup()
    {
        foreach (var group in _view.Mission.Groups.Where(g => g.Purpose == "raid"))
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
        var from = Squads.Centre(units);
        // With its tanker and supply truck behind it a group has only to get there; without, it has to come back too.
        bool supplied = _squads.Supplied(company);
        Target? best = null;
        var going = units;
        float bestScore = float.MinValue;
        foreach (var target in Targets())
        {
            float drive = Vector2.Distance(from, target.At) * Rules.Detour * (supplied ? 1 : 2);
            var able = units.Where(u => Reaches(u, drive)).ToList();
            float guards = Guards(target.At, out bool seen);
            // One transmits for others: somebody will be with it, though not enough is known to value it less for that.
            float most = target.Signal != 0 && !seen ? MathF.Max(guards, _view.Rules.Electronic.RaidGuard) : guards;
            if (able.Count < Rules.FewestVehicles || most * Rules.Odds > _strength.Of(able)) continue;
            var visit = _state.Raided.FindLast(r => Vector2.Distance(r.At, target.At) < Rules.Same * 2);
            float since = visit == null ? Rules.StaleSeconds : MathF.Min(Rules.StaleSeconds, _view.SecondsSince(visit.Tick));
            // Where it has lost vehicles lately is worth less; where it raided and lost nothing stays as it was.
            float score = target.Value + since * Rules.PerSecondUnvisited - Vector2.Distance(from, target.At) * Rules.PerMeter - guards * 0.5f
                - _danger.At(target.At) * _view.Rules.Danger.RaidPerPoint
                - MathF.Max(0, Rules.OutsideMeters - Vector2.Distance(target.At, _view.EnemyHome)) * Rules.PerMeterInside;
            if (score > bestScore) { bestScore = score; best = target; going = able; }
        }
        if (best is not { } chosen) return false;
        Guards(chosen.At, out bool looked);
        if (!looked) _scouts.Request(chosen.At, "to look before a raid");
        var op = new Operation
        {
            Kind = OperationKind.Raid, Company = company, Target = chosen.At, TargetBuilding = chosen.Building, Signal = chosen.Signal,
            Units = going.Select(u => u.Id).ToList(), StrengthAtStart = _strength.Of(going), Why = chosen.What,
        };
        if (!Plan(op, from))
        {
            _log.Again("No raid: it knows of no way over the water", op.Target);
            return false;
        }
        if (_state.Raided.Count == 0 && !_state.Timeline.Exists(m => m.Text.StartsWith("First raid")))
            _log.Moment($"First raid, on {(chosen.Building != 0 ? Words.Place(chosen.What, chosen.At, _view.EnemyHome) : Words.Yours(chosen.What))}");
        _state.Raided.Add(new TargetSeen { At = chosen.At, Tick = _view.Tick });
        if (_state.Raided.Count > 20) _state.Raided.RemoveAt(0);
        _runner.Start(op);
        Order(op, () => _orders.Move(op.Units, op.Staging));
        return true;
    }

    /// <summary>Where it gathers, the way it goes, and where it waits. False if there is no way there.</summary>
    bool Plan(Operation op, Vector2 from)
    {
        var target = op.Target;
        // A road is watched from beside it, out of the trees for choice.
        var wait = target;
        if (op.TargetBuilding == 0 && op.Signal == 0)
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
        op.Staging = _squads.Post(1);
        // Round what is known to be dangerous rather than up the road between the two headquarters.
        return Way(op, op.Staging, wait);
    }

    /// <summary>The waypoints from a place to where it waits, by the bridges it knows to stand. False if there is no way.</summary>
    bool Way(Operation op, Vector2 from, Vector2 wait)
    {
        var way = _crossings.Plan(from, wait, Danger(), pontoon: false)?.Points;
        if (way == null && _view.Decks.Any(d => d.Down)) return false;
        op.Waypoints.Clear();
        op.NextWaypoint = 0;
        op.Over = _crossings.Over(way ?? new());
        var last = from;
        foreach (var p in way ?? new())
        {
            if (Vector2.Distance(p, last) < Rules.WaypointMeters || Vector2.Distance(p, wait) < Rules.WaypointMeters / 2) continue;
            op.Waypoints.Add(p);
            last = p;
        }
        op.Waypoints.Add(wait);
        return true;
    }

    /// <summary>How much to avoid a place: for their headquarters, the depots it knows of, the guns it has seen lately,
    /// and where it has lost vehicles.</summary>
    Func<Vector2, float> Danger()
    {
        var places = new List<Vector2> { _view.EnemyHome };
        places.AddRange(_view.ReactedBuildings.Where(b => _view.Data.Buildings[b.Type] is { Buildable: true, Hub: not null }).Select(b => b.Center));
        places.AddRange(_view.Reacted.Where(c => _squads.Armed(c.Type) && _strength.Of(c) > 0).Select(c => c.Pos));
        return at =>
        {
            float nearest = float.MaxValue;
            foreach (var p in places) nearest = MathF.Min(nearest, Vector2.DistanceSquared(p, at));
            return Rules.KeepClear * MathF.Max(0, 1 - MathF.Sqrt(nearest) / Rules.KeepClearMeters) + _danger.Cost(at);
        };
    }

    /// <summary>A truck, or for a raid on one a transmitter, in reach of the group or of the place it lies in wait at.</summary>
    List<Contact> Prey(Operation op, Vector2 centre) => _view.Reacted
        .Where(c => c.Live && (Haulage(c.Type) || op.Signal != 0 && _electronic.Transmitter(c.Type)) && MathF.Min(Vector2.Distance(c.Pos, op.Target), Vector2.Distance(c.Pos, centre)) <= Rules.ChaseMeters)
        .OrderBy(c => op.Signal != 0 && !_electronic.Transmitter(c.Type)).ThenBy(c => Vector2.DistanceSquared(c.Pos, centre)).ThenBy(c => c.Id).Take(1).ToList();

    public void Tick(Operation op)
    {
        var units = _squads.Living(op.Units).Where(u => u.Company == op.Company).ToList();
        var ids = units.Select(u => u.Id).ToList();
        // Orders given again leave out those at repairs or fetching something; one that starts something new is for everyone.
        var present = Squads.Present(units);
        var again = present.Select(u => u.Id).ToList();
        float seconds = _view.SecondsSince(op.PhaseSince);
        if (units.Count == 0) { _runner.Advance(op, OperationPhase.Done, "the group is lost"); return; }
        var centre = Squads.Centre(units);
        if (op.Phase == OperationPhase.Gather) { Gather(op, present, seconds); return; }
        if (op.Phase == OperationPhase.Withdraw)
        {
            if (seconds > Rules.HomeSeconds || _view.BaseCovering(centre) != null) _runner.Advance(op, OperationPhase.Done, "home again");
            else if (present.All(u => u.Mode != UnitMode.Moving) && _view.SecondsSince(op.OrderedAt) > 10) Order(op, () => _orders.Move(again, _squads.NearestPost(centre), Formation.Column));
            return;
        }
        // A transmitter may drive on, and its place becomes surer as it is listened to.
        if (op.Signal != 0 && _electronic.Again(op.Signal, op.Target) is { } heard)
        {
            op.Signal = heard.Number;
            op.Target = op.Waypoints[^1] = heard.Pos;
        }
        if (Reason(op, units, centre) is { } why)
        {
            // Waited there and saw none: whatever trucks were seen there once don't come that way.
            if (op.Phase == OperationPhase.Strike && op.TargetBuilding == 0 && op.SeenAt == 0)
                _state.Trucks.RemoveAll(t => Vector2.Distance(t.At, op.Target) < Rules.Same * 2);
            _runner.Advance(op, OperationPhase.Withdraw, why);
            Order(op, () => _orders.Move(ids, _squads.NearestPost(centre), Formation.Column));
            return;
        }
        bool idle = present.All(u => u.Mode != UnitMode.Moving && !u.Engaged);
        if (op.Phase == OperationPhase.Approach)
        {
            if (_crossings.Cut(op))
            {
                if (!Way(op, centre, op.Waypoints[^1]))
                {
                    _runner.Advance(op, OperationPhase.Withdraw, "a bridge has fallen, and there is no other way");
                    Order(op, () => _orders.Move(ids, _squads.NearestPost(centre), Formation.Column));
                    return;
                }
                _log.Write($"Raid {op.Id}: a bridge on its way has fallen; it takes another", centre);
                Order(op, () => _orders.AttackMove(ids, op.Waypoints[0], Shape(op)));
                return;
            }
            // Trucks met on the way are what it came for.
            if (op.TargetBuilding == 0 && Prey(op, centre).Count > 0)
            {
                _runner.Advance(op, OperationPhase.Strike, "trucks in reach");
                return;
            }
            var next = op.Waypoints[Math.Min(op.NextWaypoint, op.Waypoints.Count - 1)];
            if (Vector2.Distance(centre, next) <= Rules.Reached || idle && _view.SecondsSince(op.OrderedAt) > 15)
            {
                if (++op.NextWaypoint >= op.Waypoints.Count) _runner.Advance(op, OperationPhase.Strike, "in place");
                else Order(op, () => _orders.AttackMove(ids, op.Waypoints[op.NextWaypoint], Shape(op)));
            }
            else if (seconds > Rules.ApproachSeconds) _runner.Advance(op, OperationPhase.Strike, "close enough");
            return;
        }

        // Strike: trucks in reach are gone after, a building is shot up, and otherwise it lies in wait.
        if (_view.SecondsSince(op.OrderedAt) < 4) return;
        var prey = Prey(op, centre);
        if (prey.Count > 0)
        {
            op.SeenAt = _view.Tick;
            Order(op, () => _orders.Attack(again, prey[0].Id));
        }
        else if (op.TargetBuilding != 0)
        {
            if (_view.ReactedBuildings.Any(b => b.Id == op.TargetBuilding && b.Live)) Order(op, () => _orders.Attack(again, op.TargetBuilding));
            else if (idle) Order(op, () => _orders.AttackMove(again, op.Target, Formation.Wedge));
        }
        else if (idle && Vector2.Distance(centre, op.Waypoints[^1]) > Rules.Reached) Order(op, () => _orders.AttackMove(again, op.Waypoints[^1], Formation.Wedge));
    }

    /// <summary>It drives in a column, and goes in as a wedge.</summary>
    static Formation Shape(Operation op) => op.NextWaypoint < op.Waypoints.Count - 1 ? Formation.Column : Formation.Wedge;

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
            Order(op, () => _orders.AttackMove(op.Units, op.Waypoints[0], Shape(op)));
        }
        else if (seconds >= Rules.GatherSeconds * 2) _runner.Advance(op, OperationPhase.Done, $"couldn't gather: {there:P0} of {units.Count} there");
        else if (units.All(u => u.Mode != UnitMode.Moving) && _view.SecondsSince(op.OrderedAt) > 10) Order(op, () => _orders.Move(units.Select(u => u.Id).ToList(), op.Staging));
    }

    /// <summary>Why it should leave, or null.</summary>
    string? Reason(Operation op, List<Unit> units, Vector2 centre)
    {
        float strength = _strength.Of(units);
        float enemy = _strength.Of(_view.Reacted.Where(c => c.Live && Vector2.Distance(c.Pos, centre) <= Rules.GuardReach));
        if (enemy > 0 && enemy >= strength) return "a defense as strong as itself";
        if (strength < op.StrengthAtStart * Rules.LeaveBelow) return "too few are left";
        if (_squads.AmmoShare(units) < Rules.LowAmmo && !_squads.Supplied(op.Company)) return "low on ammunition";
        if (op.Phase != OperationPhase.Strike) return null;
        if (op.Signal != 0 && op.SeenAt == 0 && _view.InSight(_view.CellAt(op.Target)) && _electronic.Again(op.Signal, op.Target) == null) return "nothing transmits there any more";
        if (op.TargetBuilding != 0 && !_view.ReactedBuildings.Any(b => b.Id == op.TargetBuilding)) return "the target is gone";
        // Trucks there were and are no more, and time enough for another to have come.
        if (op.SeenAt > 0 && _view.SecondsSince(op.SeenAt) > Rules.AfterSeconds) return op.Signal != 0 ? "the transmitter is dealt with" : "the trucks are dealt with";
        if (_view.SecondsSince(op.PhaseSince) > Rules.WaitSeconds) return "nothing more is coming";
        return null;
    }
}
