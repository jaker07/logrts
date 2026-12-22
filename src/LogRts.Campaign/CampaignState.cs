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
    /// <summary>Goods sent by order that haven't gone yet, or go every turn.</summary>
    public List<Shipment> Shipments { get; set; } = new();
    /// <summary>By good: the market price as a share of the base price.</summary>
    public float[] Prices { get; set; } = Array.Empty<float>();
    public List<Agreement> Agreements { get; set; } = new();
    public List<Offer> Offers { get; set; } = new();
    /// <summary>The last number given to an offer, agreement or project.</summary>
    public int LastId { get; set; }
    public List<Project> Projects { get; set; } = new();
    /// <summary>What vehicle plants are making.</summary>
    public List<ProductionLine> Lines { get; set; } = new();
    public List<Force> Forces { get; set; } = new();
    /// <summary>Vehicles ordered into the theater, until supply has moved what it can.</summary>
    public List<Deployment> Deployments { get; set; } = new();
    /// <summary>What went along each link in the last turn.</summary>
    public List<Flow> Flows { get; set; } = new();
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
    /// <summary>Nations this one won't trade with or let through, by nation.</summary>
    public bool[] Embargoes { get; set; } = Array.Empty<bool>();
    /// <summary>By good: what is not to be sent away from home, or used by its vehicle plants.</summary>
    public float[] Keep { get; set; } = Array.Empty<float>();
    public float Money { get; set; }
    /// <summary>Technologies it has, by index: its traits and what it has finished.</summary>
    public List<int> Techs { get; set; } = new();
    /// <summary>What it is researching now, at most two.</summary>
    public List<int> Researching { get; set; } = new();
    /// <summary>Points spent on each technology so far, by index. They are kept when research stops.</summary>
    public float[] Progress { get; set; } = Array.Empty<float>();
    /// <summary>Finished vehicles not yet in a force, by unit type.</summary>
    public int[] Pool { get; set; } = Array.Empty<int>();
    /// <summary>People free to crew vehicles.</summary>
    public float Manpower { get; set; }
    /// <summary>What is being gathered for the next operation; null when none is planned.</summary>
    public OperationStore? Operation { get; set; }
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
    /// <summary>By good: what is not to be sent away from here, or used by vehicle plants.</summary>
    public float[] Keep { get; set; } = Array.Empty<float>();
    /// <summary>0 to 1: how badly roads, rail and port are wrecked.</summary>
    public float TransportDamage { get; set; }
    public int Road { get; set; }
    public int Rail { get; set; }
    public int Port { get; set; }
    public int Fortification { get; set; }
}

/// <summary>Vehicles to go from a nation's pool to a region.</summary>
public sealed class Deployment
{
    public int Nation { get; set; }
    public int Region { get; set; }
    public int Unit { get; set; }
    public int Count { get; set; }
}

/// <summary>Goods one nation has ordered from one place to another. Places are regions, or -1 for home.</summary>
public sealed class Shipment
{
    public int Nation { get; set; }
    public int From { get; set; }
    public int To { get; set; }
    public int Good { get; set; }
    public float Amount { get; set; }
    public bool Repeat { get; set; }
}

/// <summary>Goods that went along one link, in one direction. Places are regions, or -1 for home.</summary>
public sealed class Flow
{
    public int From { get; set; }
    public int To { get; set; }
    public float Amount { get; set; }
}

/// <summary>What the next operation needs, and the region it is gathered in.</summary>
public sealed class OperationStore
{
    public int Region { get; set; }
    /// <summary>By good.</summary>
    public float[] Goods { get; set; } = Array.Empty<float>();
}

/// <summary>Goods one nation sends another each turn for money.</summary>
public sealed class Agreement
{
    public int Id { get; set; }
    public int Seller { get; set; }
    public int Buyer { get; set; }
    public int Good { get; set; }
    /// <summary>Each turn.</summary>
    public float Amount { get; set; }
    /// <summary>For each unit.</summary>
    public float Price { get; set; }
    public int TurnsLeft { get; set; }
}

/// <summary>Something a nation may take up: goods each turn for some turns, or vehicles once.</summary>
public sealed class Offer
{
    public int Id { get; set; }
    public int Seller { get; set; }
    public int Buyer { get; set; }
    /// <summary>-1 for vehicles.</summary>
    public int Good { get; set; } = -1;
    /// <summary>-1 for goods.</summary>
    public int Unit { get; set; } = -1;
    public float Amount { get; set; }
    public float Price { get; set; }
    /// <summary>How long an agreement for goods would last.</summary>
    public int Turns { get; set; }
    /// <summary>The turn an offer of vehicles is withdrawn.</summary>
    public int Expires { get; set; }
}

public enum ProjectKind { Facility, Road, Rail, Port, Fortification }

/// <summary>A level of something being built. Places are regions, or -1 for home.</summary>
public sealed class Project
{
    public int Id { get; set; }
    public int Nation { get; set; }
    public int Place { get; set; }
    public ProjectKind Kind { get; set; }
    /// <summary>The building, for a facility; -1 otherwise.</summary>
    public int Building { get; set; } = -1;
    /// <summary>Turns of goods it still needs.</summary>
    public int TurnsLeft { get; set; }
}

/// <summary>One kind of vehicle made by a nation's plants in a place. Places are regions, or -1 for home.</summary>
public sealed class ProductionLine
{
    public int Nation { get; set; }
    public int Place { get; set; }
    public int Unit { get; set; }
    /// <summary>Its part of the plants' capacity, against the other lines there.</summary>
    public float Share { get; set; }
    /// <summary>Vehicles begun and paid for but not finished, mostly less than one.</summary>
    public float Progress { get; set; }
}

/// <summary>Vehicles of one nation in one region.</summary>
public sealed class Force
{
    public int Nation { get; set; }
    public int Region { get; set; }
    /// <summary>By unit type.</summary>
    public int[] Units { get; set; } = Array.Empty<int>();
    /// <summary>The share of the fuel it needed last turn that it got.</summary>
    public float Fuel { get; set; } = 1;
    /// <summary>The same for ammunition and drones.</summary>
    public float Ammunition { get; set; } = 1;
}

/// <summary>Who is served first when inputs are short.</summary>
public enum Priority { Normal, High, Low, Off }
