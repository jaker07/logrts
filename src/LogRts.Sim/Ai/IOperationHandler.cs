namespace LogRts.Sim.Ai;

/// <summary>Runs every operation of one kind. Milestones 4 to 6 add one for each.</summary>
public interface IOperationHandler
{
    OperationKind Kind { get; }
    /// <summary>One step of one operation. Moves it on with <see cref="OperationRunner.Advance"/>.</summary>
    void Tick(Operation op);
}
