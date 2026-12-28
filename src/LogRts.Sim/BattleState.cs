using System.Numerics;
using System.Text.Json.Serialization;
using LogRts.Sim.Ai;

namespace LogRts.Sim;

public static class Owners
{
    public const int Player = 1, Enemy = 2;
    public static int Other(int owner) => owner == Player ? Enemy : Player;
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

/// <summary>How a group draws up: the plain block of ranks, or one of the player's formations.</summary>
public enum Formation : byte { Block, Column, Line, Wedge }

public enum UnitOrder : byte { None, Attack, AttackMove }

/// <summary>What a vehicle has gone to a support vehicle of its company for.</summary>
public enum SupplyNeed : byte { None, Fuel, Ammunition, Charge, Repair }

/// <summary>How a vehicle is getting on with joining its company, or with going to the rally point of the building that made it.</summary>
public enum JoinPhase : byte
{
    None,
    /// <summary>Has something to finish first: a job, loading, or getting back in network.</summary>
    Waiting,
    OnTheWay,
}

public enum TruckJob : byte { None, ToOrigin, Loading, Waiting, ToDestination, Unloading, ToHub, WaitingBack }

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
    /// <summary>For those that run on charge instead of fuel.</summary>
    public float Charge;
    /// <summary>1 is undamaged, 0 destroyed.</summary>
    public float Health;

    // Combat
    public float Ammo, Cooldown;
    public UnitOrder Order;
    public int OrderTarget, Target;
    /// <summary>Has stopped to shoot.</summary>
    public bool Engaged;
    /// <summary>A drone launcher on an attack-move that has stopped with an enemy in its drones' reach. The rest of its company fights on.</summary>
    public bool HoldsBack;

    /// <summary>The company (1..10) the player has put this vehicle in, or 0.</summary>
    public int Company;
    /// <summary>The top speed while moving with its company, or 0 for its own.</summary>
    public float Pace;

    // Company marches: the order shared by those moving together (0 for none), how far forward of the middle of the
    // formation this one's place is, the distance left, and the way to face on arrival.
    public int March;
    public float Depth, ToGo, Face;
    public bool Arrayed;
    /// <summary>The formation it draws up in, how far apart (1 for normal, also when 0), and how far right of the middle its place is.</summary>
    public Formation Shape;
    public float Spread, Lane;

    // Support vehicles: what they carry, and the trip back to a base to refill. Engineers: the steel for repairs.
    // A field maintenance vehicle carries steel in Store and parts in Store2, and Patient is what it is repairing (0 for nothing).
    public float Store, Store2;
    public int Patient;
    /// <summary>The vehicle a field maintenance vehicle was told to repair, until that is done; 0 for none.</summary>
    public int RepairOrder;
    public bool Resupplying, Serving;
    public Vector2 Home;
    /// <summary>Being topped up by a tender: 1 fuel, 2 ammunition, 4 charge.</summary>
    public byte Filling;

    // Sight and network, refreshed twice a second
    /// <summary>Inside its own side's network coverage.</summary>
    public bool Linked;
    /// <summary>Seen by the other side at all, and by the other side's network.</summary>
    public bool Spotted, Shared;

    // Drone launch vehicles: drones on the rack, how many of an order are still to go, and where.
    public float Drones;

    /// <summary>A jammer or command post told not to transmit.</summary>
    public bool Silent;

    // Engineering vehicles: the construction site, bridge or road job worked on (-1 for whichever road job is nearest, 0 for none), and the id below which
    // work isn't picked up unasked, after the player has ordered the vehicle away.
    public int BuildJob, HeldBefore;
    /// <summary>The job is repairing a finished building; and the engineer is off to a base for more steel for it, which it
    /// carries in <see cref="Store"/>.</summary>
    public bool Repairing, Fetching;

    /// <summary>The tick it was last hit or last fired; 0 for never.</summary>
    public long LastFight;
    /// <summary>When it was last shot at by a vehicle, and from where.</summary>
    public long HitAt;
    public Vector2 HitFrom;

