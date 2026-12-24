using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>
/// Looking about (AI_OPPONENT.md, section 8): keeps a couple of recon vehicles on their rounds, always to the place
/// longest unseen, brings them back from armed enemies, and goes where another part asks for a look.
/// </summary>
public sealed class Scouts : IOperationHandler
{
    readonly CommanderState _state;
    readonly SideView _view;
    readonly Orders _orders;
    readonly CommanderLog _log;
    readonly Squads _squads;
    readonly Func<MapAnalysis> _map;
    readonly OperationRunner _runner;
    readonly DangerMap _danger;

    public Scouts(CommanderState state, SideView view, Orders orders, CommanderLog log, Squads squads, Func<MapAnalysis> map, OperationRunner runner, DangerMap danger)
    {
        _danger = danger;
        _state = state;
        _view = view;
        _orders = orders;
        _log = log;
        _squads = squads;
        _map = map;
        _runner = runner;
    }

    AiRules.ScoutingRules Rules => _view.Rules.Scouting;
    public OperationKind Kind => OperationKind.Scout;

    int ScoutType => _view.Data.Units.FindIndex(u => u.Id == Rules.Unit);

    /// <summary>Takes vehicles for scouting up to the number wanted, before the groups have them.</summary>
    public void Recruit()
    {
        int type = ScoutType;
        // A convoy may take an idle scout as its escort: then it is the convoy's.
        _state.ScoutIds.RemoveAll(id => !_view.Own.Any(u => u.Id == id && u.Route == 0));
        // Spare ones first; if there are none, one is taken from a group.
        foreach (var u in _view.Own.OrderBy(u => u.Company != 0).ThenBy(u => u.Id).ToList())
        {
            if (_state.ScoutIds.Count >= Rules.Count) break;
            if (_view.KindOf(u) != type || u.Route != 0 || _state.ScoutIds.Contains(u.Id)) continue;
            if (u.Company != 0)
            {
                _orders.LeaveCompany(u.Id);
                _view.Joined(u.Id, 0);
            }
            _state.ScoutIds.Add(u.Id);
        }
    }

    /// <summary>Asks for a place to be looked at before anything else.</summary>
    public void Request(Vector2 at, string why)
    {
        if (_state.Places.Exists(p => p.Why is not (null or Prospecting) && Vector2.Distance(p.At, at) < Rules.SamePlace)) return;
        _state.Places.Add(new PlaceSeen { At = _squads.Inside(at), Tier = 1, Why = why });
    }

    /// <summary>A look wanted now: unless a scout is already on its way there, the nearest one on its rounds is
    /// called away to it.</summary>
    public void Urgent(Vector2 at, string why)
    {
        Request(at, why);
        var scouting = _state.Operations.Where(o => o.Kind == OperationKind.Scout && o.Phase < OperationPhase.Done).ToList();
        if (scouting.Exists(o => o.Phase < OperationPhase.Withdraw && Vector2.Distance(o.Target, at) < Rules.SamePlace)) return;
        var nearest = scouting.Where(o => o.Why is "on its rounds" or Prospecting && o.Phase < OperationPhase.Withdraw && _view.Own.Any(u => u.Id == o.Unit))
            .MinBy(o => Vector2.DistanceSquared(_view.Own.First(u => u.Id == o.Unit).Pos, at));
        if (nearest != null) _runner.Advance(nearest, OperationPhase.Done, $"called away {why}");
    }

    /// <summary>Whether a place it was asked to look at has been seen since.</summary>
    public bool HasLooked(Vector2 at) => !_state.Places.Exists(p => p.Why is not (null or Prospecting) && Vector2.Distance(p.At, at) < Rules.SamePlace);

