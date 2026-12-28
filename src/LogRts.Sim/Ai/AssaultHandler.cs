using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>What an assault would go for, with which groups, and why.</summary>
public sealed record AssaultPlan(Target Target, List<int> Companies, float Strength, float Need, string Why);

/// <summary>
/// Assaults (AI_OPPONENT.md, sections 9 to 11). The planner picks a target the main force is strong enough for and
/// carries the ammunition to destroy, and a way there round danger and round what failed before. The force gathers
/// and fills up at a base, behind a forward depot if the target is far; goes from waypoint to waypoint with the
/// slowest setting the pace; looks again before it goes in; fights the defenders first, then what supplies the place,
/// then the rest, with its command post and launchers behind the line; and sends whoever runs low back to the supply
/// trucks. It withdraws when it is losing, goes on after a win only with the supply and strength for the next, and
/// never leaves anyone stranded.
/// </summary>
public sealed class AssaultHandler : IOperationHandler
{
    readonly CommanderState _state;
    readonly SideView _view;
    readonly Orders _orders;
    readonly CommanderLog _log;
    readonly Squads _squads;
    readonly Strength _strength;
    readonly Targets _targets;
    readonly Staging _staging;
    readonly DangerMap _danger;
    readonly Quartermaster _quartermaster;
    readonly Scouts _scouts;
    readonly FeintHandler _feints;
    readonly Crossings _crossings;
    readonly OperationRunner _runner;
    readonly Repairs _repairs;
    readonly ElectronicWarfare _electronic;

    /// <summary>What an assault is waiting for while its feint goes ahead of it.</summary>
    const string FeintWaiting = "its feint goes ahead of it";

    public AssaultHandler(CommanderState state, SideView view, Orders orders, CommanderLog log, Squads squads, Strength strength, Targets targets,
        Staging staging, DangerMap danger, Quartermaster quartermaster, Scouts scouts, FeintHandler feints, OperationRunner runner, Repairs repairs, ElectronicWarfare electronic, Crossings crossings)
    {
        _electronic = electronic;
        _repairs = repairs;
        _feints = feints;
        _state = state;
        _view = view;
        _orders = orders;
        _log = log;
        _squads = squads;
        _strength = strength;
        _targets = targets;
        _staging = staging;
        _danger = danger;
        _quartermaster = quartermaster;
        _scouts = scouts;
        _crossings = crossings;
        _runner = runner;
    }

    AiRules.AssaultRules Rules => _view.Rules.Assaults;
    public OperationKind Kind => OperationKind.Assault;
    Mission Mission => _view.Mission;
    /// <summary>In the final push nothing but the headquarters will do (AI_OPPONENT.md, section 11, pacing), except to a raider.</summary>
    bool OnlyHeadquarters => _view.Pushing && !Mission.Raids;

    // ---- Who ----

    bool Launcher(int type) => _view.OwnStats.Units[type].DroneCapacity > 0;
    bool Post(int type) => _view.OwnStats.Units[type].Network > 0 && !_squads.Armed(type);
    /// <summary>Those that go: the armed, the command post, the maintenance vehicle, engineers it was given for a crossing, and jammers and detectors. Tankers and supply trucks run the supply line.</summary>
    bool Goes(in Unit u) => _squads.Armed(u) || Post(u.Type) || _repairs.Mends(u.Type) && !u.Resupplying || _crossings.Engineer(u) || _electronic.Uses(u);
    /// <summary>The line: armed vehicles that shoot, launchers and the command post apart.</summary>
    bool Front(in Unit u) => _squads.Armed(u) && !Launcher(u.Type);

    bool Busy(int company) => _state.Operations.Exists(o => o.Kind != OperationKind.Scout && o.Phase < OperationPhase.Done && (o.Company == company || o.Companies.Contains(company)));

    /// <summary>Main force groups with nothing to do and not held for repairs, the strongest first.</summary>
    List<(int Company, float Strength)> Available()
    {
        var groups = new List<(int, float)>();
        foreach (var group in _view.Mission.Groups.Where(g => g.Purpose == "main"))
        {
            if (Busy(group.Company) || _repairs.Held(group.Company) && !Mission.AllIn) continue;
            var fighting = _squads.Free(group.Company).Where(u => Front(u) || Launcher(u.Type)).ToList();
            if (fighting.Count > 0) groups.Add((group.Company, _strength.Of(fighting)));
        }
        return groups.OrderByDescending(g => g.Item2).ThenBy(g => g.Item1).ToList();
    }

    /// <summary>What the last target turned out to hold: the next assault needs more than that. An attacker with a goal counts their whole army, which will be there to meet it.</summary>
    float LastHeld() => MathF.Max(_state.Assaults.LastOrDefault(a => a.Outcome != AssaultOutcome.NotReady)?.Held ?? 0, Mission.Role.CountsArmy ? _state.EnemyMost : 0);

    float Need(Target target, float last) => Mission.ToTheEnd ? 0 : Mission.AllIn ? target.Defense * Mission.Odds : MathF.Max(MathF.Max(target.Defense, last) * Mission.Odds, Rules.Fewest);

    Vector2 From() => _view.BaseNear(_view.Home)?.Center ?? _view.Home;

    // ---- Choosing ----

    /// <summary>
    /// The best target the free main force is strong enough for and carries the ammunition to destroy, and the groups
    /// that would go: the strongest first, as many as it takes. Null, with what is short, if there is none.
    /// </summary>
    public AssaultPlan? Plan(out string shortfall)
    {
        var groups = Available();
        float all = groups.Sum(g => g.Strength);
        shortfall = "";
        if (groups.Count == 0) { shortfall = _state.Mending.Exists(m => !m.Over) ? "the main force is being repaired" : "no main force group is free"; return null; }
        float last = LastHeld();
        foreach (var target in _targets.All(From()))
        {
            if (OnlyHeadquarters && !target.Headquarters) continue;
            float need = Need(target, last);
            if (need > all)
            {
                if (shortfall == "") shortfall = $"{target.What} needs strength {need:0} and the main force has {all:0}";
                continue;
            }
            var chosen = new List<int>();
            float strength = 0;
            foreach (var (company, s) in groups)
            {
                if (strength >= need && !Mission.Role.Everyone) break;
                chosen.Add(company);
                strength += s;
            }
            // More groups carry more ammunition: as many as it takes for the target and those guarding it.
            float takes = _staging.Takes(target, _targets.Defenders(target.At));
            float Damage() => _staging.Damage(chosen.SelectMany(_squads.Members).ToList());
            foreach (var (company, s) in groups)
            {
                if (chosen.Contains(company) || Damage() >= takes) continue;
                chosen.Add(company);
                strength += s;
            }
            if (Damage() < takes && !Mission.AllIn)
            {
                if (shortfall == "") shortfall = $"{target.What} takes {takes:0} damage and the main force carries {Damage():0}";
                continue;
            }
            string seen = target.Looked ? "" : ", not looked at lately";
            return new AssaultPlan(target, chosen, strength, need,
                $"{target.What}: defense {target.Defense:0}{seen}; needs {need:0}, goes with {strength:0} in group(s) {string.Join(", ", chosen)}");
        }
        if (shortfall == "") shortfall = OnlyHeadquarters ? "it doesn't know where their headquarters is" : "it knows of nothing of theirs to attack";
        return null;
    }