    // A support vehicle keeping out of fire: when an enemy was last too close, and what it goes back to afterwards (its place, or
    // with a goal cell the attack it was part of). It counts as an order of its own; any other order ends it.
    public bool Evading;
    public long EvadeSince;
    public Vector2 BackTo;
    public int BackGoal, BackMarch;
    public float BackPace;
    public UnitOrder BackOrder;

    // A robot out of the network: since when it has stood there (0 if it doesn't), and whether it is on its way to a base for that.
    public long CutOffSince;
    public bool ComingBack;

    // Repairs: the Vehicle Repair Depot it is going to or standing at (0 for none), the tick it got there (0 while on the way),
    // whether it goes back to <see cref="Home"/> afterwards, and whether the player has ordered it out, so that it isn't fetched back.
    public int RepairAt;
    public long ArrivedAt;
    public bool RepairReturn, RepairDeclined;

    // Fetching supplies: what it has left its place in the company for (None if it hasn't), the support vehicle it is going to or
    // waiting at (0 on the way back to <see cref="Home"/>), when it set off or last was in reach of it, and whether an order took it
    // off such a trip, so that it isn't sent out again by itself.
    public SupplyNeed SupplyNeed;
    public int SupplyFrom;
    public long SupplySince;
    public bool SupplyDeclined;

    // Joining: the vehicle of its company it is to drive to (0 for the middle of the company), and where it was last sent. In no
    // company, that is the rally point it is going to.
    public JoinPhase Joining;
    public int JoinUnit;
    public Vector2 JoinTo;

    // Pontoon bridges: the one it is going over and how far it has got with that; since when it has waited at one (0 if it
    // doesn't), or for one that may go, since when it may; and whether it goes round by another way rather than wait.
    public int Pontoon;
    public PontoonStep PontoonStep;
    public long PontoonSince;
    public bool Detour;

    public int Salvo;
    public Vector2 StrikeAt;

    // Trucks
    public TruckJob Job;
    public int Route, Dock, CargoGood;
    /// <summary>Which of its line's convoys it belongs to, or 0; its place in that convoy, or -1 once there is none for it any
    /// more and it is only finishing its trip; and whether it is backing away from an attack.</summary>
    public int Convoy, Place;
    public bool Retreating;
    public float Cargo, Timer;
    public int[]? Path;
    public int PathPos;
}

/// <summary>May drive onto a pontoon bridge, is on it, or has just left it and is getting clear of its end.</summary>
public enum PontoonStep : byte { None, Entering, Crossing, Leaving }

public enum BuildingStatus : byte
{
    Idle, WaitingForMaterials, Constructing, Working, MissingInputs, OutputFull, NoPower, DepositEmpty, NoHub, NoFuel,
    WaitingForEngineer, Paused,
}

/// <summary>A steel bridge of the map or one that engineers built, or a pontoon bridge, which is gone after the battle.</summary>
public enum BridgeKind { Steel, Built, Pontoon }

public sealed class Bridge
{
    public int Id { get; set; }
    public BridgeKind Kind { get; set; }
    /// <summary>The decked cells, road and verges alike.</summary>
    public List<int> Cells { get; set; } = new();
    /// <summary>1 is undamaged, 0 fallen.</summary>
    public float Health { get; set; } = 1;
    /// <summary>Can't be crossed: from the moment it falls until it is wholly repaired.</summary>
    public bool Down { get; set; }
    /// <summary>The steel for the repair in hand has been paid.</summary>
    public bool Funded { get; set; }
    public bool Stalled { get; set; }
    /// <summary>For one built in the battle: the cells it runs over, from bank to bank, both banks included.</summary>
    public List<int> Line { get; set; } = new();
    /// <summary>A pontoon's traffic: the end (0 or 1 for the first or last of <see cref="Line"/>) that vehicles come from just now,
    /// and how many have gone since the turn changed.</summary>
    public int Side { get; set; }
    public int Passed { get; set; }
    /// <summary>As the player last saw it. Derived from their <see cref="SideMemory"/>, for the views.</summary>
    [JsonIgnore] public float SeenHealth = 1;
    [JsonIgnore] public bool SeenDown;
    /// <summary>The player knows of it: one the enemy has built has to be seen first.</summary>
    [JsonIgnore] public bool Known = true;
}

