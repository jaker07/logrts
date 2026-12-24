namespace LogRts.Campaign;

/// <summary>Money, or goods from what you have to spare, to a local nation. Its relations with you warm.</summary>
public sealed class GiveGift : CampaignOrder
{
    public int To { get; set; }
    public float Money { get; set; }
    /// <summary>-1 for a gift of money.</summary>
    public int Good { get; set; } = -1;
    public float Amount { get; set; }
    public override TurnStep Step => TurnStep.Trade;

    public override string? Refusal(CampaignSim sim, int nation) => sim.GiftRefusal(nation, this);
    internal override void Apply(CampaignSim sim, int nation) => sim.Deliver(nation, this);
}

/// <summary>Sign the next treaty with a local nation: a trade treaty, right of passage, then an alliance.</summary>
public sealed class SignTreaty : CampaignOrder
{
    public int Nation { get; set; }
    public override TurnStep Step => TurnStep.Trade;

    public override string? Refusal(CampaignSim sim, int nation) => sim.TreatyRefusal(nation, Nation);
    internal override void Apply(CampaignSim sim, int nation) => sim.Sign(nation, Nation);
}
