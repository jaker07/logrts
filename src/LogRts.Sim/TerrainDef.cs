namespace LogRts.Sim;

/// <summary>What a terrain type makes of a battle map (terrain.json). The region adds its seed and how built-up it is.
/// The figures of industrial_mixed are the ones to compare with: 1 of anything is as much as there.</summary>
public sealed class TerrainDef
{
    /// <summary>How rough and how wet the ground of a campaign region is, 0 to 1. Setups that name their own keep those.</summary>
    public float Hills { get; set; } = 0.5f;
    public float Water { get; set; } = 0.5f;
    /// <summary>How deep the ridges and hollows across the open country are.</summary>
    public float Swell { get; set; } = 1;
    /// <summary>Added to how readily high hills rise, from -0.2 (hardly any) to 0.2.</summary>
    public float Heights { get; set; }
    /// <summary>How far the sea comes in along one edge of the map, in cells; 0 for none.</summary>
    public int Sea { get; set; }
    /// <summary>The share of the open country under woods is what the noise has above this: lower is denser.</summary>
    public float Woods { get; set; } = 0.69f;
    /// <summary>Lines of trees along field edges, and groves.</summary>
    public float TreeLines { get; set; } = 1;
    public float Groves { get; set; } = 1;
    /// <summary>Ground dries out where the noise is above this: lower is drier.</summary>
    public float Dry { get; set; } = 0.52f;
    public TownRules Towns { get; set; } = new();
}

public sealed class TownRules
{
    /// <summary>How many: the first, and so many more for a region that is built up all over.</summary>
    public float Count { get; set; } = 2;
    public float CountBuiltUp { get; set; } = 4;
    /// <summary>Cells from the middle to the edge: the smallest, the largest, and how much larger that is where it is built up all over.</summary>
    public int Smallest { get; set; } = 8;
    public int Largest { get; set; } = 10;
    public float LargestBuiltUp { get; set; } = 6;
    /// <summary>Cells between the middles of two towns, at least.</summary>
    public int Apart { get; set; } = 44;
    /// <summary>All on one grid of streets, so that towns that touch grow into a city.</summary>
    public bool OneGrid { get; set; }
    /// <summary>How many of them are factories and a rail yard rather than houses.</summary>
    public int Industrial { get; set; } = 1;
}
