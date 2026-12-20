namespace LogRts.Sim.Ai;

/// <summary>
/// The one thing it gets for nothing (AI_OPPONENT.md, section 7): when nothing has been paid for or finished in a
/// long while and the first want can't be paid, what is missing, a little at a time and only a few times. Every
/// rescue is logged; many of them in test battles mean a planning bug.
/// </summary>
public sealed class RescueRule
{
    readonly CommanderState _state;
    readonly SideView _view;
    readonly Orders _orders;
    readonly CommanderLog _log;
    readonly Quartermaster _quartermaster;

    public RescueRule(CommanderState state, SideView view, Orders orders, CommanderLog log, Quartermaster quartermaster)
    {
        _state = state;
        _view = view;
        _orders = orders;
        _log = log;
        _quartermaster = quartermaster;
    }

    public void Think()
    {
        var rules = _view.Rules.Rescue;
        // Paid for: a site or an order more than before. Finished: a building or a vehicle more.
        int sites = _view.OwnBuildings.Count, done = _view.OwnBuildings.Count(b => b.Complete), ordered = _view.OwnBuildings.Sum(b => b.Queue.Count);
        int newest = 0;
        foreach (var u in _view.Own) newest = Math.Max(newest, u.Id);
        if (sites > _state.Sites || done > _state.Done || ordered > _state.Ordered || newest > _state.NewestUnit) _state.ProgressAt = _view.Tick;
        (_state.Sites, _state.Done, _state.Ordered, _state.NewestUnit) = (sites, done, ordered, Math.Max(newest, _state.NewestUnit));

        if (_view.SecondsSince(_state.ProgressAt) < rules.StuckSeconds) return;
        var given = _state.Rescues.Select(r => r.Tick).Distinct().ToList();
        if (given.Count >= rules.Most || given.Count > 0 && _view.SecondsSince(given[^1]) < rules.GapSeconds) return;
        var want = _state.Wants.Find(w => w.Kind != WantKind.Route);
        if (want == null) return;
        var missing = _quartermaster.Missing();
        var names = new List<string>();
        string why = $"stuck for {_view.SecondsSince(_state.ProgressAt):0} s wanting {want.Reason}";
        for (int g = 0; g < missing.Length; g++)
        {
            float amount = MathF.Min(rules.PerGood, MathF.Ceiling(missing[g]));
            if (amount <= 0 || _orders.Rescue(g, amount) != null) continue;
            string good = _view.Data.Goods[g].Name.ToLowerInvariant();
            _state.Rescues.Add(new Rescue { Tick = _view.Tick, Good = _view.Data.Goods[g].Id, Amount = amount, Why = why });
            names.Add($"{amount:0} {good}");
        }
        if (names.Count == 0) return;
        _log.Write($"Rescued with {string.Join(", ", names)}: {why}");
        _state.ProgressAt = _view.Tick;
    }
}
