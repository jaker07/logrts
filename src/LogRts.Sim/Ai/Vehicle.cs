using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>One of its own vehicles at the strategist's last look: what it counted for and where it was.</summary>
public sealed class Vehicle
{
    public int Id { get; set; }
    public int Type { get; set; }
    public float Strength { get; set; }
    public Vector2 At { get; set; }
}
