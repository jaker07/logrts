namespace LogRts.Campaign;

/// <summary>A nation's money for the turn to come, as things and the orders waiting stand.</summary>
/// <param name="Trade">What agreements and the waiting orders bring in, less what they cost.</param>
/// <param name="Recurring">The part of that which comes again every turn: the agreements.</param>
/// <param name="Vehicles">Those whose crews are to be paid.</param>
/// <param name="Left">What is left after pay.</param>
/// <param name="ShortIn">1 if the crews can't all be paid at the end of this turn, 2 if at the end of the next; 0 if both can.</param>
public sealed record MoneyOutlook(float Money, float Income, float Trade, float Recurring, int Vehicles, float Pay, float Left, int ShortIn);

public sealed partial class NationView
{
    public MoneyOutlook MoneyOutlook() => _sim.OutlookOf(Nation);
}

public sealed partial class CampaignSim
{
    /// <summary>A nation's vehicles, in its forces and waiting at home.</summary>
    public int VehiclesOf(int nation) =>
        State.Forces.Where(f => f.Nation == nation).Sum(f => f.Units.Sum()) + State.Nations[nation].Pool.Sum();

    /// <summary>What a major nation's crews cost in a turn. Local nations see to their own.</summary>
    public float CrewPayOf(int nation) => Data.Nations[nation].Def.Major ? VehiclesOf(nation) * Data.Rules.Money.CrewPay : 0;

    internal MoneyOutlook OutlookOf(int nation)
    {
        var waiting = State.Orders.Where(p => p.Nation == nation).Select(p => p.Order).ToList();
        float once = 0, recurring = 0, lasting = 0;
        int bought = 0;
        void Agreed(Agreement a, float sign)
        {
            recurring += sign * a.Amount * a.Price;
            if (a.TurnsLeft > 1) lasting += sign * a.Amount * a.Price;
        }
        var cancelled = waiting.OfType<CancelAgreement>().Select(o => o.Agreement).ToHashSet();
        foreach (var a in State.Agreements.Where(a => !cancelled.Contains(a.Id)))
            if (a.Buyer == nation) Agreed(a, -1);
            else if (a.Seller == nation) Agreed(a, 1);
        foreach (var order in waiting)
            switch (order)
            {
                case BuyGoods buy: once -= Cost(buy.Good, buy.Amount); break;
                case SellGoods sell: once += Proceeds(sell.Good, sell.Amount); break;
                case GiveGift { Good: < 0 } gift: once -= gift.Money; break;
                case AcceptOffer accept when State.Offers.Find(o => o.Id == accept.Offer && (o.Buyer == nation || IsSale(o, nation))) is { } offer:
                    if (offer.Unit >= 0)
                    {
                        once -= offer.Amount * offer.Price;
                        bought += (int)offer.Amount;
                    }
                    else Agreed(new Agreement { Amount = offer.Amount, Price = offer.Price, TurnsLeft = offer.Turns }, IsSale(offer, nation) ? 1 : -1);
                    break;
            }

        float money = State.Nations[nation].Money, income = IncomeOf(nation);
        int vehicles = VehiclesOf(nation) + bought;
        float pay = vehicles * Data.Rules.Money.CrewPay;
        float first = money + income + once + recurring - pay;
        float left = Math.Max(0, first);
        // What a battle's supplies cost is only paid after the crews.
        if (waiting.OfType<PlanOperation>().LastOrDefault()?.Supplies is { } supplies) left = Math.Max(0, left - BoughtCost(supplies));
        int shortIn = first < -0.5f ? 1 : left + income + lasting - pay < -0.5f ? 2 : 0;
        return new MoneyOutlook(money, income, once + recurring, recurring, vehicles, pay, left, shortIn);
    }

    /// <summary>
    /// Pays the crews out of what trade has left. What the money doesn't reach to costs war support, and the vehicle plants
    /// stand until everyone is paid again. Nobody leaves and no vehicle is lost.
    /// </summary>
    internal void PayCrews()
    {
        for (int n = 0; n < State.Nations.Count; n++)
        {
            if (!Data.Nations[n].Def.Major) continue;
            var nation = State.Nations[n];
            float due = CrewPayOf(n), paid = Math.Clamp(nation.Money, 0, due);
            ChangeMoney(n, -paid, LedgerCause.CrewPay);
            // A fraction of a coin is nobody's grievance.
            nation.CrewsUnpaid = due - paid < 0.5f ? 0 : (due - paid) / due;
            if (nation.CrewsUnpaid == 0) continue;
            float lost = Data.Rules.Money.UnpaidSupport * nation.CrewsUnpaid;
            ChangeWarSupport(n, -lost, LedgerCause.UnpaidCrews);
            Report(ReportKind.CrewsUnpaid, n, amount: nation.CrewsUnpaid);
        }
    }

    /// <summary>What a force uses in a turn, by good: fuel, ammunition and drones.</summary>
    public float[] NeedsOf(Force force) => Uses(force.Nation, force.Units, Data.Rules.Upkeep.Tanks, Data.Rules.Upkeep.Loads, force.Region);

