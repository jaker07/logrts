using System.Globalization;
using LogRts.Sim;

namespace LogRts.Campaign;

/// <summary>A running campaign: the fixed data and the state that the turns change. Each step of a turn has a file of its own.</summary>
public sealed partial class CampaignSim
{
    public static readonly string[] Difficulties = { "easy", "normal", "hard" };

    public CampaignData Data { get; }
    public CampaignState State { get; }

    readonly List<TurnStep> _ran = new();
    /// <summary>The steps of the last turn as they were run. Not saved.</summary>
    public IReadOnlyList<TurnStep> StepsRun => _ran;

    internal CampaignSim(CampaignData data, CampaignState state)
    {
        Data = data;
        State = state;
        _shipped = new float[data.Game.Goods.Count];
    }

    ResolvedStats[]? _stats;
    /// <summary>A nation's vehicles and buildings with its technologies applied.</summary>
    public ResolvedStats Stats(int nation) =>
        (_stats ??= new ResolvedStats[State.Nations.Count])[nation] ??=
            new ResolvedStats(Data.Game, State.Nations[nation].Techs.Select(t => Data.Game.Techs[t].Id));

    /// <summary>What a nation knows.</summary>
    public NationView View(int nation) => new(this, nation);

    /// <param name="playerNation">The id of one of the two major nations. The computer plays the other.</param>
    /// <param name="shortWar">The key regions are held for fewer turns, and the armistice comes sooner.</param>
    public static CampaignSim New(CampaignData data, ulong seed, string playerNation, string difficulty, bool shortWar = false)
    {
        int player = data.Nation(playerNation);
        if (!data.Nations[player].Def.Major) throw new ArgumentException($"'{playerNation}' is not a nation that can be played");
        if (!Difficulties.Contains(difficulty)) throw new ArgumentException($"Unknown difficulty '{difficulty}'");

        int goods = data.Game.Goods.Count, buildings = data.Game.Buildings.Count;
        var state = new CampaignState { Rng = new Rng(seed), PlayerNation = player, Difficulty = difficulty, ShortWar = shortWar };
        for (int n = 0; n < data.Nations.Count; n++)
            state.Nations.Add(new NationState
            {
                Goods = (float[])data.Nations[n].Goods.Clone(),
                Facilities = (int[])data.Nations[n].Facilities.Clone(),
                Priorities = new Priority[buildings],
                Relations = Enumerable.Range(0, data.Nations.Count).Select(o => data.Relations[n, o]).ToArray(),
                Embargoes = new bool[data.Nations.Count],
                Keep = data.Nations[n].Keep.ToArray(),
                Pool = new int[data.Game.Units.Count],
                Money = data.Nations[n].Def.Major ? data.Rules.Money.Start : 0,
                Techs = data.Nations[n].Def.Traits.Select(id => data.Game.Techs.FindIndex(t => t.Id == id)).ToList(),
                Progress = new float[data.Game.Techs.Count],
                Manpower = data.Nations[n].Def.Major ? data.Rules.Manpower.Start : 0,
                Side = data.Nations[n].Def.Major ? n : -1,
                Level = data.Nations[n].Def.Major && n != player ? difficulty : null,
                Transit = new int[data.Nations.Count],
                AttackedBy = new bool[data.Nations.Count],
                Seen = data.Theater.Regions.Select(_ => new Sighting()).ToArray(),
                WarSupport = data.Nations[n].Def.Major ? data.Rules.WarSupport.Start : 0,
                EventTurns = Enumerable.Repeat(-1, data.Events.Count).ToArray(),
            });
        foreach (var r in data.Theater.Regions)
            state.Regions.Add(new RegionState
            {
                Owner = r.Owner,
                Controller = r.Owner,
                Facilities = (int[])r.Facilities.Clone(),
                Damage = new float[buildings],
                Priorities = new Priority[buildings],
                Stock = new float[goods],
                Keep = new float[goods],
                Road = r.Def.Road,
                Rail = r.Def.Rail,
                Port = r.Def.Port,
                Fortification = r.Def.Fortification,
            });
        for (int n = 0; n < data.Nations.Count; n++)
            foreach (var (unit, share) in data.Nations[n].Def.Lines.OrderBy(l => data.Game.Unit(l.Key)))
                state.Lines.Add(new ProductionLine { Nation = n, Place = Home, Unit = data.Game.Unit(unit), Share = share });
        state.Prices = Enumerable.Repeat(1f, goods).ToArray();
        var sim = new CampaignSim(data, state);
        for (int n = 0; n < data.Nations.Count; n++)
            foreach (var (region, units) in data.StartingForces(n)) sim.NewForce(n, region).Units = units;
        sim.StockTheater();
        sim.Settle();
        sim.MakeOffers();
        sim.Look();
        sim.Record();
        return sim;
    }

