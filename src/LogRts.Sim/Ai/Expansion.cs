using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>
/// Growing and making good (AI_OPPONENT.md, section 7): a new mine when one runs out or a good runs short, a depot
/// first where the deposit is contested, and whatever of the opening was destroyed, once the enemy has gone.
/// </summary>
public sealed class Expansion
{
    readonly CommanderState _state;
    readonly SideView _view;
    readonly Quartermaster _quartermaster;
    readonly Func<MapAnalysis> _map;
    readonly IBuildSites _sites;

    public Expansion(CommanderState state, SideView view, Quartermaster quartermaster, Func<MapAnalysis> map, IBuildSites sites)
    {
        _sites = sites;
        _state = state;
        _view = view;
        _quartermaster = quartermaster;
        _map = map;
    }

    AiRules.ExpansionRules Rules => _view.Rules.Expansion;
    BuildingDef Def(int type) => _view.Data.Buildings[type];
    int Have(int type) => _view.OwnBuildings.Count(b => b.Type == type);
    /// <summary>The good a mine or well digs, or -1.</summary>
    int Digs(int type) => Def(type).Recipe is { } r && _view.Data.Recipe(r).Deposit is { } good ? _view.Data.Good(good) : -1;

    public void Think()
    {
        // A want for a particular place that has nowhere left to go would only hold back the goods for it.
        _state.Wants.RemoveAll(w => !w.Opening && w.Near != null && w.Kind is WantKind.Building or WantKind.Depot && _sites.Site(w.Type, w.Near) == null);
        Rebuild();
        ReplaceEmptied();
        // The strategist's Expand stance looks for sites more often.
        float every = _state.Stance == Stance.Expand ? _view.Rules.Strategist.ExpandSeconds : Rules.EverySeconds;
        if (_state.OpeningDoneAt == 0 || _view.SecondsSince(_state.ExpandedAt) < every) return;
        _state.ExpandedAt = _view.Tick;
        Expand();
    }

    // ---- Rebuilding ----

    void Rebuild()
    {
        var opening = _view.Rules.Openings[_state.Opening].Steps.Where(s => s.Building != null).Select(s => _view.Data.Building(s.Building!)).ToHashSet();
        var here = _view.OwnBuildings.Select(b => b.Id).ToHashSet();
        foreach (var b in _view.OwnBuildings)
        {
            if (!Def(b.Type).Buildable || !opening.Contains(b.Type) || _state.Standing.Exists(s => s.Id == b.Id)) continue;
            // Part of the opening, or put up in the place of one that was.
            if (_state.OpeningDoneAt > 0 && !_state.Rebuilding.Remove(b.Type)) continue;
            _state.Standing.Add(new Standing { Id = b.Id, Type = b.Type, At = b.Center });
        }
        foreach (var lost in _state.Standing.ToArray())
        {
            if (here.Contains(lost.Id)) continue;
            if (lost.LostAt == 0) lost.LostAt = _view.Tick;
            // A want for a place is dropped when the planner can't use the place just then, if only because an enemy drives by.
            // So what was lost stays on the list until its replacement is begun, though not for ever.
            if (lost.Asked)
            {
                if (_state.Wants.Exists(w => w.Type == lost.Type && w.Kind == WantKind.Building && w.Near == lost.At)) continue;
                if (_view.OwnBuildings.Any(b => b.Type == lost.Type && b.Id > lost.Id && Vector2.Distance(b.Center, lost.At) < 150)) { _state.Standing.Remove(lost); continue; }
                lost.Asked = false;
                _state.Rebuilding.Remove(lost.Type);
            }
            if (_view.SecondsSince(lost.LostAt) < Rules.RebuildSeconds || EnemyNear(lost.At)) continue;
            bool placed = Digs(lost.Type) >= 0 || Def(lost.Type).Hub != null, waits = placed && _view.SecondsSince(lost.LostAt) < Rules.RebuildWaitSeconds;
            if (waits && _sites.Site(lost.Type, lost.At) == null) continue;
            _quartermaster.AskForRebuilding(new Want
            {
                Kind = WantKind.Building, Type = lost.Type, Count = Have(lost.Type) + 1, Near = placed ? lost.At : null,
                Reason = "rebuilding what was destroyed",
            });
            if (waits) lost.Asked = true;
            else _state.Standing.Remove(lost);
            _state.Rebuilding.Add(lost.Type);
        }
    }

