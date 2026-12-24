using System.Numerics;

namespace LogRts.Sim.Ai;

public enum GroupOrderKind : byte { Move, AttackMove, Attack }

/// <summary>An order to a group, which needs a path worked out, kept until it is its turn.</summary>
public sealed class GroupOrder
{
    public GroupOrderKind Kind { get; set; }
    public List<int> Units { get; set; } = new();
    public Vector2 To { get; set; }
    /// <summary>For a move: the formation it goes in, and the way it faces there; none is the way it arrives.</summary>
    public Formation Shape { get; set; }
    public Vector2 Facing { get; set; }
    /// <summary>For an attack: the enemy unit or building.</summary>
    public int Target { get; set; }
    /// <summary>Who gave it, for the log.</summary>
    public string Part { get; set; } = "";
}
