using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>
/// The strategist (AI_OPPONENT.md, section 11). Every so often it weighs the stances, takes the one with the highest
/// score whose reason holds, and keeps it a while; then it starts the raids and assaults that the stance and the
/// level allow. It keeps count of what it loses, and the assault planner leaves a note of how each assault went,
/// so that the next asks for more.
///
/// As built in milestone 6: a feint is decided in <see cref="StartOperations"/> when an assault starts, from the
/// level's feintShare and the state's Rng; it counts toward the operations, never toward the assault's strength, and
/// holds the assault back no more than its lead of 90 seconds (<see cref="FeintHandler"/>). The delay before it
/// reacts, and the error in its judgment of enemy strength, are not here: the first is in what the view hands this
/// part (<see cref="SideView.Reacted"/>), the second in <see cref="Strength"/>; neither changes the scores or the
/// holding time. The final push from minute 60 changes <see cref="Gap"/>, the home guard's size and the targets the
/// assault planner may choose, and nothing else.
/// </summary>
public sealed class Strategist
{
    readonly CommanderState _state;
    readonly SideView _view;
    readonly CommanderLog _log;
    readonly Squads _squads;
    readonly Strength _strength;
    readonly RaidHandler _raids;
    readonly AssaultHandler _assaults;
    readonly FeintHandler _feints;
    readonly Quartermaster _quartermaster;
    readonly OperationRunner _runner;

    public Strategist(CommanderState state, SideView view, CommanderLog log, Squads squads, Strength strength, RaidHandler raids,
        AssaultHandler assaults, FeintHandler feints, Quartermaster quartermaster, OperationRunner runner)
    {
        _state = state;
        _view = view;
        _log = log;
        _squads = squads;
        _strength = strength;
        _raids = raids;
        _assaults = assaults;
        _feints = feints;
        _quartermaster = quartermaster;
        _runner = runner;
    }

    AiRules.StrategistRules Rules => _view.Rules.Strategist;
    Mission Mission => _view.Mission;
    AiRules.DifficultyDef Level => _view.Rules.Difficulties[_state.Difficulty];

    /// <summary>A stance, its score, and why it would be taken, with the numbers behind it.</summary>
    public readonly record struct Reason(Stance Stance, float Score, string Why);

    /// <summary>The reasons at its last turn, best first, for the debug view.</summary>
    public IReadOnlyList<Reason> Last { get; private set; } = Array.Empty<Reason>();

    // ---- Losses, every second ----

    /// <summary>An engineer lost at a crossing counts for much more than its strength, which is none: the next is to go elsewhere.</summary>
    float Counts(Vehicle v) => _view.Data.Units[v.Type].Role == "engineer"
        && _view.Nearest(_view.CellAt(v.At), (int)(_view.Rules.Danger.CrossingMeters / _view.CellSize), c => _view.GroundAt(c) is Ground.Water or Ground.Ford) >= 0
        ? _view.Rules.Danger.EngineerAtCrossing : v.Strength;

    /// <summary>Notes the vehicles it has lost since the last look, and where.</summary>
    public void Watch()
    {
        var alive = new HashSet<int>(_view.Own.Count);
        foreach (var u in _view.Own) alive.Add(u.Id);
        foreach (var v in _state.Army)
            if (!alive.Contains(v.Id))
                _state.Losses.Add(new Loss { Tick = _view.Tick, Type = v.Type, Strength = Counts(v), Armed = _squads.Armed(v.Type), At = v.At });
        float keep = MathF.Max(_view.Rules.Danger.ForgetMinutes, Rules.LossMinutes) * 60;
        _state.Losses.RemoveAll(l => _view.SecondsSince(l.Tick) > keep);
        // The vehicles are kept and changed in place: this runs every second.
        int k = 0;
        foreach (var u in _view.Own)
        {
            if (k == _state.Army.Count) _state.Army.Add(new Vehicle());
            var v = _state.Army[k++];
            v.Id = u.Id;
            v.Type = u.Type;
            v.Strength = _strength.Full(u.Type);
            v.At = u.Pos;
        }
        _state.Army.RemoveRange(k, _state.Army.Count - k);
        if (Mission.Role.StopBelow > 0 && _state.Began == 0) _state.Began = Ours();
        if (Mission.Role.CounterOdds > 0 || Mission.Role.CountsArmy) WatchTheirArmy();
    }

    /// <summary>The most it has seen of their army at once lately: what is out of sight again hasn't gone.</summary>
    void WatchTheirArmy()
    {
        float now = Theirs();
        if (now < _state.EnemyMost && _view.SecondsSince(_state.EnemyMostAt) < Mission.Role.CounterMinutes * 60) return;
        _state.EnemyMost = now;
        _state.EnemyMostAt = _view.Tick;
    }

    // ---- Its turn ----

