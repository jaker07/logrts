namespace LogRts.Campaign;

public sealed partial class CampaignRules
{
    public GiftRules Gifts { get; set; } = new();
    public TreatyRules Treaties { get; set; } = new();
}

public sealed class GiftRules
{
    /// <summary>What a gift must be worth, at market prices, to warm relations by one.</summary>
    public float PerPoint { get; set; }
    /// <summary>The share of that left for each earlier gift to the same nation within <see cref="Turns"/> turns.</summary>
    public float Falloff { get; set; }
    public int Turns { get; set; }
    /// <summary>The most gifts to one nation can warm relations in a turn.</summary>
    public int Cap { get; set; }
}

public sealed class TreatyRules
{
    /// <summary>The relations each treaty needs to be signed.</summary>
    public int Trade { get; set; }
    public int Passage { get; set; }
    public int Alliance { get; set; }
    /// <summary>How far below that relations may fall before a treaty is in danger.</summary>
    public int Slack { get; set; }
    /// <summary>What a trade treaty takes off what you pay and adds to what you get, as a share.</summary>
    public float Better { get; set; }
    /// <summary>Its agreements last this many times as long.</summary>
    public float Longer { get; set; }
    /// <summary>An ally sends vehicles this often.</summary>
    public int AidTurns { get; set; }

    public int Needed(TreatyLevel level) => level switch
    {
        TreatyLevel.Trade => Trade,
        TreatyLevel.Passage => Passage,
        TreatyLevel.Alliance => Alliance,
        _ => -100,
    };
}
