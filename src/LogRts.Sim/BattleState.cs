using System.Numerics;
using System.Text.Json.Serialization;

namespace LogRts.Sim;

public static class Owners
{
    public const int Player = 1, Enemy = 2;
}

public enum UnitMode : byte
{
    Idle,
    /// <summary>Cross-country along a flow field.</summary>
    Moving,
    /// <summary>A truck driving the road network.</summary>
    Road,
    /// <summary>A truck inside a hub: not on the map.</summary>
    Docked,
}

public enum UnitOrder : byte { None, Attack, AttackMove }

public enum TruckJob : byte { None, ToOrigin, Loading, Waiting, ToDestination, Unloading, ToHub }

/// <summary>One unit. Kept as a flat struct in a dense array so 1,000 of them stay cheap to update.</summary>
public struct Unit
{
    public int Id, Type, Owner;
    public Vector2 Pos, PrevPos;
    public float Heading, PrevHeading, Speed;
    public UnitMode Mode;

    // Cross-country movement
    public Vector2 Slot;
    public int GoalCell;
    public float Stuck;

    public float Fuel;
    /// <summary>1 is undamaged, 0 destroyed.</summary>
    public float Health;

    // Combat
    public float Ammo, Cooldown;
    public UnitOrder Order;
    public int OrderTarget, Target;
    /// <summary>Has stopped to shoot.</summary>
    public bool Engaged;
    /// <summary>The raid an enemy unit belongs to, or 0.</summary>
    public int Raid;

    /// <summary>The company (1..10) the player has put this vehicle in, or 0.</summary>
    public int Company;
    /// <summary>The top speed while moving with its company, or 0 for its own.</summary>
    public float Pace;

    // Company marches: the order shared by those moving together (0 for none), how far forward of the middle of the
    // formation this one's place is, the distance left, and the way to face on arrival.
    public int March;
    public float Depth, ToGo, Face;
    public bool Arrayed;

    // Fuel tankers and supply trucks: what they carry, and the trip back to a base to refill.
    public float Store;
    public bool Resupplying, Serving;
    public Vector2 Home;
    /// <summary>Being topped up by a tender: 1 fuel, 2 ammunition.</summary>
    public byte Filling;

    // Sight and network, refreshed twice a second
    /// <summary>Inside its own side's network coverage.</summary>
    public bool Linked;
    /// <summary>Seen by the other side at all, and by the other side's network.</summary>
    public bool Spotted, Shared;

    // Drone launch vehicles: drones on the rack, how many of an order are still to go, and where.
    public float Drones;

    // Engineering vehicles: the construction site worked on (-1 for roads, 0 for none), and the id below which
    // work isn't picked up unasked, after the player has ordered the vehicle away.
    public int BuildJob, HeldBefore;
    public int Salvo;
    public Vector2 StrikeAt;

    // Trucks
    public TruckJob Job;
    public int Route, Dock, CargoGood;
    /// <summary>Which of its line's designed convoys it belongs to, or 0; and whether it is backing away from an attack.</summary>
    public int Convoy;
    public bool Retreating;
    public float Cargo, Timer;
    public int[]? Path;
    public int PathPos;
}

public enum BuildingStatus : byte
{
    Idle, WaitingForMaterials, Constructing, Working, MissingInputs, OutputFull, NoPower, DepositEmpty, NoHub, NoFuel,
    WaitingForEngineer,
}

public sealed class Bridge
{
    public int Id { get; set; }
    /// <summary>The decked cells, road and verges alike.</summary>
    public List<int> Cells { get; set; } = new();
    /// <summary>1 is undamaged, 0 fallen.</summary>
    public float Health { get; set; } = 1;
    /// <summary>Can't be crossed: from the moment it falls until it is wholly repaired.</summary>
    public bool Down { get; set; }
    /// <summary>The steel for the repair in hand has been paid.</summary>
    public bool Funded { get; set; }
    public bool Stalled { get; set; }
    /// <summary>As the player last saw it.</summary>
    public float SeenHealth { get; set; } = 1;
    public bool SeenDown { get; set; }
}

/// <summary>Where an enemy vehicle was when the player last saw it.</summary>
public sealed class Ghost
{
    public int Id { get; set; }
    public int Type { get; set; }
    public System.Numerics.Vector2 Pos { get; set; }
    public float Heading { get; set; }
}

public sealed class Building
{
    public int Id { get; set; }
    public int Type { get; set; }
    public int Owner { get; set; }
    /// <summary>1 is undamaged, 0 destroyed.</summary>
    public float Health { get; set; } = 1;
    /// <summary>The other side has found it.</summary>
    public bool Seen { get; set; }
    public int X { get; set; }
    public int Z { get; set; }
    public int W { get; set; }
    public int H { get; set; }
    public bool Paid { get; set; }
    /// <summary>The base whose goods went into it, for giving them back if it is called off; 0 for none.</summary>
    public int PaidFrom { get; set; }
    public bool Complete { get; set; }
    /// <summary>Construction progress, 0..1.</summary>
    public float Progress { get; set; }
    /// <summary>Hubs: the base network's shared stock. Other buildings: their input and output buffers.</summary>
    public float[] Stock { get; set; } = Array.Empty<float>();
    public bool Working { get; set; }
    public float RecipeProgress { get; set; }
    public List<int> Queue { get; set; } = new();
    public float QueueProgress { get; set; }
    public BuildingStatus Status { get; set; }
    /// <summary>Entry points: which map entry this is.</summary>
    public string? EntryPoint { get; set; }

