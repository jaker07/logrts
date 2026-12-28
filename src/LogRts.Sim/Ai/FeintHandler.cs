using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>
/// Feints (AI_OPPONENT.md, sections 9 and 12): before some assaults a few fast vehicles, borrowed from a raider group
/// into company 7, go down another way and show themselves at the edge of the enemy's ground, so that its defense
/// looks the wrong way. They go 60 to 90 seconds before the assault does, stay 45 seconds and come home.
/// A feint never counts toward the assault's strength, and the assault waits for it no longer than the lead.
/// </summary>
public sealed class FeintHandler : IOperationHandler
{
    readonly CommanderState _state;
    readonly SideView _view;
    readonly Orders _orders;
    readonly CommanderLog _log;
    readonly Squads _squads;
    readonly Strength _strength;
    readonly Func<MapAnalysis> _map;
    readonly OperationRunner _runner;

    public FeintHandler(CommanderState state, SideView view, Orders orders, CommanderLog log, Squads squads, Strength strength, Func<MapAnalysis> map, OperationRunner runner)
    {
        _state = state;
        _view = view;
        _orders = orders;
        _log = log;
        _squads = squads;
        _strength = strength;
        _map = map;
        _runner = runner;
    }

    AiRules.FeintRules Rules => _view.Rules.Feints;
    public OperationKind Kind => OperationKind.Feint;

    bool Busy(int company) => _state.Operations.Exists(o => o.Kind != OperationKind.Scout && o.Phase < OperationPhase.Done && (o.Company == company || o.Companies.Contains(company)));

    // ---- Planning ----

    /// <summary>
    /// Plans a feint for an assault that has just been started: the fast vehicles to send, and another way for them to
    /// go. Null, with the reason in the log, if there is nothing to send or no other way on the map.
    /// </summary>
    public Operation? Plan(Operation assault)
    {
        // Not one whose bridge it knows to have fallen.
        var routes = _map().Routes.Where(r => r.Points.All(p => _view.Passable(_view.CellAt(p)))).ToList();
        if (routes.Count < 2) { _log.Again("No feint: the map has only one way"); return null; }
        int type = _view.Data.Unit(Rules.Unit);
        // The raider group with the most vehicles of the kind to spare.
        List<Unit> fast = new();
        int source = 0;
        foreach (var group in _view.Mission.Groups.Where(g => g.Purpose == "raid" && !Busy(g.Company)))
        {
            var some = Squads.Present(_squads.Free(group.Company)).Where(u => _view.KindOf(u) == type && !_state.ScoutIds.Contains(u.Id) && _squads.FuelShare(u) >= 0.5f).ToList();
            if (some.Count > fast.Count) (fast, source) = (some, group.Company);
        }
        if (fast.Count < Rules.Fewest) { _log.Again("No feint: no fast vehicles to spare"); return null; }
        fast = fast.OrderBy(u => u.Id).Take(Rules.Most).ToList();

        var theirs = TheirGround();
        var way = new List<Vector2> { assault.Staging };
        way.AddRange(assault.Waypoints);
        way.Add(assault.Target);
        // The way that keeps farthest from the assault's, over the middle of it, where the ways are apart.
        Approach? other = null;
        float apart = 0;
        foreach (var route in routes)
        {
            int from = route.Points.Count / 4, to = route.Points.Count * 3 / 4;
            if (to <= from) continue;
            float mean = 0;
            int count = 0;
            for (int i = from; i < to; i += 4, count++) mean += Away(way, route.Points[i]);
            mean /= Math.Max(1, count);
            if (mean > apart) (apart, other) = (mean, route);
        }
        if (other == null || apart < Rules.Different) { _log.Again($"No feint: the other ways are only {apart:0} m from the assault's"); return null; }

        // Along that way to the edge: the first place, from their side, that is no nearer to what they own than that.
        int edge = other.Points.Count - 1;
        while (edge > 0 && theirs.Min(b => Vector2.Distance(b, other.Points[edge])) < Rules.EdgeMeters) edge--;
        var centre = Squads.Centre(fast);
        int begin = 0;
        for (int i = 0; i < other.Points.Count; i++)
            if (Vector2.DistanceSquared(other.Points[i], centre) < Vector2.DistanceSquared(other.Points[begin], centre)) begin = i;
        var op = new Operation
        {
            Kind = OperationKind.Feint, Company = Rules.Company, Companies = new List<int> { source }, Units = fast.Select(u => u.Id).ToList(),
            Target = other.Points[edge], Staging = centre, Partner = assault.Id, Lead = _state.Rng.Range(Rules.LeadSeconds[0], Rules.LeadSeconds[1]),
            What = "a feint", Why = $"a feint to the {Words.Compass(_view.EnemyHome, other.Points[edge])} of their base, {fast.Count} fast vehicles, ahead of assault {assault.Id}",
        };
        float walked = 0;
        for (int i = begin + 1; i < edge; i++)
        {
            walked += Vector2.Distance(other.Points[i - 1], other.Points[i]);
            if (walked < Rules.WaypointMeters) continue;
            op.Waypoints.Add(other.Points[i]);
            walked = 0;
        }
        op.Waypoints.Add(other.Points[edge]);
        _runner.Start(op);
        assault.Partner = op.Id;
        return op;
    }

