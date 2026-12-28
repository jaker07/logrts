namespace LogRts.Campaign;

// Who comes first when a good doesn't reach (CROSSINGS_AND_RAIL.md, R2). Every use of a good is one of six, served in a fixed order
// that the player can change for each good. The turn takes goods in an order of its own (factories in step 2, the rest in step 6,
// an operation in step 8), so each use leaves what those ranked above it will still take.
public sealed partial class CampaignSim
{
    /// <summary>The order uses are served in when a good doesn't reach, unless the player has changed it for that good.</summary>
    public static IReadOnlyList<SupplyUse> DefaultUseOrder { get; } = Enum.GetValues<SupplyUse>();
    static int Uses6 => DefaultUseOrder.Count;

    /// <summary>The order a nation serves uses in for one good, the first to be served first.</summary>
    public IReadOnlyList<SupplyUse> UseOrderOf(int nation, int good) =>
        State.Nations[nation].UseOrder.TryGetValue(good, out var order) ? order : DefaultUseOrder;

    /// <summary>Where a use stands in a good's order: 0 is served first.</summary>
    int RankOf(int nation, int good, SupplyUse use)
    {
        var order = UseOrderOf(nation, good);
        for (int i = 0; i < order.Count; i++)
            if (order[i] == use) return i;
        return (int)use;
    }

    /// <summary>When in the turn a use takes its goods.</summary>
    static int TakenAt(SupplyUse use) => use switch
    {
        SupplyUse.Factories => 0,
        SupplyUse.Forces => 1,
        SupplyUse.Repairs => 2,
        SupplyUse.Construction => 3,
        SupplyUse.Plants => 4,
        _ => 5, // the operation draws its goods when it starts
    };

    /// <summary>What a use has to leave in a stock: what the uses ranked above it for a good will still take this turn.</summary>
    float[] HeldBack(int nation, int place, SupplyUse use)
    {
        int goods = Data.Game.Goods.Count;
        var held = new float[goods];
        float[]?[] demands = new float[]?[Uses6];
        for (int g = 0; g < goods; g++)
        {
            int own = RankOf(nation, g, use);
            foreach (var other in DefaultUseOrder)
                if (TakenAt(other) > TakenAt(use) && RankOf(nation, g, other) < own)
                    held[g] += (demands[(int)other] ??= DemandNow(nation, StockPlace(place), other))[g];
        }
        return held;
    }

    /// <summary>What one use may take of the stock in a place.</summary>
    float[] FreeAt(int nation, int place, SupplyUse use)
    {
        var held = HeldBack(nation, place, use);
        return StockAt(nation, place).Select((v, g) => Math.Max(0, v - held[g])).ToArray();
    }

    /// <summary>What a use will take this turn of the stock a place shares, for home that of the whole grid. Factories are not asked for: they are first to take.</summary>
    float[] DemandNow(int nation, int place, SupplyUse use)
    {
        var total = new float[Data.Game.Goods.Count];
        bool pooled = place == Home;
        var here = pooled ? GridOf(nation).ToList() : new List<int> { place };
        switch (use)
        {
            case SupplyUse.Operation:
                Add(total, SetAside(nation, place));
                break;
            case SupplyUse.Forces:
                foreach (int r in here) Add(total, UpkeepAt(nation, r));
                break;
            case SupplyUse.Repairs:
                foreach (int r in here.Where(r => Holds(nation, r)))
                {
                    Add(total, RepairNeeds(nation, r));
                    if (Data.Nations[nation].Def.Major) Add(total, ForceRepairNeeds(nation, r));
                }
                break;
            case SupplyUse.Construction:
                var free = (float[])StockAt(nation, place).Clone();
                foreach (var project in ProjectsIn(nation, pooled ? here.Prepend(Home) : here))
                {
                    var needs = Instalment(project);
                    if (needs.Where((v, g) => free[g] < v - 0.01f).Any()) continue;
                    for (int g = 0; g < needs.Length; g++) free[g] -= needs[g];
                    Add(total, needs);
                }
                break;
            case SupplyUse.Plants:
                if (State.Nations[nation].CrewsUnpaid > 0) break;
                foreach (int r in pooled ? here.Prepend(Home) : here)
                    if (r == Home || Holds(nation, r)) Add(total, LineNeeds(nation, r).SelectMany(n => new[] { n.Needs }).Aggregate(new float[total.Length], (sum, v) => { Add(sum, v); return sum; }));
                break;
        }
        return total;
    }

    /// <summary>A nation's projects in some places, those marked first before the others.</summary>
    IEnumerable<Project> ProjectsIn(int nation, IEnumerable<int> places)
    {
        var set = places.ToHashSet();
        return State.Projects.Where(p => p.Nation == nation && set.Contains(p.Place)).OrderBy(p => Turnwise(p.Priority));
    }

    /// <summary>Sorts first before usual before last.</summary>
    static int Turnwise(Priority p) => p == Priority.High ? 0 : p == Priority.Low ? 2 : 1;
}
