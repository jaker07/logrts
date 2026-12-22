using LogRts.Sim;

namespace LogRts.Campaign;

/// <summary>Everything about a running campaign that is saved. Nations, regions, goods and buildings are by index.</summary>
public sealed class CampaignState
{
    public int Turn { get; set; }
    /// <summary>The only source of chance, so that the same start and orders give the same campaign.</summary>
    public Rng Rng { get; set; } = new();
    public int PlayerNation { get; set; }
    public string Difficulty { get; set; } = "normal";
    public List<NationState> Nations { get; set; } = new();
    public List<RegionState> Regions { get; set; } = new();
    /// <summary>Given this turn and not yet carried out.</summary>
    public List<PendingOrder> Orders { get; set; } = new();
    /// <summary>What happened in the last turn.</summary>
    public List<TurnReport> Reports { get; set; } = new();
}

public sealed class NationState
{
    /// <summary>The home stock, by good.</summary>
    public float[] Goods { get; set; } = Array.Empty<float>();
    /// <summary>Level of the home facility by building type.</summary>
    public int[] Facilities { get; set; } = Array.Empty<int>();
    /// <summary>Who goes first for the home facility's inputs, by building type.</summary>
    public Priority[] Priorities { get; set; } = Array.Empty<Priority>();
    /// <summary>-100 to 100, by nation. The same both ways round.</summary>
    public int[] Relations { get; set; } = Array.Empty<int>();
}

public sealed class RegionState
{
    public int Owner { get; set; }
    /// <summary>Who holds it now; not the owner when it is occupied.</summary>
    public int Controller { get; set; }
    /// <summary>Level of the facility by building type.</summary>
    public int[] Facilities { get; set; } = Array.Empty<int>();
    /// <summary>0 to 1 by building type.</summary>
    public float[] Damage { get; set; } = Array.Empty<float>();
    public Priority[] Priorities { get; set; } = Array.Empty<Priority>();
    /// <summary>By good.</summary>
    public float[] Stock { get; set; } = Array.Empty<float>();
    public int Road { get; set; }
    public int Rail { get; set; }
    public int Port { get; set; }
    public int Fortification { get; set; }
}

/// <summary>Who is served first when inputs are short.</summary>
public enum Priority { Normal, High, Low, Off }
