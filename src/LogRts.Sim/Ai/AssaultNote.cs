using System.Numerics;

namespace LogRts.Sim.Ai;

public enum AssaultOutcome : byte { Won, Failed, CalledOff, NotReady }

/// <summary>How an assault went, so that the next one asks for more and tries another way after a failure.</summary>
public sealed class AssaultNote
{
    public long Tick { get; set; }
    public Vector2 Target { get; set; }
    public int TargetBuilding { get; set; }
    /// <summary>The most it saw of the enemy there, and what it went with.</summary>
    public float Held { get; set; }
    public float Sent { get; set; }
    public AssaultOutcome Outcome { get; set; }
    /// <summary>The way it went.</summary>
    public List<Vector2> Way { get; set; } = new();
}
