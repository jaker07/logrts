using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>
/// Base defense (AI_OPPONENT.md, section 9): armed enemies near anything of its own are met by the nearest groups
/// that are strong enough together, the home guard first; if none are, everything gathers at the headquarters.
/// Trucks wait while the enemy is on their road.
/// </summary>
public sealed class DefendHandler : IOperationHandler
{
    readonly CommanderState _state;
    readonly SideView _view;
    readonly Orders _orders;
    readonly CommanderLog _log;
    readonly Squads _squads;
    readonly Strength _strength;
    readonly Logistics _logistics;
    readonly OperationRunner _runner;
    readonly ElectronicWarfare _electronic;

    public DefendHandler(CommanderState state, SideView view, Orders orders, CommanderLog log, Squads squads, Strength strength, Logistics logistics, OperationRunner runner, ElectronicWarfare electronic)
    {
        _electronic = electronic;
        _state = state;
        _view = view;
        _orders = orders;
        _log = log;
        _squads = squads;
        _strength = strength;
        _logistics = logistics;
        _runner = runner;
    }

    AiRules.DefenseRules Rules => _view.Rules.Defense;
    public OperationKind Kind => OperationKind.Defend;

    /// <summary>Whether a base is worth calling the assaults home for: the headquarters,
    /// one with plants or factories by it, or a forward depot an assault waits at or gathers by.</summary>
    public static bool Matters(SideView view, CommanderState state, Building hub)
    {
        if (view.BaseNear(view.Home) == hub) return true;
        var rules = view.Rules.Defense;
        if (view.OwnBuildings.Any(b => rules.Matters.Contains(view.Data.Buildings[b.Type].Category) && Vector2.Distance(b.Center, hub.Center) <= rules.Reach))
            return true;
        float radius = view.StatsOf(hub).HubRadius;
        return state.Operations.Any(o => o.Kind == OperationKind.Assault && o.Phase < OperationPhase.Done
            && (o.Base == hub.Id || o.DepotSite is { } site && Vector2.Distance(site, hub.Center) <= radius * 2));
    }

    /// <summary>Its bases, mines and the roads its trucks drive.</summary>
    List<Vector2> Assets()
    {
        var assets = _view.OwnBuildings.Where(b => b.EntryPoint == null && (_view.Data.Buildings[b.Type].Hub != null || _view.Data.Buildings[b.Type].Recipe != null))
            .Select(b => b.Center).ToList();
        foreach (var route in _view.OwnRoutes.Where(r => r.Company == 0))
            if (_view.RouteCells(route) is { } cells)
                for (int i = 0; i < cells.Length; i += 16) assets.Add(_view.Center(cells[i]));
        return assets;
    }

    record struct Threat(Vector2 At, float Strength);

    List<Threat> Threats(List<Vector2> assets)
    {
        var armed = _view.Reacted.Where(c => _squads.Armed(c.Type) && (c.Live || _view.SecondsSince(c.SeenAt) < Rules.ForgetSeconds)
            && assets.Exists(a => Vector2.Distance(a, c.Pos) <= Rules.Reach)).OrderBy(c => c.Id).ToList();
        var threats = new List<Threat>();
        while (armed.Count > 0)
        {
            var group = new List<Contact> { armed[0] };
            armed.RemoveAt(0);
            for (int k = 0; k < group.Count; k++)
                for (int i = armed.Count - 1; i >= 0; i--)
                    if (Vector2.Distance(armed[i].Pos, group[k].Pos) <= Rules.Together) { group.Add(armed[i]); armed.RemoveAt(i); }
            float strength = _strength.Of(group);
            if (strength > 0) threats.Add(new Threat(group.Aggregate(Vector2.Zero, (s, c) => s + c.Pos) / group.Count, strength));
        }
        return threats.OrderByDescending(t => t.Strength).ToList();
    }

    /// <summary>Looks for threats, begins or keeps up a defense for each, and holds the trucks that would run into one.</summary>
    public void Watch()
    {
        var threats = Threats(Assets());
        HoldTrucks(threats);
        var seen = new HashSet<int>();
        foreach (var threat in threats)
        {
            var op = _state.Operations.Find(o => o.Kind == OperationKind.Defend && !seen.Contains(o.Id) && o.Phase < OperationPhase.Withdraw
                && Vector2.Distance(o.Target, threat.At) <= Rules.Same);
            if (op == null)
            {
                op = new Operation { Kind = OperationKind.Defend, Target = threat.At, Why = $"enemies of strength {threat.Strength:0}" };
                _runner.Start(op);
            }
            seen.Add(op.Id);
            op.Target = threat.At;
            op.SeenAt = _view.Tick;
            op.Enemy = threat.Strength;
            Call(op);
        }
    }

    float Strong(IEnumerable<int> companies) => companies.Sum(c => _strength.Of(Squads.Present(_squads.Free(c))));