    /// <summary>
    /// What it takes to fill some vehicles' tanks and magazines so many times. Electric ones have no tank: generators burn
    /// fuel to charge them, unless there is solar where they are.
    /// </summary>
    internal float[] Uses(int nation, int[] units, float tanks, float loads, int region = Home)
    {
        var needs = new float[Data.Game.Goods.Count];
        // Local nations supply their own garrisons, as they do their industry: they have no home to ship it from.
        if (!Data.Nations[nation].Def.Major) return needs;
        var stats = Stats(nation);
        for (int u = 0; u < units.Length; u++)
        {
            int count = units[u];
            if (count == 0) continue;
            needs[Data.FuelGood] += count * tanks * (stats.Units[u].ChargeCapacity > 0
                ? stats.Units[Data.Game.BaseOf(u)].FuelCapacity * Data.Rules.Upkeep.Charge * (1 - Math.Min(1, SolarAt(region)))
                : stats.Units[u].FuelCapacity * Data.Thrift(u));
            needs[Data.Ammunition] += count * stats.Units[u].AmmoCapacity * loads;
            needs[Data.Drones] += count * stats.Units[u].DroneCapacity * loads;
        }
        return needs;
    }

    /// <summary>What the forces in a place use in a turn, by good.</summary>
    internal float[] UpkeepAt(int nation, int place)
    {
        var total = new float[Data.Game.Goods.Count];
        foreach (var force in State.Forces.Where(f => f.Nation == nation && f.Region == place))
        {
            var needs = NeedsOf(force);
            for (int g = 0; g < total.Length; g++) total[g] += needs[g];
        }
        return total;
    }

    /// <summary>What repairs, projects and lines in a region want brought in, on top of what its facilities take.</summary>
    void AddOtherNeeds(int nation, int place, float[] takes, Priority[] rank)
    {
        if (place == Home) return; // home's projects and lines get what is left there
        var stats = Stats(nation);
        var repairs = RepairNeeds(nation, place);
        var vehicles = ForceRepairNeeds(nation, place);
        for (int g = 0; g < takes.Length; g++)
        {
            takes[g] += repairs[g] + vehicles[g];
            if (vehicles[g] > 0 && rank[g] == Priority.Low) rank[g] = Priority.Normal;
        }
        foreach (var project in State.Projects.Where(p => p.Nation == nation && p.Place == place))
        {
            var instalment = Instalment(project);
            for (int g = 0; g < takes.Length; g++)
            {
                takes[g] += instalment[g];
                if (instalment[g] > 0 && rank[g] == Priority.Low) rank[g] = Priority.Normal;
            }
        }
        foreach (var (plant, lines) in LinesAt(nation, place))
        {
            var priority = PrioritiesAt(nation, place)[plant];
            void Need(int good, float amount)
            {
                if (amount <= 0) return;
                takes[good] += amount;
                if (priority == Priority.High || priority == Priority.Normal && rank[good] == Priority.Low) rank[good] = priority;
            }
            Need(Data.FuelGood, FacilitiesAt(nation, place)[plant] * (1 - DamageAt(place, plant)) * PowerFuel(nation, plant, place));
            var capacity = Capacity(nation, place, plant, lines);
            for (int i = 0; i < lines.Count; i++)
                for (int g = 0; g < takes.Length; g++)
                    Need(g, stats.UnitCosts[lines[i].Unit][g] * capacity[i]);
        }
    }

    /// <summary>
    /// Step 6: crews are paid, forces use what was brought to them, damage is mended, projects go forward, and then the vehicle plants
    /// work with what is left, so that nothing asked for elsewhere is held up by them.
    /// </summary>
    internal void Upkeep()
    {
        PayCrews();
        foreach (var here in State.Forces.GroupBy(f => (f.Nation, f.Region)).OrderBy(g => g.Key.Region).ThenBy(g => g.Key.Nation))
        {
            var (nation, region) = here.Key;
            var needs = UpkeepAt(nation, region);
            var stock = State.Regions[region].Stock;
            bool held = MayEnter(nation, region);
            var got = new float[needs.Length];
            for (int g = 0; g < needs.Length; g++)
            {
                got[g] = needs[g] > 0 ? (held ? Math.Min(1, stock[g] / needs[g]) : 0) : 1;
                if (needs[g] > 0 && held) stock[g] = Math.Max(0, stock[g] - needs[g]);
                if (got[g] < 0.999f) Report(ReportKind.Unsupplied, nation, region, g, got[g]);
            }
            foreach (var force in here)
            {
                force.Fuel = got[Data.FuelGood];
                force.Ammunition = AmmunitionShare(nation, force.Units, got[Data.Ammunition], got[Data.Drones]);
            }
        }
        RepairForces();
        RegrowGarrisons();
        Repair();
        Construct();
        for (int n = 0; n < State.Nations.Count; n++)
            if (Data.Nations[n].Def.Major && State.Nations[n].CrewsUnpaid == 0) ProduceLines(n, Home);
        for (int r = 0; r < State.Regions.Count; r++)
            if (State.Nations[State.Regions[r].Controller].CrewsUnpaid == 0) ProduceLines(State.Regions[r].Controller, r);
    }
}
