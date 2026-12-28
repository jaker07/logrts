namespace LogRts.Sim;

/// <summary>A good that a building takes in or puts out, as its panel shows it.</summary>
/// <param name="Held">What the building itself has now.</param>
/// <param name="Batch">What one batch takes or makes; for a repair depot and a generator what it likes to have by.</param>
/// <param name="PerMinute">What it takes or makes a minute while it works.</param>
public readonly record struct GoodUse(int Good, float Held, float Batch, float PerMinute);

/// <summary>Why a good a building lacks doesn't come.</summary>
public enum LackReason : byte { NoBase, BaseHasNone, BaseKeepsIt, OwnMinimum, OnItsWay }

// What buildings hold, need and lack, for the panels. Nothing here changes the battle.
public sealed partial class BattleSim
{
    /// <summary>What a building needs to work: a factory's inputs, a generator's fuel, a repair depot's steel and parts.</summary>
    public List<GoodUse> InputsOf(Building b)
    {
        var list = new List<GoodUse>();
        ref readonly var s = ref StatsOf(b);
        if (Def(b).Repair is { } repair)
            foreach (var (id, keep) in repair.Keeps) list.Add(new(Data.Good(id), b.Stock[Data.Good(id)], keep, 0));
        if (s.PowerFuel >= 0) list.Add(new(s.PowerFuel, b.Stock[s.PowerFuel], s.FuelPerSecond * 60, s.FuelPerSecond * 60));
        if (s.Recipe != null)
            for (int g = 0; g < b.Stock.Length; g++)
                if (s.Inputs[g] > 0) list.Add(new(g, b.Stock[g], s.Inputs[g], s.Inputs[g] * BatchesPerMinute(b)));
        return list;
    }

    /// <summary>What a factory, mine or well makes.</summary>
    public List<GoodUse> OutputsOf(Building b)
    {
        var list = new List<GoodUse>();
        ref readonly var s = ref StatsOf(b);
        if (s.Recipe != null)
            for (int g = 0; g < b.Stock.Length; g++)
                if (s.Outputs[g] > 0) list.Add(new(g, b.Stock[g], s.Outputs[g], s.Outputs[g] * BatchesPerMinute(b)));
        return list;
    }

    /// <summary>At full power.</summary>
    float BatchesPerMinute(Building b) =>
        60 / StatsOf(b).Recipe!.Seconds * StatsOf(b).ProductionSpeed * (StatsOf(b).Recipe!.Deposit != null ? DepositShare(b) : 1);

    /// <summary>The goods that keep a building from working just now. Empty while it works, is paused, or stands still for another reason.</summary>
    public List<int> LacksOf(Building b)
    {
        var list = new List<int>();
        if (!b.Complete || b.Paused || b.Stock.Length == 0) return list;
        ref readonly var s = ref StatsOf(b);
        if (Def(b).Repair is { } repair)
            list.AddRange(repair.Keeps.Keys.Select(Data.Good).Where(g => b.Stock[g] < 0.1f));
        else if (b.Status == BuildingStatus.NoFuel) list.Add(s.PowerFuel);
        else if (b.Status == BuildingStatus.MissingInputs && s.Recipe != null)
            for (int g = 0; g < b.Stock.Length; g++)
                if (s.Inputs[g] > 0 && b.Stock[g] - s.Inputs[g] < Minimum(b, g) - 1e-4f) list.Add(g);
        return list;
    }

    public LackReason WhyLacking(Building b, int good)
    {
        if (b.Hub == null) return LackReason.NoBase;
        if (Def(b).Repair == null && StatsOf(b).Recipe != null && b.Stock[good] >= StatsOf(b).Inputs[good] - 1e-4f) return LackReason.OwnMinimum;
        float held = b.Hub.Stock[good], keeps = IsGenerator(b) ? 0 : Minimum(b.Hub, good);
        // A trickle that is used up as it comes in is none.
        return held > keeps + 0.5f ? LackReason.OnItsWay : keeps > 0 && held >= 0.5f ? LackReason.BaseKeepsIt : LackReason.BaseHasNone;
    }

    /// <summary>What the buildings at work in a base make and use of a good a minute, at the power there is.</summary>
    public (float Made, float Used) FlowOf(Building hub, int good)
    {
        float made = 0, used = 0;
        float power = hub.PowerDemand > hub.PowerSupply ? hub.PowerSupply / hub.PowerDemand : 1;
        foreach (var b in State.Buildings)
        {
            if (b == hub || b.Hub != hub || !b.Complete || b.Status != BuildingStatus.Working) continue;
            ref readonly var s = ref StatsOf(b);
            if (s.Recipe != null)
            {
                float batches = BatchesPerMinute(b) * power;
                made += s.Outputs[good] * batches;
                used += s.Inputs[good] * batches;
            }
            if (s.PowerFuel == good) used += s.FuelPerSecond * 60 * GeneratorLoad(hub);
        }
        return (made, used);
    }

    /// <summary>How hard the generators of a base work, 0 to 1, going by the power its buildings ask for.</summary>
    float GeneratorLoad(Building hub)
    {
        float free = StatsOf(hub).PowerOutput, burned = 0;
        foreach (var b in State.Buildings)
        {
            if (b == hub || b.Hub != hub || !b.Complete) continue;
            ref readonly var s = ref StatsOf(b);
            if (s.PowerFuel < 0) free += s.PowerOutput;
            else if (b.Stock[s.PowerFuel] > 0) burned += s.PowerOutput;
        }
        return burned > 0 ? Math.Clamp((hub.PowerDemand - free) / burned, 0, 1) : 0;
    }
}
