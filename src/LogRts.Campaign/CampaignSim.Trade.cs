namespace LogRts.Campaign;

public sealed partial class CampaignSim
{
    /// <summary>The network of the turn under way: trade uses some of it, and supply has the rest.</summary>
    Network? _network;
    /// <summary>The links as the turn's gifts have left them, until trade takes them over.</summary>
    Network? _giftNetwork;

    /// <summary>What one unit of a good costs on the market now.</summary>
    public float PriceOf(int good) => Data.BasePrice[good] * State.Prices[good];

    /// <summary>What buying an amount would cost: the price rises as it is bought.</summary>
    public float Cost(int good, float amount) => amount * Data.BasePrice[good] * (State.Prices[good] + Moved(good, amount)) / 2;
    /// <summary>What selling an amount would bring: the price falls as it is sold, and a seller gets less than a buyer pays.</summary>
    public float Proceeds(int good, float amount) => amount * Data.BasePrice[good] * (State.Prices[good] + Moved(good, -amount)) / 2 * Data.Market.SellShare;

    float Moved(int good, float bought) => Math.Clamp(State.Prices[good] + bought * Data.Market.Swing, Data.Market.Lowest, Data.Market.Highest);

    internal void Buy(int nation, int good, float amount)
    {
        ChangeMoney(nation, -Cost(good, amount), LedgerCause.MarketPurchases);
        State.Nations[nation].Goods[good] += amount;
        if (Account?.Nation == nation) Account.Bought[good] += amount;
        State.Prices[good] = Moved(good, amount);
    }

    internal void Sell(int nation, int good, float amount)
    {
        ChangeMoney(nation, Proceeds(good, amount), LedgerCause.MarketSales);
        State.Nations[nation].Goods[good] -= amount;
        State.Prices[good] = Moved(good, -amount);
    }

    /// <summary>Whether two nations will do business: on good enough terms, and neither has stopped the other.</summary>
    public bool CanTrade(int a, int b) =>
        a != b && State.Nations[a].Relations[b] >= Data.Rules.Relations.Trade && !State.Nations[a].Embargoes[b] && !State.Nations[b].Embargoes[a];

    /// <summary>Step 4: prices settle, agreements deliver, and new offers are made.</summary>
    internal void Trade()
    {
        for (int g = 0; g < State.Prices.Length; g++) State.Prices[g] += (1 - State.Prices[g]) * Data.Market.Settle;
        (_network, _giftNetwork) = (_giftNetwork ?? new Network(this), null); // gifts of goods have gone first
        foreach (var agreement in State.Agreements.ToList()) Deliver(_network, agreement);
        MakeOffers();
    }

    /// <summary>Whether an offer is a local nation's to buy goods of this one.</summary>
    public static bool IsSale(Offer offer, int nation) => offer.Seller == nation && offer.Unit < 0;

    void Deliver(Network network, Agreement a)
    {
        if (!Data.Nations[a.Buyer].Def.Major)
        {
            DeliverSale(network, a);
            return;
        }
        var buyer = State.Nations[a.Buyer];
        string? why = null;
        float arrived = 0;
        if (!CanTrade(a.Buyer, a.Seller)) why = "they won't trade";
        else
        {
            float want = a.Price > 0 ? Math.Min(a.Amount, buyer.Money / a.Price) : a.Amount;
            if (want < a.Amount - 0.5f) why = "not enough money";
            arrived = Import(network, a.Buyer, a.Seller, a.Good, want);
            a.Delivered += arrived;
            if (Account?.Nation == a.Buyer) Account.Bought[a.Good] += arrived;
            if (arrived < want - 0.5f)
                why = StocksOf(a.Seller).Sum(r => StockAt(a.Seller, r)[a.Good]) > Trifle ? "there is no way through" : "they have none to send";
            ChangeMoney(a.Buyer, Math.Max(0, buyer.Money - arrived * a.Price) - buyer.Money, LedgerCause.Imports);
            ChangeMoney(a.Seller, arrived * a.Price, LedgerCause.Deliveries);
        }
        if (arrived > Trifle)
        {
            Report(ReportKind.Delivered, a.Buyer, good: a.Good, amount: arrived);
            ChangeRelations(a.Buyer, a.Seller, Data.Rules.Relations.ForDelivery, RelationCause.Delivery);
        }
        if (why != null) Report(ReportKind.DeliveryShort, a.Buyer, good: a.Good, amount: arrived, note: why);
        if (--a.TurnsLeft <= 0) End(a, a.Buyer);
    }

