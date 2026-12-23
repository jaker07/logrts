using LogRts.Campaign;

namespace LogRts.SimTests;

/// <summary>Local nations buy (PHASE5.md, D1).</summary>
public static partial class Tests
{
    static int LocalC => Campaign.Nation("local_c");

    public static void ALocalNationOffersToBuy()
    {
        var sim = NewCampaign();
        // Every local nation wants two or three goods that nothing of its own makes.
        foreach (var nation in Campaign.Nations.Where(n => !n.Def.Major))
        {
            int index = Campaign.Nation(nation.Def.Id);
            var made = Campaign.Theater.Regions.Where(r => r.Owner == index)
                .SelectMany(r => Data.Buildings.Where((b, i) => r.Facilities[i] > 0 && b.Recipe != null))
                .SelectMany(b => Data.Recipe(b.Recipe!).Outputs.Keys).ToHashSet();
            Check(nation.Def.Wants.Count is 2 or 3, $"{nation.Def.Id} wants {nation.Def.Wants.Count} goods");
            Check(!nation.Def.Wants.Keys.Any(made.Contains), $"{nation.Def.Id} wants what it makes");
        }

        var sales = sim.State.Offers.Where(o => CampaignSim.IsSale(o, West)).ToList();
        Check(sales.Count == 6, $"both nations on terms with the west offer to buy ({sales.Count} offers)");
        Check(sim.View(West).Offers.Count(o => CampaignSim.IsSale(o, West)) == 6, "and it sees them");
        Check(!sales.Any(o => o.Buyer == Campaign.Nation("local_b")), "one on bad terms offers nothing");
        var steel = sales.Single(o => o.Buyer == LocalA && o.Good == Good("steel"));
        Near(steel.Amount, Campaign.Nations[LocalA].Wants[Good("steel")], 0, "the amount for a turn is what it wants");
        Near(steel.Price, sim.PriceOf(Good("steel")) * Campaign.Market.Agreement.BuyPrice, 0.001f, "at more than the market's price");
        Check(steel.Price > sim.Proceeds(Good("steel"), 1) * 2, "and far more than the market pays");

        // What one has taken up isn't offered to the other; an agreement covers the want.
        var fuel = sales.Single(o => o.Buyer == LocalC && o.Good == Good("fuel"));
        Check(sim.State.Offers.Any(o => CampaignSim.IsSale(o, East) && o.Buyer == LocalC && o.Good == fuel.Good), "the east is offered it too");
        sim.Accept(fuel);
        Check(!sim.State.Offers.Any(o => o.Buyer == LocalC && o.Good == fuel.Good), "once taken it is gone");
        sim.MakeOffers();
        Check(!sim.State.Offers.Any(o => o.Buyer == LocalC && o.Good == fuel.Good), "and isn't offered again while it runs");
    }

    /// <summary>The west sends local_a, two steps inland, steel from home.</summary>
    static (CampaignSim Sim, Agreement Agreement) Selling(params string[] west)
    {
        var sim = Quiet();
        OnlyHolds(sim, west);
        sim.State.Regions[At("stonefell")].Controller = LocalA;
        Give(sim, CampaignSim.Home, ("steel", 2000));
        var agreement = new Agreement { Id = 9000, Seller = West, Buyer = LocalA, Good = Good("steel"), Amount = 300, Price = 2, TurnsLeft = 3 };
        sim.State.Agreements.Add(agreement);
        return (sim, agreement);
    }

    public static void ADeliveryPaysAndWarmsRelations()
    {
        var (sim, _) = Selling("cadmere", "norvale");
        var west = sim.State.Nations[West];
        float money = west.Money;
        int relations = west.Relations[LocalA];
        Near(sim.View(West).MoneyOutlook().Recurring, 600, 0.01f, "the money to come is counted");
        sim.Trade();
        Near(Home(sim, "steel"), 1700, 0.5f, "it goes from home");
        Near(west.Money - money, 600, 1, "and is paid for as it arrives");
        Near(Stock(sim, "stonefell", "steel"), 0, 0.01f, "the buyer uses it up");
        Check(west.Relations[LocalA] == relations + Campaign.Rules.Relations.ForDelivery, "a delivery warms relations");
        Check(sim.State.Reports.Any(r => r.Kind == ReportKind.Delivered && r.Nation == West), "and the seller hears of it");

        // What is kept back stays, and only what goes is paid for.
        west.Keep[Good("steel")] = 1600;
        money = west.Money;
        sim.Trade();
        Near(Home(sim, "steel"), 1600, 0.5f, "what is kept stays");
        Near(west.Money - money, 200, 1, "paid for what went");
        Check(sim.State.Reports.Any(r => r.Kind == ReportKind.DeliveryShort && r.Note!.Contains("none to send")), "and the rest is reported");

        Check(sim.Give(West, new CancelAgreement { Agreement = 9000 }) == null, "the seller can break it off");
        Carry(sim);
        Check(sim.State.Agreements.Count == 0 && west.Relations[LocalA] < relations + 2, "which the buyer takes badly");
    }

    public static void NoRouteNoSale()
    {
        // Norvale belongs to a nation that lets nothing through, so nothing reaches Stonefell.
        var (sim, agreement) = Selling("cadmere");
        var offer = new Offer { Id = 9001, Seller = West, Buyer = LocalA, Good = Good("parts"), Amount = 100, Price = 3, Turns = 6 };
        sim.State.Offers.Add(offer);
        Check(sim.Give(West, new AcceptOffer { Offer = 9001 })?.Contains("no way") == true, "an offer that can't be met is refused");
        float money = sim.State.Nations[West].Money;
        sim.Trade();
        Near(Home(sim, "steel"), 2000, 0.01f, "nothing leaves");
        Near(sim.State.Nations[West].Money, money, 0.01f, "nothing is paid");
        Check(sim.State.Reports.Single(r => r.Kind == ReportKind.DeliveryShort).Note!.Contains("no way") && agreement.TurnsLeft == 2, "and that is reported");

        sim.State.Nations[LocalA].AttackedBy[West] = true;
        sim.Trade();
        Check(sim.State.Agreements.Count == 0, "a nation the seller attacks buys no more");
    }

    public static void TheAiSellsOnlyItsSurplus()
    {
        var sim = NewCampaign();
        var west = sim.State.Nations[West];
        Give(sim, CampaignSim.Home, ("steel", 10000), ("ammunition", 500), ("parts", 500), ("fuel", 500));
        var (orders, _) = Thoughts(sim, West);
        var sold = orders.OfType<AcceptOffer>().Select(a => sim.State.Offers.Single(o => o.Id == a.Offer)).Where(o => CampaignSim.IsSale(o, West)).ToList();
        Check(sold.Count > 0 && sold.All(o => o.Good == Good("steel")), $"it sells {string.Join(", ", sold.Select(o => Data.Goods[o.Good].Id))}");

        // Short of it, it stops.
        sim.State.Agreements.Add(new Agreement { Id = 9000, Seller = West, Buyer = LocalA, Good = Good("steel"), Amount = 300, Price = 1, TurnsLeft = 3 });
        west.Goods[Good("steel")] = 0;
        sim.State.Reports.Add(new TurnReport { Turn = sim.State.Turn, Kind = ReportKind.Short, Nation = West, Region = CampaignSim.Home, Good = Good("steel"), Item = Data.Building("machine_shop"), Amount = 0 });
        (orders, _) = Thoughts(sim, West);
        Check(orders.OfType<CancelAgreement>().Any(c => c.Agreement == 9000), "it goes on selling what it lacks");
    }
}