    /// <summary>Their buildings it knows of, or their headquarters' corner if it knows of none.</summary>
    List<Vector2> TheirGround()
    {
        var ground = _view.ReactedBuildings.Select(b => b.Center).ToList();
        if (ground.Count == 0) ground.Add(_view.EnemyHome);
        return ground;
    }

    /// <summary>How far a place is from a way.</summary>
    static float Away(List<Vector2> way, Vector2 p)
    {
        float best = float.MaxValue;
        for (int i = 1; i < way.Count; i++)
        {
            var a = way[i - 1];
            var ab = way[i] - a;
            float t = ab.LengthSquared() < 1e-3f ? 0 : Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0, 1);
            best = MathF.Min(best, Vector2.Distance(a + ab * t, p));
        }
        return best;
    }

    // ---- The assault's side of it ----

    /// <summary>
    /// Whether an assault that is ready to go has to wait for its feint: the feint goes first, and the assault goes
    /// when it has been out for the lead. Called every second by an assault that is ready; false once it may go.
    /// </summary>
    public bool Holds(Operation assault)
    {
        var feint = _state.Operations.Find(o => o.Id == assault.Partner && o.Kind == OperationKind.Feint);
        if (feint == null || feint.Phase >= OperationPhase.Withdraw) return false;
        if (feint.Phase == OperationPhase.Gather && !Launch(feint, assault)) return false;
        return _view.SecondsSince(feint.WaitSince) < feint.Lead;
    }

    bool Launch(Operation feint, Operation assault)
    {
        var units = Squads.Present(_squads.Living(feint.Units));
        if (units.Count < Rules.Fewest) { _runner.Advance(feint, OperationPhase.Done, "too few of them are left to go"); return false; }
        var joined = new List<int>();
        foreach (var u in units)
            if (_orders.JoinCompany(u.Id, Rules.Company) == null) { joined.Add(u.Id); _view.Joined(u.Id, Rules.Company); }
        if (joined.Count < Rules.Fewest)
        {
            foreach (int id in joined) Return(id, feint);
            _runner.Advance(feint, OperationPhase.Done, "couldn't make a company of them");
            return false;
        }
        feint.Units = joined;
        feint.WaitSince = _view.Tick;
        feint.StrengthAtStart = _strength.Of(_squads.Living(joined));
        assault.Feinted = Words.Compass(_view.EnemyHome, feint.Target);
        _runner.Advance(feint, OperationPhase.Approach, $"{joined.Count} set out, {feint.Lead:0} s before assault {assault.Id}");
        feint.NextWaypoint = 0;
        Order(feint, () => _orders.AttackMove(joined, feint.Waypoints[0], Shape(feint)));
        return true;
    }

    /// <summary>It drives in a column, and shows itself in a line, as broad as it can.</summary>
    static Formation Shape(Operation op) => op.NextWaypoint < op.Waypoints.Count - 1 ? Formation.Column : Formation.Line;

    void Order(Operation op, Func<string?> give)
    {
        op.OrderedAt = _view.Tick;
        give();
    }

    /// <summary>A vehicle goes back to the group that lent it, if that has room; otherwise it is on its own.</summary>
    void Return(int unit, Operation feint)
    {
        _orders.LeaveCompany(unit);
        _view.Joined(unit, 0);
        int home = feint.Companies.Count > 0 ? feint.Companies[0] : 0;
        if (home > 0 && _orders.JoinCompany(unit, home) == null) _view.Joined(unit, home);
    }

    // ---- Each second ----

    public void Tick(Operation op)
    {
        var assault = _state.Operations.Find(o => o.Id == op.Partner && o.Kind == OperationKind.Assault && o.Phase < OperationPhase.Done);
        if (op.Phase == OperationPhase.Gather)
        {
            // Waiting for the assault to say go; if that never comes, or the group is wanted at home, it is off.
            if (assault == null) _runner.Advance(op, OperationPhase.Done, "the assault it was for never set out");
            else if (_state.Operations.Exists(o => o.Kind == OperationKind.Defend && o.Phase < OperationPhase.Withdraw && op.Companies.Exists(o.Companies.Contains)))
                _runner.Advance(op, OperationPhase.Done, "its vehicles are needed at home");
            return;
        }
        var units = _squads.Living(op.Units).Where(u => u.Company == Rules.Company).ToList();
        var ids = units.Select(u => u.Id).ToList();
        if (units.Count == 0) { _runner.Advance(op, OperationPhase.Done, "the feint is lost"); return; }
        var centre = Squads.Centre(units);
        float seconds = _view.SecondsSince(op.PhaseSince);
        if (op.Phase == OperationPhase.Withdraw)
        {
            if (seconds > Rules.HomeSeconds || _view.BaseCovering(centre) != null) Finish(op, units);
            else if (units.All(u => u.Mode != UnitMode.Moving) && _view.SecondsSince(op.OrderedAt) > 10) Order(op, () => _orders.Move(ids, _squads.NearestPost(centre), Formation.Column));
            return;
        }
        if (Reason(op, units, centre, assault) is { } why)
        {
            _runner.Advance(op, OperationPhase.Withdraw, why);
            Order(op, () => _orders.Move(ids, _squads.NearestPost(centre), Formation.Column));
            return;
        }
        bool idle = units.All(u => u.Mode != UnitMode.Moving && !u.Engaged);
        if (op.Phase == OperationPhase.Approach)
        {
            var next = op.Waypoints[Math.Min(op.NextWaypoint, op.Waypoints.Count - 1)];
            if (Vector2.Distance(centre, next) <= Rules.Reached || idle && _view.SecondsSince(op.OrderedAt) > 15)
            {
                if (++op.NextWaypoint >= op.Waypoints.Count) _runner.Advance(op, OperationPhase.Strike, "at the edge of their ground: it shows itself");
                else Order(op, () => _orders.AttackMove(ids, op.Waypoints[op.NextWaypoint], Shape(op)));
            }
            else if (seconds > Rules.ApproachSeconds) _runner.Advance(op, OperationPhase.Strike, "close enough");
            return;
        }
        // At the edge: it shoots at what comes, and stays its time.
        if (units.Any(u => u.Engaged) && op.SeenAt == 0) { op.SeenAt = _view.Tick; _log.Write($"Feint {op.Id} is in a fight at the edge of their ground", centre); }
        if (idle && _view.SecondsSince(op.OrderedAt) > 8 && Vector2.Distance(centre, op.Target) > Rules.Reached) Order(op, () => _orders.AttackMove(ids, op.Target, Formation.Line));
        if (seconds >= Rules.StaySeconds)
        {
            _runner.Advance(op, OperationPhase.Withdraw, op.SeenAt > 0 ? "it was fought, and goes home" : "it has been there its time, and goes home");
            Order(op, () => _orders.Move(ids, _squads.NearestPost(centre), Formation.Column));
        }
    }

    /// <summary>Why it should leave early, or null: too many gone, an enemy stronger than itself near, or the assault over.</summary>
    string? Reason(Operation op, List<Unit> units, Vector2 centre, Operation? assault)
    {
        float strength = _strength.Of(units);
        float enemy = _strength.Of(_view.Reacted.Where(c => c.Live && Vector2.Distance(c.Pos, centre) <= Rules.ThreatMeters));
        if (enemy > 0 && enemy >= strength * 2) return "a defense much stronger than itself";
        if (strength < op.StrengthAtStart * Rules.LeaveBelow) return "too few are left";
        // The assault has been given up, or is over: there is nothing left to draw the eye from.
        if (assault == null || assault.Phase >= OperationPhase.Withdraw) return "the assault is over";
        return null;
    }

    /// <summary>The vehicles go back to the groups they came from.</summary>
    void Finish(Operation op, List<Unit> units)
    {
        foreach (var u in units) Return(u.Id, op);
        _runner.Advance(op, OperationPhase.Done, "home again");
    }
}