/// <summary>A bridge that engineers are to build or are building. It is paid for when it is ordered.</summary>
public sealed class BridgeWork
{
    public int Id { get; set; }
    public int Owner { get; set; }
    public BridgeKind Kind { get; set; }
    /// <summary>From bank to bank, both banks included.</summary>
    public List<int> Line { get; set; } = new();
    /// <summary>From 0 to 1.</summary>
    public float Progress { get; set; }
    /// <summary>The base that paid.</summary>
    public int PaidFrom { get; set; }
}

/// <summary>A bridge as one side last saw it. One of the map's that it has no note of counts as whole; one that was built, as unknown.</summary>
public sealed class BridgeMemory
{
    public int Id { get; set; }
    public float Health { get; set; } = 1;
    public bool Down { get; set; }
}

/// <summary>What one side knows of the map and of the other side. Only full sides have one.</summary>
public sealed class SideMemory
{
    public int Owner { get; set; }
    /// <summary>The tick it last looked around. Whatever was seen then is in sight now.</summary>
    public long LookedAt { get; set; }
    /// <summary>One per map cell: 1 where the side has ever had sight.</summary>
    public byte[] Explored { get; set; } = Array.Empty<byte>();
    /// <summary>One per map cell: the kind of road the side knows of there.</summary>
    public byte[] Roads { get; set; } = Array.Empty<byte>();
    /// <summary>The other side's vehicles and buildings as last seen.</summary>
    public List<Ghost> Ghosts { get; set; } = new();
    public List<Building> Memories { get; set; } = new();
    public List<BridgeMemory> Bridges { get; set; } = new();
    /// <summary>What was left in each deposit cell when it was last looked at. All are surveyed when the battle starts. Kept for the player only.</summary>
    public Dictionary<int, float> Deposits { get; set; } = new();
    /// <summary>The other side's transmitters its signals detection has located, and when it last listened.</summary>
    public List<SignalFix> Signals { get; set; } = new();
    public long ListenedAt { get; set; }
}

/// <summary>A transmitter one side has located. Read it through <see cref="BattleSim.SignalsOf"/>, which holds back what
/// the side doesn't know.</summary>
public sealed class SignalFix
{
    public int Number { get; set; }
    public int Source { get; set; }
    public int Type { get; set; }
    public bool Building { get; set; }
    public System.Numerics.Vector2 Pos { get; set; }
    public float Error { get; set; }
    public bool Exact { get; set; }
    /// <summary>Where the nearest detector stood when it was first heard.</summary>
    public System.Numerics.Vector2 From { get; set; }
    public long HeardAt { get; set; }
}

/// <summary>Where a vehicle was when the other side last saw it.</summary>
public sealed class Ghost
{
    public int Id { get; set; }
    public int Type { get; set; }
    public System.Numerics.Vector2 Pos { get; set; }
    public float Heading { get; set; }
    public float Health { get; set; } = 1;
    public long SeenAt { get; set; }
}

/// <summary>Where the vehicles a building makes go: a place, or one of the side's own vehicles and into the company it is in.</summary>
public sealed class RallyPoint
{
    /// <summary>The place, or where the vehicle was last.</summary>
    public Vector2 At { get; set; }
    /// <summary>The vehicle it follows, or 0.</summary>
    public int Unit { get; set; }
    /// <summary>The company that vehicle is in, or 0.</summary>
    public int Company { get; set; }
}

