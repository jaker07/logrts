namespace LogRts.Campaign;

/// <summary>How a place gets its goods.</summary>
public enum SupplyWay
{
    /// <summary>It shares the one stock of the rail grid: at once, and without limit.</summary>
    Grid,
    /// <summary>By road or sea: so much a turn, and one turn on the way.</summary>
    Road,
    /// <summary>Nothing reaches it from the grid or from home.</summary>
    CutOff,
}

/// <summary>Why a region isn't on the rail grid.</summary>
public enum OffGrid
{
    None,
    /// <summary>It has no rail.</summary>
    NoRail,
    /// <summary>All its bridges are down.</summary>
    Bridges,
    /// <summary>It has rail, but none that leads on to home.</summary>
    Gap,
}

/// <summary>Why nothing gets through to a region that is cut off.</summary>
public enum Severed
{
    None,
    /// <summary>No land that is open to its nation leads to it from home, or no way in from home is held.</summary>
    Land,
    /// <summary>The land is open, but some road, port or rail on the way is missing or wrecked.</summary>
    Roads,
}

/// <summary>How a region is supplied, and why no better.</summary>
/// <param name="Room">What can reach it in a turn while nothing else is on the way; <see cref="CampaignSim.Unlimited"/> on the grid.</param>
/// <param name="BySea">The last step of the nearest way is by sea.</param>
public sealed record Standing(SupplyWay Way, OffGrid Off, Severed Cut, float Room, bool BySea);

// The rail grid: every region of a major nation that is joined by rail to home, through neighbors that both have rail. All of
// it shares one stock with home, NationState.Goods; RegionState.Stock is only used off the grid. RegionState.Grid says whose stock a region
// shares, and Settle is the one place that changes it, so that goods go along when the grid grows, shrinks or falls apart.
public sealed partial class CampaignSim
{
    /// <summary>More than anything could want: what links on the grid carry in a turn.</summary>
    public const float Unlimited = 1e9f;

    /// <summary>Whether a region shares its nation's stock.</summary>
    public bool OnGrid(int place) => place != Home && State.Regions[place].Grid >= 0;

    /// <summary>The place that stands for a stock: home for all of the grid, and otherwise the place itself.</summary>
    internal int StockPlace(int place) => OnGrid(place) ? Home : place;

    /// <summary>Whether two places of a nation have one stock.</summary>
    public bool SameStock(int a, int b) => StockPlace(a) == StockPlace(b);

    /// <summary>The regions that share a nation's stock with its home.</summary>
    internal IEnumerable<int> GridOf(int nation) => Enumerable.Range(0, State.Regions.Count).Where(r => State.Regions[r].Grid == nation);

    /// <summary>Every place where a nation has a stock of its own: home with the grid, then the regions it holds off it.</summary>
    internal IEnumerable<int> StocksOf(int nation) => Held(nation).Where(r => !OnGrid(r)).Prepend(Home);

    /// <summary>What a place holds of each good: a region off the grid, or home and the grid together.</summary>
    internal float Storage(int nation, int place) =>
        StockPlace(place) != Home ? Data.Rules.Storage.Region : Data.Rules.Storage.Home + Data.Rules.Storage.Region * GridOf(nation).Count();

    /// <summary>The regions that are joined to a nation's home by rail as things stand.</summary>
    /// <param name="rail">A region to be looked at as if it had rail; -1 for none.</param>
    /// <param name="bridges">A region to be looked at as if its bridges stood; -1 for none.</param>
    internal HashSet<int> JoinedTo(int nation, int rail = -1, int bridges = -1)
    {
        var joined = new HashSet<int>();
        if (!Data.Nations[nation].Def.Major) return joined;
        bool Carries(int r) => State.Regions[r].Controller == nation && (State.Regions[r].Rail > 0 || r == rail) && (!State.Regions[r].BridgesOut || r == bridges);
        var open = new Queue<int>();
        foreach (var region in Data.Theater.Regions)
            if (region.Entry == nation && Carries(region.Index) && joined.Add(region.Index)) open.Enqueue(region.Index);
        while (open.TryDequeue(out int at))
            foreach (int next in Data.Theater.Regions[at].Neighbors)
                if (!joined.Contains(next) && Carries(next))
                {
                    joined.Add(next);
                    open.Enqueue(next);
                }
        return joined;
    }

