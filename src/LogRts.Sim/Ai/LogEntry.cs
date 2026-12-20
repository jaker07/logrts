using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>One line of the commander's log: what it decided, and why.</summary>
public sealed class LogEntry
{
    public long Tick { get; set; }
    public string Part { get; set; } = "";
    public string Text { get; set; } = "";
    public Vector2? At { get; set; }
    /// <summary>How often this has been said, for lines that would otherwise repeat, and when last.</summary>
    public int Count { get; set; } = 1;
    public long LastTick { get; set; }
    /// <summary>An order the simulation turned down.</summary>
    public bool Refused { get; set; }
}
