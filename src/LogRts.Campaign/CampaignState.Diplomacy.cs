namespace LogRts.Campaign;

/// <summary>What changed the relations between two nations.</summary>
public enum RelationCause { Delivery, Gift, BrokenAgreement, Embargo, Attack, Aggression, Event, Joined }

/// <summary>The treaties between a major nation and a local one, each including those before it.</summary>
public enum TreatyLevel { None, Trade, Passage, Alliance }

/// <summary>One change to the relations of two nations: all of one cause in one turn. The lower index is first.</summary>
public sealed class RelationChange
{
    public int A { get; set; }
    public int B { get; set; }
    public int Turn { get; set; }
    public RelationCause Cause { get; set; }
    public int Amount { get; set; }
}

/// <summary>What a major nation has signed with a local one.</summary>
public sealed class Treaty
{
    public int Major { get; set; }
    public int Local { get; set; }
    public TreatyLevel Level { get; set; }
    /// <summary>Relations were too low for it last turn: if they still are at the end of this one, its highest part ends.</summary>
    public bool Warned { get; set; }
    /// <summary>The turn an ally next sends vehicles.</summary>
    public int NextAid { get; set; }
}

/// <summary>A gift that has arrived.</summary>
public sealed class Gift
{
    public int From { get; set; }
    public int To { get; set; }
    public int Turn { get; set; }
    public float Money { get; set; }
    /// <summary>-1 for money.</summary>
    public int Good { get; set; } = -1;
    public float Amount { get; set; }
    /// <summary>What it did to relations.</summary>
    public int Points { get; set; }
}

public sealed partial class CampaignState
{
    /// <summary>The latest changes to relations, for each pair of nations.</summary>
    public List<RelationChange> RelationLog { get; set; } = new();
    public List<Treaty> Treaties { get; set; } = new();
    public List<Gift> Gifts { get; set; } = new();
    /// <summary>Agreements that have ended, the latest last.</summary>
    public List<Agreement> PastAgreements { get; set; } = new();
}
