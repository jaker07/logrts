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
    /// <summary>For a raid on a transmitter it has located, the number of the fix; otherwise 0.</summary>
    public int Signal { get; set; }
    /// <summary>For a defense, the groups called to it.</summary>
    public List<int> Companies { get; set; } = new();
    /// <summary>When what it is about was last seen, and how strong the enemy there is taken to be.</summary>
    public long SeenAt { get; set; }
    public float Enemy { get; set; }
    public long OrderedAt { get; set; }

    // Assaults
    /// <summary>The base it draws on, where it gathers and fills up: the headquarters or a forward depot.</summary>
    public int Base { get; set; }
    /// <summary>Where a forward depot is to stand, if it needs one.</summary>
    public Vector2? DepotSite { get; set; }
    /// <summary>What it has to be at least as strong as.</summary>
    public float Need { get; set; }
    /// <summary>The most it has seen of the enemy at the target.</summary>
    public float Held { get; set; }
    /// <summary>When it began waiting: for more groups, for its supply after a win, or its rearguard.</summary>
    public long WaitSince { get; set; }
    /// <summary>Vehicles gone back to the supply trucks to fill up, or for the rearguard, those that leave last.</summary>
    public List<int> Resting { get; set; } = new();
    /// <summary>Gone on from an assault that won, without going home first.</summary>
    public bool FollowUp { get; set; }
    public bool Won { get; set; }
    /// <summary>How it went has been noted for the strategist.</summary>
    public bool Noted { get; set; }
    /// <summary>When it asked the scouts for a fresh look at the target from the look-out.</summary>
    public long LookAsked { get; set; }
    /// <summary>Why it isn't ready to set out yet, for the log and the debug view.</summary>
    public string Waiting { get; set; } = "";
    /// <summary>What it is after, in a few words: "their depot".</summary>
    public string What { get; set; } = "";
    /// <summary>How many set out, for the account of how it went.</summary>
    public int SetOut { get; set; }

    // Crossings, for assaults and raids
    /// <summary>A cell of each bridge on its way: when one has fallen it looks for another way.</summary>
    public List<int> Over { get; set; } = new();
    /// <summary>The pontoon bridge it has to lay first, or null; one it has laid, by a cell of its deck; and how many were shot down.</summary>
    public PontoonPlan? Pontoon { get; set; }
    public int Laid { get; set; }
    public int Sunk { get; set; }
    /// <summary>It waited for engineers in vain.</summary>
    public bool NoEngineers { get; set; }
    /// <summary>There is no way over the water that it knows of.</summary>
    public bool NoWay { get; set; }

    // Feints
    /// <summary>For an assault, the feint that goes ahead of it; for a feint, the assault it is for. 0 for neither.</summary>
    public int Partner { get; set; }
    /// <summary>For a feint, how long before the assault it goes; and for an assault, where its feint went, once it has.</summary>
    public float Lead { get; set; }
    public string Feinted { get; set; } = "";
}