    /// <summary>
    /// Sends a local nation what it agreed to buy. It is paid from outside the game, as local nations keep no accounts, and
    /// uses the goods up as they arrive. A buyer with no land left, or one the seller has attacked, buys nothing more.
    /// </summary>
    void DeliverSale(Network network, Agreement a)
    {
        if (!Held(a.Buyer).Any() || State.Nations[a.Buyer].AttackedBy[a.Seller])
        {
            End(a, a.Seller);
            return;
        }
        string? why = null;
        float arrived = 0;
        if (!CanTrade(a.Seller, a.Buyer)) why = "they won't trade";
        else
        {
            arrived = Export(network, a.Seller, a.Buyer, a.Good, a.Amount);
            a.Delivered += arrived;
            if (arrived < a.Amount - 0.5f) why = SpareToSell(network, a.Seller, a.Good) > Trifle ? "there is no way through" : "you have none to send";
            ChangeMoney(a.Seller, arrived * a.Price, LedgerCause.Deliveries);
        }
        if (arrived > Trifle)
        {
            Report(ReportKind.Delivered, a.Seller, good: a.Good, amount: arrived);
            ChangeRelations(a.Seller, a.Buyer, Data.Rules.Relations.ForDelivery, RelationCause.Delivery);
        }
        if (why != null) Report(ReportKind.DeliveryShort, a.Seller, good: a.Good, amount: arrived, note: why);
        if (--a.TurnsLeft <= 0) End(a, a.Seller);
    }

    void End(Agreement a, int told)
    {
        EndAgreements(other => other == a, a.TurnsLeft <= 0 ? "ran its course" : "they buy no more");
        Report(ReportKind.AgreementEnded, told, good: a.Good);
    }

    float SpareToSell(Network network, int seller, int good) => StocksOf(seller).Sum(place => network.Spare(seller, place, good));

    /// <summary>
    /// Takes goods from what a seller has to spare, at home or in its regions, to whichever of the buyer's regions can be
    /// reached. The buyer's land is open to them.
    /// </summary>
    /// <returns>How much arrived.</returns>
    float Export(Network network, int seller, int buyer, int good, float amount)
    {
        float arrived = 0;
        foreach (int to in Held(buyer).ToList())
            while (amount - arrived > Trifle)
            {
                if (network.Route(seller, to, place => place != to && network.Spare(seller, place, good) > Trifle, guest: buyer) is not { } route) break;
                float moved = Math.Min(Math.Min(amount - arrived, route.Room), network.Spare(seller, route.Source, good));
                if (moved <= Trifle) break;
                StockAt(seller, route.Source)[good] -= moved;
                network.Use(route, moved);
                arrived += moved;
            }
        return arrived;
    }

    /// <summary>Brings goods from a seller's regions: home through an entry region, or else over a shared border.</summary>
    /// <returns>How much arrived.</returns>
    float Import(Network network, int buyer, int seller, int good, float amount)
    {
        float arrived = Bring(Home, amount);
        var regions = Data.Theater.Regions;
        foreach (int r in Held(buyer).Where(r => regions[r].Neighbors.Any(o => State.Regions[o].Controller == seller)).ToList())
            arrived += Bring(r, amount - arrived);
        return arrived;

        float Bring(int to, float wanted)
        {
            float got = 0;
            while (wanted - got > Trifle)
            {
                if (network.Route(buyer, to, place => place != Home && StockAt(seller, place)[good] > Trifle, seller) is not { } route) break;
                float moved = Carry(network, buyer, good, Math.Min(wanted - got, StockAt(seller, route.Source)[good]), route);
                if (moved <= Trifle) break;
                got += moved;
            }
            return got;
        }
    }

    /// <returns>Whether goods could be sent from a major nation to any of a local buyer's regions.</returns>
    public bool SaleRouteExists(int seller, int buyer)
    {
        var network = new Network(this);
        return Held(buyer).Any(to => network.Route(seller, to, place => place != to, guest: buyer) != null);
    }

    /// <returns>Whether goods could reach a buyer from any of a seller's regions.</returns>
    public bool RouteExists(int buyer, int seller)
    {
        var network = new Network(this);
        var regions = Data.Theater.Regions;
        return Held(buyer).Where(r => regions[r].Neighbors.Any(o => State.Regions[o].Controller == seller)).Prepend(Home)
            .Any(to => network.Route(buyer, to, place => place != Home, seller) != null);
    }

    /// <summary>What a nation's theater industry makes in a turn beyond what it takes, by good.</summary>
    float[] Surplus(int nation)
    {
        var net = new float[Data.Game.Goods.Count];
        foreach (int r in Held(nation))
            foreach (var plan in Plans(nation, r))
            {
                net[Data.FuelGood] -= plan.Fuel;
                for (int g = 0; g < net.Length; g++) net[g] += plan.Outputs[g] - plan.Inputs[g];
            }
        return net;
    }

