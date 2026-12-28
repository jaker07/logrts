using LogRts.Sim;

namespace LogRts.Campaign;

public sealed partial class CampaignSim
{
    /// <summary>The place that is a nation's home, off the map; every other place is a region index.</summary>
    public const int Home = -1;

    /// <summary>What one facility would use and make in a turn with everything it asks for.</summary>
    /// <param name="Fuel">Burned for power, apart from what the recipe takes.</param>
    /// <param name="Depth">How far down the chain it is: what makes a thing comes before what takes it.</param>
    /// <param name="FuelChain">It makes fuel or what fuel is made of, so it never stops for want of it.</param>
    /// <param name="Place">Where it stands.</param>
    internal readonly record struct FacilityPlan(int Building, Priority Priority, float Fuel, float[] Inputs, float[] Outputs, int Depth, bool FuelChain, int Place);

    /// <summary>The goods in a place. All places on a nation's rail grid share its home's.</summary>
    internal float[] StockAt(int nation, int place) =>
        place == Home ? State.Nations[nation].Goods : State.Regions[place].Grid is >= 0 and var grid ? State.Nations[grid].Goods : State.Regions[place].Stock;
    /// <summary>What a stock is told to keep back.</summary>
    internal float[] KeepAt(int nation, int place) => StockPlace(place) == Home ? State.Nations[nation].Keep : State.Regions[place].Keep;
    int[] FacilitiesAt(int nation, int place) => place == Home ? State.Nations[nation].Facilities : State.Regions[place].Facilities;
    Priority[] PrioritiesAt(int nation, int place) => place == Home ? State.Nations[nation].Priorities : State.Regions[place].Priorities;
    /// <summary>The part of a facility that isn't working: wrecked, or not yet running for a new controller.</summary>
    float DamageAt(int place, int building) => place == Home ? 0 : 1 - (1 - State.Regions[place].Damage[building]) * Yield(State.Regions[place]);
    /// <summary>What a region gives of what it could: less for some turns after it has been taken.</summary>
    float Yield(RegionState region)
    {
        var rules = Data.Rules.Operations.Capture;
        return region.Unsettled <= 0 ? 1 : 1 - (1 - rules.Yield) * region.Unsettled / Math.Max(1, rules.Turns);
    }

    float TurnSeconds => Data.Rules.TurnMinutes * 60;

    /// <summary>The facilities of a place that are working, in the order of the chain.</summary>
    internal List<FacilityPlan> Plans(int nation, int place)
    {
        var stats = Stats(nation);
        int[] levels = FacilitiesAt(nation, place);
        var plans = new List<FacilityPlan>();
        for (int b = 0; b < levels.Length; b++)
        {
            var building = stats.Buildings[b];
            var priority = PrioritiesAt(nation, place)[b];
            if (levels[b] == 0 || building.Recipe == null || priority == Priority.Off) continue;
            float working = levels[b] * (1 - DamageAt(place, b));
            float cycles = working * TurnSeconds / building.Recipe.Seconds * building.ProductionSpeed;
            // Only the hardest level gets more from home, and the player is told so.
            float bonus = place == Home && State.Nations[nation].Level is { } level ? 1 + Data.Ai.Levels[level].Goods : 1;
            plans.Add(new FacilityPlan(b, priority, working * PowerFuel(nation, b, place),
                building.Inputs.Select(a => a * cycles).ToArray(), building.Outputs.Select(a => a * cycles * bonus).ToArray(),
                Data.Depth(building.Recipe.Id), Data.IsFuelChain(building.Recipe.Id), place));
        }
        return plans.OrderBy(p => p.Depth).ThenBy(p => p.Building).ToList();
    }

    /// <summary>The working facilities that share a stock: those of one place off the grid, or of home and the grid together.</summary>
    List<FacilityPlan> PlansSharing(int nation, int place)
    {
        if (StockPlace(place) != Home) return Plans(nation, place);
        var all = GridOf(nation).SelectMany(r => Plans(nation, r));
        // Local nations have no home.
        if (Data.Nations[nation].Def.Major) all = Plans(nation, Home).Concat(all);
        return all.OrderBy(p => p.Depth).ThenBy(p => p.Building).ThenBy(p => p.Place).ToList();
    }

    /// <summary>
    /// The fuel one level of a building burns in a turn for its power: what a diesel generator burns to make as much.
    /// </summary>
    /// <param name="place">Where it stands: solar fields there take over what they can of it.</param>
    internal float PowerFuel(int nation, int building, int place = Home)
    {
        // Local nations' industry runs on their own civil power: they have no home to ship them fuel.
        if (!Data.Nations[nation].Def.Major) return 0;
        var stats = Stats(nation);
        var generator = stats.Buildings[Data.Generator];
        return stats.Buildings[building].PowerUse / generator.PowerOutput * generator.FuelPerSecond * TurnSeconds * stats.Campaign.PowerFuel * (1 - SolarShare(nation, place));
    }

    /// <summary>The working levels of solar in a region.</summary>
    float SolarAt(int place)
    {
        if (place == Home) return 0;
        float working = 0;
        for (int b = 0; b < State.Regions[place].Facilities.Length; b++)
            if (State.Regions[place].Facilities[b] > 0 && Data.IsSolar(b)) working += State.Regions[place].Facilities[b] * (1 - DamageAt(place, b));
        return working;
    }

    /// <summary>The share of its industry's power that a region's solar fields give.</summary>
    float SolarShare(int nation, int place)
    {
        if (SolarAt(place) <= 0) return 0;
        var stats = Stats(nation);
        float made = 0, used = 0;
        for (int b = 0; b < State.Regions[place].Facilities.Length; b++)
        {
            float working = State.Regions[place].Facilities[b] * (1 - DamageAt(place, b));
            if (Data.IsSolar(b)) made += working * stats.Buildings[b].PowerOutput;
            else if (State.Regions[place].Priorities[b] != Priority.Off) used += working * stats.Buildings[b].PowerUse;
        }
        return used <= 0 ? 0 : Math.Min(1, made / used);
    }

    /// <summary>Shares an amount among those that want it: the higher priority first, and in proportion within one.</summary>
    static float[] Share(float amount, IReadOnlyList<float> wanted, IReadOnlyList<Priority> priority)
    {
        var given = new float[wanted.Count];
        foreach (var rank in new[] { Priority.High, Priority.Normal, Priority.Low })
        {
            float total = 0;
            for (int i = 0; i < wanted.Count; i++)
                if (priority[i] == rank) total += wanted[i];
            if (total <= 0) continue;
            float part = Math.Min(1, amount / total);
            for (int i = 0; i < wanted.Count; i++)
                if (priority[i] == rank) given[i] = wanted[i] * part;
            amount = Math.Max(0, amount - total * part);
        }
        return given;
    }
}