    public void Think()
    {
        if (_state.Places.Count == 0) FindPlaces();
        AddFound();
        Prospect();
        Recruit();
        Mark();
        if (_view.Contacts.Any(c => c.Live) || _view.EnemyBuildings.Any(b => b.Live)) _state.LastSightAt = _view.Tick;
        if (_view.Hint(_state.Rng, _state.LastSightAt, _state.HintAt) is { } hint)
        {
            _state.HintAt = _view.Tick;
            _log.Write("Told roughly where the enemy is", hint);
            Request(hint, "a report of the enemy");
        }
        foreach (int id in _state.ScoutIds)
        {
            if (_state.Operations.Exists(o => o.Kind == OperationKind.Scout && o.Unit == id)) continue;
            var scout = _view.Own.First(u => u.Id == id);
            if (scout.RepairAt != 0 || Next(scout) is not { } place) continue;
            _runner.Start(new Operation { Kind = OperationKind.Scout, Unit = id, Target = place.At, Why = place.Why ?? "on its rounds" });
        }
    }

    void FindPlaces()
    {
        foreach (var at in _view.Mission.Search) _state.Places.Add(new PlaceSeen { At = _squads.Inside(at), Tier = -1, Search = true });
        foreach (var site in _map().Sites)
        {
            if (site.FromHome == float.MaxValue) continue;
            bool ours = site.FromHome <= site.FromEnemy * 1.15f;
            if (!site.IsDeposit && ours) continue; // its own entry points are no news
            _state.Places.Add(new PlaceSeen { At = site.Center, Tier = ours ? 0 : 1 });
        }
        foreach (var offset in new[] { new Vector2(1, 1), new Vector2(-1, 1), new Vector2(1, -1), new Vector2(-1, -1) })
            _state.Places.Add(new PlaceSeen { At = _squads.Inside(_view.EnemyHome + offset * Rules.RoundBase), Tier = 2 });
        _state.Places.Add(new PlaceSeen { At = _view.EnemyHome, Tier = 2 });
    }

    const string Prospecting = "looking for deposits";
    const int ProspectCells = 24;

    /// <summary>A deposit found since its rounds were drawn up joins them.</summary>
    void AddFound()
    {
        foreach (var site in _map().Sites)
        {
            if (!site.IsDeposit || site.FromHome == float.MaxValue || _state.Places.Exists(p => p.Why == null && Vector2.Distance(p.At, site.Center) < Rules.SamePlace)) continue;
            _state.Places.Add(new PlaceSeen { At = site.Center, Tier = site.FromHome <= site.FromEnemy * 1.15f ? 0 : 1, SeenAt = Math.Max(1, _view.Tick) });
        }
    }

    /// <summary>Whether some good it digs for has no working mine, or too little coming in, and no deposit it knows of
    /// to put another on.</summary>
    bool Lacking()
    {
        var expansion = _view.Rules.Expansion;
        for (int type = 0; type < _view.Data.Buildings.Count; type++)
        {
            if (!_view.CanBuild(type) || _view.OwnStats.Buildings[type].Recipe?.Deposit is not { } id) continue;
            int good = _view.Data.Good(id);
            var mines = _view.OwnBuildings.Where(b => b.Type == type).ToList();
            int working = mines.Count(b => !b.Complete || _view.DepositShare(b) >= expansion.EmptyShare);
            if (working >= expansion.MinesPerGood || working > 0 && _view.Stock(good) >= expansion.Plenty) continue;
            if (!_map().Sites.Any(s => s.Good == good && s.FromHome < float.MaxValue && s.FromHome <= s.FromEnemy * 1.25f
                    && !mines.Exists(b => s.Cells.Any(c => Vector2.Distance(_view.Center(c), b.Center) < 2 * _view.CellSize)))) return true;
        }
        return false;
    }

    /// <summary>While it lacks a good with no known deposit for it, sends a scout over ground it has never seen: its own
    /// side of the map first, the nearest first. One place at a time.</summary>
    void Prospect()
    {
        _state.Places.RemoveAll(p => p.Why == Prospecting && _view.Explored(_view.CellAt(p.At)));
        if (!Lacking()) { _state.Places.RemoveAll(p => p.Why == Prospecting); return; }
        if (_state.Places.Exists(p => p.Why == Prospecting && p.AvoidUntil <= _view.Tick)) return;
        var map = _map();
        int n = _view.MapSize;
        Vector2? best = null;
        float least = float.MaxValue;
        for (int z = ProspectCells / 2; z < n; z += ProspectCells)
            for (int x = ProspectCells / 2; x < n; x += ProspectCells)
            {
                int cell = _view.Nearest(z * n + x, 6, _view.Crossable);
                if (cell < 0 || _view.Explored(cell)) continue;
                var at = _view.Center(cell);
                float home = map.FromHome(at), enemy = map.FromEnemy(at);
                if (home == float.MaxValue || _state.Places.Exists(p => p.Why == Prospecting && Vector2.Distance(p.At, at) < Rules.SamePlace)) continue;
                float score = home <= enemy * 1.15f ? home : home + 100_000;
                if (score < least) (best, least) = (at, score);
            }
        if (best is { } found) _state.Places.Add(new PlaceSeen { At = found, Tier = 0, Why = Prospecting });
    }

