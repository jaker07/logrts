using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>Somewhere the scouts go to look.</summary>
public sealed class PlaceSeen
{
    public Vector2 At { get; set; }
    /// <summary>0 its own deposits and the middle, 1 where the enemy may be building, 2 round the enemy's base.</summary>
    public int Tier { get; set; }
    public long SeenAt { get; set; }
    /// <summary>Left alone until then: a scout was driven off it, or couldn't get there.</summary>
    public long AvoidUntil { get; set; }
    /// <summary>Where a raider may find what it is after (<see cref="Mission.Search"/>). Those come before all others.</summary>
    public bool Search { get; set; }
    /// <summary>Why another part wants it looked at, or null.</summary>
    public string? Why { get; set; }
}
