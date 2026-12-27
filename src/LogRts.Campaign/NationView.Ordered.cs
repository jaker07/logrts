namespace LogRts.Campaign;

// What the orders that wait for the end of the turn will take, and what that leaves to spend.
public sealed partial class NationView
{
    /// <summary>The waiting orders; none while a battle has stopped the turn, for they have been carried out by then.</summary>
    IEnumerable<CampaignOrder> Open => _sim.State.Battle != null ? Array.Empty<CampaignOrder>() : Waiting;

    float MoneyOf(CampaignOrder order) => order switch
    {
        BuyGoods buy => Cost(buy.Good, buy.Amount),
        GiveGift { Good: < 0 } gift => gift.Money,
        // An agreement's first delivery is paid for this turn.
        AcceptOffer accept when _sim.State.Offers.Find(o => o.Id == accept.Offer && o.Buyer == Nation) is { } offer => offer.Amount * offer.Price,
        PlanOperation { Supplies: { } supplies } => BoughtCost(supplies),
        ChooseEvent choose => EffectsOf(choose).Where(e => e.Does == EventEffectKind.Money && e.Amount < 0).Sum(e => -e.Amount),
        _ => 0,
    };

    /// <summary>The offer of vehicles an order takes up, or null.</summary>
    Offer? Bought(AcceptOffer accept) => _sim.State.Offers.Find(o => o.Id == accept.Offer && o.Buyer == Nation && o.Unit >= 0);

    int CrewsOf(CampaignOrder order) => order is AcceptOffer accept && Bought(accept) is { } offer ? (int)offer.Amount * Data.Game.Units[offer.Unit].Crew : 0;

    IEnumerable<EventEffectDef> EffectsOf(ChooseEvent choose) =>
        _sim.State.Events.Find(e => e.Id == choose.Event) is { } pending && choose.Choice >= 0 && choose.Choice < Data.Events[pending.Event].Choices.Count
            ? Data.Events[pending.Event].Choices[choose.Choice].Effects : Enumerable.Empty<EventEffectDef>();

    /// <summary>What each waiting order costs in money, those that cost some.</summary>
    public IReadOnlyList<(CampaignOrder Order, float Amount)> MoneyOrdered() => Open.Select(o => (o, MoneyOf(o))).Where(o => o.Item2 > 0).ToList();

    /// <summary>The money the waiting orders leave. What they bring in isn't counted, as it may come too late to be spent.</summary>
    public float MoneyFree => Math.Max(0, Own.Money - Open.Sum(MoneyOf));

    /// <summary>The same without the operation's own supplies, for the window that sets them.</summary>
    public float MoneyFreeForOperation => Math.Max(0, Own.Money - Open.Where(o => o is not PlanOperation).Sum(MoneyOf));

    public float ManpowerFree => Math.Max(0, Own.Manpower - Open.Sum(CrewsOf));

    /// <summary>
    /// The goods each waiting order takes, and where from. Works take a part each turn: this is the first. Shipments only move goods, so they
    /// count for the place and not for the nation.
    /// </summary>
    public IReadOnlyList<(CampaignOrder Order, int Place, float[] Goods)> GoodsOrdered()
    {
        var list = new List<(CampaignOrder, int, float[])>();
        float[] One(int good, float amount) { var goods = new float[Data.Game.Goods.Count]; goods[good] = amount; return goods; }
        var hurried = Open.OfType<PlanOperation>().LastOrDefault(p => p.Kind == OperationKind.Buildup);
        foreach (var order in Open)
            switch (order)
            {
                case SellGoods sell: list.Add((sell, CampaignSim.Home, One(sell.Good, sell.Amount))); break;
                case GiveGift { Good: >= 0 } gift: list.Add((gift, CampaignSim.Home, One(gift.Good, gift.Amount))); break;
                case Send { Amount: > 0 } send: list.Add((send, send.From, One(send.Good, send.Amount))); break;
                case ChooseEvent choose:
                    foreach (var e in EffectsOf(choose).Where(e => e.Does == EventEffectKind.Goods && e.Amount < 0))
                        list.Add((choose, CampaignSim.Home, One(Data.Game.Good(e.Good!), -e.Amount)));
                    break;
                // Speeding up counts the works of its region itself.
                case Build build when hurried == null || hurried.From != build.Region:
                    list.Add((build, build.Region, Instalment(new Project { Nation = Nation, Place = build.Region, Kind = build.Kind, Building = build.Building })));
                    break;
                case PlanOperation { Kind: OperationKind.Buildup } speed when speed == hurried:
                    foreach (var one in Speedups(speed.From)) list.Add((speed, speed.From, one.Takes));
                    break;
                case PlanOperation { Kind: not OperationKind.Buildup } plan:
                    var forces = Forces.Where(f => plan.Forces.Contains(f.Id)).ToList();
                    if (forces.Count > 0) list.Add((plan, plan.From, plan.Goods ?? _sim.OperationNeeds(Nation, _sim.Committed(plan.Kind, forces, plan.Leave), plan.From)));
                    break;
            }
        return list;
    }

