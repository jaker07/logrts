using LogRts.Sim;

namespace LogRts.Campaign;

/// <summary>Everything about a running campaign that is saved. Nations, regions, goods and buildings are by index.</summary>
public sealed partial class CampaignState
{
    public int Turn { get; set; }
    /// <summary>The only source of chance, so that the same start and orders give the same campaign.</summary>
    public Rng Rng { get; set; } = new();
    public int PlayerNation { get; set; }
    public string Difficulty { get; set; } = "normal";
    /// <summary>A short war was chosen: the key regions are held for fewer turns, and the armistice comes sooner.</summary>
    public bool ShortWar { get; set; }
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
    /// <summary>Goods on the road since this turn's supply; they arrive when it ends.</summary>
    public List<Transit> OnTheWay { get; set; } = new();
    /// <summary>What went along each link in the last turn.</summary>
    public List<Flow> Flows { get; set; } = new();
    /// <summary>The turn has stopped in the middle for a battle the player may fight; null between turns.</summary>
    public BattlePause? Battle { get; set; }
    /// <summary>What happened in the last turn.</summary>
    public List<TurnReport> Reports { get; set; } = new();
    /// <summary>The operations and other fights of the last turn.</summary>
    public List<OperationResult> Results { get; set; } = new();
    /// <summary>How the war stood at the start of each turn, and now.</summary>
    public List<TurnRecord> History { get; set; } = new();
    /// <summary>What changed each major nation's figures, for the last <see cref="CampaignSim.LedgerTurns"/> turns.</summary>
    public List<LedgerTurn> Ledger { get; set; } = new();
    /// <summary>The main moves of every turn so far.</summary>
    public List<TurnReport> Moves { get; set; } = new();
    /// <summary>Events waiting for a choice.</summary>
    public List<PendingEvent> Events { get; set; } = new();
    /// <summary>The war is over: nothing changes any more.</summary>
    public bool Over { get; set; }
    /// <summary>The major nation that won, or -1 while it goes on or when nobody did.</summary>
    public int Winner { get; set; } = -1;
    public WarEnd End { get; set; }
}

public sealed class NationState
{
    /// <summary>The home stock, by good. All regions on the nation's rail grid share it.</summary>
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
    /// <summary>By good: the order its uses are served in when there isn't enough, where the player changed it.</summary>
    public Dictionary<int, SupplyUse[]> UseOrder { get; set; } = new();
    public float Money { get; set; }
    /// <summary>The share of its crews' pay that was missing last turn, 0 to 1. Its vehicle plants stand while it is above 0.</summary>
    public float CrewsUnpaid { get; set; }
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
    /// <summary>The operation of this turn, for which goods are being gathered; null when none is planned.</summary>
    public OperationStore? Operation { get; set; }
    /// <summary>The major nation whose side it is on; -1 for none. A major nation is on its own.</summary>
    public int Side { get; set; } = -1;
    /// <summary>One of the difficulties when the computer plays this nation; null when it doesn't.</summary>
    public string? Level { get; set; }
    /// <summary>By nation: 1 lets its goods through whatever the relations, -1 doesn't, 0 goes by the relations.</summary>
    public int[] Transit { get; set; } = Array.Empty<int>();
    /// <summary>By nation: whether that one has attacked it.</summary>
    public bool[] AttackedBy { get; set; } = Array.Empty<bool>();
    /// <summary>What it knows of each region it doesn't hold.</summary>
    public Sighting[] Seen { get; set; } = Array.Empty<Sighting>();
    /// <summary>0 to 100, for a major nation.</summary>
    public float WarSupport { get; set; }
    /// <summary>What this turn's fights have done to it so far.</summary>
    public float SupportChange { get; set; }
    /// <summary>That change by cause, to go into the ledger when it is applied.</summary>
    public List<LedgerEntry> SupportCauses { get; set; } = new();
    /// <summary>People lost, in this turn and in all.</summary>
    public float TurnCasualties { get; set; }
    public float Casualties { get; set; }
    /// <summary>Turns in a row that its side has held enough key regions to win.</summary>
    public int KeyTurns { get; set; }
    /// <summary>By event: the turn it last came to this nation, or -1.</summary>
    public int[] EventTurns { get; set; } = Array.Empty<int>();
    /// <summary>What the computer means to go on with.</summary>
    public AiMemory Ai { get; set; } = new();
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
    /// <summary>The nation whose home stock it shares, being on its rail grid; -1 for none.</summary>
    public int Grid { get; set; } = -1;
    /// <summary>What it has of its own, by good: nothing while it is on the grid.</summary>
    public float[] Stock { get; set; } = Array.Empty<float>();
    /// <summary>By good: what is not to be sent away from here, or used by vehicle plants.</summary>
    public float[] Keep { get; set; } = Array.Empty<float>();
    /// <summary>0 to 1: how badly roads, rail and port are wrecked.</summary>
    public float TransportDamage { get; set; }
    public int Road { get; set; }
    public int Rail { get; set; }
    public int Port { get; set; }
    public int Fortification { get; set; }
    /// <summary>1 when there is a research laboratory here.</summary>
    public int Lab { get; set; }
    /// <summary>0 to 1: how badly the laboratory is wrecked.</summary>
    public float LabDamage { get; set; }
    /// <summary>The turn whoever holds it now took it; 0 when it has not changed hands.</summary>
    public int Since { get; set; }
    /// <summary>Turns until it gives a new controller all it can.</summary>
    public int Unsettled { get; set; }
    /// <summary>What the player built here in battles and has not lost: it stands there again in the next one.</summary>
    public List<BuiltResult> Built { get; set; } = new();
    /// <summary>Road cells the player laid here in battles, each once, whoever holds the region now.</summary>
    public List<CellSpec> BuiltRoads { get; set; } = new();
    /// <summary>The bridges of those roads that were left damaged or down.</summary>
    public List<BridgeSpec> BuiltBridges { get; set; } = new();
    /// <summary>The map's own bridges that a battle left damaged or down; the others are whole.</summary>
    public List<BridgeSpec> Bridges { get; set; } = new();
    /// <summary>All of the map's own bridges are down: the region is off the rail grid until they are rebuilt.</summary>
    public bool BridgesOut { get; set; }
}

