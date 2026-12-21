using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>The commander's diary. Every decision of note goes in, with its reason; all its parts write to it.</summary>
public sealed class CommanderLog
{
    public const int MostEntries = 400;

    readonly CommanderState _state;
    readonly SideView _view;

    public CommanderLog(CommanderState state, SideView view) { _state = state; _view = view; }

    /// <summary>The part whose turn it is. The commander sets it.</summary>
    public string Part { get; set; } = "Commander";

    public void Write(string text, Vector2? at = null) => Add(text, at, false);

    /// <summary>A main move, for the result screen's account of what the enemy did (task 6.4). In plain words, as the
    /// side it is fighting would tell it: "your depot". Only the first few and the latest are kept.</summary>
    public void Moment(string text)
    {
        var rules = _view.Rules.Timeline;
        _state.Timeline.Add(new Moment { Tick = _view.Tick, Text = text });
        while (_state.Timeline.Count > rules.Most) _state.Timeline.RemoveAt(rules.KeepFirst);
    }

    /// <summary>For what would be said again at every turn: one line, with a count.</summary>
    public void Again(string text, Vector2? at = null) => Repeat(text, at, false);

    /// <summary>An order that was turned down. The same one again only raises the count.</summary>
    public void Refusal(string text, Vector2? at = null) => Repeat(text, at, true);

    void Repeat(string text, Vector2? at, bool refused)
    {
        // Amounts change from one time to the next ("need 80, have 61"); the problem is the same.
        string key = Key(text);
        var old = _state.Log.FindLast(e => e.Part == Part && e.Refused == refused && Key(e.Text) == key);
        if (old == null) { Add(text, at, refused); return; }
        old.Count++;
        old.LastTick = _view.Tick;
        old.Text = text;
        old.At = at;
    }

    static string Key(string text) => new(text.Where(c => !char.IsDigit(c) && c is not ('.' or '-')).ToArray());

    void Add(string text, Vector2? at, bool refused)
    {
        _state.Log.Add(new LogEntry { Tick = _view.Tick, LastTick = _view.Tick, Part = Part, Text = text, At = at, Refused = refused });
        if (_state.Log.Count > MostEntries) _state.Log.RemoveRange(0, _state.Log.Count - MostEntries);
    }
}