public sealed class Building
{
    public int Id { get; set; }
    public int Type { get; set; }
    public int Owner { get; set; }
    /// <summary>1 is undamaged, 0 destroyed.</summary>
    public float Health { get; set; } = 1;
    /// <summary>The tick it was last hit; 0 for never.</summary>
    public long LastHit { get; set; }
    /// <summary>The other side has found it.</summary>
    public bool Seen { get; set; }
    /// <summary>Remembered buildings only: the tick this is how it looked.</summary>
    public long SeenAt { get; set; }
    public int X { get; set; }
    public int Z { get; set; }
    public int W { get; set; }
    public int H { get; set; }
    /// <summary>Quarter turns clockwise, seen from above, 0 to 3. At 0 its front faces south, and a factory grows that way.</summary>
    public int Turn { get; set; }
    /// <summary>The level it is at; its footprint and figures are this level's. A building that was never upgraded is 1.</summary>
    public int Level { get; set; } = 1;
    /// <summary>The level an upgrade under way takes it to, or 0 for none. Until it is done the building works as before.</summary>
    public int UpgradeTo { get; set; }
    /// <summary>Upgrade progress, 0..1.</summary>
    public float UpgradeProgress { get; set; }
    public bool Paid { get; set; }
    /// <summary>The base whose goods went into it, for giving them back if it is called off; 0 for none.</summary>
    public int PaidFrom { get; set; }
    public bool Complete { get; set; }
    /// <summary>Construction progress, 0..1.</summary>
    public float Progress { get; set; }
    /// <summary>Hubs: the base network's shared stock. Other buildings: their input and output buffers.</summary>
    public float[] Stock { get; set; } = Array.Empty<float>();
    /// <summary>The player's minimum per good (empty means zero everywhere): processors and factories leave this much
    /// of it alone, so that it stays for building and vehicles. Hubs: nothing is pulled out of the stock at or below it.</summary>
    public float[] Min { get; set; } = Array.Empty<float>();
    /// <summary>The player stopped this extractor or factory; it keeps its place in a cycle and takes no power or goods.</summary>
    public bool Paused { get; set; }
    /// <summary>Remote mines and wells: the player took its supply line away, so it gets none until given one.</summary>
    public bool NoLine { get; set; }
    public bool Working { get; set; }
    public float RecipeProgress { get; set; }
    public List<int> Queue { get; set; } = new();
    public float QueueProgress { get; set; }
    /// <summary>Where the vehicles it makes go, or null: they stay where they come out.</summary>
    public RallyPoint? Rally { get; set; }
    public BuildingStatus Status { get; set; }
    /// <summary>Entry points: which map entry this is.</summary>
    public string? EntryPoint { get; set; }

    /// <summary>What a solar field has kept of its power, in power times seconds.</summary>
    public float PowerStored { get; set; }

    // Hubs only: last tick's power balance, shown in the HUD.
    public float PowerSupply { get; set; }
    public float PowerDemand { get; set; }
    /// <summary>Hubs: the charge a second its charging stations have the power to give, and what the vehicles there asked of them last tick.</summary>
    public float ChargeRate { get; set; }
    public float ChargeAsked { get; set; }

    /// <summary>The hub serving this building (itself for hubs), or null. Derived.</summary>
    [JsonIgnore] public Building? Hub;
    /// <summary>Hubs: storage limit per good including warehouses. Derived.</summary>
    [JsonIgnore] public float Capacity;
    /// <summary>Hubs: fuel held back for the generators it serves, which nothing else may take. Derived.</summary>
    [JsonIgnore] public float FuelKept;

    [JsonIgnore] public Vector2 Center => new((X + W * 0.5f) * MapState.CellSize, (Z + H * 0.5f) * MapState.CellSize);
}

public enum RouteStatus : byte { Ok, NoTrucks, NoRoad, OriginEmpty, DestinationFull, AtMaximum }

/// <summary>One vehicle's place in a line's convoys: its type, and the goods it carries on the way out and on the way back,
/// -1 for nothing. An escort or a support vehicle carries nothing either way.</summary>
public sealed class Place
{
    public int Type { get; set; }
    public int Out { get; set; } = -1;
    public int Back { get; set; } = -1;
    [JsonIgnore] public bool Hauls => Out >= 0 || Back >= 0;
}

/// <summary>What the player wants of one good on a line. A line carries a good one way only, so the good says which way.</summary>
public sealed class CargoRule
{
    public int Good { get; set; }
    /// <summary>Delivery stops while the destination holds this much, 0 for no limit.</summary>
    public float Max { get; set; }
    /// <summary>The convoy waits until every vehicle with this good is full.</summary>
    public bool Full { get; set; }
}

