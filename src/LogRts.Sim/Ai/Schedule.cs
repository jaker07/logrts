namespace LogRts.Sim.Ai;

/// <summary>
/// When raids start, until the strategist takes that over: from the level's earliest minute, with a few minutes
/// between one and the next.
/// </summary>
public sealed class Schedule
{
    readonly CommanderState _state;
    readonly SideView _view;
    readonly RaidHandler _raids;

    public Schedule(CommanderState state, SideView view, RaidHandler raids)
    {
        _state = state;
        _view = view;
        _raids = raids;
    }

    public void Think()
    {
        _raids.Watch();
        var level = _view.Data.AiRules.Difficulties[_state.Difficulty];
        if (_view.Seconds < level.FirstRaidMinute * 60 || _view.Tick < _state.NextRaidAt) return;
        if (_state.Operations.Count(o => o.Kind == OperationKind.Raid) >= level.Operations) return;
        if (!_raids.Start()) return;
        var gap = _view.Rules.Raids.GapMinutes;
        _state.NextRaidAt = _view.Tick + (long)(_state.Rng.Range(gap[0], gap[1]) * 600);
    }
}