    void Mark()
    {
        foreach (var place in _state.Places.ToArray())
        {
            if (!_view.InSight(_view.CellAt(place.At))) continue;
            place.SeenAt = Math.Max(1, _view.Tick);
            if (place.Why != null) _state.Places.Remove(place);
        }
    }

    /// <summary>What was asked for; else the never seen, its own side first; else the longest unseen. Its rounds keep
    /// away from where the side has been hurt lately; a look another part asks for goes all the same.</summary>
    PlaceSeen? Next(in Unit scout)
    {
        var from = scout.Pos;
        var taken = _state.Operations.Where(o => o.Kind == OperationKind.Scout).Select(o => o.Target).ToList();
        return _state.Places
            .Where(p => p.AvoidUntil <= _view.Tick && !taken.Exists(t => Vector2.Distance(t, p.At) < Rules.SamePlace))
            .Where(p => p.Why != null || _danger.At(p.At) < _view.Rules.Danger.ScoutsAvoid)
            .Where(p => p.SeenAt == 0 || _view.SecondsSince(p.SeenAt) > Rules.FreshSeconds || p.Why != null)
            .OrderBy(p => p.Why == null)
            .ThenBy(p => p.SeenAt)
            .ThenBy(p => p.Tier)
            .ThenBy(p => Vector2.DistanceSquared(p.At, from))
            .FirstOrDefault();
    }

    bool Threatened(in Unit scout)
    {
        foreach (var c in _view.Contacts)
            if (c.Live && _squads.Armed(c.Type) && Vector2.Distance(c.Pos, scout.Pos) <= _view.StatsOf(c).Range + Rules.Margin) return true;
        return false;
    }

    public void Tick(Operation op)
    {
        var found = _view.Own.Where(u => u.Id == op.Unit).Take(1).ToList();
        if (found.Count == 0) { Avoid(op); _runner.Advance(op, OperationPhase.Done, "the scout is lost"); return; }
        var scout = found[0];
        if (scout.Route != 0) { _runner.Advance(op, OperationPhase.Done, "the scout escorts a convoy now"); return; }
        float seconds = _view.SecondsSince(op.PhaseSince);
        var units = new[] { scout.Id };
        if (op.Phase == OperationPhase.Gather)
        {
            _orders.Move(units, op.Target);
            _runner.Advance(op, OperationPhase.Approach, "sets off");
        }
        else if (op.Phase == OperationPhase.Approach)
        {
            if (Threatened(scout))
            {
                Avoid(op);
                _orders.Move(units, _squads.NearestPost(scout.Pos));
                _runner.Advance(op, OperationPhase.Withdraw, "armed enemies: turns back");
            }
            else if (_view.InSight(_view.CellAt(op.Target))) _runner.Advance(op, OperationPhase.Done, "has had its look");
            else if (seconds > Rules.GiveUpSeconds || seconds > 10 && scout.Mode != UnitMode.Moving)
            {
                Avoid(op);
                _runner.Advance(op, OperationPhase.Done, "can't get there");
            }
        }
        else if (seconds > Rules.BackSeconds || _view.BaseCovering(scout.Pos) != null) _runner.Advance(op, OperationPhase.Done, "is out of it");
    }

    void Avoid(Operation op)
    {
        foreach (var p in _state.Places)
            if (Vector2.Distance(p.At, op.Target) < Rules.SamePlace) p.AvoidUntil = _view.Tick + (long)(Rules.AvoidSeconds * 10);
    }
}
