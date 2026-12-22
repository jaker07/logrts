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
    }

    /// <param name="playerNation">The id of one of the two major nations.</param>
    public static CampaignSim New(CampaignData data, ulong seed, string playerNation, string difficulty)
    {
        int player = data.Nation(playerNation);
        if (!data.Nations[player].Def.Major) throw new ArgumentException($"'{playerNation}' is not a nation that can be played");
        if (!Difficulties.Contains(difficulty)) throw new ArgumentException($"Unknown difficulty '{difficulty}'");

        int goods = data.Game.Goods.Count, buildings = data.Game.Buildings.Count;
        var state = new CampaignState { Rng = new Rng(seed), PlayerNation = player, Difficulty = difficulty };
        for (int n = 0; n < data.Nations.Count; n++)
            state.Nations.Add(new NationState
            {
                Goods = (float[])data.Nations[n].Goods.Clone(),
                Facilities = (int[])data.Nations[n].Facilities.Clone(),
                Priorities = new Priority[buildings],
                Relations = Enumerable.Range(0, data.Nations.Count).Select(o => data.Relations[n, o]).ToArray(),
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
                Road = r.Def.Road,
                Rail = r.Def.Rail,
                Port = r.Def.Port,
                Fortification = r.Def.Fortification,
            });
        return new CampaignSim(data, state);
    }

    /// <summary>The day the turn to come begins.</summary>
    public DateOnly Date => Data.Start.AddDays(State.Turn * Data.Rules.TurnDays);

    /// <summary>The date as it is written for the player.</summary>
    public string DateText => Date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>Takes an order, to be carried out when the turn ends.</summary>
    /// <returns>Why it was refused, or null if it was taken.</returns>
    public string? Give(int nation, CampaignOrder order)
    {
        if (nation < 0 || nation >= State.Nations.Count) return "There is no such nation";
        string? refusal = order.Refusal(this, nation);
        if (refusal == null) State.Orders.Add(new PendingOrder { Nation = nation, Order = order });
        return refusal;
    }

    public void EndTurn()
    {
        State.Reports.Clear();
        _ran.Clear();
        Run(TurnStep.Orders, GiveAiOrders);
        Run(TurnStep.Production, Produce);
        Run(TurnStep.Research, Research);
        Run(TurnStep.Trade, Trade);
        Run(TurnStep.Supply, Supply);
        Run(TurnStep.Upkeep, Upkeep);
        Run(TurnStep.Movement, Move);
        Run(TurnStep.Operations, Operate);
        Run(TurnStep.Control, Control);
        Run(TurnStep.Events, Events);
        State.Orders.Clear();
        State.Turn++;
    }

    void Run(TurnStep step, Action work)
    {
        _ran.Add(step);
        // The AI's orders are given first, so that they are carried out along with everyone's.
        if (step == TurnStep.Orders) work();
        foreach (var pending in State.Orders.Where(p => p.Order.Step == step))
        {
            // Asked again, because the turn may have changed things since the order was given.
            string? refusal = pending.Order.Refusal(this, pending.Nation);
            if (refusal == null) pending.Order.Apply(this, pending.Nation);
            else Report(ReportKind.OrderDropped, pending.Nation, note: refusal);
        }
        if (step != TurnStep.Orders) work();
    }

    void Report(ReportKind kind, int nation = -1, int region = -1, int good = -1, float amount = 0, string? note = null) =>
        State.Reports.Add(new TurnReport { Kind = kind, Turn = State.Turn, Nation = nation, Region = region, Good = good, Amount = amount, Note = note });
}
