namespace LogRts.Campaign;

public enum ReportKind
{
    /// <summary>A turn has ended and the next has begun.</summary>
    NewTurn,
    /// <summary>An order could no longer be carried out when its step came.</summary>
    OrderDropped,
    /// <summary>A facility or line ran short. Item is the building, Good what it lacked, Amount the share it managed.</summary>
    Short,
    /// <summary>There was no room for this much of a good, over all of a nation's places.</summary>
    Lost,
    /// <summary>Less than was ordered could be sent. Amount is what arrived.</summary>
    SentShort,
    /// <summary>Vehicles reached a region. Item is the unit, Amount how many.</summary>
    VehiclesSent,
    /// <summary>Vehicles that couldn't go stay in the pool. Item is the unit, Amount how many.</summary>
    VehiclesLeft,
    /// <summary>Vehicles were finished. Item is the unit, Amount how many.</summary>
    Built,
    /// <summary>A line stood idle for want of people to crew its vehicles. Item is the unit.</summary>
    NoCrews,
    /// <summary>A force got less than it needed. Good is what was short, Amount the share it got.</summary>
    Unsupplied,
    /// <summary>A technology was finished. Item is the technology.</summary>
    Researched,
    /// <summary>Goods arrived under an agreement.</summary>
    Delivered,
    /// <summary>Less arrived than agreed; Note says why.</summary>
    DeliveryShort,
    AgreementEnded,
    /// <summary>Vehicles are for sale. Item is the unit, Amount how many.</summary>
    ArmsOffered,
    ArmsBought,
    /// <summary>A project stood still for want of a good. Note is the kind of work, Item the building.</summary>
    ProjectWaits,
    /// <summary>A project was finished. Note is the kind of work, Item the building.</summary>
    Completed,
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
    /// <summary>A building, vehicle or technology, as the kind says.</summary>
    public int Item { get; set; } = -1;
    /// <summary>Why, where the kind alone doesn't say.</summary>
    public string? Note { get; set; }
}