/// <summary>What a nation last knew of the forces in a region that isn't its own.</summary>
public sealed class Sighting
{
    /// <summary>The turn it was seen; -1 for never.</summary>
    public int Turn { get; set; } = -1;
    /// <summary>Of every force there that isn't on its side, as far as it can tell.</summary>
    public float Strength { get; set; }
    /// <summary>How wrong that can be, as a share.</summary>
    public float Error { get; set; }
    public int Fortification { get; set; }
}

/// <summary>An event that has come to a nation and what it is about.</summary>
public sealed class PendingEvent
{
    public int Id { get; set; }
    /// <summary>By the order of events.json.</summary>
    public int Event { get; set; }
    public int Nation { get; set; }
    /// <summary>The local nation it is about; -1 for none.</summary>
    public int Local { get; set; } = -1;
    public int Turn { get; set; }
}

public enum WarEnd { None, KeyRegions, WarSupport, Armistice }

public sealed class AiMemory
{
    /// <summary>The region it is gathering against, and the one it gathers in; -1 for none.</summary>
    public int Target { get; set; } = -1;
    public int From { get; set; } = -1;
    /// <summary>Turns without an offensive.</summary>
    public int Idle { get; set; }
    /// <summary>Fuel has held it up more than electronics have: it wants vehicles that burn less, or none.</summary>
    public bool Electrifies { get; set; }
}

