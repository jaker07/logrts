using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>
/// Electronic warfare (AI_OPPONENT.md, section 9): a few jammers and signals-detection vehicles for the main force, when
/// a jammer transmits, where the detectors listen from, and which of the transmitters they have located are worth going after.
/// All it knows of the enemy's transmitters is what its detectors have located and what its vehicles see. A level
/// without electronic warfare does none of it.
/// </summary>
public sealed class ElectronicWarfare
{
    readonly CommanderState _state;
    readonly SideView _view;
    readonly Orders _orders;
    readonly CommanderLog _log;
    readonly Squads _squads;
    readonly int _jammer, _detector;

    public ElectronicWarfare(CommanderState state, SideView view, Orders orders, CommanderLog log, Squads squads)
    {
        _state = state;
        _view = view;
        _orders = orders;
        _log = log;
        _squads = squads;
        _jammer = view.Data.Unit(view.Rules.Electronic.Jammer);
        _detector = view.Data.Unit(view.Rules.Electronic.Detector);
        On = view.Rules.Difficulties[state.Difficulty].Electronic;
    }

    AiRules.ElectronicRules Rules => _view.Rules.Electronic;
    /// <summary>Whether its level uses any of it.</summary>
    public bool On { get; }

    public bool Jammer(in Unit u) => On && _view.Data.Units[u.Type].Jammer != null;
    public bool Detector(in Unit u) => On && _view.Data.Units[u.Type].Detector != null;
    /// <summary>One that goes along with the main force without fighting.</summary>
    public bool Uses(in Unit u) => Jammer(u) || Detector(u);

    // ---- Having some ----

    IEnumerable<int> MainForce => _view.Mission.Groups.Where(g => g.Purpose == "main").Select(g => g.Company);
    int Fighting(int company) => _squads.Members(company).Count(u => _squads.Armed(u));
    bool Has(int company, bool jammer) => _squads.Members(company).Exists(u => jammer ? Jammer(u) : Detector(u));
    bool Busy(int company) => _state.Operations.Exists(o => o.Kind != OperationKind.Scout && o.Phase < OperationPhase.Done && (o.Company == company || o.Companies.Contains(company)));

    /// <summary>The main force group that a jammer or detector without one belongs in, or 0: the one with the most to fight with, one of a kind
    /// to a group, and rather one that hasn't left.</summary>
    public int GroupFor(in Unit u)
    {
        bool jammer = Jammer(u);
        return MainForce.Where(c => !Has(c, jammer) && Fighting(c) > 0).OrderBy(Busy).ThenByDescending(Fighting).ThenBy(c => c).FirstOrDefault();
    }

    /// <summary>
    /// The next one to have made, or null: at most one of a kind for each main force group that has enough to fight
    /// with, and only out of plenty, so that the army never waits for it. One that has been jammed lately wants to
    /// find what jams it before it does the same.
    /// </summary>
    public Want? Wanted(Quartermaster quartermaster)
    {
        if (!On || _view.BaseNear(_view.Home) is not { } home) return null;
        bool jammed = _state.JammedAt > 0 && _view.SecondsSince(_state.JammedAt) < Rules.JammedMinutes * 60;
        int groups = MainForce.Count(c => Fighting(c) >= Rules.FightingFrom);
        foreach (bool jammer in jammed ? new[] { false, true } : new[] { true, false })
        {
            int type = jammer ? _jammer : _detector, most = Math.Min(groups, jammer ? Rules.Jammers : Rules.Detectors);
            int have = _view.Own.Count(u => _view.KindOf(u) == type) + _view.OwnBuildings.Sum(b => b.Queue.Count(t => t == type));
            if (have >= most || !_view.CanMake(type)) continue;
            var cost = _view.OwnStats.UnitCosts[type];
            bool plenty = true;
            for (int g = 0; g < cost.Length; g++) plenty &= cost[g] <= 0 || quartermaster.Unreserved(home, g) >= cost[g] * Rules.AffordTimes;
            if (plenty) return new Want { Kind = WantKind.Unit, Type = type, Count = have + 1, Reason = !jammer && jammed ? "for finding what jams it" : "for the main force" };
        }
        return null;
    }

    // ---- When to transmit ----

