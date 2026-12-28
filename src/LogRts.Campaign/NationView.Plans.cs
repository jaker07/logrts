namespace LogRts.Campaign;

/// <summary>Why a place went short of a good in the last turn.</summary>
public enum ShortWhy
{
    /// <summary>It is there, and the place is told to keep it back from its vehicle plants.</summary>
    Kept,
    /// <summary>Nothing the nation holds makes it.</summary>
    NoFacility,
    /// <summary>What makes it went short of something itself.</summary>
    NoInput,
    /// <summary>There is some elsewhere, and it didn't get through.</summary>
    NoWay,
    /// <summary>What makes it ran as it should, and that isn't enough.</summary>
    TooLittle,
}

/// <summary>A good that somewhere had less of than it wanted.</summary>
/// <param name="Got">The share of what was wanted that there was.</param>
/// <param name="Input">For <see cref="ShortWhy.NoInput"/>, the good its maker lacked; otherwise -1.</param>
public sealed record Shortage(int Good, int Place, float Got, ShortWhy Why, int Input);

// What the interface needs: the orders still waiting and what they change, what went short, and what ending the turn would cost.
public sealed partial class NationView
{
    // ---- Orders waiting for the end of the turn ----

    /// <summary>Its own orders that haven't been carried out yet, in the order they were given.</summary>
    public IEnumerable<CampaignOrder> Waiting => _sim.State.Orders.Where(p => p.Nation == Nation).Select(p => p.Order);
    public IEnumerable<T> WaitingFor<T>() where T : CampaignOrder => Waiting.OfType<T>();
    /// <summary>Why an order couldn't be given, or null. Nothing is given by asking.</summary>
    public string? Refusal(CampaignOrder order) => _sim.State.Over ? "The war is over" : order.Refusal(_sim, Nation);

    /// <summary>The vehicles in the pool that no waiting order has spoken for.</summary>
    public int PoolFree(int unit) => Math.Max(0, Own.Pool[unit]
        - WaitingFor<SendVehicles>().Where(o => o.Unit == unit).Sum(o => o.Count)
        - WaitingFor<FormForce>().Sum(o => o.Units[unit])
        - WaitingFor<ReinforceForce>().Where(o => o.Unit == unit).Sum(o => o.Count));

    /// <summary>What will be researched once the waiting orders are carried out.</summary>
    public IReadOnlyList<int> Researching
    {
        get
        {
            var list = Own.Researching.ToList();
            foreach (var order in Waiting)
                if (order is StartResearch start && !list.Contains(start.Tech)) list.Add(start.Tech);
                else if (order is StopResearch stop) list.Remove(stop.Tech);
            return list;
        }
    }

    public Priority PriorityOf(int place, int building) =>
        WaitingFor<SetPriority>().LastOrDefault(o => o.Region == place && o.Building == building)?.Priority
        ?? (place == CampaignSim.Home ? Own.Priorities : _sim.State.Regions[place].Priorities)[building];

    public float ShareOf(int place, int unit) =>
        WaitingFor<SetLine>().LastOrDefault(o => o.Region == place && o.Unit == unit)?.Share
        ?? Lines.FirstOrDefault(l => l.Place == place && l.Unit == unit)?.Share ?? 0;

    public float KeepOf(int place, int good) =>
        WaitingFor<Keep>().LastOrDefault(o => SameStock(o.Region, place) && o.Good == good)?.Amount ?? _sim.KeepAt(Nation, place)[good];

    public PlanOperation? Planned => WaitingFor<PlanOperation>().LastOrDefault();
    public MoveForce? Moving(int force) => WaitingFor<MoveForce>().LastOrDefault(o => o.Force == force);
    public bool Embargoes(int other) => WaitingFor<Embargo>().LastOrDefault(o => o.Nation == other) is { } order ? !order.Lift : Own.Embargoes[other];

    /// <summary>Goods it has ordered from one place to another that haven't gone yet, or go every turn.</summary>
    public IEnumerable<Shipment> Shipments => _sim.State.Shipments.Where(s => s.Nation == Nation);

    // ---- Its places ----

    /// <summary>Home, then every region it holds.</summary>
    public IEnumerable<int> Places => Regions.Prepend(CampaignSim.Home);
    /// <summary>The goods in one of its places; empty for any other. Home and the regions on the rail grid all give the one stock they share.</summary>
    public float[] StockOf(int place) => place == CampaignSim.Home || IsFriendly(place) ? _sim.StockAt(Nation, place) : Array.Empty<float>();
    /// <summary>The goods in all its places, by good, the shared stock counted once.</summary>
    public float[] Total()
    {
        var total = new float[Data.Game.Goods.Count];
        foreach (int place in Stocks)
            for (int g = 0; g < total.Length; g++) total[g] += StockOf(place)[g];
        return total;
    }
    /// <summary>Facility levels in one of its places, by building.</summary>
    public int[] FacilitiesOf(int place) => place == CampaignSim.Home ? Own.Facilities : Region(place)?.Facilities ?? Array.Empty<int>();
    public float Storage(int place) => _sim.Storage(Nation, place);
    public int PlantFor(int place, int unit) => _sim.PlantFor(Nation, place, unit);
    public int MaxFacilityLevel(int place, int building) => _sim.MaxFacilityLevel(Nation, place, building);
    public int LevelOf(int place, ProjectKind kind, int building) => _sim.LevelOf(Nation, place, kind, building);
    /// <summary>A project as an order given now would start it: its level, its turns and, with <see cref="Instalment"/>, its price.</summary>
    public Project AsProject(Build order) => _sim.Begin(Nation, order, _sim.BeingBuilt(Nation, order.Region, order));
    public float[] Instalment(Project project) => _sim.Instalment(project);
    public bool Unlocked(string id, bool building) => _sim.Unlocked(Nation, id, building);
    /// <summary>The fuel its working facilities burn for power in a turn.</summary>
    public float PowerFuel(int place) => _sim.Plans(Nation, place).Sum(plan => plan.Fuel);
    public float PowerFuel() => Places.Sum(p => _sim.Plans(Nation, p).Sum(plan => plan.Fuel));

