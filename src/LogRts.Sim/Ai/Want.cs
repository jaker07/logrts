using System.Numerics;

namespace LogRts.Sim.Ai;

public enum WantKind : byte { Building, Unit, Route, Depot }

/// <summary>Something the commander means to have. Any part may ask for one, through the quartermaster.</summary>
public sealed class Want
{
    public WantKind Kind { get; set; }
    /// <summary>A building type, a unit type, or for a route the good it should carry.</summary>
    public int Type { get; set; }
    /// <summary>How many to have in all, not how many more. Not used for a depot, which is about a place.</summary>
    public int Count { get; set; } = 1;
    public string Reason { get; set; } = "";
    /// <summary>Where it should stand. Unset: near the headquarters.</summary>
    public Vector2? Near { get; set; }
    /// <summary>Part of the opening.</summary>
    public bool Opening { get; set; }
}
