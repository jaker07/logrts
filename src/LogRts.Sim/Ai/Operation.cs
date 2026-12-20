using System.Numerics;

namespace LogRts.Sim.Ai;

public enum OperationKind : byte { Scout, Raid, Defend, Assault, Feint }

/// <summary>In order: an operation only ever goes forward, though it may skip some.</summary>
public enum OperationPhase : byte { Gather, Approach, Strike, Withdraw, Done }

/// <summary>Something a group has been sent to do. Made by the scouts, the strategist or base defense; run by its
/// kind's <see cref="IOperationHandler"/>.</summary>
public sealed class Operation
{
    public int Id { get; set; }
    public OperationKind Kind { get; set; }
    public OperationPhase Phase { get; set; }
    public long PhaseSince { get; set; }
    /// <summary>The group doing it.</summary>
    public int Company { get; set; }
    public int TargetBuilding { get; set; }
    public Vector2 Target { get; set; }
    /// <summary>Where the group gathers first.</summary>
    public Vector2 Staging { get; set; }
    public List<Vector2> Waypoints { get; set; } = new();
    public int NextWaypoint { get; set; }
    public float StrengthAtStart { get; set; }
    public string Why { get; set; } = "";
    /// <summary>For a scout, the vehicle.</summary>
    public int Unit { get; set; }
    /// <summary>For a raid, the vehicles that go.</summary>
    public List<int> Units { get; set; } = new();
    /// <summary>For a defense, the groups called to it.</summary>
    public List<int> Companies { get; set; } = new();
    /// <summary>When what it is about was last seen, and how strong the enemy there is taken to be.</summary>
    public long SeenAt { get; set; }
    public float Enemy { get; set; }
    public long OrderedAt { get; set; }
}