    // ---- Others ----

    public bool CanTrade(int other) => _sim.CanTrade(Nation, other);
    /// <summary>Whether its goods may go through what another nation holds.</summary>
    public bool LetsThrough(int holder) => _sim.CanUse(holder, Nation);
    public float Proceeds(int good, float amount) => _sim.Proceeds(good, amount);
    public bool Friendly(int other) => _sim.Friendly(other, Nation);
    public int Enemy => _sim.EnemyOf(Nation);
    /// <summary>The text of an event as the player reads it.</summary>
    public string TextOf(PendingEvent pending) => _sim.TextOf(pending);

    /// <summary>The fights of the last turn it had a part in.</summary>
    public IEnumerable<OperationResult> Results =>
        _sim.State.Results.Where(r => r.Attacker.Nation == Nation || r.Holder == Nation || r.Defenders.Any(d => d.Nation == Nation));

    // ---- The end of the war ----

    public bool Over => _sim.State.Over;
    /// <summary>The course of the war, told only once it is over.</summary>
    public IReadOnlyList<TurnRecord> History => Over ? _sim.State.History : Array.Empty<TurnRecord>();
    /// <summary>The main moves of both sides, told only once it is over.</summary>
    public IReadOnlyList<TurnReport> Moves => Over ? _sim.State.Moves : Array.Empty<TurnReport>();

    // ---- What went short, and what ending the turn would cost ----

    /// <summary>What was short in the last turn, the worst of each good in each place, and why.</summary>
    public IReadOnlyList<Shortage> Shortages()
    {
        var mine = Reports.Where(r => r.Nation == Nation && r.Good >= 0).ToList();
        var shorts = mine.Where(r => r.Kind is ReportKind.Short or ReportKind.Unsupplied or ReportKind.ProjectWaits)
            .GroupBy(r => (r.Good, r.Region))
            .Select(g => (g.Key.Good, Place: g.Key.Region, Got: g.Min(r => r.Kind == ReportKind.ProjectWaits ? 0 : r.Amount)));
        var places = Places.ToList();
        return shorts.Select(s =>
        {
            var makers = new HashSet<int>();
            foreach (int place in places)
            {
                var levels = FacilitiesOf(place);
                for (int b = 0; b < levels.Length; b++)
                    if (levels[b] > 0 && Data.Game.Buildings[b].Recipe is { } recipe && Data.Game.Recipe(recipe).Outputs.ContainsKey(Data.Game.Goods[s.Good].Id))
                        makers.Add(b);
            }
            bool elsewhere = places.Any(p => !SameStock(p, s.Place) && StockOf(p)[s.Good] - KeepOf(p, s.Good) >= 1);
            var lacking = mine.FirstOrDefault(r => r.Kind == ReportKind.Short && r.Good != s.Good && makers.Contains(r.Item));
            bool kept = StockOf(s.Place) is { Length: > 0 } here && here[s.Good] >= 1 && here[s.Good] <= KeepOf(s.Place, s.Good) + 1
                && mine.Any(r => r.Kind == ReportKind.Short && r.Good == s.Good && r.Region == s.Place && r.Item >= 0 && Data.Game.Buildings[r.Item].Produces.Count > 0);
            var why = kept ? ShortWhy.Kept : elsewhere ? ShortWhy.NoWay : makers.Count == 0 ? ShortWhy.NoFacility : lacking != null ? ShortWhy.NoInput : ShortWhy.TooLittle;
            return new Shortage(s.Good, s.Place, s.Got, why, why == ShortWhy.NoInput ? lacking!.Good : -1);
        }).OrderBy(s => s.Good).ThenBy(s => s.Place).ToList();
    }

    /// <summary>Events nobody has answered: ending the turn takes their first choice.</summary>
    public IEnumerable<PendingEvent> Unanswered => Events.Where(e => !WaitingFor<ChooseEvent>().Any(o => o.Event == e.Id));
    /// <summary>Offers of vehicles that are gone after this turn.</summary>
    public IEnumerable<Offer> Lapsing => Offers.Where(o => o.Unit >= 0 && o.Expires <= Turn + 1 && !WaitingFor<AcceptOffer>().Any(a => a.Offer == o.Id));
    /// <summary>Nothing is being researched though something could be, so this turn's points would be lost.</summary>
    public bool ResearchIdle => Researching.Count == 0 && Enumerable.Range(0, Data.Game.Techs.Count).Any(t => Refusal(new StartResearch { Tech = t }) == null);
}