    /// <summary>The theater's facilities begin with something to work on, and forces off the rail grid with something to live on, before
    /// anything has been sent to them.</summary>
    void StockTheater()
    {
        for (int r = 0; r < State.Regions.Count; r++)
        {
            var stock = State.Regions[r].Stock;
            foreach (var plan in Plans(State.Regions[r].Controller, r))
            {
                for (int g = 0; g < stock.Length; g++) stock[g] += plan.Inputs[g] * Data.Rules.StartingStockTurns;
                stock[Data.FuelGood] += plan.Fuel * Data.Rules.StartingStockTurns;
            }
            if (!JoinedTo(State.Regions[r].Controller).Contains(r)) Add(stock, UpkeepAt(State.Regions[r].Controller, r));
        }
    }

    /// <summary>The day the turn to come begins.</summary>
    public DateOnly Date => Data.Start.AddDays(State.Turn * Data.Rules.TurnDays);

    /// <summary>The date as it is written for the player.</summary>
    public string DateText => Date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>Takes an order, to be carried out when the turn ends.</summary>
    /// <returns>Why it was refused, or null if it was taken.</returns>
    public string? Give(int nation, CampaignOrder order)
    {
        if (State.Over) return "The war is over";
        if (State.Battle != null) return "A battle comes first";
        if (nation < 0 || nation >= State.Nations.Count) return "There is no such nation";
        string? refusal = order.Refusal(this, nation);
        if (refusal == null) State.Orders.Add(new PendingOrder { Nation = nation, Order = order });
        return refusal;
    }

    /// <summary>Does nothing once the war is over.</summary>
    public void EndTurn()
    {
        if (State.Over || State.Battle != null) return;
        // The computer plans by what it was told last turn, as the player does.
        _told = State.Reports.ToList();
        State.Reports.Clear();
        State.Results.Clear();
        State.News.Clear();
        State.NewsTold = 0;
        _ran.Clear();
        Array.Clear(_shipped);
        Settle();
        Run(TurnStep.Orders, GiveAiOrders);
        Run(TurnStep.Production, Produce);
        Run(TurnStep.Research, Research);
        Run(TurnStep.Trade, Trade);
        Run(TurnStep.Supply, Supply);
        Run(TurnStep.Upkeep, Upkeep);
        Run(TurnStep.Movement, Move);
        Run(TurnStep.Operations, StartOperations);
        if (State.Battle == null) FinishTurn();
    }

    /// <summary>A turn's steps up to the vehicle plants, with the orders waiting and nobody else's. For a copy that is looked into and thrown away.</summary>
    internal void PlayOwnTurn()
    {
        State.Reports.Clear();
        Settle();
        Run(TurnStep.Orders, () => { });
        Run(TurnStep.Production, Produce);
        Run(TurnStep.Research, Research);
        Run(TurnStep.Trade, Trade);
        Run(TurnStep.Supply, Supply);
        Run(TurnStep.Upkeep, Upkeep);
    }

    /// <summary>What comes after the operations: once a battle is over, the turn goes on from here.</summary>
    void FinishTurn()
    {
        Settle();
        Arrive();
        Run(TurnStep.Control, Control);
        Run(TurnStep.Events, Events);
        State.Orders.Clear();
        State.Turn++;
        Record();
    }

    IReadOnlyList<TurnReport> _told = Array.Empty<TurnReport>();

    void Run(TurnStep step, Action work)
    {
        _ran.Add(step);
        // The AI's orders are given first, so that they are carried out along with everyone's.
        if (step == TurnStep.Orders) work();
        foreach (var pending in State.Orders.Where(p => p.Order.Step == step).ToList())
        {
            // Asked again, because the turn may have changed things since the order was given.
            string? refusal = pending.Order.Refusal(this, pending.Nation);
            if (refusal == null) pending.Order.Apply(this, pending.Nation);
            else Report(ReportKind.OrderDropped, pending.Nation, note: refusal);
        }
        if (step != TurnStep.Orders) work();
    }

    void Report(ReportKind kind, int nation = -1, int region = -1, int good = -1, float amount = 0, string? note = null, int item = -1) =>
        State.Reports.Add(new TurnReport { Kind = kind, Turn = State.Turn, Nation = nation, Region = region, Good = good, Amount = amount, Note = note, Item = item });
}