    /// <summary>Every second: notes whether it is being jammed, has its jammers transmit or be silent, and sends drones at what it has located.</summary>
    public void Think()
    {
        if (_view.Own.Any(u => _view.Jammed(u)))
        {
            if (_state.JammedAt == 0) _log.Write("Its network is being jammed");
            _state.JammedAt = _view.Tick;
        }
        // A level that doesn't use them, or one that has no use for one now, leaves them silent: they would only give themselves away.
        foreach (var u in _view.Own.Where(u => _view.Data.Units[u.Type].Jammer != null).ToList())
        {
            int id = u.Id;
            bool made = !_state.Jammers.Exists(n => n.Id == id);
            bool on = On && Transmits(u);
            if (u.Silent != on || _orders.SetSilent(u.Id, !on) != null) continue;
            if (on) _log.Write("A jammer starts transmitting: the fight has begun", u.Pos);
            else if (On && !made) _log.Again(Quiet(u.Id) ? "A jammer goes silent: drones are coming" : "A jammer goes silent: there is nothing to jam", u.Pos);
        }
        _state.Jammers.RemoveAll(n => !_view.Own.Any(u => u.Id == n.Id));
        if (!On) return;
        if (Located(Rules.RaidError) is { Count: > 0 } located) _log.Again($"{located.Count} of their transmitters located away from their headquarters", located[0].Pos);
        StrikeLocated();
    }

    bool Quiet(int id) => _state.Jammers.Exists(n => n.Id == id && n.QuietUntil > _view.Tick);

    /// <summary>It transmits while its group is in a fight and there are enemies its circle could reach, and never with strike
    /// drones about, which would find it.</summary>
    bool Transmits(in Unit u)
    {
        int id = u.Id, company = u.Company;
        var at = u.Pos;
        var note = _state.Jammers.Find(n => n.Id == id);
        if (note == null) _state.Jammers.Add(note = new JammerNote { Id = id });
        if (_view.EnemyDrones.Any(d => Vector2.Distance(d, at) <= Rules.DroneMeters)) note.QuietUntil = _view.Tick + (long)(Rules.QuietSeconds * 10);
        if (InFight(company) && _view.Reacted.Any(c => c.Live && _squads.Armed(c.Type) && Vector2.Distance(c.Pos, at) <= Rules.JamMeters))
            note.OnUntil = _view.Tick + (long)(Rules.KeepSeconds * 10);
        return note.OnUntil > _view.Tick && note.QuietUntil <= _view.Tick;
    }

    bool InFight(int company) => company != 0 && _state.Operations.Exists(o => (o.Company == company || o.Companies.Contains(company)) && o.Kind switch
    {
        OperationKind.Assault or OperationKind.Defend => o.Phase == OperationPhase.Strike
            || o.Phase == OperationPhase.Approach && _squads.Members(company).Exists(m => _squads.Armed(m) && m.Engaged),
        _ => false,
    });

    /// <summary>Keeps the jammers of the groups in a fight close behind the line: farther back their circle wouldn't reach the enemy.</summary>
    public void Follow(IEnumerable<Unit> units, Vector2 post)
    {
        foreach (var u in units.Where(u => Jammer(u) && !u.Resupplying && !Squads.Away(u)).ToList())
        {
            float off = Vector2.Distance(u.Pos, post);
            // On its way, it is sent on only once the line has gone well past where it is going.
            if (off <= Rules.DriftMeters || u.Mode == UnitMode.Moving && Vector2.Distance(u.Slot, post) <= Rules.DriftMeters * 2) continue;
            _orders.Move(new[] { u.Id }, post);
        }
    }

    // ---- Being jammed ----

    /// <summary>The jammer to shoot at before anything else, or null: enough of a force is cut off, and it sees one near.</summary>
    public Contact? Culprit(IReadOnlyCollection<Unit> force)
    {
        if (!On || force.Count == 0) return null;
        // Vehicles that have lost the network may be missing from what it can give orders to: they count all the same.
        var companies = force.Select(u => u.Company).Where(c => c != 0).ToHashSet();
        var all = _view.Own.Where(u => companies.Contains(u.Company) && _squads.Armed(u)).ToList();
        if (all.Count(u => _view.Jammed(u)) < Rules.JammedShare * all.Count || !all.Exists(u => _view.Jammed(u))) return null;
        var centre = Squads.Centre(force.ToList());
        Contact? best = null;
        foreach (var c in _view.Reacted)
            if (c.Live && _view.Data.Units[c.Type].Jammer != null && Vector2.Distance(c.Pos, centre) is var d && d <= Rules.HuntMeters
                && (best is not { } b || d < Vector2.Distance(b.Pos, centre))) best = c;
        return best;
    }

