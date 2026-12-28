using LogRts.Sim;

namespace LogRts.Campaign;

public sealed partial class CampaignData
{
    const string EventsFile = "campaign/events.json", AiFile = "campaign/ai.json";

    public IReadOnlyList<EventDef> Events { get; private set; } = Array.Empty<EventDef>();
    public StrategicAiRules Ai { get; private set; } = new();
    /// <summary>What ground does for a defender, by region.</summary>
    public float[] Cover { get; private set; } = Array.Empty<float>();
    public int Ammunition { get; private set; }
    public int Drones { get; private set; }

    /// <summary>Checks the sections about the war, once everything they name is loaded.</summary>
    void LoadWar(List<EventDef> events, StrategicAiRules ai)
    {
        void Need(bool ok, string what) { if (!ok) throw Wrong(RulesFile, what); }

        Ammunition = Game.Good("ammunition");
        Drones = Game.Good("strike_drones");
        var f = Rules.Forces;
        Need(f.RailSteps >= 1 && f.RepairPerTurn is > 0 and <= 1 && f.RepairCost >= 0, "forces: a figure is out of range");
        Need(Rules.View.Error is >= 0 and < 1 && Rules.View.Recon >= 0, "view: error must be 0 to 1, and recon not below zero");

        var c = Rules.Combat;
        Need(c.Exponent > 0 && c.Unsupplied is > 0 and <= 1 && c.RoundLoss > 0 && c.LeastRounds >= 1 && c.Rounds >= c.LeastRounds, "combat: exponent, unsupplied, roundLoss or rounds is out of range");
        Need(c.BreakAt is > 0 and < 1 && c.Luck >= 0 && c.Fortification >= 0 && c.Destroyed is >= 0 and <= 1 && c.SupportLoss is >= 0 and <= 1, "combat: breakAt, luck, fortification, destroyed or supportLoss is out of range");
        Need(c.Pursuit is >= 0 and < 1 && c.Decisive is >= 0 and < 1 && c.Forecasts >= 1, "combat: pursuit, decisive or forecasts is out of range");
        foreach (var (terrain, cover) in c.Terrain) Need(Theater.Terrains.Contains(terrain) && cover > 0, $"combat: terrain '{terrain}' is unknown or not above zero");
        foreach (string terrain in Theater.Terrains) Need(c.Terrain.ContainsKey(terrain), $"combat: terrain '{terrain}' is missing");
        Cover = Theater.Regions.Select(r => c.Terrain[r.Def.Terrain]).ToArray();

        var o = Rules.Operations;
        Need(o.Tanks >= 0 && o.Loads >= 0 && o.Casualties is >= 0 and <= 1, "operations: tanks, loads or casualties is out of range");
        Need(o.Buildup.Cost > 0 && o.Buildup.Speed >= 1, "operations: buildup needs a cost above zero and a speed of at least 1");
        Need(o.Raid.Vehicles >= 1 && o.Raid.Met is >= 0 and <= 1 && o.Raid.Damage is >= 0 and <= 1 && o.Raid.Transport is >= 0 and <= 1 && o.Raid.Stock is >= 0 and <= 1, "operations: raid has a figure out of range");
        Need(o.Played.Bridges is >= 0 and <= 1 && o.Played.RaidStock is >= 0 and <= 1, "operations: played has a figure out of range");
        Need(o.Capture.Damage is [>= 0 and <= 1, >= 0 and <= 1] && o.Capture.Damage[0] <= o.Capture.Damage[1], "operations: capture.damage needs a least and a most, 0 to 1");
        Need(o.Capture.Transport is >= 0 and <= 1 && o.Capture.Stock is >= 0 and <= 1 && o.Capture.Vehicles is >= 0 and <= 1 && o.Capture.Turns >= 0 && o.Capture.Hold >= 0 && o.Capture.Hold < Math.Max(1, o.Capture.Turns) && o.Capture.Yield is >= 0 and <= 1, "operations: capture has a figure out of range");
        Need(o.Help.Minutes >= 0 && o.Help.Worth is >= 0 and <= 1 && o.Help.RaidWorth is >= 0 and <= 1 && o.Help.Neighbors is >= 0 and <= 1 && o.Help.Reserves is >= 0 and <= 1, "operations: help has a figure out of range");
        Need(o.Clashes.Least >= 0 && o.Clashes.Most >= o.Clashes.Least && o.Clashes.Share is > 0 and <= 1 && o.Clashes.Rounds >= 1 && o.Clashes.Breakthrough is >= 0 and <= 1, "operations: clashes has a figure out of range");
        foreach (string good in o.Battle.Goods.Keys.Concat(o.Battle.Supply.Keys).Concat(o.Battle.Buy.Keys)) Known(Game.Good, good, what => Wrong(RulesFile, what));
        Need(o.Battle.Goods.Values.Concat(o.Battle.Supply.Values).All(v => v >= 0) && o.Battle.Supply.Values.Any(v => v > 0), "operations: battle.goods and battle.supply can't be below zero, and something has to arrive");
        Need(o.Battle.LeastSupply is >= 0 and <= 1 && o.Battle.MostSupply >= 1, "operations: battle.leastSupply must be 0 to 1, and mostSupply at least 1");
        Need(o.Battle.Buy.All(b => b.Value >= 0 && (b.Value == 0 || o.Battle.Supply.GetValueOrDefault(b.Key) > 0)) && o.Battle.BuyPrice > 0, "operations: battle.buy is of goods that usually arrive, and buyPrice more than zero");
        Need(Rules.Garrison.Regrow >= 0, "garrison: regrow can't be below zero");

        var w = Rules.WarSupport;
        Need(w.Start is > 0 and <= 100 && w.Middle is >= 0 and <= 100 && w.Drift >= 0, "warSupport: start, middle or drift is out of range");
        foreach (string good in w.Goods) Known(Game.Good, good, what => Wrong(RulesFile, what));
        Need(Rules.Victory.Keys >= 1 && Rules.Victory.Turns >= 1 && Rules.Victory.LastTurn >= 1, "victory needs keys, turns and lastTurn of at least 1");
        Need(Rules.Victory.Short.Turns >= 1 && Rules.Victory.Short.LastTurn >= 1, "victory.short needs turns and lastTurn of at least 1");
        foreach (var size in Enum.GetNames<CustomSize>().Select(s => s.ToLowerInvariant()))
        {
            Need(Rules.Custom.Armies.TryGetValue(size, out var army) && army.Values.Sum() > 0, $"custom.armies needs a '{size}' army");
            foreach (var (unit, count) in Rules.Custom.Armies[size])
            {
                Known(Game.Unit, unit, what => Wrong(RulesFile, what));
                Need(count >= 0, "custom.armies can't have less than none of a vehicle");
            }
        }
        Need(Rules.Events.Chance is >= 0 and <= 1, "events: chance must be 0 to 1");

        var ids = new HashSet<string>();
        foreach (var e in events)
        {
            if (string.IsNullOrEmpty(e.Id) || !ids.Add(e.Id)) throw Wrong(EventsFile, $"missing or duplicate event id '{e.Id}'");
            if (e.Mistake(Game) is { } mistake) throw Wrong(EventsFile, $"event '{e.Id}': {mistake}");
        }
        Events = events;

        foreach (string level in CampaignSim.Difficulties)
            if (!ai.Levels.TryGetValue(level, out var l) || !(l.Error >= 0 && l.Chance is > 0 and < 1 && l.Goods >= 0)) throw Wrong(AiFile, $"level '{level}' is missing or has a figure out of range");
        if (!(ai.Answer.Gain is >= 0 and <= 1 && ai.Answer.Enough is > 0 and <= 1 && ai.Answer.Expect is >= 0 and <= 1)) throw Wrong(AiFile, "answer has a figure out of range");
        if (ai.Rails.AtOnce < 0 || ai.Rails.Beyond is not (>= 0 and <= 1) || ai.Rails.Least < 0) throw Wrong(AiFile, "rails has a figure out of range");
        foreach (string unit in ai.Army.Support.Keys.Concat(ai.Army.Chargers.Keys)) Known(Game.Unit, unit, what => Wrong(AiFile, what));
        if (ai.Army.Support.Values.Concat(ai.Army.Chargers.Values).Any(each => each < 0) || ai.Army.SupportShare < 0 || ai.Economy.DriveShort <= 0) throw Wrong(AiFile, "support, chargers, supportShare or driveShort has a figure out of range");
        if (!(ai.Army.Odds > 0 && ai.Army.Leave is >= 0 and < 1 && ai.Army.Parts.Length > 0 && ai.Army.Parts.All(p => p is > 0 and <= 1) && ai.Army.PoolFull > ai.Army.PoolLow && ai.Economy.Projects >= 0 && ai.Economy.PayTurns >= 0 && ai.Army.Buy is >= 0 and <= 1 && ai.Economy.SellTurns > 0)) throw Wrong(AiFile, "army or economy has a figure out of range");
        Ai = ai;
    }

    /// <summary>Vehicles by region at the start.</summary>
    internal IEnumerable<(int Region, int[] Units)> StartingForces(int nation)
    {
        InvalidDataException Bad(string what) => Wrong(NationsFile, $"nation '{Nations[nation].Def.Id}': {what}");
        foreach (var (region, units) in Nations[nation].Def.Forces)
        {
            int r = Known(Theater.Region, region, Bad);
            if (Theater.Regions[r].Owner != nation) throw Bad($"has a force in '{region}', which isn't its own");
            var counts = new int[Game.Units.Count];
            foreach (var (unit, count) in units)
            {
                if (count < 1) throw Bad($"the force in '{region}' needs a count of '{unit}'");
                counts[Known(Game.Unit, unit, Bad)] = count;
            }
            yield return (r, counts);
        }
    }
}