    /// <summary>What the waiting orders leave of a place's stock, by good.</summary>
    /// <param name="operation">Whether what the operation takes counts too; not for the window that sets it.</param>
    public float[] StockFree(int place, bool operation = true) =>
        Less(StockOf(place), GoodsOrdered().Where(o => o.Place == place && (operation || o.Order is not PlanOperation)));

    /// <summary>What the waiting orders leave of everything there is, by good. What a place lacks for an attack or a work is brought from the others.</summary>
    public float[] TotalFree() => Less(Total(), GoodsOrdered().Where(o => o.Order is not Send));

    static float[] Less(float[] stock, IEnumerable<(CampaignOrder Order, int Place, float[] Goods)> taken)
    {
        var left = (float[])stock.Clone();
        foreach (var (_, _, goods) in taken)
            for (int g = 0; g < left.Length; g++) left[g] = Math.Max(0, left[g] - goods[g]);
        return left;
    }

    /// <summary>Bought on the market and home when the turn ends.</summary>
    public float Incoming(int good) => Open.OfType<BuyGoods>().Where(o => o.Good == good).Sum(o => o.Amount);

    /// <summary>
    /// Why an order can't be given on top of those that wait, though it could be by itself: together they would take more than there is,
    /// and the last of them would come to nothing when the turn ends.
    /// </summary>
    public string? Uncovered(CampaignOrder order)
    {
        // A choice takes the place of an earlier one for the same event.
        float back = order is ChooseEvent chosen ? Open.OfType<ChooseEvent>().Where(o => o.Event == chosen.Event).Sum(MoneyOf) : 0;
        // An operation gets what the money reaches to, and so does an agreement.
        float money = order is PlanOperation || order is AcceptOffer accept && Bought(accept) == null ? 0 : MoneyOf(order), free = MoneyFree + back;
        if (money > free + 0.5f) return $"Your other orders leave only {free:N0} money";
        if (CrewsOf(order) > ManpowerFree) return $"Your other orders leave only {ManpowerFree:N0} people for crews";
        if (order is SellGoods sell && sell.Amount > StockFree(CampaignSim.Home)[sell.Good] + 0.5f)
            return $"Your other orders leave only {StockFree(CampaignSim.Home)[sell.Good]:N0} at home";
        if (order is GiveGift { Good: >= 0 } gift && gift.Amount > TotalFree()[gift.Good] + 0.5f) return $"Your other orders leave only {TotalFree()[gift.Good]:N0}";
        return null;
    }

    /// <summary>Vehicles ordered to a force that stands already.</summary>
    public int ComingToForce(int force) => Open.OfType<ReinforceForce>().Where(o => o.Force == force).Sum(o => o.Count);

    /// <summary>Vehicles ordered from the reserves to a region.</summary>
    public int ComingTo(int region) => Open.OfType<FormForce>().Where(o => o.Region == region).Sum(o => o.Units.Sum())
        + Open.OfType<SendVehicles>().Where(o => o.Region == region).Sum(o => o.Count) + ForcesIn(region).Sum(f => ComingToForce(f.Id));

    /// <summary>Levels being built or ordered, without those given up.</summary>
    public int LevelsComing(int place, ProjectKind kind, int building = -1) =>
        Projects.Count(p => p.Place == place && p.Kind == kind && (kind != ProjectKind.Facility || p.Building == building) && !GivenUp(p.Id))
        + Open.OfType<Build>().Count(o => o.Region == place && o.Kind == kind && (kind != ProjectKind.Facility || o.Building == building));

    public bool GivenUp(int project) => Open.OfType<CancelProject>().Any(o => o.Project == project);
}