/// <summary>A standing convoy order between two places, over roads. Every convoy on it is made up alike.</summary>
public sealed class ConvoyRoute
{
    public int Id { get; set; }
    public int Owner { get; set; }
    public int From { get; set; }
    public int To { get; set; }
    /// <summary>The good the line was made for: what vehicles added to it carry out unless told otherwise. -1 for a company's line.</summary>
    public int Good { get; set; }
    /// <summary>The vehicles of one convoy, those that carry first.</summary>
    public List<Place> Places { get; set; } = new();
    public List<Convoy> Convoys { get; set; } = new();
    public List<CargoRule> Rules { get; set; } = new();
    /// <summary>Everything brought to where it was going, both ways together.</summary>
    public float Delivered { get; set; }
    public RouteStatus Status { get; set; }
    /// <summary>Set up by itself to collect from a remote mine or well.</summary>
    public bool Auto { get; set; }
    /// <summary>The player picked where it goes. A mine's line otherwise goes to the nearest base.</summary>
    public bool Chosen { get; set; }
    /// <summary>The base the player picked is gone, and they haven't been told yet.</summary>
    public bool ChoiceLost { get; set; }
    /// <summary>Some convoy that can't go incomplete has places nothing is free to fill.</summary>
    public bool Short { get; set; }
    /// <summary>The company a line supplies, or 0. Such a line has no destination building and no goods of its own.</summary>
    public int Company { get; set; }

    /// <summary>The types of one convoy's vehicles.</summary>
    [JsonIgnore] public List<int> Design => Places.ConvertAll(p => p.Type);
    /// <summary>How many vehicles of a convoy carry goods.</summary>
    [JsonIgnore] public int Trucks => Places.Count(p => p.Hauls);
    /// <summary>Has vehicles along that carry nothing: such a convoy never sets out incomplete.</summary>
    [JsonIgnore] public bool Escorted => Company == 0 && Places.Exists(p => !p.Hauls);
    [JsonIgnore] public bool TwoWay => Places.Exists(p => p.Back >= 0);
    /// <summary>The maximum of the good the line was made for.</summary>
    [JsonIgnore] public float Max => MaxOf(Good);

    /// <summary>The goods it carries, out first; the one it was made for while it has no vehicles.</summary>
    [JsonIgnore] public List<int> Goods
    {
        get
        {
            var goods = Places.Select(p => p.Out).Concat(Places.Select(p => p.Back)).Where(g => g >= 0).Distinct().ToList();
            if (goods.Count == 0 && Good >= 0) goods.Add(Good);
            return goods;
        }
    }

