namespace LogRts.Campaign;

/// <summary>What stands in the way of a production line.</summary>
public enum HoldKind
{
    /// <summary>A good it is made of, or the fuel the plant burns for power.</summary>
    Goods,
    Power,
    Crews,
    UnpaidCrews,
    /// <summary>The plant is switched off.</summary>
    Off,
}

/// <param name="Good">For <see cref="HoldKind.Goods"/>, which; otherwise -1.</param>
/// <param name="Got">For goods and power, the share of what was wanted that there is.</param>
public sealed record ProductionHold(HoldKind Kind, int Good = -1, float Got = 0);

/// <summary>One vehicle a place can make.</summary>
/// <param name="Plant">The building that makes it there.</param>
/// <param name="Share">Its part of that plant's time, 0 to 1.</param>
/// <param name="Cost">What one costs in goods.</param>
/// <param name="Made">Whole vehicles it finishes when this turn ends.</param>
/// <param name="Progress">The part of the next one that is done now.</param>
/// <param name="Toward">The part of the one after those that will be done when the turn ends.</param>
public sealed record ProductionRow(int Unit, int Plant, float Share, float[] Cost, int Crew, int Made, float Progress, float Toward,
    int Reserve, IReadOnlyList<ProductionHold> Holds);

// The vehicle plants as the interface shows them.
public sealed partial class NationView
{
    CampaignSim? _ahead;

    /// <summary>
    /// The campaign as it will stand once its own side of this turn is done: a copy, played up to the vehicle plants with the
    /// orders waiting. What the others do, and battles, are not in it.
    /// </summary>
    CampaignSim Ahead()
    {
        if (_ahead != null) return _ahead;
        var copy = CampaignSave.Read(CampaignSave.Write(_sim), Data);
        copy.State.Orders.RemoveAll(o => o.Nation != Nation);
        copy.Account = new CampaignSim.TurnAccount(Nation, Data.Game.Goods.Count);
        copy.PlayOwnTurn();
        return _ahead = copy;
    }

    /// <summary>Every vehicle a place of its own can make, plant by plant.</summary>
    public IReadOnlyList<ProductionRow> Production(int place)
    {
        var units = Enumerable.Range(0, Data.Game.Units.Count)
            .Where(u => PlantFor(place, u) >= 0 && Unlocked(Data.Game.Units[u].Id, false)).ToList();
        if (units.Count == 0 || !Places.Contains(place)) return Array.Empty<ProductionRow>();
        var after = Ahead();
        var mine = after.State.Reports.Where(r => r.Nation == Nation && (r.Region == place || r.Kind == ReportKind.CrewsUnpaid)).ToList();
        float Progress(CampaignState state, int unit) => state.Lines.FirstOrDefault(l => l.Nation == Nation && l.Place == place && l.Unit == unit)?.Progress ?? 0;

        return units.Select(u =>
        {
            int plant = PlantFor(place, u);
            float total = units.Where(o => PlantFor(place, o) == plant).Sum(o => ShareOf(place, o));
            float share = total > 0 ? ShareOf(place, u) / total : 0;
            var cost = Stats.UnitCosts[u];
            var holds = new List<ProductionHold>();
            if (share > 0)
            {
                if (PriorityOf(place, plant) == Priority.Off) holds.Add(new ProductionHold(HoldKind.Off));
                if (mine.Any(r => r.Kind == ReportKind.CrewsUnpaid)) holds.Add(new ProductionHold(HoldKind.UnpaidCrews));
                foreach (var r in mine.Where(r => r.Kind == ReportKind.Short && r.Item == plant))
                    if (cost[r.Good] > 0) holds.Add(new ProductionHold(HoldKind.Goods, r.Good, r.Amount));
                    else if (r.Good == Data.FuelGood) holds.Add(new ProductionHold(HoldKind.Power, Got: r.Amount));
                if (mine.Any(r => r.Kind == ReportKind.NoCrews && r.Item == u)) holds.Add(new ProductionHold(HoldKind.Crews));
            }
            int made = (int)mine.Where(r => r.Kind == ReportKind.Built && r.Item == u).Sum(r => r.Amount);
            return new ProductionRow(u, plant, share, cost, Data.Game.Units[u].Crew, made, Progress(_sim.State, u), Progress(after.State, u),
                PoolFree(u), holds);
        }).OrderBy(r => r.Plant).ThenBy(r => r.Unit).ToList();
    }
}