    // ---- What it has located ----

    /// <summary>A vehicle that would be heard if it isn't silent, whoever has it.</summary>
    public bool Transmitter(int type) => _view.Data.Units[type].Jammer != null || _view.EnemyStats.Units[type].Network > 0;

    /// <summary>
    /// Transmitters located lately and closely enough to go after. Not what may be a headquarters, which everyone knows
    /// the place of and which neither a raid nor a few drones can do anything about.
    /// </summary>
    public List<SignalContact> Located(float error)
    {
        var located = new List<SignalContact>();
        if (!On) return located;
        foreach (var s in _view.ReactedSignals)
            if (!s.Building && s.Error <= error && s.Age <= Rules.FreshSeconds && Vector2.Distance(s.Pos, _view.EnemyHome) > s.Error + Rules.HomeMeters) located.Add(s);
        return located;
    }

    /// <summary>What a raid is after, as it is known now: the same transmitter, or one found again close to where that was.</summary>
    public SignalContact? Again(int number, Vector2 at)
    {
        SignalContact? best = null;
        foreach (var s in Located(Rules.RaidError))
        {
            if (s.Number == number) return s;
            if (Vector2.Distance(s.Pos, at) <= Rules.SameMeters && (best is not { } b || Vector2.Distance(s.Pos, at) < Vector2.Distance(b.Pos, at))) best = s;
        }
        return best;
    }

    /// <summary>One loaded launcher in range of a located transmitter sends its drones there, now and then.</summary>
    void StrikeLocated()
    {
        if (_state.LocatedStruckAt > 0 && _view.SecondsSince(_state.LocatedStruckAt) < Rules.StrikeSeconds) return;
        var launchers = _view.Own.Where(u => _view.Data.Units[u.Type].Drones is { } rack && u.Drones >= rack.Salvo && u.Salvo == 0 && !Squads.Away(u) && u.Mode != UnitMode.Docked).ToList();
        if (launchers.Count == 0) return;
        foreach (var s in Located(Rules.StrikeError).OrderBy(s => s.Error).ThenBy(s => s.Number))
        {
            var able = launchers.Where(u => Vector2.Distance(u.Pos, s.Pos) <= _view.Data.Units[u.Type].Drones!.Range)
                .OrderBy(u => Vector2.DistanceSquared(u.Pos, s.Pos)).ThenBy(u => u.Id).Take(1).Select(u => u.Id).ToList();
            if (able.Count == 0) continue;
            _state.LocatedStruckAt = _view.Tick;
            if (_orders.Strike(able, s.Pos) == null) _log.Again("Sends drones at a transmitter it has located", s.Pos);
            return;
        }
    }

    // ---- Listening ----

    /// <summary>Detectors of groups with nothing to do listen from the base nearest the enemy, so far apart that
    /// what they hear is placed from two sides.</summary>
    public void Listen()
    {
        if (!On) return;
        var idle = _view.Own.Where(u => Detector(u) && u.Route == 0 && !Busy(u.Company)).OrderBy(u => u.Id).ToList();
        if (idle.Count == 0 || _view.BaseNear(_view.EnemyHome) is not { } post) return;
        var forward = _view.EnemyHome - post.Center;
        forward = forward.LengthSquared() < 1 ? new Vector2(0, 1) : Vector2.Normalize(forward);
        for (int i = 0; i < idle.Count; i++)
        {
            var u = idle[i];
            if (u.Mode == UnitMode.Moving || u.Resupplying || Squads.Away(u)) continue;
            float across = (i - (idle.Count - 1) * 0.5f) * Rules.ListenApart;
            var at = _squads.OffRoad(post.Center + forward * Rules.ListenMeters + new Vector2(-forward.Y, forward.X) * across);
            if (Vector2.Distance(u.Pos, at) > Rules.DriftMeters) _orders.Move(new[] { u.Id }, at);
        }
    }
}
