namespace LogRts.Campaign;

/// <summary>Buy goods on the world market, delivered home.</summary>
public sealed class BuyGoods : CampaignOrder
{
    public int Good { get; set; }
    public float Amount { get; set; }
    public override TurnStep Step => TurnStep.Trade;

    public override string? Refusal(CampaignSim sim, int nation)
    {
        if (!sim.Data.Nations[nation].Def.Major) return "Only the major nations use the world market";
        if (Good < 0 || Good >= sim.Data.Game.Goods.Count) return "There is no such good";
        if (!float.IsFinite(Amount) || Amount <= 0) return "Say how much to buy";
        if (sim.State.Nations[nation].Goods[Good] + Amount > sim.Data.Rules.Storage.Home) return "There is no room for that much";
        return sim.Cost(Good, Amount) <= sim.State.Nations[nation].Money ? null : "There isn't money enough";
    }

    internal override void Apply(CampaignSim sim, int nation) => sim.Buy(nation, Good, Amount);
}

/// <summary>Sell goods from home on the world market.</summary>
public sealed class SellGoods : CampaignOrder
{
    public int Good { get; set; }
    public float Amount { get; set; }
    public override TurnStep Step => TurnStep.Trade;

    public override string? Refusal(CampaignSim sim, int nation)
    {
        if (!sim.Data.Nations[nation].Def.Major) return "Only the major nations use the world market";
        if (Good < 0 || Good >= sim.Data.Game.Goods.Count) return "There is no such good";
        if (!float.IsFinite(Amount) || Amount <= 0) return "Say how much to sell";
        return Amount <= sim.State.Nations[nation].Goods[Good] ? null : "There isn't that much at home";
    }

    internal override void Apply(CampaignSim sim, int nation) => sim.Sell(nation, Good, Amount);
}

/// <summary>Take up an offer: an agreement for goods, or vehicles outright.</summary>
public sealed class AcceptOffer : CampaignOrder
{
    public int Offer { get; set; }
    public override TurnStep Step => TurnStep.Trade;

    public override string? Refusal(CampaignSim sim, int nation)
    {
        var offer = sim.State.Offers.Find(o => o.Id == Offer && (o.Buyer == nation || CampaignSim.IsSale(o, nation)));
        if (offer == null) return "That offer is no longer open";
        if (CampaignSim.IsSale(offer, nation))
        {
            if (!sim.CanTrade(nation, offer.Buyer)) return $"{sim.Data.Nations[offer.Buyer].Def.Name} won't trade with you";
            return sim.SaleRouteExists(nation, offer.Buyer) ? null : "There is no way to get goods to them";
        }
        if (!sim.CanTrade(nation, offer.Seller)) return $"{sim.Data.Nations[offer.Seller].Def.Name} won't trade with you";
        if (offer.Unit < 0) return null;
        if (offer.Amount * offer.Price > sim.State.Nations[nation].Money) return "There isn't money enough";
        if (offer.Amount * sim.Data.Game.Units[offer.Unit].Crew > sim.State.Nations[nation].Manpower) return "There aren't people enough to crew them";
        return sim.RouteExists(nation, offer.Seller) ? null : "There is no way to bring them in";
    }

    internal override void Apply(CampaignSim sim, int nation) => sim.Accept(sim.State.Offers.Find(o => o.Id == Offer && (o.Buyer == nation || CampaignSim.IsSale(o, nation)))!);
}

/// <summary>Break off an agreement.</summary>
public sealed class CancelAgreement : CampaignOrder
{
    public int Agreement { get; set; }

    public override string? Refusal(CampaignSim sim, int nation) =>
        sim.State.Agreements.Any(a => a.Id == Agreement && (a.Buyer == nation || a.Seller == nation)) ? null : "There is no such agreement";

    internal override void Apply(CampaignSim sim, int nation)
    {
        var agreement = sim.State.Agreements.Find(a => a.Id == Agreement)!;
        sim.State.Agreements.Remove(agreement);
        sim.ChangeRelations(nation, agreement.Seller == nation ? agreement.Buyer : agreement.Seller, sim.Data.Rules.Relations.ForCancel);
    }
}

/// <summary>Stop all trade with a nation and close your lands to its goods, or lift that again.</summary>
public sealed class Embargo : CampaignOrder
{
    public int Nation { get; set; }
    public bool Lift { get; set; }

    public override string? Refusal(CampaignSim sim, int nation)
    {
        if (Nation < 0 || Nation >= sim.Data.Nations.Count || Nation == nation) return "There is no such nation";
        return sim.State.Nations[nation].Embargoes[Nation] == !Lift ? (Lift ? "There is no embargo to lift" : "There is an embargo already") : null;
    }

    internal override void Apply(CampaignSim sim, int nation)
    {
        sim.State.Nations[nation].Embargoes[Nation] = !Lift;
        if (Lift) return;
        sim.State.Agreements.RemoveAll(a => a.Buyer == nation && a.Seller == Nation || a.Buyer == Nation && a.Seller == nation);
        sim.ChangeRelations(nation, Nation, sim.Data.Rules.Relations.ForEmbargo);
    }
}