    /// <summary>Adds groups until they are enough: the home guard first, then the nearest, those on a raid last.</summary>
    void Call(Operation op)
    {
        // In a side's last hour its main force is for the attack: the guard has to do.
        var main = _view.Mission.AllIn ? _view.Mission.Groups.Where(g => g.Purpose == "main").Select(g => g.Company).ToHashSet() : new HashSet<int>();
        if (main.Count > 0) op.Companies.RemoveAll(main.Contains);
        float need = op.Enemy * Rules.Odds;
        op.Companies.RemoveAll(c => _squads.Free(c).Count == 0);
        if (Strong(op.Companies) >= need) return;
        var taken = _state.Operations.Where(o => o.Kind == OperationKind.Defend).SelectMany(o => o.Companies).ToHashSet();
        var raiding = _state.Operations.Where(o => o.Kind == OperationKind.Raid).Select(o => o.Company).ToHashSet();
        // Groups on an assault are left to it, unless the strategist has called everyone home.
        var assaulting = _state.Stance == Stance.Defend ? new HashSet<int>()
            : _state.Operations.Where(o => o.Kind == OperationKind.Assault).SelectMany(o => o.Companies).ToHashSet();
        var guard = _view.Mission.Groups.Where(g => g.Purpose == "guard").Select(g => g.Company).ToHashSet();
        foreach (int company in _view.Mission.Groups.Select(g => g.Company)
            .Where(c => !taken.Contains(c) && !main.Contains(c) && !assaulting.Contains(c) && _squads.Free(c).Any(u => _squads.Armed(u)))
            .OrderBy(c => !guard.Contains(c)).ThenBy(c => raiding.Contains(c))
            .ThenBy(c => Vector2.DistanceSquared(Squads.Centre(_squads.Free(c)), op.Target)).ToList())
        {
            op.Companies.Add(company);
            foreach (var raid in _state.Operations.Where(o => o.Kind == OperationKind.Raid && o.Company == company && o.Phase < OperationPhase.Done).ToList())
                _runner.Advance(raid, OperationPhase.Done, "the group is needed at home");
            if (Strong(op.Companies) >= need) break;
        }
    }

    public void Tick(Operation op)
    {
        var units = Squads.Present(op.Companies.SelectMany(_squads.Free)).Where(u => _squads.Armed(u)).ToList();
        var ids = units.Select(u => u.Id).ToList();
        if (op.Phase == OperationPhase.Withdraw)
        {
            if (ids.Count > 0) _orders.Move(ids, _squads.Post(0));
            _runner.Advance(op, OperationPhase.Done, "back to waiting");
            return;
        }
        var home = _view.BaseNear(_view.Home)?.Center ?? _view.Home;
        var assets = Assets();
        if (_view.SecondsSince(op.SeenAt) > Rules.QuietSeconds) { CallOff(op, "nothing seen there for a while"); return; }
        if (assets.Count > 0 && assets.Min(a => Vector2.Distance(a, op.Target)) > Rules.Chase) { CallOff(op, "won't chase any farther"); return; }
        if (ids.Count == 0) return;

        bool enough = _strength.Of(units) >= op.Enemy * Rules.Odds;
        if (op.Phase == OperationPhase.Gather)
        {
            if (enough) _runner.Advance(op, OperationPhase.Approach, $"{op.Companies.Count} group(s) go to meet them");
            // Too weak to go out: they fight together at the headquarters, when it comes to them.
            else if (Vector2.Distance(home, op.Target) <= Rules.LastStand) _runner.Advance(op, OperationPhase.Strike, "they are at the headquarters");
            else
            {
                var post = _squads.Post(0);
                if (units.All(u => u.Mode != UnitMode.Moving) && Vector2.Distance(Squads.Centre(units), post) > Rules.Reorder)
                {
                    _log.Again("Not strong enough for them: gathers at the headquarters", post);
                    _orders.AttackMove(ids, post, Formation.Line, op.Target - post);
                }
                return;
            }
        }
        // Its jammers come up close behind them.
        var centre = Squads.Centre(units);
        var back = home - op.Target;
        if (back.LengthSquared() > 1)
            _electronic.Follow(op.Companies.SelectMany(_squads.Free), _squads.Inside(centre + Vector2.Normalize(back) * _view.Rules.Electronic.BehindMeters));
        // What jams them is shot at first.
        if (_electronic.Culprit(units) is { } culprit)
        {
            if (op.Unit != culprit.Id || _view.SecondsSince(op.OrderedAt) > 10 && units.Any(u => u.Mode != UnitMode.Moving && !u.Engaged))
            {
                op.Unit = culprit.Id;
                op.OrderedAt = _view.Tick;
                _log.Again("Goes for the jammer that cuts it off", culprit.Pos);
                _orders.Attack(ids, culprit.Id);
            }
            return;
        }
        // Ordered again only when they have moved, or some of its own have stopped short.
        bool moved = op.OrderedAt == 0 || Vector2.Distance(op.Staging, op.Target) > Rules.Reorder;
        bool idle = units.Any(u => u.Mode != UnitMode.Moving && !u.Engaged && Vector2.Distance(u.Pos, op.Target) > Rules.Together);
        if (moved || idle && _view.SecondsSince(op.OrderedAt) > 5)
        {
            op.Staging = op.Target;
            op.OrderedAt = _view.Tick;
            _orders.AttackMove(ids, op.Target, Formation.Line);
        }
        if (op.Phase == OperationPhase.Approach && Vector2.Distance(Squads.Centre(units), op.Target) < Rules.Same)
            _runner.Advance(op, OperationPhase.Strike, "in among them");
    }

    void CallOff(Operation op, string why) => _runner.Advance(op, OperationPhase.Withdraw, why);

    void HoldTrucks(List<Threat> threats)
    {
        foreach (var route in _view.OwnRoutes.ToList())
        {
            if (route.Company > 0 || route.Escorted) continue;
            var cells = _view.RouteCells(route);
            bool threatened = cells != null && threats.Exists(t => cells.Any(c => Vector2.Distance(_view.Center(c), t.At) <= Rules.RoadReach));
            _logistics.Hold(route, threatened);
        }
    }
}