    bool EnemyNear(Vector2 at) => _view.Contacts.Any(c => _view.StatsOf(c).Range > 0 && _view.SecondsSince(c.SeenAt) < 120
        && Vector2.Distance(c.Pos, at) < Rules.RebuildSafeMeters);

    // ---- Mines ----

    void ReplaceEmptied()
    {
        foreach (var mine in _view.OwnBuildings)
        {
            if (!mine.Complete || Digs(mine.Type) is not (>= 0 and var good) || _state.Replaced.Contains(mine.Id) || _view.DepositShare(mine) >= Rules.EmptyShare) continue;
            // It digs only what is right under it: as that goes it slows down, long before it stops.
            if (_view.Stock(good) >= Rules.Plenty) continue;
            _state.Replaced.Add(mine.Id);
            _quartermaster.Ask(new Want
            {
                Kind = WantKind.Building, Type = mine.Type, Count = Have(mine.Type) + 1, Reason = $"its {Def(mine.Type).Name.ToLowerInvariant()} is running out",
            });
        }
    }

    /// <summary>More of what makes fuel and ammunition when those run low, then a mine or well for the good it is
    /// shortest of, on the nearest patch with room for one.</summary>
    void Expand()
    {
        if (_quartermaster.Income is not { } income) return;
        // One that was destroyed is put back once it is safe, not in a hurry somewhere else.
        var awaited = _state.Standing.Where(s => s.Awaited()).Select(s => s.Type).ToHashSet();
        foreach (var (id, rule) in Rules.Made)
            if (_view.Stock(_view.Data.Good(id)) < rule.Below) _quartermaster.AskForMore(_view.Data.Good(id), rule.Most, rule.Mines ?? Rules.MinesPerGood, awaited);
        // Nothing new while the last is still to be built.
        if (_state.Wants.Exists(w => w.Kind != WantKind.Unit && w.Kind != WantKind.Route && Digs(w.Type) >= 0)
            || _view.OwnBuildings.Any(b => !b.Complete && Digs(b.Type) >= 0)) return;
        var types = Enumerable.Range(0, _view.Data.Buildings.Count).Where(t => _view.CanBuild(t) && Digs(t) >= 0);
        foreach (int type in types.OrderBy(t => _view.Stock(Digs(t)) + income.Net(Digs(t)) * 2).ThenBy(t => t))
        {
            int good = Digs(type);
            if (_view.Stock(good) >= Rules.Plenty || income.Net(good) > 0) continue;
            if (_view.OwnBuildings.Count(b => b.Type == type && _view.DepositShare(b) >= Rules.EmptyShare) >= Rules.MinesPerGood) continue;
            var patches = _map().Sites
                .Where(s => s.Good == good && s.FromHome < float.MaxValue && s.FromHome <= s.FromEnemy * 1.25f && !EnemyNear(s.Center)
                    && !_view.EnemyBuildings.Any(b => Vector2.Distance(b.Center, s.Center) < Rules.RebuildSafeMeters))
                .OrderBy(s => s.FromHome);
            var patch = patches.FirstOrDefault(s => _sites.Site(type, s.Center) != null);
            if (patch == null) continue;
            string name = _view.Data.Goods[good].Name.ToLowerInvariant();
            // Far out and as near the enemy as to us: hold the ground first.
            int depot = _view.Data.Buildings.FindIndex(b => b.Id == "depot");
            if (depot >= 0 && patch.FromHome > patch.FromEnemy * 0.75f && _view.BaseCovering(patch.Center) == null
                && _sites.Site(depot, patch.Center) != null)
                _quartermaster.Ask(new Want { Kind = WantKind.Depot, Type = depot, Near = patch.Center, Reason = $"to hold the {name} in the middle" });
            _quartermaster.Ask(new Want { Kind = WantKind.Building, Type = type, Count = Have(type) + 1, Near = patch.Center, Reason = $"short of {name}" });
            return;
        }
    }
}

/// <summary>A building of the opening, so that it can be put up again if it goes.</summary>
public sealed class Standing
{
    public int Id { get; set; }
    public int Type { get; set; }
    public Vector2 At { get; set; }
    public long LostAt { get; set; }
    /// <summary>Lost, and its replacement is asked for but not begun.</summary>
    public bool Asked { get; set; }
    /// <summary>Lost, and waiting until it can be asked for.</summary>
    public bool Awaited() => LostAt > 0 && !Asked;
}