    public void Think()
    {
        var reasons = Reasons();
        Last = reasons;
        var best = reasons[0];
        if (best.Stance != _state.Stance)
        {
            bool may = Mission.AllIn || best.Stance == Stance.Defend || _state.Stance == Stance.Defend || _view.SecondsSince(_state.StanceSince) >= Rules.HoldSeconds;
            if (may)
            {
                _log.Write($"{_state.Stance} -> {best.Stance}: {best.Why}");
                _state.Stance = best.Stance;
                _state.StanceSince = _view.Tick;
            }
        }
        NoteLosses();
        Ask();
        StartOperations();
    }

    /// <summary>Heavy losses go in the account of what it did, now and then.</summary>
    void NoteLosses()
    {
        var (lost, have) = Lost();
        if (lost < Rules.LossFewest || lost < Rules.LossShare * (lost + have)) return;
        if (_state.LossNotedAt > 0 && _view.SecondsSince(_state.LossNotedAt) < _view.Rules.Timeline.LossGapMinutes * 60) return;
        _state.LossNotedAt = _view.Tick;
        _log.Moment($"Lost {lost} of its {lost + have} fighting vehicles in {Rules.LossMinutes:0} minutes");
    }

    float Score(Stance stance) => Rules.Scores[stance.ToString().ToLowerInvariant()];

    /// <summary>Every stance whose reason holds now, best first. BuildUp always holds.</summary>
    List<Reason> Reasons()
    {
        var reasons = new List<Reason>();
        void Add(Stance stance, string why) => reasons.Add(new Reason(stance, Score(stance), why));

        // A force near a base that matters, not a scout or a raid on a mine, a road or a depot out on its own, which
        // base defense meets without calling the assaults home; and stronger than what the side has there: the home
        // guard and the groups waiting by it, or an assault gathering at a forward depot.
        // Nothing of this holds a side back once its last hour has come: then only the attack counts.
        float reach = _view.Rules.Defense.Reach;
        foreach (var op in _state.Operations.Where(o => !Mission.AllIn && o.Kind == OperationKind.Defend && o.Phase < OperationPhase.Withdraw && o.Enemy >= Rules.DefendLeast)
            .OrderByDescending(o => o.Enemy))
        {
            if (_view.Bases.Where(b => Vector2.Distance(b.Center, op.Target) <= reach && DefendHandler.Matters(_view, _state, b))
                .MinBy(b => Vector2.DistanceSquared(b.Center, op.Target)) is not { } hub) continue;
            float there = _strength.Of(_view.Own.Where(u => _squads.Armed(u) && !_state.ScoutIds.Contains(u.Id) && Vector2.Distance(u.Pos, hub.Center) <= reach));
            if (op.Enemy <= there) continue;
            Add(Stance.Defend, $"enemies of strength {op.Enemy:0} near a base, and it has {there:0} there");
            break;
        }

        var (lost, have) = Lost();
        if (Mission.AllIn) { }
        else if (lost >= Rules.LossFewest && lost >= Rules.LossShare * (lost + have))
            Add(Stance.Recover, $"lost {lost} of its {lost + have} fighting vehicles in {Rules.LossMinutes:0} minutes");
        else if (_state.Assaults.LastOrDefault(a => a.Outcome != AssaultOutcome.NotReady) is { Outcome: AssaultOutcome.Failed } failed
            && _view.SecondsSince(failed.Tick) < Rules.FailedMinutes * 60)
            Add(Stance.Recover, $"its last assault failed against strength {failed.Held:0}, with {failed.Sent:0}");

        if (_state.OpeningDoneAt == 0 && _view.Seconds < Mission.OpenMinutes * 60) Add(Stance.Open, "the opening isn't done yet");

        string? building = null;
        if (_state.Operations.Exists(o => o.Kind == OperationKind.Assault && o.Phase < OperationPhase.Withdraw)) Add(Stance.Assault, "an assault is under way");
        else if (MayAssault() is { } wait) building = wait;
        else if (_assaults.Plan(out string shortfall) is { } plan) Add(Stance.Assault, plan.Why);
        else building = shortfall;

        if (Mission.Role.SmallRaids && _raids.ReadyGroup() != 0 && _raids.KnowsConvoys(out string convoys)) Add(Stance.Harass, $"raiders are ready and {convoys}");

        if (Short() is { } shortOf && Ours() >= Rules.Weaker * Theirs()) Add(Stance.Expand, shortOf);

        Add(Stance.BuildUp, building ?? "the army is all it has to do");
        return reasons.OrderByDescending(r => r.Score).ThenBy(r => r.Stance).ToList();
    }


    /// <summary>Fighting vehicles lost lately, and how many it has now.</summary>
    (int Lost, int Have) Lost()
    {
        int lost = _state.Losses.Count(l => l.Armed && _view.SecondsSince(l.Tick) <= Rules.LossMinutes * 60);
        int have = _view.Own.Count(u => _squads.Armed(u) && !_state.ScoutIds.Contains(u.Id));
        return (lost, have);
    }

    /// <summary>The time between assaults on this level; in the final push, shorter.</summary>
    float Gap() => Level.AssaultGapMinutes * 60 * Mission.Role.AssaultGap * (_view.Pushing ? _view.Rules.Pacing.GapShare : 1);

