using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>A place and a time: where enemy trucks have been seen, or where it has raided.</summary>
public sealed class TargetSeen
{
    public Vector2 At { get; set; }
    public long Tick { get; set; }
}
