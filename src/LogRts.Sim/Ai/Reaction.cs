namespace LogRts.Sim.Ai;

/// <summary>
/// The delay before it reacts to something new (AI_OPPONENT.md, section 12). An enemy vehicle or building it sees for
/// the first time reaches the strategist and the operations only after a time the level draws, once for each. What
/// the vehicles do on their own, shoot back and turn from guns, isn't held up: this only filters what the deciding
/// parts read (<see cref="SideView.Reacted"/>). When one has been out of memory it is new again.
/// What it has noticed is in the state, so a loaded battle goes on as the original would have.
/// </summary>
public sealed class Reaction
{
    readonly CommanderState _state;
    readonly SideView _view;
    readonly Dictionary<int, Noticed> _index = new();

    public Reaction(CommanderState state, SideView view)
    {
        _state = state;
        _view = view;
    }

    AiRules.DifficultyDef Level => _view.Rules.Difficulties[_state.Difficulty];

    /// <summary>Sorts what is known into what it has had time to react to, and notes what is new.</summary>
    internal void Apply(IReadOnlyList<Contact> contacts, IReadOnlyList<BuildingContact> buildings, IReadOnlyList<SignalContact> signals,
        List<Contact> reactedContacts, List<BuildingContact> reactedBuildings, List<SignalContact> reactedSignals)
    {
        var react = Level.ReactSeconds;
        if (react[1] <= 0)
        {
            reactedContacts.AddRange(contacts);
            reactedBuildings.AddRange(buildings);
            reactedSignals.AddRange(signals);
            return;
        }
        _index.Clear();
        foreach (var n in _state.Noticed) _index[n.Id] = n;
        long now = _view.Tick;
        bool Ready(int id)
        {
            if (!_index.TryGetValue(id, out var n))
            {
                n = new Noticed { Id = id, ReactAt = now + (long)(_state.Rng.Range(react[0], react[1]) * 10) };
                _state.Noticed.Add(n);
                _index[id] = n;
            }
            return n.ReactAt <= now;
        }
        foreach (var c in contacts)
            if (Ready(c.Id)) reactedContacts.Add(c);
        foreach (var b in buildings)
            if (Ready(b.Id)) reactedBuildings.Add(b);
        // By the number of the fix: which vehicle it is may not be known yet.
        foreach (var s in signals)
            if (Ready(s.Number)) reactedSignals.Add(s);
        // Whatever it no longer knows of is forgotten, now and then.
        if (now % 100 == 0 && _state.Noticed.Count > contacts.Count + buildings.Count + signals.Count)
        {
            var known = new HashSet<int>(contacts.Count + buildings.Count);
            foreach (var c in contacts) known.Add(c.Id);
            foreach (var b in buildings) known.Add(b.Id);
            foreach (var s in signals) known.Add(s.Number);
            _state.Noticed.RemoveAll(n => !known.Contains(n.Id));
        }
    }
}