    /// <summary>Why it may not start an assault yet, or null if the time allows it.</summary>
    string? MayAssault()
    {
        if (_state.Began > 0 && Ours() < Mission.Role.StopBelow * _state.Began) return $"with strength {Ours():0} of the {_state.Began:0} it came with, it stays at home";
        if (Mission.AllIn) return null;
        float first = Level.FirstAssaultMinute * Mission.Role.FirstAssault;
        if (_view.Seconds < first * 60) return $"no assault before minute {first:0}";
        if (Mission.Role.CounterOdds > 0)
        {
            if (_state.EnemyMost < Rules.DefendLeast) return "it only has to hold, and hasn't seen their army lately";
            if (Ours() < Mission.Role.CounterOdds * _state.EnemyMost) return $"it only has to hold: strength {Ours():0} is not clearly more than the {_state.EnemyMost:0} it has seen";
        }
        if (_state.AssaultAt > 0 && _view.SecondsSince(_state.AssaultAt) < Gap()) return $"the last assault set out {_view.SecondsSince(_state.AssaultAt) / 60:0} minutes ago";
        if (_view.Tick < _state.NextAssaultAt) return "the last assault couldn't get ready; it tries again soon";
        return null;
    }

    /// <summary>A good the army needs that comes in too slowly, or null.</summary>
    string? Short()
    {
        if (_quartermaster.Income is not { } income) return null;
        foreach (string id in Rules.NeededGoods)
        {
            int good = _view.Data.Good(id);
            float net = income.Net(good);
            if (net < Rules.LowIncome && _view.Stock(good) < _view.Rules.Expansion.Plenty)
                return $"{_view.Data.Goods[good].Name.ToLowerInvariant()} comes in at {net:0} a minute and it has {_view.Stock(good):0}";
        }
        return null;
    }

    float Ours() => _strength.Of(_view.Own.Where(u => _squads.Armed(u)));
    float Theirs() => _strength.Of(_view.Reacted);

    // ---- What the stance asks of the others ----

    /// <summary>Building up wants ammunition for the next assault; the other stances work through the parts that
    /// read <see cref="CommanderState.Stance"/>: Forces fills the main force first in BuildUp and Recover, Expansion
    /// looks for sites more often in Expand, and base defense may take assaulting groups home in Defend.</summary>
    void Ask()
    {
        if (_state.Stance != Stance.BuildUp || !Mission.Role.Builds || _quartermaster.Income == null) return;
        var awaited = _state.Standing.Where(s => s.Awaited()).Select(s => s.Type).ToHashSet();
        foreach (var (id, enough) in new[] { ("ammunition", Rules.BuildUpAmmunition), ("fuel", Rules.BuildUpFuel) })
        {
            int good = _view.Data.Good(id);
            if (_view.Stock(good) >= enough || !_view.Rules.Expansion.Made.TryGetValue(id, out var made)) continue;
            _quartermaster.AskForMore(good, made.Most, made.Mines ?? _view.Rules.Expansion.MinesPerGood, awaited);
        }
    }

    /// <summary>Starts what the stance calls for, within the number of operations the level allows at once.</summary>
    void StartOperations()
    {
        var running = _state.Operations.Where(o => o.Kind is OperationKind.Raid or OperationKind.Assault or OperationKind.Feint && o.Phase < OperationPhase.Done).ToList();
        bool assaulting = running.Exists(o => o.Kind == OperationKind.Assault);

        // Everything comes home: what hasn't gone far turns round.
        if (_state.Stance == Stance.Defend)
            foreach (var op in running.Where(o => o.Kind == OperationKind.Assault && o.Phase <= OperationPhase.Approach).ToList())
                _assaults.CallHome(op);

        if (_state.Stance == Stance.Assault && !assaulting && (running.Count < Level.Operations || Mission.AllIn) && MayAssault() == null
            && _assaults.Plan(out _) is { } plan)
        {
            // Whether it feints is drawn only on a level that does, so that the others' draws stay as they are.
            bool feint = Level.FeintShare > 0 && !Mission.AllIn && _state.Rng.Range(0, 1) < Level.FeintShare;
            _assaults.Start(plan);
            running.Add(_state.Operations[^1]);
            assaulting = true;
            if (feint && running.Count < Level.Operations && _feints.Plan(_state.Operations.Last(o => o.Kind == OperationKind.Assault)) is { } plannedFeint)
                running.Add(plannedFeint);
        }

        if (_state.Stance is Stance.Defend or Stance.Recover || !Mission.Role.SmallRaids) return;
        if (_view.Seconds < Level.FirstRaidMinute * 60 || _view.Tick < _state.NextRaidAt) return;
        // While it means to assault, one place is kept for that.
        int room = Level.Operations - (_state.Stance == Stance.Assault && !assaulting ? 1 : 0);
        if (running.Count >= room || !_raids.Start()) return;
        var gap = _state.Stance == Stance.Harass ? Rules.HarassGapMinutes : _view.Rules.Raids.GapMinutes;
        _state.NextRaidAt = _view.Tick + (long)(_state.Rng.Range(gap[0], gap[1]) * 600);
    }
}
