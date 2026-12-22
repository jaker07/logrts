namespace LogRts.Campaign;

public enum ReportKind
{
    /// <summary>A turn has ended and the next has begun.</summary>
    NewTurn,
    /// <summary>An order could no longer be carried out when its step came.</summary>
    OrderDropped,
}

/// <summary>One thing that happened in a turn, for the interface and the logs.</summary>
public sealed class TurnReport
{
    public ReportKind Kind { get; set; }
    /// <summary>The turn it happened in.</summary>
    public int Turn { get; set; }
    /// <summary>-1 for none, as with the others below.</summary>
    public int Nation { get; set; } = -1;
    public int Region { get; set; } = -1;
    public int Good { get; set; } = -1;
    public float Amount { get; set; }
    /// <summary>Why, where the kind alone doesn't say.</summary>
    public string? Note { get; set; }
}