    public void Start(AssaultPlan plan)
    {
        var target = plan.Target;
        // The base nearest the target that can fill the force; failing that the headquarters, which makes what it needs.
        var force = plan.Companies.SelectMany(_squads.Members).Where(u => Goes(u)).ToList();
        var hub = _view.Bases.Where(b => _staging.Fills(b, force)).MinBy(b => Vector2.DistanceSquared(b.Center, target.At))
            ?? _view.BaseNear(_view.Home) ?? _view.Bases.MinBy(b => Vector2.DistanceSquared(b.Center, target.At))!;
        var op = new Operation
        {
            Kind = OperationKind.Assault, Company = plan.Companies[0], Companies = plan.Companies.ToList(), Target = target.At, TargetBuilding = target.Building,
            Need = plan.Need, Base = hub.Id, Why = plan.Why, What = target.What,
        };
        op.Staging = Gathering(hub, target.At);
        var way = Route(op, op.Staging, out var reached);
        // Far off: a depot on the way first, to fill up at and fall back on.
        if (!op.NoWay && Staging.Length(way) > Rules.ForwardMeters && Mission.Role.Forward)
        {
            op.DepotSite = _staging.ForwardSite(way, target.At, _strength.Of(force), reached);
            // With water still to be bridged there may be no place short of it: it goes from home.
            if (op.DepotSite == null && op.Pontoon == null) op.Waiting = "no place for a forward operating base";
        }
        if (!target.Looked) _scouts.Request(target.At, "to look before an assault");
        _runner.Start(op);
        if (op.DepotSite is { } site) _log.Write($"Assault {op.Id} needs a forward operating base first: the way is {Staging.Length(way):0} m", site);
        Order(op, () => _orders.Move(Ids(Squads.Present(Gathering(op))), op.Staging));
    }

    /// <summary>Where a force gathers at a base: inside its reach, so that everyone fills up, on the side toward the target.</summary>
    Vector2 Gathering(Building hub, Vector2 target)
    {
        var toward = target - hub.Center;
        toward = toward.LengthSquared() < 1 ? new Vector2(0, 1) : Vector2.Normalize(toward);
        return _squads.OffRoad(hub.Center + toward * _view.StatsOf(hub).HubRadius * 0.5f);
    }

    /// <summary>
    /// The way from a place to the target round danger and round the ways that failed before, as waypoints: one every
    /// so many meters, and the last a look-out short of the target. Returns the whole way, for a forward depot site,
    /// and what of it can be reached before any pontoon bridge is laid. Where one is needed, it stops at the bank and draws up again on the other side.
    /// </summary>
    List<Vector2> Route(Operation op, Vector2 from) => Route(op, from, out _);

    List<Vector2> Route(Operation op, Vector2 from, out Func<Vector2, bool>? reached)
    {
        var failed = _state.Assaults.Where(a => a.Outcome is AssaultOutcome.Failed or AssaultOutcome.CalledOff && a.Way.Count > 1).Select(a => a.Way).ToList();
        float Cost(Vector2 p) => _danger.Cost(p) + (failed.Exists(w => Near(w, p, Rules.FailedWayMeters)) ? Rules.FailedWayCost : 0);
        var plan = _crossings.Plan(from, op.Target, Cost, _crossings.Could(op));
        reached = plan?.Reached;
        op.NoWay = plan == null && _view.Decks.Any(d => d.Down);
        var way = plan?.Points ?? new List<Vector2> { from, op.Target };
        op.Over = plan == null ? new() : _crossings.Over(way);
        op.Pontoon = plan is { Bank: >= 0 } ? new PontoonPlan { From = plan.From, To = plan.To, AskedAt = op.Pontoon?.AskedAt ?? 0 } : null;
        op.Waypoints.Clear();
        op.NextWaypoint = 0;
        int look = way.Count - 1;
        while (look > 0 && Vector2.Distance(way[look], op.Target) < Rules.LookMeters) look--;
        int hold = -1, beyond = -1;
        if (op.Pontoon != null)
        {
            var banks = (Near: way[plan!.Bank], Far: way[plan.Bank + 1]);
            hold = plan.Bank;
            while (hold > 0 && Vector2.Distance(way[hold], banks.Near) < _view.Rules.Crossings.BankMeters) hold--;
            beyond = plan.Bank + 1;
            while (beyond < way.Count - 1 && Vector2.Distance(way[beyond], banks.Far) < _view.Rules.Crossings.BeyondMeters) beyond++;
            look = Math.Max(look, beyond);
        }
        float walked = 0;
        for (int i = 0; i < look; i++)
        {
            if (i == hold || i == beyond)
            {
                op.Waypoints.Add(way[i]);
                if (i == hold) op.Pontoon!.Waypoint = op.Waypoints.Count - 1;
                walked = 0;
                continue;
            }
            if (i == 0 || i > hold && i < beyond) continue;
            walked += Vector2.Distance(way[i - 1], way[i]);
            if (walked < Rules.WaypointMeters) continue;
            op.Waypoints.Add(way[i]);
            walked = 0;
        }
        if (op.Waypoints.Count == 0 || op.Pontoon?.Waypoint == op.Waypoints.Count - 1 || Vector2.Distance(op.Waypoints[^1], way[look]) > Rules.Reached) op.Waypoints.Add(way[look]);
        return way;
    }