    // Hubs only: last tick's power balance, shown in the HUD.
    public float PowerSupply { get; set; }
    public float PowerDemand { get; set; }

    /// <summary>The hub serving this building (itself for hubs), or null. Derived.</summary>
    [JsonIgnore] public Building? Hub;
    /// <summary>Hubs: storage limit per good including warehouses. Derived.</summary>
    [JsonIgnore] public float Capacity;

    [JsonIgnore] public Vector2 Center => new((X + W * 0.5f) * MapState.CellSize, (Z + H * 0.5f) * MapState.CellSize);
}

public enum RouteStatus : byte { Ok, NoTrucks, NoRoad, OriginEmpty, DestinationFull }

/// <summary>A standing convoy order: carry one good from one hub to another, over roads.</summary>
public sealed class ConvoyRoute
{
    public int Id { get; set; }
    public int Owner { get; set; }
    public int From { get; set; }
    public int To { get; set; }
    public int Good { get; set; }
    public int Trucks { get; set; }
    public float Delivered { get; set; }
    public RouteStatus Status { get; set; }
    /// <summary>Set up by itself to collect from a remote mine or well.</summary>
    public bool Auto { get; set; }
    /// <summary>The vehicle types of one convoy, one entry per vehicle. Empty for a line run by plain trucks.</summary>
    public List<int> Design { get; set; } = new();
    public List<Convoy> Convoys { get; set; } = new();
    /// <summary>Some convoy has places nothing is free to fill.</summary>
    public bool Short { get; set; }
    /// <summary>The company a line supplies, or 0. Such a line has no destination building and no single good.</summary>
    public int Company { get; set; }
}

/// <summary>How far a company's convoy has got on its run.</summary>
public enum ConvoyPhase : byte { AtBase, Out, Delivering, Back }

public sealed class Convoy
{
    public int Id { get; set; }
    public bool Threatened { get; set; }
    /// <summary>Where it was first attacked, and where the nearest attacker is now.</summary>
    public Vector2 Anchor { get; set; }
    public Vector2 ThreatAt { get; set; }
    public float Quiet { get; set; }
    public ConvoyPhase Phase { get; set; }
    public float Waited { get; set; }
}

/// <summary>One side's road building: what is waiting to be laid and how far the engineers have got.</summary>
public sealed class RoadWork
{
    public int Owner { get; set; }
    /// <summary>Road cells waiting to be built, in order.</summary>
    public List<int> Queue { get; set; } = new();
    public float Progress { get; set; }
    public bool Stalled { get; set; }
    /// <summary>The id of the latest road order.</summary>
    public int Order { get; set; }
}

/// <summary>Everything that changes during a battle. Saving a battle is saving this.</summary>
public sealed class BattleState
{
    public BattleSetup Setup { get; set; } = new();
    public long Tick { get; set; }
    public int NextId { get; set; } = 1;
    public Rng Rng { get; set; } = new();
    public MapState Map { get; set; } = new();
    public Unit[] Units { get; set; } = Array.Empty<Unit>();
    public int UnitCount { get; set; }
    public List<Bridge> Bridges { get; set; } = new();
    /// <summary>One per map cell: 1 where the player has ever had sight.</summary>
    public byte[] Explored { get; set; } = Array.Empty<byte>();
    /// <summary>Enemy vehicles and buildings as the player last saw them.</summary>
    public List<Ghost> Ghosts { get; set; } = new();
    public List<Building> Memories { get; set; } = new();
    public List<Building> Buildings { get; set; } = new();
    public List<ConvoyRoute> Routes { get; set; } = new();
    /// <summary>Each side's planned roads.</summary>
    public List<RoadWork> RoadWorks { get; set; } = new();
    public List<Raid> Raids { get; set; } = new();
    /// <summary>Strike drones in the air.</summary>
    public List<Drone> Drones { get; set; } = new();

    // How the battle stands, and what has been lost for the battle result.
    public BattleOutcome Outcome { get; set; }
    /// <summary>Enemy buildings at the start: the outposts to clear.</summary>
    public int Outposts { get; set; }
    /// <summary>The enemy started with a headquarters: destroying it wins.</summary>
    public bool EnemyHeadquarters { get; set; }
    /// <summary>Buildings with this id or higher were put up during the battle.</summary>
    public int FirstBuiltId { get; set; }
    public int[] UnitsLost { get; set; } = Array.Empty<int>();
    public int[] EnemyUnitsLost { get; set; } = Array.Empty<int>();
    /// <summary>The types of the player's destroyed buildings.</summary>
    public List<int> BuildingsLost { get; set; } = new();
    public int RoadsBuilt { get; set; }
    /// <summary>The tick each of the setup's raids next arrives.</summary>
    public List<long> RaidDue { get; set; } = new();
}