/// <summary>Vehicles to go from a nation's pool to a region.</summary>
public sealed class Deployment
{
    public int Nation { get; set; }
    public int Region { get; set; }
    public int Unit { get; set; }
    public int Count { get; set; }
    /// <summary>The force they join, or are to be; 0 for whichever is there.</summary>
    public int Force { get; set; }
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

/// <summary>Goods of a nation on their way to a place: a region, or -1 for home and its grid.</summary>
public sealed class Transit
{
    public int Nation { get; set; }
    public int To { get; set; }
    public int Good { get; set; }
    public float Amount { get; set; }
}

/// <summary>Goods that went along one link, in one direction. Places are regions, or -1 for home.</summary>
public sealed class Flow
{
    public int From { get; set; }
    public int To { get; set; }
    public float Amount { get; set; }
}

/// <summary>Where the fights of a turn stand while the player is in, or before, a battle.</summary>
public sealed class BattlePause
{
    /// <summary>The nation whose operation it is about.</summary>
    public int Nation { get; set; }
    /// <summary>The nations whose operations come after it.</summary>
    public List<int> Left { get; set; } = new();
    /// <summary>Regions that have had their fight.</summary>
    public List<int> Busy { get; set; } = new();
    /// <summary>A battle that was begun was saved along with the campaign.</summary>
    public bool Begun { get; set; }
    /// <summary>What each side has bought for the battle; null for nothing.</summary>
    public BoughtGoods? Attacker { get; set; }
    public BoughtGoods? Defender { get; set; }
    /// <summary>What comes to the defender's help, if anything; the player's can change until the battle begins.</summary>
    public HelpStore? Help { get; set; }
}

/// <summary>Goods bought for a battle, with the money set aside for all of them. By good.</summary>
public sealed class BoughtGoods
{
    public float[] Amounts { get; set; } = Array.Empty<float>();
    /// <summary>For one unit, as it was when they were ordered.</summary>
    public float[] Prices { get; set; } = Array.Empty<float>();
}

public enum OperationKind { Buildup, Offensive, Raid }

/// <summary>A nation's operation of the turn: what it needs, and the region it is gathered in.</summary>
public sealed class OperationStore
{
    public OperationKind Kind { get; set; }
    /// <summary>Where it starts from, or what is built up.</summary>
    public int Region { get; set; }
    /// <summary>The region it goes into; -1 for a buildup.</summary>
    public int Target { get; set; } = -1;
    /// <summary>The forces committed to it, by id.</summary>
    public List<int> Forces { get; set; } = new();
    /// <summary>The share of them that stays behind to hold the region.</summary>
    public float Leave { get; set; }
    /// <summary>By good.</summary>
    public float[] Goods { get; set; } = Array.Empty<float>();
    /// <summary>What is to be bought for the battle, by good. Only a battle that is played uses and costs it.</summary>
    public float[] Supplies { get; set; } = Array.Empty<float>();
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
    /// <summary>What has arrived under it so far.</summary>
    public float Delivered { get; set; }
    /// <summary>The turn it ended, or -1 while it runs; and why.</summary>
    public int Ended { get; set; } = -1;
    public string? Why { get; set; }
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

/// <summary>What is built. Bridges are no level: that work puts back a region's fallen ones.</summary>
public enum ProjectKind { Facility, Road, Rail, Port, Fortification, Lab, Bridges }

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
    /// <summary>The level it raises a railway to, as the first costs less; 0 for whichever is next.</summary>
    public int Level { get; set; }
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
    public int Id { get; set; }
    public int Nation { get; set; }
    public int Region { get; set; }
    /// <summary>By unit type.</summary>
    public int[] Units { get; set; } = Array.Empty<int>();
    /// <summary>The average health of each type, 0 to 1. Empty while everything is whole.</summary>
    public float[] Health { get; set; } = Array.Empty<float>();
    /// <summary>The share of the fuel it needed last turn that it got.</summary>
    public float Fuel { get; set; } = 1;
    /// <summary>The same for ammunition and drones, each counting for the strength that depends on it.</summary>
    public float Ammunition { get; set; } = 1;
    /// <summary>It has moved this turn.</summary>
    public bool Moved { get; set; }
    /// <summary>It has been in an operation this turn, on either side.</summary>
    public bool Fought { get; set; }

    public float HealthOf(int unit) => Health.Length == 0 ? 1 : Health[unit];

    /// <summary>Puts in more of a type at some health.</summary>
    public void Add(int unit, int count, float health)
    {
        if (count <= 0) return;
        SetHealth(unit, (HealthOf(unit) * Units[unit] + health * count) / (Units[unit] + count));
        Units[unit] += count;
    }

    public void SetHealth(int unit, float health)
    {
        if (Health.Length == 0)
        {
            if (health >= 1) return;
            Health = Enumerable.Repeat(1f, Units.Length).ToArray();
        }
        Health[unit] = Math.Clamp(health, 0, 1);
    }
}

/// <summary>What goods are used for, in the order they are served in unless the nation says otherwise.</summary>
public enum SupplyUse { Operation, Forces, Repairs, Factories, Construction, Plants }

/// <summary>Who is served first when inputs are short.</summary>
public enum Priority { Normal, High, Low, Off }
