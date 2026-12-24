namespace LogRts.Campaign;

/// <summary>Fuel a kind of facility burns for power, or makes, in one place.</summary>
public sealed record FuelAt(int Place, int Building, float Amount);

// What the screens behind the top bar's figures read.
public sealed partial class NationView
{
    /// <summary>What its working facilities burn for power in a turn, by place and kind.</summary>
    public IReadOnlyList<FuelAt> FuelBurned() =>
        (from place in Places from plan in _sim.Plans(Nation, place) where plan.Fuel > 0 select new FuelAt(place, plan.Building, plan.Fuel)).ToList();

    /// <summary>What its working facilities make of fuel in a turn, by place and kind.</summary>
    public IReadOnlyList<FuelAt> FuelMade() =>
        (from place in Places from plan in _sim.Plans(Nation, place) where plan.Outputs[Data.FuelGood] > 0
         select new FuelAt(place, plan.Building, plan.Outputs[Data.FuelGood])).ToList();

    /// <summary>The turn whoever holds a region now took it; 0 when it has not changed hands. No secret.</summary>
    public int HeldSince(int region) => _sim.State.Regions[region].Since;

    /// <summary>The key regions either side holds, and held at the start of each of the last turns: the map is no secret.</summary>
    public int KeyRegionsOf(int major) => _sim.KeyRegions(major);
    public float[] PastKeys(int major) =>
        _sim.State.History.TakeLast(CampaignSim.LedgerTurns + 1).Where(h => h.Keys.Length > major).Select(h => (float)h.Keys[major]).ToArray();
}