    /// <summary>Local nations offer what they have to spare, and now and then somebody has vehicles for sale.</summary>
    internal void MakeOffers()
    {
        var market = Data.Market;
        State.Offers.RemoveAll(o => o.Unit < 0 || o.Expires <= State.Turn);
        var majors = Enumerable.Range(0, Data.Nations.Count).Where(n => Data.Nations[n].Def.Major).ToList();
        for (int seller = 0; seller < Data.Nations.Count; seller++)
        {
            if (Data.Nations[seller].Def.Major) continue;
            var spare = Surplus(seller);
            for (int g = 0; g < spare.Length; g++)
            {
                float left = spare[g] * market.Agreement.Share - State.Agreements.Where(a => a.Seller == seller && a.Good == g).Sum(a => a.Amount);
                if (left < market.Agreement.Least) continue;
                foreach (int buyer in majors.Where(b => CanTrade(b, seller)))
                    State.Offers.Add(new Offer
                    {
                        Id = ++State.LastId, Seller = seller, Buyer = buyer, Good = g, Amount = MathF.Floor(left),
                        Price = PriceOf(g) * market.Agreement.Price * Buying(buyer, seller), Turns = LengthFor(buyer, seller),
                    });
            }
        }

        // What local nations want to buy, offered to every major nation on terms with them. The first to take it has it.
        for (int local = 0; local < Data.Nations.Count; local++)
        {
            if (Data.Nations[local].Def.Major || !Held(local).Any()) continue;
            var wants = Data.Nations[local].Wants;
            for (int g = 0; g < wants.Length; g++)
            {
                float left = wants[g] - State.Agreements.Where(a => a.Buyer == local && a.Good == g).Sum(a => a.Amount);
                if (left < market.Agreement.Least) continue;
                foreach (int seller in majors.Where(s => CanTrade(s, local) && !State.Nations[local].AttackedBy[s]))
                    State.Offers.Add(new Offer
                    {
                        Id = ++State.LastId, Seller = seller, Buyer = local, Good = g, Amount = MathF.Floor(left),
                        Price = PriceOf(g) * market.Agreement.BuyPrice * Selling(seller, local), Turns = LengthFor(seller, local),
                    });
            }
        }

        foreach (int buyer in majors)
        {
            if (market.Arms.Offers.Count == 0 || !State.Rng.Chance(market.Arms.Chance)) continue;
            var sellers = Enumerable.Range(0, Data.Nations.Count).Where(s => !Data.Nations[s].Def.Major && CanTrade(buyer, s)).ToList();
            if (sellers.Count == 0) continue;
            var arms = market.Arms.Offers[State.Rng.Int(0, market.Arms.Offers.Count)];
            int unit = Data.Game.Unit(arms.Unit);
            float each = Stats(buyer).UnitCosts[unit].Select((amount, g) => amount * Data.BasePrice[g]).Sum() * market.Arms.Markup;
            int from = sellers[State.Rng.Int(0, sellers.Count)];
            var offer = new Offer
            {
                Id = ++State.LastId, Seller = from, Buyer = buyer, Unit = unit,
                Amount = arms.Count, Price = each * Buying(buyer, from), Expires = State.Turn + market.Arms.Lasts,
            };
            State.Offers.Add(offer);
            Report(ReportKind.ArmsOffered, buyer, amount: arms.Count, item: unit);
        }
    }

    // What a trade treaty does to what a major nation pays a local one, to what it is paid, and to how long it lasts.
    float Buying(int major, int local) => TreatyLevelWith(major, local) >= TreatyLevel.Trade ? 1 - Data.Rules.Treaties.Better : 1;
    float Selling(int major, int local) => TreatyLevelWith(major, local) >= TreatyLevel.Trade ? 1 + Data.Rules.Treaties.Better : 1;
    int LengthFor(int major, int local) =>
        (int)MathF.Round(Data.Market.Agreement.Turns * (TreatyLevelWith(major, local) >= TreatyLevel.Trade ? Data.Rules.Treaties.Longer : 1));

    internal void Accept(Offer offer)
    {
        State.Offers.Remove(offer);
        if (offer.Unit >= 0)
        {
            var buyer = State.Nations[offer.Buyer];
            ChangeMoney(offer.Buyer, -offer.Amount * offer.Price, LedgerCause.Arms);
            ChangeMoney(offer.Seller, offer.Amount * offer.Price, LedgerCause.Arms);
            buyer.Pool[offer.Unit] += (int)offer.Amount;
            ChangeManpower(offer.Buyer, -offer.Amount * Data.Game.Units[offer.Unit].Crew, LedgerCause.ArmsCrews);
            Report(ReportKind.ArmsBought, offer.Buyer, amount: offer.Amount, item: offer.Unit);
        }
        else
        {
            State.Agreements.Add(new Agreement
            {
                Id = offer.Id, Seller = offer.Seller, Buyer = offer.Buyer, Good = offer.Good, Amount = offer.Amount,
                Price = offer.Price, TurnsLeft = offer.Turns,
            });
            // A local nation wants so much and no more: nobody else can sell it the same.
            if (!Data.Nations[offer.Buyer].Def.Major) State.Offers.RemoveAll(o => o.Buyer == offer.Buyer && o.Good == offer.Good && o.Unit < 0);
        }
    }
}