    static bool Near(List<Vector2> way, Vector2 p, float meters)
    {
        for (int i = 1; i < way.Count; i++)
        {
            var a = way[i - 1];
            var ab = way[i] - a;
            float t = ab.LengthSquared() < 1e-3f ? 0 : Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0, 1);
            if (Vector2.DistanceSquared(a + ab * t, p) <= meters * meters) return true;
        }
        return false;
    }

    // ---- Orders ----

    static List<int> Ids(IEnumerable<Unit> units) => units.Select(u => u.Id).ToList();

    void Order(Operation op, Func<string?> give)
    {
        op.OrderedAt = _view.Tick;
        give();
    }

    /// <summary>Those of its groups that would go, before it sets out.</summary>
    List<Unit> Gathering(Operation op) => op.Companies.SelectMany(_squads.Free).Where(u => Goes(u)).ToList();

    /// <summary>Those that set out and are still with it.</summary>
    List<Unit> Going(Operation op) => _squads.Living(op.Units).Where(u => op.Companies.Contains(u.Company)).ToList();

    /// <summary>A point so far back from the front, toward where it came from.</summary>
    Vector2 Behind(Operation op, Vector2 front, float? meters = null)
    {
        var back = op.NextWaypoint > 0 ? op.Waypoints[Math.Min(op.NextWaypoint, op.Waypoints.Count) - 1] : op.Staging;
        if (Vector2.DistanceSquared(back, front) < 100) back = op.Staging;
        var dir = back - front;
        dir = dir.LengthSquared() < 1 ? Vector2.Normalize(op.Staging - op.Target + new Vector2(0.01f, 0)) : Vector2.Normalize(dir);
        return _squads.Inside(front + dir * (meters ?? Rules.BehindMeters));
    }

    /// <summary>On to the next waypoint, everyone: whoever is fetching something would be left behind with nobody to fetch it from.</summary>
    void OrderOn(Operation op, List<Unit> going)
    {
        var to = op.Waypoints[op.NextWaypoint];
        var front = going.Where(u => Front(u)).ToList();
        var support = going.Where(u => !Front(u)).ToList();
        Order(op, () => _orders.AttackMove(Ids(front), to, Formation.Wedge));
        if (support.Count > 0) _orders.Move(Ids(support), Behind(op, to));
    }

    // ---- Each second ----

    public void Tick(Operation op)
    {
        // Base defense may have taken some of its groups home.
        var defending = _state.Operations.Where(o => o.Kind == OperationKind.Defend).SelectMany(o => o.Companies).ToHashSet();
        if (op.Companies.RemoveAll(defending.Contains) > 0 && op.Companies.Count > 0) op.Company = op.Companies[0];
        if (op.Companies.Count == 0)
        {
            Note(op, AssaultOutcome.NotReady);
            _runner.Advance(op, OperationPhase.Done, "its groups are needed at home");
            return;
        }
        if (op.TargetBuilding == 0 && op.Phase < OperationPhase.Withdraw && Seek(op)) return;
        switch (op.Phase)
        {
            case OperationPhase.Gather: Gather(op); break;
            case OperationPhase.Approach: Approach(op); break;
            case OperationPhase.Strike: Strike(op); break;
            case OperationPhase.Withdraw: Withdraw(op); break;
        }
    }

    /// <summary>Turns back whatever hasn't gone far: base defense needs everyone.</summary>
    public void CallHome(Operation op)
    {
        if (op.Phase == OperationPhase.Gather)
        {
            // Still filling up at one of its bases, not yet moved up to a forward depot, it is home already: base
            // defense takes the groups it needs, and those it leaves stay ready.
            if (!MovedUp(op)) return;
            Note(op, AssaultOutcome.NotReady);
            _runner.Advance(op, OperationPhase.Done, "everyone is needed at home");
        }
        else if (op.Phase == OperationPhase.Approach) BeginWithdraw(op, Going(op), "everyone is needed at home", AssaultOutcome.NotReady);
    }

    // ---- Gather: fill up at a base, behind a forward depot if it is far ----

    bool Headquarters(Operation op) => op.TargetBuilding == 0 && Mission.Attacks || _view.ReactedBuildings.Any(b => b.Id == op.TargetBuilding && _view.Data.Buildings[b.Type].Id == "headquarters");

    void Gather(Operation op)
    {
        var going = Gathering(op);
        float seconds = _view.SecondsSince(op.PhaseSince);
        if (going.Count == 0)
        {
            Note(op, AssaultOutcome.NotReady);
            _runner.Advance(op, OperationPhase.Done, "nobody is left to go");
            return;
        }
        if (_crossings.Cut(op) && !op.FollowUp)
        {
            Route(op, op.Staging);
            if (!op.NoWay) _log.Write($"Assault {op.Id}: a bridge on its way has fallen; it will take another", op.Staging);
        }
        if (op.FollowUp)
        {
            op.Units = Ids(going.Where(u => op.Units.Contains(u.Id)));
            _runner.Advance(op, OperationPhase.Approach, $"{op.Units.Count} go on");
            OrderOn(op, Going(op));
            return;
        }
        if (op.NoWay)
        {
            Note(op, AssaultOutcome.NotReady);
            _runner.Advance(op, OperationPhase.Done, "it knows of no way over the water");
            return;
        }
        float limit = op.DepotSite != null ? Rules.DepotSeconds : Rules.ReadySeconds;
        if (seconds > limit && op.Waiting != FeintWaiting || op.Waiting is "no place for a forward operating base" or "the forward operating base couldn't be begun")
        {
            if (op.Waiting == "the forward operating base couldn't be begun" && op.DepotSite is { } failed) _staging.Failed(failed);
            Note(op, AssaultOutcome.NotReady);
            _runner.Advance(op, OperationPhase.Done, $"never got ready: {op.Waiting}");
            return;
        }
        // Far off: it fills up at home while the forward depot goes up, then guards it from just outside its reach
        // while the convoys stock it, and moves up only then.
        Building? forward = null;
        if (op.DepotSite is { } site)
        {
            if (ForwardDepot(op, site, going) is not { } depot) return;
            if (op.Base != depot.Id) forward = depot;
            if (forward != null && Guards(op, forward))
            {
                MoveUp(op, forward, going);
                return;
            }
        }

        // Water on its way that has to be bridged: it takes engineers, or if none can be had another way.
        if (_crossings.Engineers(op) is { } engineer)
        {
            op.Waiting = engineer;
            if (op.NoEngineers) Route(op, op.Staging);
            Regather(op, going);
            return;
        }

        // Those at repairs come back whole: a short wait for them is worth it, and then it goes without them.
        int away = going.Count(u => Squads.Away(u));
        if (away > 0 && seconds < _view.Rules.Repairs.GatherSeconds)
        {
            op.Waiting = $"{away} are being repaired or filling up";
            Regather(op, going);
            return;
        }
        going = Squads.Present(going);
        bool headquarters = Headquarters(op);
        _staging.Fetch(op, headquarters);
        float near = Rules.GatherMeters * Mission.Room(going.Count);
        float there = Squads.Gathered(going, op.Staging, near);
        if (there < Rules.GatherShare && !(seconds >= Rules.GatherSeconds && there >= Rules.LateShare))
        {
            op.Waiting = $"{there:P0} have gathered";
            Regather(op, going);
            return;
        }
        // Stragglers stay behind for the next one.
        var ready = going.Where(u => Vector2.Distance(u.Pos, op.Staging) <= near).ToList();
        // A side with little time goes with what it has once it has waited long enough.
        if (ready.Count == 0) { Regather(op, going); return; }
        if (op.Pontoon != null && !ready.Exists(u => _crossings.Engineer(u)))
        {
            op.Waiting = "its engineers to come up";
            Regather(op, going);
            return;
        }
        bool goes = Mission.AllIn || Mission.Role.ReadySeconds > 0 && seconds >= Mission.Role.ReadySeconds;
        if (!goes && _staging.Lacks(op, ready, headquarters) is { } lack)
        {
            if (op.Waiting != lack) _log.Again($"Assault {op.Id} waits: {lack}", op.Staging);
            op.Waiting = lack;
            Regather(op, going);
            return;
        }
        if (forward != null)
        {
            GoGuard(op, forward, going);
            return;
        }
        var target = _targets.All(op.Staging).Find(t => t.Building == op.TargetBuilding);
        if (!goes && target != null && _staging.Damage(ready.Concat(op.Companies.SelectMany(_squads.Members).Where(u => u.Route != 0)).ToList())
                < _staging.Takes(target, _targets.Defenders(target.At)))
        {
            _staging.WantsMoreAmmunition(op);
            op.Waiting = "it carries too little ammunition for the target";
            return;
        }
        // Its feint goes first, and it goes when the feint has been out for its lead: never longer than that.
        if (op.Partner != 0 && _feints.Holds(op))
        {
            if (op.Waiting != FeintWaiting) _log.Write($"Assault {op.Id} waits for its feint to get ahead", op.Staging);
            op.Waiting = FeintWaiting;
            Regather(op, going);
            return;
        }
        op.Waiting = "";
        // The clock it kept while waiting for its depot to be begun isn't the one it keeps on the way.
        op.WaitSince = 0;
        op.Units = Ids(ready);
        op.SetOut = ready.Count;
        op.StrengthAtStart = _strength.Of(ready);
        _state.AssaultAt = _view.Tick;
        _runner.Advance(op, OperationPhase.Approach, $"{ready.Count} set out with strength {op.StrengthAtStart:0}");
        OrderOn(op, ready);
    }

    void Regather(Operation op, List<Unit> going)
    {
        var away = going.Where(u => Vector2.Distance(u.Pos, op.Staging) > Rules.GatherMeters && u.Mode != UnitMode.Moving && !u.Resupplying && !Squads.Away(u)).ToList();
        if (away.Count > 0 && _view.SecondsSince(op.OrderedAt) > 10) Order(op, () => _orders.Move(Ids(away), op.Staging));
    }

    /// <summary>Whether it has moved up to the forward depot it draws on.</summary>
    bool MovedUp(Operation op) => op.DepotSite is { } site && _view.Bases.FirstOrDefault(b => b.Id == op.Base) is { } hub
        && Vector2.Distance(hub.Center, site) <= _view.StatsOf(hub).HubRadius * 2;

    /// <summary>The strength of the forces getting ready to fill up at a forward depot to stand at this site.</summary>
    public float Guarding(Vector2 site) => _state.Operations.Where(o => o.Kind == OperationKind.Assault && o.Phase == OperationPhase.Gather && o.DepotSite == site)
        .Sum(o => _strength.Of(Gathering(o)));

    /// <summary>
    /// The forward depot once it stands, or null while it is still to be begun or built. Until it stands the force
    /// waits at home; if it can't be begun, the assault doesn't go.
    /// </summary>
    Building? ForwardDepot(Operation op, Vector2 site, List<Unit> going)
    {
        int type = _view.Data.Building("depot");
        float near = _view.OwnStats.Buildings[type].HubRadius * 2;
        if (_view.Bases.FirstOrDefault(b => b.Type == type && Vector2.Distance(b.Center, site) <= near) is { } depot) return depot;
        // Once begun, it is the engineers' and the convoys' business until it stands.
        bool begun = _view.OwnBuildings.Any(b => b.Type == type && Vector2.Distance(b.Center, site) <= near);
        if (!begun)
        {
            if (op.WaitSince == 0) op.WaitSince = _view.Tick;
            if (_view.SecondsSince(op.WaitSince) > Rules.DepotBeginSeconds) { op.Waiting = "the forward operating base couldn't be begun"; return null; }
            if (!_state.Wants.Exists(w => w.Kind == WantKind.Depot && w.Near == site))
                _quartermaster.Ask(new Want { Kind = WantKind.Depot, Type = type, Near = site, Reason = $"a forward operating base for assault {op.Id}" }, first: true);
            op.Waiting = "the forward operating base to be begun";
        }
        else
        {
            op.WaitSince = 0;
            op.Waiting = "the forward operating base to be built";
        }
        Regather(op, going);
        return null;
    }

    /// <summary>Where a force waits by its forward depot while that is stocked: so far out from it toward home that it
    /// guards it without filling up from it.</summary>
    Vector2 GuardPoint(Building depot)
    {
        var back = (_view.BaseNear(_view.Home)?.Center ?? _view.Home) - depot.Center;
        back = back.LengthSquared() < 1 ? new Vector2(0, 1) : Vector2.Normalize(back);
        return _squads.OffRoad(depot.Center + back * _view.StatsOf(depot).HubRadius * Rules.DepotGuardRadii);
    }

    /// <summary>Whether it has gone out to guard its forward depot.</summary>
    bool Guards(Operation op, Building depot) =>
        Vector2.Distance(op.Staging, depot.Center) <= _view.StatsOf(depot).HubRadius * Rules.DepotGuardRadii * 2;

    /// <summary>Filled up at home, with its tankers and supply trucks loaded, it goes out to guard its forward depot.</summary>
    void GoGuard(Operation op, Building depot, List<Unit> going)
    {
        if (_staging.Loaded(op.Companies) is { } loading)
        {
            op.Waiting = loading;
            Regather(op, going);
            return;
        }
        op.Staging = GuardPoint(depot);
        op.Waiting = "on its way to guard the forward operating base";
        _log.Write($"Assault {op.Id} is filled up; it guards the forward operating base while that is stocked", op.Staging);
        // In a line toward where the enemy would come from.
        var shape = going.Count <= _view.Rules.Orders.LongestLine ? Formation.Line : Formation.Block;
        Order(op, () => _orders.Move(Ids(going), op.Staging, shape, op.Target - op.Staging));
    }

    /// <summary>
    /// From beside it, it moves up to the forward depot once that has a road home and holds what the force will take
    /// there and its reserve. Taking it from a depot half stocked would empty it, and the convoys can't refill it while
    /// the force sits there.
    /// </summary>
    void MoveUp(Operation op, Building depot, List<Unit> going)
    {
        var home = _view.BaseNear(_view.Home);
        string? wait = home != null && !_view.RoadConnected(home, depot) ? "a road to the forward operating base"
            : _staging.Stocked(depot, op.Companies.SelectMany(_squads.Members));
        if (wait != null)
        {
            if (op.Waiting != wait) _log.Again($"Assault {op.Id} waits: {wait}", depot.Center);
            op.Waiting = wait;
            Regather(op, going);
            return;
        }
        op.Base = depot.Id;
        op.Staging = Gathering(depot, op.Target);
        Route(op, op.Staging);
        _log.Write($"Assault {op.Id}: the forward operating base is stocked; it moves up and gathers there", depot.Center);
        Order(op, () => _orders.Move(Ids(going), op.Staging));
    }

    // ---- Approach: together, waypoint by waypoint ----

    void Approach(Operation op)
    {
        var going = Going(op);
        var front = going.Where(u => Front(u)).ToList();
        if (front.Count == 0) { Lost(op); return; }
        if (Reason(op, front, out bool outmatched) is { } why)
        {
            // On the last leg, a defense grown too strong is for the look to weigh, unless it is already shooting.
            if (!outmatched || op.NextWaypoint < op.Waypoints.Count - 1) { BeginWithdraw(op, going, why, AssaultOutcome.Failed); return; }
            if (front.Any(u => u.Engaged)) { BeginWithdraw(op, going, $"called off under fire: {why}", AssaultOutcome.CalledOff); return; }
        }
        // Waiting at the look-out for more groups to come up.
        if (op.WaitSince > 0) { WaitForMore(op, going); return; }

        if (op.NoWay) { BeginWithdraw(op, going, "it knows of no way over the water", AssaultOutcome.NotReady); return; }
        if (_crossings.Cut(op))
        {
            _crossings.Sunk(op);
            Reroute(op, going, "a bridge on its way has fallen");
            return;
        }

        var to = op.Waypoints[op.NextWaypoint];
        var present = Squads.Present(front);
        float room = Mission.Room(present.Count), reached = Rules.Reached * room;
        bool there = Squads.Gathered(present, to, reached) >= Rules.Arrived;
        bool late = _view.SecondsSince(op.OrderedAt) > Rules.WaypointSeconds && Squads.Gathered(present, to, reached * 2) >= 0.5f;
        bool halted = present.All(u => u.Mode != UnitMode.Moving && !u.Engaged) && _view.SecondsSince(op.OrderedAt) > 15;
        // A large force that has come to a stop around the place is there: ordering it on again would only start the wait anew.
        bool stands = halted && present.Count > 0 && Mission.Role.CrowdFrom > 0 && Squads.Gathered(present, to, reached * 2) >= 0.5f;
        if (op.Pontoon is { } pontoon && op.NextWaypoint == pontoon.Waypoint && (pontoon.Since > 0 || there || late || stands))
        {
            switch (_crossings.Lay(op))
            {
                case Crossings.Work.Stands:
                    op.NextWaypoint++;
                    OrderOn(op, going);
                    break;
                case Crossings.Work.Failed:
                    Reroute(op, going, "it couldn't cross there");
                    break;
            }
            return;
        }
        if (there || late || stands)
        {
            if (op.NextWaypoint < op.Waypoints.Count - 1)
            {
                op.NextWaypoint++;
                OrderOn(op, going);
            }
            // An attacker with a goal doesn't stand there under fire until a scout has been, and a raider has no time for it at all.
            else if (Mission.ToTheEnd || Mission.Raids || Mission.Attacks && front.Any(u => u.Engaged) || LookedAgain(op)) Look(op, going);
        }
        // It ended up short of the place because there is no way on: a bridge must be down, and it goes to see which.
        else if (halted && op.Over.Count > 0 && _view.NoWay(Ids(present), to)) LookAtBridge(op, present);
        else if (halted) OrderOn(op, Squads.Present(going));
    }

    void LookAtBridge(Operation op, List<Unit> present)
    {
        var centre = Squads.Centre(present);
        var bridge = op.Over.Select(_view.Center).MinBy(c => Vector2.DistanceSquared(c, centre));
        _log.Again($"Assault {op.Id}: there is no way on; it goes to look at the bridge", bridge);
        Order(op, () => _orders.AttackMove(Ids(present), bridge, Formation.Column));
    }

    /// <summary>Another way to the target from where it is, by the bridges it now knows to stand.</summary>
    void Reroute(Operation op, List<Unit> going, string why)
    {
        op.Staging = Squads.Centre(going.Where(u => Front(u)).ToList());
        Route(op, op.Staging);
        if (op.NoWay) { BeginWithdraw(op, going, $"{why}, and it knows of no other way", AssaultOutcome.NotReady); return; }
        _log.Write($"Assault {op.Id}: {why}; it takes another way{(op.Pontoon != null ? ", over a pontoon bridge" : "")}", op.Staging);
        OrderOn(op, going);
    }

    /// <summary>
    /// Whether it has had a fresh look at the target from the look-out: it sees the place itself, or it asked its
    /// scouts and one has been there since. It goes on what it knows if none comes in time.
    /// </summary>
    bool LookedAgain(Operation op)
    {
        if (_view.InSight(_view.CellAt(op.Target))) return true;
        if (op.LookAsked == 0)
        {
            op.LookAsked = _view.Tick;
            _scouts.Urgent(op.Target, "to look before a strike");
            _log.Write($"Assault {op.Id} waits at the look-out for a scout to look", op.Target);
        }
        return _scouts.HasLooked(op.Target) || _view.SecondsSince(op.LookAsked) > Rules.LookWaitSeconds;
    }

    /// <summary>At the look-out: goes in if it is still strong enough; otherwise waits for more, turns elsewhere, or calls it off.</summary>
    void Look(Operation op, List<Unit> going)
    {
        var front = going.Where(u => Front(u)).ToList();
        bool hq = Headquarters(op);
        float defense = _targets.Defense(op.Target, hq, out _);
        float own = _strength.Of(going);
        op.Held = MathF.Max(op.Held, defense);
        if (defense * Mission.Odds <= own || Mission.ToTheEnd)
        {
            _runner.Advance(op, OperationPhase.Strike, $"goes in: strength {own:0} against a defense of {defense:0}");
            return;
        }
        // More of the main force, if that would be enough.
        var more = Available();
        if (more.Sum(g => g.Strength) + own >= defense * Mission.Odds)
        {
            foreach (var (company, s) in more)
            {
                if (own >= defense * Mission.Odds) break;
                op.Companies.Add(company);
                own += s;
                Order(op, () => _orders.AttackMove(Ids(_squads.Free(company).Where(u => Goes(u))), op.Waypoints[^1], Formation.Column));
            }
            op.WaitSince = _view.Tick;
            _log.Write($"Assault {op.Id} waits at the look-out: the defense is now {defense:0}, and more groups come up", op.Waypoints[^1]);
            return;
        }
        // Something else in reach that it is strong enough for.
        float last = LastHeld();
        var centre = Squads.Centre(front);
        if (_targets.All(centre).Find(t => t.Building != op.TargetBuilding && (!OnlyHeadquarters || t.Headquarters) && Need(t, last) <= own && Vector2.Distance(t.At, centre) < Rules.ForwardMeters
                && _staging.Damage(going) >= _staging.Takes(t, _targets.Defenders(t.At))) is { } other)
        {
            _log.Write($"Assault {op.Id}: the defense there is now {defense:0}, too much for {own:0}; it turns to {other.What}", other.At);
            Note(op, AssaultOutcome.CalledOff, going.Count);
            op.Feinted = "";
            TurnTo(op, other, centre, last);
            OrderOn(op, going);
            return;
        }
        BeginWithdraw(op, going, $"called off: the defense is now {defense:0}, too much for {own:0}", AssaultOutcome.CalledOff);
    }

    void TurnTo(Operation op, Target other, Vector2 from, float last)
    {
        op.What = other.What;
        op.Target = other.At;
        op.TargetBuilding = other.Building;
        op.Need = Need(other, last);
        op.Held = 0;
        op.Noted = false;
        op.LookAsked = 0;
        op.Why = other.What;
        op.Staging = from;
        Route(op, from);
    }

    /// <summary>
    /// An assault that set out for a place, not for a building it knows of: on the headquarters, which it takes for its target
    /// as soon as it has been seen, or a raider's search, which turns to the first base found, looks at the next place
    /// if there is nothing at this one, and goes home when there is nowhere left to look. True if the operation is over or
    /// has new orders.
    /// </summary>
    bool Seek(Operation op)
    {
        if (Mission.Attacks)
        {
            int hq = _view.ReactedBuildings.Where(b => _view.Data.Buildings[b.Type].Id == "headquarters").Select(b => b.Id).FirstOrDefault();
            if (hq != 0) op.TargetBuilding = hq;
            return false;
        }
        if (!Mission.Raids) return false;
        bool gathering = op.Phase == OperationPhase.Gather;
        var going = gathering ? Gathering(op) : Going(op);
        if (going.Count == 0) return false;
        var from = gathering ? op.Staging : Squads.Centre(going);
        float last = LastHeld();
        // Those found come first in the list; without one it holds the places still to be searched, and goes on with the one it is on.
        var best = _targets.All(from).FirstOrDefault();
        bool found = best != null && best.Building != 0, searched = _view.InSight(_view.CellAt(op.Target));
        if (!found && !searched) return false;
        if (best == null)
        {
            if (gathering) { Note(op, AssaultOutcome.NotReady); _runner.Advance(op, OperationPhase.Done, "there is nowhere left to look"); }
            else BeginWithdraw(op, going, "there is nowhere left to look", AssaultOutcome.NotReady);
            return true;
        }
        _log.Write($"Assault {op.Id}: {(found ? "has found" : "nothing there; goes on to look for")} {best.What}", best.At);
        if (op.Phase == OperationPhase.Strike)
        {
            Next(op, going, best, _strength.Of(going), last, "nothing here");
            return true;
        }
        TurnTo(op, best, from, last);
        if (gathering) return false;
        op.WaitSince = 0;
        OrderOn(op, going);
        return true;
    }

    void WaitForMore(Operation op, List<Unit> going)
    {
        var look = op.Waypoints[^1];
        var coming = op.Companies.SelectMany(_squads.Free).Where(u => Goes(u) && !op.Units.Contains(u.Id)).ToList();
        bool arrived = coming.Count == 0 || Squads.Gathered(coming, look, Rules.GatherMeters * 1.5f) >= Rules.GatherShare;
        if (!arrived && _view.SecondsSince(op.WaitSince) < Rules.WaitForMoreSeconds) return;
        op.Units.AddRange(coming.Where(u => Vector2.Distance(u.Pos, look) <= Rules.GatherMeters * 1.5f).Select(u => u.Id));
        op.StrengthAtStart = _strength.Of(Going(op));
        op.WaitSince = 0;
        Look(op, Going(op));
    }

    // ---- Strike ----

    bool TargetGone(Operation op) => op.TargetBuilding != 0 && !_view.ReactedBuildings.Any(b => b.Id == op.TargetBuilding);

    void Strike(Operation op)
    {
        var going = Going(op);
        var front = going.Where(u => Front(u)).ToList();
        if (front.Count == 0) { Lost(op); return; }
        var centre = Squads.Centre(front);
        var foes = _view.Reacted.Where(c => c.Live && _squads.Armed(c.Type)
                && (Vector2.Distance(c.Pos, op.Target) <= Rules.StrikeReach || Vector2.Distance(c.Pos, centre) <= Rules.StrikeReach))
            .OrderBy(c => Vector2.DistanceSquared(c.Pos, centre)).ThenBy(c => c.Id).ToList();
        op.Held = MathF.Max(op.Held, _strength.Of(foes.Where(c => Vector2.Distance(c.Pos, op.Target) <= Rules.DefenseReach)));
        // What jams it is shot at before any of them.
        if (_electronic.Culprit(front) is { } culprit)
        {
            foes.RemoveAll(c => c.Id == culprit.Id);
            foes.Insert(0, culprit);
            if (op.Unit != culprit.Id) _log.Again($"Assault {op.Id}: goes for the jammer that cuts it off", culprit.Pos);
        }
        if (TargetGone(op))
        {
            FollowUp(op, going, front);
            if (op.Phase == OperationPhase.Strike) Support(op, going, centre, foes);
            return;
        }
        if (Reason(op, front, out _) is { } why) { BeginWithdraw(op, going, why, AssaultOutcome.Failed); return; }
        if (_view.SecondsSince(op.PhaseSince) > Rules.StrikeSeconds && !Mission.ToTheEnd) { BeginWithdraw(op, going, "the fight has gone on too long", AssaultOutcome.Failed); return; }

        Rest(op, front, going);
        var fighting = Squads.Present(front).Where(u => !op.Resting.Contains(u.Id)).ToList();
        bool idle = fighting.Any(u => u.Mode != UnitMode.Moving && !u.Engaged && u.Order == UnitOrder.None);
        // Water still between it and the target, and the last bridge is down. It breaks off, and the next assault finds another way over.
        if (op.Over.Count > 0 && fighting.Count > 0 && _view.SecondsSince(op.OrderedAt) > 15 && fighting.All(u => u.Mode != UnitMode.Moving && !u.Engaged)
            && _view.NoWay(Ids(fighting), op.Target))
        {
            if (_crossings.Cut(op)) BeginWithdraw(op, going, "a bridge on its way has fallen, and there is no way on", AssaultOutcome.NotReady);
            else LookAtBridge(op, fighting);
            return;
        }
        if (fighting.Count > 0 && _view.SecondsSince(op.OrderedAt) >= 4)
        {
            // Defenders first, then what supplies the place, then the target and the rest.
            if (foes.Count > 0 && !Mission.OnlyGoal)
            {
                if (op.Unit != foes[0].Id || idle && _view.SecondsSince(op.OrderedAt) >= 10)
                {
                    op.Unit = foes[0].Id;
                    Order(op, () => _orders.Attack(Ids(fighting), foes[0].Id));
                }
            }
            else if (((Mission.OnlyGoal ? Goal(op) : null) ?? Next(op, centre)) is { } building)
            {
                if (op.Unit != building.Id || idle && _view.SecondsSince(op.OrderedAt) >= 10)
                {
                    op.Unit = building.Id;
                    Order(op, () => _orders.Attack(Ids(fighting), building.Id));
                }
            }
            else if (idle && _view.SecondsSince(op.OrderedAt) >= 10)
            {
                op.Unit = 0;
                Order(op, () => _orders.AttackMove(Ids(fighting), op.Target, Formation.Wedge));
            }
        }
        Support(op, going, centre, foes);
    }

    BuildingContact? Goal(Operation op)
    {
        foreach (var b in _view.ReactedBuildings) if (b.Id == op.TargetBuilding) return b;
        return null;
    }

    /// <summary>The building to shoot at next: those that supply the place, then the target, then the nearest.</summary>
    BuildingContact? Next(Operation op, Vector2 centre)
    {
        var near = _view.ReactedBuildings.Where(b => b.Live && Vector2.Distance(b.Center, op.Target) <= Rules.StrikeReach && _view.StatsOf(b).MaxHealth > 0).ToList();
        if (near.Count == 0) return null;
        return near.OrderBy(b => _view.Data.Buildings[b.Type].Hub != null ? 0 : b.Id == op.TargetBuilding ? 1 : 2)
            .ThenBy(b => Vector2.DistanceSquared(b.Center, centre)).ThenBy(b => b.Id).First();
    }

    /// <summary>The command post, the maintenance vehicle and the launchers keep behind the line; the launchers fire at the enemies it sees.</summary>
    void Support(Operation op, List<Unit> going, Vector2 centre, List<Contact> foes)
    {
        var behind = Behind(op, centre);
        _electronic.Follow(going, Behind(op, centre, _view.Rules.Electronic.BehindMeters));
        var support = going.Where(u => !Front(u) && !_electronic.Jammer(u) && u.Salvo == 0 && Vector2.Distance(u.Pos, behind) > Rules.Reached && u.Mode != UnitMode.Moving
            && !u.Evading && !Squads.Away(u) && !u.Resupplying && !_repairs.AtWork(u)).ToList();
        if (support.Count > 0) _orders.Move(Ids(support), behind);
        var launchers = going.Where(u => Launcher(u.Type) && u.Drones >= 1 && u.Salvo == 0).ToList();
        if (launchers.Count == 0 || foes.Count == 0 || _view.SecondsSince(op.SeenAt) < 6) return;
        op.SeenAt = _view.Tick;
        _orders.Strike(Ids(launchers), foes[0].Pos);
    }

    float AmmoShare(in Unit u)
    {
        ref readonly var s = ref _view.StatsOf(u);
        return s.DroneCapacity > 0 ? u.Drones / s.DroneCapacity : s.AmmoCapacity > 0 ? u.Ammo / s.AmmoCapacity : 1;
    }

    /// <summary>The share of ammunition a force has left, each counted by what it is worth in a fight.</summary>
    float AmmoShare(List<Unit> front)
    {
        float worth = front.Sum(u => _strength.Full(u.Type));
        return worth <= 0 ? 0 : front.Sum(u => _strength.Full(u.Type) * AmmoShare(u)) / worth;
    }

    /// <summary>Whoever runs low goes back to the supply trucks, and returns once filled up again.</summary>
    void Rest(Operation op, List<Unit> front, List<Unit> going)
    {
        var mender = _repairs.FieldRepair(going);
        var repairs = _view.Rules.Repairs;
        op.Resting.RemoveAll(id => !front.Exists(u => u.Id == id) || front.Find(u => u.Id == id) is var u && AmmoShare(u) >= Rules.BackShare
            && (mender == null || u.Health >= repairs.BackAbove));
        GoMend(op, front, mender);
        var low = front.Where(u => !op.Resting.Contains(u.Id) && AmmoShare(u) < Rules.RestShare).ToList();
        if (low.Count == 0) return;
        op.Resting.AddRange(low.Select(u => u.Id));
        // To a supply truck that is out with the group, or back behind the line, where the next will come.
        var trucks = op.Companies.SelectMany(_squads.Members).Where(u => u.Route != 0 && _view.Data.Units[u.Type].Tender?.Good == "ammunition" && (u.Mode == UnitMode.Moving || u.Serving)).ToList();
        var centre = Squads.Centre(front);
        var to = trucks.Count > 0 ? trucks.MinBy(u => Vector2.DistanceSquared(u.Pos, centre)).Pos : Behind(op, centre);
        _orders.Move(Ids(low), to);
        _log.Again($"Assault {op.Id}: {low.Count} low on ammunition go back to fill up", to);
    }

    /// <summary>The worst damaged go back to the maintenance vehicle, a few at a time: standing by it out of the fight, they are
    /// repaired without being told, and they return to the line after.</summary>
    void GoMend(Operation op, List<Unit> front, Unit? mender)
    {
        if (mender is not { } by) return;
        var rules = _view.Rules.Repairs;
        int room = Math.Max(1, (int)(front.Count * rules.BackShare)) - front.Count(u => u.Health < rules.BackAbove && (op.Resting.Contains(u.Id) || Squads.Away(u)));
        if (room <= 0) return;
        var bad = front.Where(u => u.Health < rules.BackBelow && !op.Resting.Contains(u.Id) && !Squads.Away(u)).OrderBy(u => u.Health).ThenBy(u => u.Id).Take(room).ToList();
        if (bad.Count == 0) return;
        op.Resting.AddRange(Ids(bad));
        _orders.Move(Ids(bad), by.Pos);
        _log.Again($"Assault {op.Id}: {bad.Count} badly damaged go back to be repaired", by.Pos);
    }

    // ---- Withdrawing, following up ----

    /// <summary>Why it should pull back, or null: the enemy near is too strong, too few are left, or it is out of ammunition with no supply truck.</summary>
    string? Reason(Operation op, List<Unit> front, out bool outmatched)
    {
        outmatched = false;
        if (Mission.ToTheEnd) return null;
        var centre = Squads.Centre(front);
        float own = _strength.Of(front);
        float enemy = _strength.Of(_view.Reacted.Where(c => c.Live && _squads.Armed(c.Type) && Vector2.Distance(c.Pos, centre) <= Rules.StrikeReach));
        outmatched = enemy > 0 && own < enemy * Mission.PullBack;
        if (outmatched) return $"outmatched: strength {own:0} against {enemy:0}";
        if (own < op.StrengthAtStart * Mission.FewLeft) return $"too few are left: strength {own:0} of the {op.StrengthAtStart:0} it set out with";
        float ammo = AmmoShare(front);
        if (ammo < Rules.LowAmmo && !op.Companies.Any(_squads.Supplied)) return "low on ammunition, with no supply truck";
        return null;
    }

    void Lost(Operation op)
    {
        Note(op, op.Won ? AssaultOutcome.Won : AssaultOutcome.Failed, 0);
        _runner.Advance(op, OperationPhase.Done, "nothing of the force is left");
    }

    /// <summary>The goal is gone. It goes on to the next target only if its supply and strength pass for it;
    /// otherwise it holds while its supply line fills it up, or goes back.</summary>
    void FollowUp(Operation op, List<Unit> going, List<Unit> front)
    {
        if (!op.Won)
        {
            op.Won = true;
            op.WaitSince = _view.Tick;
            Note(op, AssaultOutcome.Won, going.Count);
        }
        if (!Mission.AllIn && _repairs.ShouldMend(front, out _, out string mend))
        {
            BeginWithdraw(op, going, $"won, and goes home for repairs: {mend}", AssaultOutcome.Won);
            return;
        }
        var centre = Squads.Centre(front);
        float own = _strength.Of(front), last = LastHeld();
        float ammo = AmmoShare(front);
        bool supplied = op.Companies.Any(_squads.Supplied);
        string why = $"ammunition at {ammo:P0}";
        if (ammo >= Rules.FollowAmmo)
            foreach (var t in _targets.All(centre))
            {
                if (OnlyHeadquarters && !t.Headquarters) continue;
                if (Need(t, last) > own) { why = $"{t.What} needs {Need(t, last):0} and it has {own:0}"; continue; }
                float drive = Vector2.Distance(centre, t.At) * Rules.Detour;
                if (!supplied && !front.All(u => Reaches(u, drive * 2))) { why = $"not the fuel for {t.What}"; continue; }
                if (!Mission.AllIn && _staging.Damage(going) < _staging.Takes(t, _targets.Defenders(t.At))) { why = $"not the ammunition for {t.What}"; continue; }
                Next(op, going, t, own, last);
                return;
            }
        if (supplied && _view.SecondsSince(op.WaitSince) < Rules.HoldSeconds)
        {
            if (op.Waiting == "") _log.Write($"Assault {op.Id} won and holds for its supply: {why}", centre);
            op.Waiting = why;
            return;
        }
        BeginWithdraw(op, going, $"won, and goes back to fill up: {why}", AssaultOutcome.Won);
    }

    void Next(Operation op, List<Unit> going, Target target, float own, float last, string how = "won")
    {
        _runner.Advance(op, OperationPhase.Done, $"{how}; goes on to {target.What}");
        var next = new Operation
        {
            Kind = OperationKind.Assault, Company = op.Company, Companies = op.Companies.ToList(), Target = target.At, TargetBuilding = target.Building,
            Need = Need(target, last), Base = op.Base, Why = $"{target.What}, straight on from a win", What = target.What, FollowUp = true,
            Units = Ids(going), StrengthAtStart = own, SetOut = going.Count,
        };
        next.Staging = Squads.Centre(going);
        Route(next, next.Staging);
        _runner.Start(next);
    }

    bool Reaches(in Unit u, float meters) => _squads.Reaches(u, meters);

    /// <summary>The nearest base with fuel and ammunition to fill up at, or failing that the nearest.</summary>
    Building? Haven(Vector2 from) =>
        _view.Bases.Where(b => b.Stock[_view.Data.Good("fuel")] >= Rules.WithdrawFuel && b.Stock[_view.Data.Good("ammunition")] >= Rules.WithdrawAmmunition)
            .MinBy(b => Vector2.DistanceSquared(b.Center, from)) ?? _view.BaseNear(from);

    void BeginWithdraw(Operation op, List<Unit> going, string why, AssaultOutcome outcome)
    {
        Note(op, outcome, going.Count);
        _runner.Advance(op, OperationPhase.Withdraw, why);
        var centre = going.Count > 0 ? Squads.Centre(going) : op.Target;
        var haven = Haven(centre);
        // A badly damaged one goes where it can be repaired, if it has the fuel for that.
        if (_repairs.ShouldMend(going, out var depot, out string mend) && depot != haven && depot != null
            && going.All(u => Reaches(u, Vector2.Distance(u.Pos, depot.Center) * Rules.Detour)))
        {
            haven = depot;
            _log.Write($"Assault {op.Id} goes back to where it can be repaired: {mend}", depot.Center);
        }
        op.Staging = haven != null ? Gathering(haven, centre) : _view.Home;
        op.WaitSince = _view.Tick;
        // Tanks that can still fire leave last, to cover the others.
        float heaviest = going.Where(u => Front(u)).Select(u => _view.StatsOf(u).Armor).DefaultIfEmpty().Max();
        var rear = going.Where(u => Front(u) && _view.StatsOf(u).Armor >= heaviest && _strength.Of(u) > 0).ToList();
        op.Resting = Ids(rear);
        var others = going.Where(u => !op.Resting.Contains(u.Id)).ToList();
        if (others.Count > 0) Order(op, () => _orders.Move(Ids(others), op.Staging));
        else op.WaitSince = 0;
    }

    void Withdraw(Operation op)
    {
        var going = Going(op);
        if (going.Count == 0) { _runner.Advance(op, OperationPhase.Done, "nothing of the force is left"); return; }
        if (op.Resting.Count > 0 && _view.SecondsSince(op.WaitSince) >= Rules.RearguardSeconds)
        {
            Order(op, () => _orders.Move(op.Resting.ToList(), op.Staging));
            op.Resting.Clear();
        }
        // Nobody is left stranded: one that can't get there on its fuel waits for its tanker, which comes out to it.
        var stranded = going.Where(u => !Reaches(u, Vector2.Distance(u.Pos, op.Staging) * Rules.Detour) && _view.BaseCovering(u.Pos) == null).ToList();
        foreach (var u in stranded)
            if (u.Mode == UnitMode.Moving)
            {
                _orders.Stop(new[] { u.Id });
                _log.Again($"Assault {op.Id}: one can't get back on its fuel and waits for its tanker", u.Pos);
            }
        var moving = going.Where(u => !stranded.Contains(u) && !op.Resting.Contains(u.Id) && u.Mode != UnitMode.Moving
            && !Squads.Away(u) && Vector2.Distance(u.Pos, op.Staging) > Rules.GatherMeters && _view.BaseCovering(u.Pos) == null).ToList();
        if (moving.Count > 0 && _view.SecondsSince(op.OrderedAt) > 10) Order(op, () => _orders.Move(Ids(moving), op.Staging));
        bool home = going.All(u => _view.BaseCovering(u.Pos) != null);
        float seconds = _view.SecondsSince(op.PhaseSince);
        // Those waiting for a tanker are the supply line's business after a while: the groups are wanted again.
        if (home || seconds > Rules.HomeSeconds && (stranded.Count == 0 || seconds > Rules.HomeSeconds * 2))
            _runner.Advance(op, OperationPhase.Done, home ? "back at a base" : "the rest make their own way");
    }

    /// <summary>The assault's line in the account of what it did, as the other side would tell it.</summary>
    void Account(Operation op, AssaultOutcome outcome, int left)
    {
        string place = Words.Place(op.What == "" ? "their buildings" : op.What, op.Target, _view.EnemyHome);
        string feint = op.Feinted == "" ? "" : $" after a feint to the {op.Feinted}";
        int lost = Math.Max(0, op.SetOut - left);
        string text = outcome switch
        {
            AssaultOutcome.Won => $"Destroyed {place}{feint}, " + (lost == 0 ? "losing nobody" : $"losing {lost} of {op.SetOut} vehicles"),
            AssaultOutcome.CalledOff => $"Called off its attack on {place}{feint} when it saw the defense; {left} of {op.SetOut} vehicles came back",
            _ => $"Attacked {place}{feint}; withdrew with {left} of {op.SetOut} vehicles",
        };
        _log.Moment(text);
    }

    /// <summary>Leaves a note of how it went, once, for the strategist and the next assault, and a line in the account
    /// of what it did. <paramref name="left"/> is how many of the vehicles that set out are still with it.</summary>
    void Note(Operation op, AssaultOutcome outcome, int left = -1)
    {
        if (op.Noted) return;
        op.Noted = true;
        if (outcome != AssaultOutcome.NotReady) Account(op, outcome, left < 0 ? Going(op).Count : left);
        // Once one has been beaten off, it keeps its raiders at home a little while.
        if (outcome == AssaultOutcome.Failed)
            _state.NextRaidAt = Math.Max(_state.NextRaidAt, _view.Tick + (long)(_view.Rules.Pacing.NoRaidSeconds * 10));
        var way = new List<Vector2> { op.Staging };
        way.AddRange(op.Waypoints);
        way.Add(op.Target);
        _state.Assaults.Add(new AssaultNote
        {
            Tick = _view.Tick, Target = op.Target, TargetBuilding = op.TargetBuilding, Held = op.Held, Sent = op.StrengthAtStart, Outcome = outcome, Way = way,
        });
        if (_state.Assaults.Count > _view.Rules.Strategist.Remember) _state.Assaults.RemoveAt(0);
        if (outcome == AssaultOutcome.NotReady) _state.NextAssaultAt = _view.Tick + (long)(_view.Rules.Strategist.RetryMinutes * 600);
    }
}