    public bool IsBack(int good) => Places.Exists(p => p.Back == good);
    public float MaxOf(int good) => Rules.Find(r => r.Good == good)?.Max ?? 0;
    public bool WaitsUntilFull(int good) => Rules.Find(r => r.Good == good)?.Full ?? false;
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

/// <summary>One road a side has ordered: what is still to be laid and how far its engineers have got.</summary>
public sealed class RoadWork
{
    public int Owner { get; set; }
    /// <summary>Road cells waiting to be built, in order.</summary>
    public List<int> Queue { get; set; } = new();
    public float Progress { get; set; }
    public bool Stalled { get; set; }
    /// <summary>Its own id, which engineers are assigned to. Saves from before roads were separate jobs hold one for each
    /// side, under this name the id of its latest order.</summary>
    [JsonPropertyName("Order")] public int Id { get; set; }
    /// <summary>Meters to be laid when it was ordered; 0 if that isn't known.</summary>
    public float Length { get; set; }
    /// <summary>The bridge that has to be built before engineers get to it, or 0.</summary>
    public int AfterBridge { get; set; }
}

/// <summary>Goods a commander was given to get its economy going again. Kept here, beside the goods, so that the
/// limits don't rest on the commander's own count.</summary>
public sealed class RescueGrant
{
    public int Owner { get; set; }
    public long Tick { get; set; }
    public int Good { get; set; }
    public float Amount { get; set; }
}

/// <summary>What one side has had of goods besides what arrives at its entry points, by good.</summary>
public sealed class GoodsAccount
{
    public int Owner { get; set; }
    public double[] Started { get; set; } = Array.Empty<double>();
    public double[] Produced { get; set; } = Array.Empty<double>();
    public double[] Granted { get; set; } = Array.Empty<double>();
}

/// <summary>Where a structure of the setup was put.</summary>
public sealed class PlacedStructure
{
    public int Id { get; set; }
    public int X { get; set; }
    public int Z { get; set; }
}

public sealed class LaidRoad
{
    public int Cell { get; set; }
    public int Owner { get; set; }
}

/// <summary>Something the player must act on, kept until it is resolved. Kind "upgrade-no-room": an upgrade waits for
/// space on the side its footprint grows to.</summary>
public sealed class BuildingAlert
{
    public string Kind { get; set; } = "";
    public int Building { get; set; }
    public int Owner { get; set; }
    public long Tick { get; set; }
}

/// <summary>Everything that changes during a battle. Saving a battle is saving this.</summary>
public sealed class BattleState
{
    public BattleSetup Setup { get; set; } = new();
    public long Tick { get; set; }
    public List<BuildingAlert> Alerts { get; set; } = new();
    public int NextId { get; set; } = 1;
    public Rng Rng { get; set; } = new();
    public MapState Map { get; set; } = new();
    public Unit[] Units { get; set; } = Array.Empty<Unit>();
    public int UnitCount { get; set; }
    public List<Bridge> Bridges { get; set; } = new();
    /// <summary>What each full side knows.</summary>
    public List<SideMemory> Sides { get; set; } = new();
    /// <summary>Enemy vehicles and buildings as the player last saw them.</summary>
    [JsonIgnore] public List<Ghost> Ghosts => Memory(Owners.Player).Ghosts;
    [JsonIgnore] public List<Building> Memories => Memory(Owners.Player).Memories;
    public List<Building> Buildings { get; set; } = new();
    public List<ConvoyRoute> Routes { get; set; } = new();
    /// <summary>Each side's planned roads.</summary>
    public List<RoadWork> RoadWorks { get; set; } = new();
    public List<BridgeWork> BridgeWorks { get; set; } = new();
    /// <summary>What each AI commander remembers. Only the commander itself reads or changes it.</summary>
    public List<CommanderState> Commanders { get; set; } = new();
    public List<RescueGrant> Rescued { get; set; } = new();
    /// <summary>Strike drones in the air.</summary>
    public List<Drone> Drones { get; set; } = new();

    // How the battle stands, and what has been lost for the battle result.
    public BattleOutcome Outcome { get; set; }
    /// <summary>Enemy buildings at the start: the outposts to clear.</summary>
    public int Outposts { get; set; }
    /// <summary>The enemy started with a headquarters: destroying it wins.</summary>
    public bool EnemyHeadquarters { get; set; }
    /// <summary>In a raid: the enemy buildings there were to destroy at the start.</summary>
    public int RaidTargets { get; set; }
    /// <summary>Buildings with this id or higher were put up during the battle.</summary>
    public int FirstBuiltId { get; set; }
    public int[] UnitsLost { get; set; } = Array.Empty<int>();
    public int[] EnemyUnitsLost { get; set; } = Array.Empty<int>();
    /// <summary>The types of the player's destroyed buildings.</summary>
    public List<int> BuildingsLost { get; set; } = new();
    public int RoadsBuilt { get; set; }
    public List<int> EnemyBuildingsLost { get; set; } = new();
    /// <summary>Every road cell laid during the battle, by either side.</summary>
    public List<LaidRoad> RoadsLaid { get; set; } = new();
    /// <summary>The setup's structures, in its order.</summary>
    public List<PlacedStructure> Structures { get; set; } = new();
    /// <summary>What has come in on each of the setup's supply lines.</summary>
    public double[] Arrived { get; set; } = Array.Empty<double>();
    public List<GoodsAccount> Accounts { get; set; } = new();
    /// <summary>The setup's forces with an hour of their own that have come, by index.</summary>
    public List<int> LateArrived { get; set; } = new();

    /// <summary>What a side knows, started if it has nothing yet.</summary>
    public SideMemory Memory(int owner)
    {
        foreach (var m in Sides)
            if (m.Owner == owner) return m;
        var memory = new SideMemory { Owner = owner };
        Sides.Add(memory);
        return memory;
    }
}