    /// <summary>The part of a grid's stock that belongs to one place on it: the same for each and for home, and no more than a region holds.</summary>
    float ShareOf(float stock, int regions) => Math.Min(stock / (regions + 1), Data.Rules.Storage.Region);

    /// <summary>Takes a region off the grid it is on, with its share of the stock.</summary>
    void LeaveGrid(int region)
    {
        var state = State.Regions[region];
        if (state.Grid < 0) return;
        var pool = State.Nations[state.Grid].Goods;
        int regions = GridOf(state.Grid).Count();
        for (int g = 0; g < pool.Length; g++)
        {
            float share = ShareOf(pool[g], regions);
            pool[g] -= share;
            state.Stock[g] += share;
        }
        state.Grid = -1;
    }

    /// <summary>
    /// Brings who shares which stock up to date with the rails, the bridges and who holds what. A region that leaves takes its share along,
    /// one that joins brings what it has. Changes nothing when nothing has changed.
    /// </summary>
    internal void Settle()
    {
        var joined = Enumerable.Range(0, State.Nations.Count).Select(n => JoinedTo(n)).ToArray();
        // One by one comes to the same share for each, whatever the order.
        for (int r = 0; r < State.Regions.Count; r++)
            if (State.Regions[r].Grid is >= 0 and var grid && !joined[grid].Contains(r)) LeaveGrid(r);
        for (int n = 0; n < joined.Length; n++)
            foreach (int r in joined[n])
            {
                var region = State.Regions[r];
                region.Grid = n;
                for (int g = 0; g < region.Stock.Length; g++) State.Nations[n].Goods[g] += region.Stock[g];
                Array.Clear(region.Stock);
            }
    }

    // ---- The questions the rest asks ----

    /// <summary>How a region that a nation holds gets its goods, and why no better.</summary>
    public Standing StandingOf(int nation, int region)
    {
        if (State.Regions[region].Grid == nation) return new(SupplyWay.Grid, OffGrid.None, Severed.None, Unlimited, false);
        var state = State.Regions[region];
        var off = state.BridgesOut ? OffGrid.Bridges : state.Rail == 0 ? OffGrid.NoRail : OffGrid.Gap;
        var network = new Network(this);
        float room = 0;
        bool sea = false;
        while (network.Route(nation, region, place => StockPlace(place) == Home) is { } route)
        {
            if (room == 0)
            {
                int before = route.Places[^2];
                sea = WholeLinks(nation, before, region) is { Sea: > 0, Road: 0 };
            }
            room += route.Room;
            network.Use(route, route.Room);
        }
        return room > 0 ? new(SupplyWay.Road, off, Severed.None, room, sea) : new(SupplyWay.CutOff, off, LandOpen(nation, region) ? Severed.Roads : Severed.Land, 0, false);
    }

    /// <summary>Whether land open to a nation leads from its home to a region, whatever the roads are like.</summary>
    bool LandOpen(int nation, int region)
    {
        var seen = new HashSet<int> { region };
        var open = new Queue<int>(seen);
        while (open.TryDequeue(out int at))
        {
            if (Data.Theater.Regions[at].Entry == nation && State.Regions[at].Controller == nation) return true;
            foreach (var next in Data.Theater.Regions)
                if ((Data.Theater.Regions[at].Neighbors.Contains(next.Index) || next.SharesSea(Data.Theater.Regions[at]))
                    && CanUse(State.Regions[next.Index].Controller, nation) && seen.Add(next.Index)) open.Enqueue(next.Index);
        }
        return false;
    }

    /// <summary>The regions that would come onto the grid if one that a nation holds had rail, itself among them; empty when it wouldn't help.</summary>
    public IReadOnlyList<int> JoinsWithRail(int nation, int region) => Joining(nation, region, -1);
    /// <summary>The same if the bridges of one were rebuilt.</summary>
    public IReadOnlyList<int> JoinsWithBridges(int nation, int region) => Joining(nation, -1, region);
    IReadOnlyList<int> Joining(int nation, int rail, int bridges) => JoinedTo(nation, rail, bridges).Except(GridOf(nation)).Order().ToList();
}
