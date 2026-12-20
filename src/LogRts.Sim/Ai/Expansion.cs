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
        if (_state.OpeningDoneAt == 0 || _view.SecondsSince(_state.ExpandedAt) < Rules.EverySeconds) return;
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
            if (_view.SecondsSince(lost.LostAt) < Rules.RebuildSeconds || EnemyNear(lost.At)) continue;
            bool placed = Digs(lost.Type) >= 0 || Def(lost.Type).Hub != null;
            _quartermaster.Ask(new Want
            {
                Kind = WantKind.Building, Type = lost.Type, Count = Have(lost.Type) + 1, Near = placed ? lost.At : null,
                Reason = "rebuilding what was destroyed",
            });
            _state.Standing.Remove(lost);
            _state.Rebuilding.Add(lost.Type);
        }
    }

    bool EnemyNear(Vector2 at) => _view.Contacts.Any(c => _view.Stats.Units[c.Type].Range > 0 && _view.SecondsSince(c.SeenAt) < 120
        && Vector2.Distance(c.Pos, at) < Rules.RebuildSafeMeters);

    // ---- Mines ----

    void ReplaceEmptied()
    {
        foreach (var mine in _view.OwnBuildings)
        {
            if (!mine.Complete || Digs(mine.Type) < 0 || _state.Replaced.Contains(mine.Id) || _view.DepositShare(mine) >= Rules.EmptyShare) continue;
            _state.Replaced.Add(mine.Id);
            _quartermaster.Ask(new Want
            {
                Kind = WantKind.Building, Type = mine.Type, Count = Have(mine.Type) + 1, Reason = $"its {Def(mine.Type).Name.ToLowerInvariant()} is running out",
            });
        }
    }

    /// <summary>A mine or well for the good it is shortest of, on the nearest patch nothing of its own stands on.</summary>
    void Expand()
    {
        if (_quartermaster.Income is not { } income) return;
        // Nothing new while the last is still to be built.
        if (_state.Wants.Exists(w => w.Kind != WantKind.Unit && w.Kind != WantKind.Route && Digs(w.Type) >= 0)
            || _view.OwnBuildings.Any(b => !b.Complete && Digs(b.Type) >= 0)) return;
        // Fuel is made, not dug: when it runs short another refinery is wanted, and what feeds it follows by itself.
        int fuel = _view.Data.Good("fuel"), refinery = _view.Data.Buildings.FindIndex(b => b.Id == "refinery");
        if (refinery >= 0 && _view.Stock(fuel) < Rules.Plenty && income.Net(fuel) <= 0 && Have(refinery) < Rules.Refineries)
        {
            _quartermaster.Ask(new Want { Kind = WantKind.Building, Type = refinery, Count = Have(refinery) + 1, Reason = "short of fuel" });
            return;
        }
        var types = Enumerable.Range(0, _view.Data.Buildings.Count).Where(t => Def(t).Buildable && Digs(t) >= 0);
        foreach (int type in types.OrderBy(t => _view.Stock(Digs(t)) + income.Net(Digs(t)) * 2).ThenBy(t => t))
        {
            int good = Digs(type);
            if (_view.Stock(good) >= Rules.Plenty || income.Net(good) > 0) continue;
            if (_view.OwnBuildings.Count(b => b.Type == type && _view.DepositShare(b) >= Rules.EmptyShare) >= Rules.MinesPerGood) continue;
            var patches = _map().Sites
                .Where(s => s.Good == good && s.FromHome < float.MaxValue && s.FromHome <= s.FromEnemy * 1.25f && !EnemyNear(s.Center)
                    && !_view.OwnBuildings.Any(b => b.Type == type && Vector2.Distance(b.Center, s.Center) < 50)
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
}
