namespace LogRts.Sim.Ai;

/// <summary>Starts operations, gives each to the handler for its kind, and clears away those that are done.</summary>
public sealed class OperationRunner
{
    readonly CommanderState _state;
    readonly SideView _view;
    readonly CommanderLog _log;
    readonly List<IOperationHandler> _handlers = new();

    public OperationRunner(CommanderState state, SideView view, CommanderLog log) { _state = state; _view = view; _log = log; }

    /// <summary>Called when the commander is put together. One handler for each kind.</summary>
    public void Add(IOperationHandler handler)
    {
        if (_handlers.Exists(h => h.Kind == handler.Kind)) throw new InvalidOperationException($"Two handlers for {handler.Kind}");
        _handlers.Add(handler);
    }

    /// <summary>Begins an operation. The caller fills in what it is and why; this, its number and first phase.</summary>
    public void Start(Operation op)
    {
        op.Id = _state.NextOperation++;
        op.Phase = OperationPhase.Gather;
        op.PhaseSince = _view.Tick;
        _state.Operations.Add(op);
        _log.Write($"{op.Kind} {op.Id} begins: {op.Why}", op.Target);
    }

    public void Advance(Operation op, OperationPhase phase, string why)
    {
        if (phase <= op.Phase) throw new InvalidOperationException($"{op.Kind} can't go from {op.Phase} to {phase}");
        op.Phase = phase;
        op.PhaseSince = _view.Tick;
        _log.Write($"{op.Kind} {op.Id}, {phase.ToString().ToLowerInvariant()}: {why}", op.Target);
    }

    internal void Tick()
    {
        // A handler may start another operation while it runs: that one gets its first turn next time.
        foreach (var op in _state.Operations.ToArray())
        {
            // One that another part has ended meanwhile is only waiting to be cleared away.
            if (op.Phase == OperationPhase.Done) continue;
            if (_handlers.Find(h => h.Kind == op.Kind) is { } handler) handler.Tick(op);
            else Advance(op, OperationPhase.Done, "nobody knows how to do that yet");
        }
        _state.Operations.RemoveAll(o => o.Phase == OperationPhase.Done);
    }
}
