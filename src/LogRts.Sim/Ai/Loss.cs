using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>A vehicle it lost: when, where it was last seen, and what it counted for.</summary>
public sealed class Loss
{
    public long Tick { get; set; }
    public int Type { get; set; }
    public float Strength { get; set; }
    public bool Armed { get; set; }
    public Vector2 At { get; set; }
}
