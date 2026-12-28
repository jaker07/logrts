namespace LogRts.Campaign;

// The rail grid as the nation sees it: who shares its stock, and how the others are supplied.
public sealed partial class NationView
{
    /// <summary>How one of its own regions gets its goods, and why no better; null for any other region, and for home.</summary>
    public Standing? StandingOf(int region) => region != CampaignSim.Home && Controller(region) == Nation ? _sim.StandingOf(Nation, region) : null;
    /// <summary>Whether a region of its own is on its rail grid.</summary>
    public bool OnGrid(int region) => region != CampaignSim.Home && Controller(region) == Nation && _sim.OnGrid(region);
    /// <summary>The regions that would come onto the grid if one of its own had rail, itself among them; empty when it wouldn't help.</summary>
    public IReadOnlyList<int> JoinsWithRail(int region) => Controller(region) == Nation ? _sim.JoinsWithRail(Nation, region) : Array.Empty<int>();
    /// <summary>All the map's bridges there are down, until somebody rebuilds them.</summary>
    public bool BridgesOut(int region) => _sim.State.Regions[region].BridgesOut;
    /// <summary>The same if its fallen bridges were rebuilt.</summary>
    public IReadOnlyList<int> JoinsWithBridges(int region) => Controller(region) == Nation ? _sim.JoinsWithBridges(Nation, region) : Array.Empty<int>();

    /// <summary>The places that have a stock of their own: home, which stands for all of the grid, and the regions off it.</summary>
    public IEnumerable<int> Stocks => _sim.StocksOf(Nation);
    public bool SameStock(int a, int b) => _sim.SameStock(a, b);
    /// <summary>Goods on the road to a place. They are there when the turn is over, so there are none except while a turn waits for a battle.</summary>
    public float OnTheWay(int place, int good) => _sim.Coming(Nation, place, good);
}
