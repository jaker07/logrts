using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>A place where a forward depot was wanted and couldn't be begun.</summary>
public sealed class FailedSite
{
    public Vector2 At { get; set; }
    public long Tick { get; set; }
}
