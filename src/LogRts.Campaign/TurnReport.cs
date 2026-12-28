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
    /// <summary>No longer raised: goods aren't sent by hand. It stays, as saves hold these as numbers.</summary>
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
    /// <summary>A force reached a region.</summary>
    Moved,
    /// <summary>An offensive or raid was fought. Nation attacked, Region is the target, Note the kind and outcome.</summary>
    Operation,
    /// <summary>The same as the nation that was attacked saw it. Note is its outcome.</summary>
    Attacked,
    /// <summary>One of the turn's smaller fights. Nation came out better, Region is where the other side stood.</summary>
    Clash,
    /// <summary>What a nation lost in a fight. Item is the vehicle, Amount how many.</summary>
    Destroyed,
    /// <summary>A region changed hands: Nation took it, Item is the nation that lost it.</summary>
    Taken,
    /// <summary>A force had nowhere to fall back to. Amount is how many vehicles were lost with it.</summary>
    ForceLost,
    /// <summary>A region is being built up.</summary>
    Buildup,
    /// <summary>War support at the end of the turn. Amount is where it stands, Note what changed it.</summary>
    WarSupport,
    /// <summary>An event has come and waits for a choice. Item is the event, Note its title.</summary>
    Event,
    /// <summary>A choice was made. Item is the event, Note the choice.</summary>
    EventChoice,
    /// <summary>A local nation joined a side: Nation is the one that joined, Note whose side.</summary>
    Joined,
    /// <summary>Why the computer did something. Not for the player to see.</summary>
    Reason,
    /// <summary>The war is over. Nation won, or -1; Note says how.</summary>
    WarOver,
    /// <summary>Crews weren't all paid, so war support fell and the vehicle plants stand. Amount is the share missing.</summary>
    CrewsUnpaid, // added at the end: saves hold these as numbers
    /// <summary>A facility was wrecked in a played battle. Item is the building, Amount the damage, Note how many of its
    /// buildings were destroyed.</summary>
    FacilityWrecked,
    /// <summary>The same for the roads, by their bridges: Note is how many came down.</summary>
    BridgesWrecked,
    /// <summary>Amount is how many bunkers were destroyed, Note the levels of fortification lost with them.</summary>
    BunkersWrecked,
    /// <summary>A raid burned this share of the region's stock.</summary>
    StockBurned,
    /// <summary>Amount is the money paid for the goods bought for a battle that arrived.</summary>
    SuppliesPaid,
    /// <summary>The region's research laboratory was wrecked by this share.</summary>
    LabWrecked,
    /// <summary>A gift arrived. Item is who got it, Note their name, Good the good or -1, Amount what it was worth.</summary>
    GiftSent,
    /// <summary>A treaty was signed. Item is its level, Note the nation.</summary>
    TreatySigned,
    /// <summary>Relations are too low for a treaty: it lapses next turn unless they recover. Item is its level.</summary>
    TreatyWarned,
    /// <summary>A treaty ended. Item is its level, Note the nation and why.</summary>
    TreatyEnded,
    /// <summary>An ally's vehicles reached the pool. Item is the unit, Amount how many, Note the ally.</summary>
    AllyVehicles,
    /// <summary>A force marched home from land it may no longer be in. Amount is its vehicles.</summary>
    SentHome,
    /// <summary>A battle brought down all the bridges of a region, which took it, or one behind it, off the rail grid.</summary>
    OffTheGrid,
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
