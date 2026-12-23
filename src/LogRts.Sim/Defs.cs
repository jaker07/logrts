using System.Text.Json;
using LogRts.Sim.Ai;

namespace LogRts.Sim;

/// <summary>Definitions loaded from game/data/*.json. Shared by the battle and (later) strategic layers.</summary>
public sealed class GoodDef
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#FFFFFF";
    /// <summary>The unit role that collects it from a remote site, if not an ordinary cargo truck.</summary>
    public string? Carrier { get; set; }
}

public sealed class RecipeDef
{
    public string Id { get; set; } = "";
    public float Seconds { get; set; } = 10;
    public string? Deposit { get; set; }
    public Dictionary<string, float> Inputs { get; set; } = new();
    public Dictionary<string, float> Outputs { get; set; } = new();
}

public sealed class HubDef
{
    /// <summary>Buildings within this distance (meters) join the hub's base network.</summary>
    public float Radius { get; set; }
    public float StoragePerGood { get; set; }
    /// <summary>Goods per second the whole base network can move.</summary>
    public float Throughput { get; set; } = 20;
}

public sealed class PowerDef
{
    /// <summary>"none", "built_in" or "diesel" today; solar and reactors are further values, not new code paths.</summary>
    public string Source { get; set; } = "none";
    public float Output { get; set; }
    public float Use { get; set; }
    public string? Fuel { get; set; }
    public float FuelPerSecond { get; set; }
}

public sealed class BuildingDef
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>The group of the build menu it is in. Anything buildable needs one.</summary>
    public string Category { get; set; } = "";
    /// <summary>Footprint in map cells (width along X, depth along Z).</summary>
    public int[] Size { get; set; } = { 2, 2 };
    public float Height { get; set; } = 6;
    public string Color { get; set; } = "#B5AEA2";
    public bool Buildable { get; set; } = true;
    public float BuildSeconds { get; set; } = 20;
    /// <summary>The steel for repairing it from 0 to 100%; zero means it can't be repaired. At most half its steel price,
    /// which demolishing returns.</summary>
    public float RepairSteel { get; set; }
    public Dictionary<string, float> Cost { get; set; } = new();
    public string? Recipe { get; set; }
    /// <summary>Goods per second this building can exchange with its base network.</summary>
    public float Throughput { get; set; } = 2;
    public float ExtraStoragePerGood { get; set; }
    public HubDef? Hub { get; set; }
    public PowerDef Power { get; set; } = new();
    /// <summary>Zero means it can't be destroyed.</summary>
    public float Health { get; set; } = 500;
    /// <summary>How far it sees, in meters.</summary>
    public float Sight { get; set; } = 150;
    /// <summary>Radius of the control network it provides; zero for none.</summary>
    public float Network { get; set; }
    public List<string> Produces { get; set; } = new();
    /// <summary>For a building that repairs vehicles.</summary>
    public RepairDepotDef? Repair { get; set; }
    /// <summary>For a building that shelters vehicles near it.</summary>
    public ShelterDef? Shelter { get; set; }
}

/// <summary>Cover for its side's vehicles. Several don't add up. Nobody fires at such a building without an order: it is no threat.</summary>
public sealed class ShelterDef
{
    /// <summary>How close a vehicle has to be to its middle, in meters.</summary>
    public float Radius { get; set; } = 48;
    /// <summary>The share of a hit that still comes through.</summary>
    public float Damage { get; set; } = 0.6f;
}

public sealed class RepairDepotDef
{
    /// <summary>How many vehicles it works on at once, how close to its walls they stand, and how many times faster than
    /// in the field.</summary>
    public int Bays { get; set; } = 2;
    public float Range { get; set; } = 30;
    public float Speed { get; set; } = 3;
    /// <summary>What it draws from its base and holds ready, by good.</summary>
    public Dictionary<string, float> Keeps { get; set; } = new();
}

public sealed class VehicleRepairRules
{
    /// <summary>The share of a vehicle's steel and parts that a repair from 0 to 100% takes.</summary>
    public float CostShare { get; set; } = 0.5f;
}

/// <summary>When company vehicles go to a support vehicle of their company by themselves.</summary>
public sealed class FetchRules
{
    /// <summary>Below this share of fuel, ammunition or health, out of a fight. A tanker or supply truck starts on those in its reach here too.</summary>
    public float Below { get; set; } = 0.5f;
    /// <summary>In a fight: fuel and ammunition, and health.</summary>
    public float FightBelow { get; set; } = 0.25f;
    public float FightHealth { get; set; } = 0.35f;
    /// <summary>The most of a company that may be away at once.</summary>
    public float CompanyShare { get; set; } = 0.25f;
    /// <summary>A support vehicle farther off than this many meters isn't with the company.</summary>
    public float Reach { get; set; } = 400;
}

public sealed class DriveDef
{
    /// <summary>"diesel", "hybrid" or "electric". Consumption starts in Phase 3; the data is declared now.</summary>
    public string Type { get; set; } = "diesel";
    public string Supply { get; set; } = "fuel";
    public float Capacity { get; set; }
    public float PerKm { get; set; }
    /// <summary>Burned while standing still with the engine running.</summary>
    public float IdlePerMinute { get; set; }
}

public sealed class WeaponDef
{
    public float Range { get; set; }
    public float Damage { get; set; }
    /// <summary>Seconds between shots.</summary>
    /// <summary>Rounds per minute.</summary>
    public float FireRate { get; set; } = 60;
    /// <summary>Points of the target's armor this weapon ignores.</summary>
    public float Piercing { get; set; }
    public float AmmoPerShot { get; set; } = 1;
    public float AmmoCapacity { get; set; }
    public string Sound { get; set; } = "";
    public float SoundPitch { get; set; } = 1;
}

public sealed class DroneRackDef
{
    public int Capacity { get; set; } = 12;
    /// <summary>Drones sent by one order.</summary>
    public int Salvo { get; set; } = 4;
    /// <summary>Drones launched per minute while a salvo goes.</summary>
    public float FireRate { get; set; } = 120;
    public float Piercing { get; set; }
    public float LoadPerSecond { get; set; } = 1;
    /// <summary>How far from the launcher an area can be.</summary>
    public float Range { get; set; } = 500;
    /// <summary>How far from that area a drone will hunt.</summary>
    public float Leash { get; set; } = 150;
    public float Sight { get; set; } = 100;
    public float Speed { get; set; } = 40;
    public float Damage { get; set; } = 100;
    /// <summary>Seconds in the air before the battery is flat.</summary>
    public float Endurance { get; set; } = 45;
}

/// <summary>What a support vehicle carries for others: a tanker or supply truck one good to hand out, a field
/// maintenance vehicle two to repair with.</summary>
public sealed class TenderDef
{
    public string Good { get; set; } = "fuel";
    public float Capacity { get; set; } = 100;
    /// <summary>A second good and how much of it, for a vehicle that needs two.</summary>
    public string? Good2 { get; set; }
    public float Capacity2 { get; set; }
    /// <summary>Above 0, the goods aren't handed out: it repairs vehicles with them, steel first and parts second, up to
    /// this health.</summary>
    public float RepairsTo { get; set; }
    public float Range { get; set; } = 45;
    /// <summary>Given to each vehicle in reach, and taken on at a base.</summary>
    public float PerSecond { get; set; } = 3;
    public float LoadPerSecond { get; set; } = 10;
}

/// <summary>A vehicle that takes the other side's network away around it.</summary>
public sealed class JammerDef
{
    public float Radius { get; set; } = 250;
    /// <summary>The share of its speed it makes while it jams.</summary>
    public float SpeedFactor { get; set; } = 0.4f;
}

/// <summary>A vehicle that locates what transmits, through woods.</summary>
public sealed class DetectorDef
{
    public float Range { get; set; } = 900;
}

/// <summary>How well transmitters are located.</summary>
public sealed class SignalRules
{
    /// <summary>A rough fix is off by up to this share of the distance to the nearest detector, and at least so many meters.</summary>
    public float ErrorShare { get; set; } = 0.2f;
    public float LeastError { get; set; } = 60;
    /// <summary>How far a single detector has to have come for its fix to be exact.</summary>
    public float MoveOn { get; set; } = 150;
    /// <summary>How long a fix is kept after it was last heard.</summary>
    public float ForgetSeconds { get; set; } = 120;
}

public sealed class UnitDef
{
    /// <summary>Set for a jammer.</summary>
    public JammerDef? Jammer { get; set; }
    /// <summary>Set for a signals-detection vehicle.</summary>
    public DetectorDef? Detector { get; set; }
    public TenderDef? Tender { get; set; }
    /// <summary>What it can haul from a remote site, for a vehicle that isn't a cargo truck.</summary>
    public float Haul { get; set; }
    public List<string> Hauls { get; set; } = new();
    /// <summary>Cuts the damage taken, and decides who stands in front when a company halts.</summary>
    public float Armor { get; set; }
    /// <summary>Set for a drone launch vehicle.</summary>
    public DroneRackDef? Drones { get; set; }
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Role { get; set; } = "combat";
    /// <summary>Width, height, length in meters.</summary>
    public float[] Size { get; set; } = { 3, 3, 8 };
    public float Speed { get; set; } = 10;
    public float OffRoadFactor { get; set; } = 0.8f;
    public float Accel { get; set; } = 4;
    public float TurnRate { get; set; } = 2;
    public float Cargo { get; set; }
    public DriveDef Drive { get; set; } = new();
    public float Health { get; set; } = 100;
    public float Sight { get; set; } = 150;
    public float Network { get; set; }
    /// <summary>Uncrewed: depends on the control network.</summary>
    public bool Autonomous { get; set; }
    public WeaponDef? Weapon { get; set; }
    /// <summary>The time to repair it from 0 to 100% in the field; a depot is faster. Zero means it can't be repaired.</summary>
    public float RepairSeconds { get; set; }
    public float BuildSeconds { get; set; } = 15;
    public Dictionary<string, float> Cost { get; set; } = new();
    /// <summary>People it takes to man one. Only the strategic layer reads it so far.</summary>
    public int Crew { get; set; }
}

public sealed class ModifierDef
{
    /// <summary>"unit:&lt;id&gt;" or "building:&lt;id&gt;"; "*" as the id matches all.</summary>
    public string Target { get; set; } = "";
    public string Stat { get; set; } = "";
    public float Multiply { get; set; } = 1;
    public float Add { get; set; }
}

public sealed class TechDef
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<ModifierDef> Modifiers { get; set; } = new();
    /// <summary>The part of the tree it is in; not needed for a nation's trait.</summary>
    public string Branch { get; set; } = "";
    /// <summary>1 to 3, or 0 for a trait a nation starts with and nobody can research.</summary>
    public int Tier { get; set; }
    /// <summary>Research points.</summary>
    public float Cost { get; set; }
    /// <summary>Technologies that must come first.</summary>
    public List<string> Needs { get; set; } = new();
    public string Text { get; set; } = "";
    /// <summary>What no nation can make until it has this.</summary>
    public TechUnlocks Unlocks { get; set; } = new();

    public static readonly string[] Branches = { "armor", "drones", "networks", "logistics", "energy", "industry" };
}

public sealed class TechUnlocks
{
    public List<string> Units { get; set; } = new();
    public List<string> Buildings { get; set; } = new();
}

public sealed class CoverRules
{
    /// <summary>Share of the usual sighting distance at which a vehicle among trees is noticed.</summary>
    public float InTrees { get; set; } = 0.45f;
    /// <summary>The same for one in the open with trees between it and the lookout.</summary>
    public float BehindTrees { get; set; } = 0.65f;
}

public sealed class SupplyLine
{
    public string Good { get; set; } = "";
    public float PerMinute { get; set; }
    /// <summary>How likely home is to be sending it at all.</summary>
    public float Chance { get; set; } = 1;
    /// <summary>Which entry point it arrives at; -1 for any.</summary>
    public int Entry { get; set; } = -1;
}

public sealed class SupplyRules
{
    public float MinStrength { get; set; } = 0.7f;
    public float MaxStrength { get; set; } = 1.3f;
    public List<SupplyLine> Lines { get; set; } = new();
}

public sealed class BridgeRules
{
    public float Health { get; set; } = 900;
    public float Armor { get; set; } = 6;
    public float RepairSteelPerCell { get; set; } = 12;
    /// <summary>One engineer's time to put back a fallen bridge, per cell of road on it.</summary>
    public float RepairSecondsPerCell { get; set; } = 4;
}

public sealed class CombatRules
{
    /// <summary>The armor, beyond what a weapon pierces, that halves its damage.</summary>
    public float ArmorHalving { get; set; } = 10;
}

public sealed class ConstructionRules
{
    /// <summary>How close an engineering vehicle must be to a building, or to the next cell of a road, to work.</summary>
    public float Range { get; set; } = 16;
    public float RoadRange { get; set; } = 20;
    /// <summary>Most vehicles that speed up one job.</summary>
    public int MaxBuilders { get; set; } = 4;
    /// <summary>Repairs: the steel an engineering vehicle carries and how fast it takes it on; how long one of them takes over a
    /// whole building, as a share of its build time; and how long after a hit it has to wait.</summary>
    public float CarrySteel { get; set; } = 20;
    public float SteelPerSecond { get; set; } = 10;
    public float RepairTime { get; set; } = 1;
    public float QuietSeconds { get; set; } = 10;
}

public sealed class RoadRules
{
    public Dictionary<string, float> Cost { get; set; } = new();
    public float BridgeCostMultiplier { get; set; } = 4;
    public float CellsPerSecond { get; set; } = 3;
}

public sealed class FuelRules
{
    /// <summary>Share of normal speed an empty vehicle still manages.</summary>
    public float EmptySpeedFactor { get; set; } = 0.2f;
    /// <summary>A tank below this share is "low": the fuel bar shows and the player is warned.</summary>
    public float LowShare { get; set; } = 0.25f;
    public float RefuelPerSecond { get; set; } = 3;
    /// <summary>A base keeps this long of its generators' fuel for them alone.</summary>
    public float GeneratorReserveSeconds { get; set; } = 120;
}

public sealed class AmmoRules
{
    public float LowShare { get; set; } = 0.25f;
    public float RearmPerSecond { get; set; } = 1.5f;
}

public sealed class NetworkRules
{
    /// <summary>Damage a robot outside coverage does, as a share of normal.</summary>
    public float UncoveredAccuracy { get; set; } = 0.6f;
    /// <summary>How long it takes to open fire on a new target.</summary>
    public float UncoveredReactionSeconds { get; set; } = 1.5f;
}

public sealed class RulesDef
{
    public NetworkRules Network { get; set; } = new();
    public SignalRules Signals { get; set; } = new();
    public CombatRules Combat { get; set; } = new();
    public CoverRules Cover { get; set; } = new();
    public SupplyRules Supply { get; set; } = new();
    /// <summary>The share of a finished building's cost that demolishing it gives back, in whole units.</summary>
    public float DemolishReturn { get; set; } = 0.5f;
    /// <summary>What a remote mine or well holds while it waits to be collected.</summary>
    public float RemoteStorage { get; set; } = 80;
    /// <summary>Vehicles are drawn, and take up room, at this multiple of their true size, so they can be told apart.</summary>
    public float VehicleScale { get; set; } = 1.5f;
    public BridgeRules Bridge { get; set; } = new();
    public VehicleRepairRules VehicleRepair { get; set; } = new();
    public FetchRules Fetch { get; set; } = new();
    public ConstructionRules Construction { get; set; } = new();
    /// <summary>Most strike drones in the air at once.</summary>
    public int MaxDrones { get; set; } = 300;
    public AmmoRules Ammo { get; set; } = new();
    public RoadRules Road { get; set; } = new();
    public FuelRules Fuel { get; set; } = new();
    public float BufferCycles { get; set; } = 3;
    public float TruckLoadPerSecond { get; set; } = 5;
    public float ConvoyMaxWaitSeconds { get; set; } = 45;
    /// <summary>A truck that has loaded nothing in this long leaves its route and goes back to a base.</summary>
    public float ConvoyGiveUpSeconds { get; set; } = 90;
}

/// <summary>All definitions, validated, with string ids resolved to indices for use in the simulation.</summary>
public sealed class GameData
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
    };

    public List<GoodDef> Goods { get; }
    public List<RecipeDef> Recipes { get; }
    public List<BuildingDef> Buildings { get; }
    public List<UnitDef> Units { get; }
    public List<TechDef> Techs { get; }
    public RulesDef Rules { get; }
    /// <summary>The AI opponent's figures.</summary>
    public AiRules AiRules { get; }
    /// <summary>What each terrain type makes of a battle map, by its id.</summary>
    public Dictionary<string, TerrainDef> Terrain { get; }

    readonly Dictionary<string, int> _good = new(), _building = new(), _unit = new();

    GameData(List<GoodDef> goods, List<RecipeDef> recipes, List<BuildingDef> buildings, List<UnitDef> units,
        List<TechDef> techs, RulesDef rules, AiRules aiRules, Dictionary<string, TerrainDef> terrain)
    {
        Terrain = terrain;
        Goods = goods; Recipes = recipes; Buildings = buildings; Units = units; Techs = techs; Rules = rules; AiRules = aiRules;
        for (int i = 0; i < goods.Count; i++) AddUnique(_good, goods[i].Id, i, "good");
        for (int i = 0; i < buildings.Count; i++) AddUnique(_building, buildings[i].Id, i, "building");
        for (int i = 0; i < units.Count; i++) AddUnique(_unit, units[i].Id, i, "unit");
        Validate();
    }

    /// <param name="read">Returns the text of a data file by name, e.g. "goods.json".</param>
    public static GameData Load(Func<string, string> read)
    {
        T Get<T>(string file)
        {
            try { return JsonSerializer.Deserialize<T>(read(file), Json) ?? throw new InvalidDataException("file is empty"); }
            catch (JsonException e) { throw new InvalidDataException($"{file}: {e.Message}", e); }
        }
        return new GameData(Get<List<GoodDef>>("goods.json"), Get<List<RecipeDef>>("recipes.json"),
            Get<List<BuildingDef>>("buildings.json"), Get<List<UnitDef>>("units.json"),
            Get<List<TechDef>>("tech.json"), Get<RulesDef>("rules.json"), Get<AiRules>("ai.json"), Get<Dictionary<string, TerrainDef>>("terrain.json"));
    }

    public static GameData LoadFrom(string directory) => Load(f => File.ReadAllText(Path.Combine(directory, f)));

    public int Good(string id) => Find(_good, id, "good");
    public int Building(string id) => Find(_building, id, "building");
    public int Unit(string id) => Find(_unit, id, "unit");
    public RecipeDef Recipe(string id) => Recipes.Find(r => r.Id == id) ?? throw new InvalidDataException($"Unknown recipe '{id}'");

    /// <summary>Turns {"steel": 5} into a dense per-good array.</summary>
    public float[] Amounts(Dictionary<string, float> byId)
    {
        var a = new float[Goods.Count];
        foreach (var (id, v) in byId) a[Good(id)] = v;
        return a;
    }

    static void AddUnique(Dictionary<string, int> map, string id, int i, string kind)
    {
        if (string.IsNullOrEmpty(id) || !map.TryAdd(id, i)) throw new InvalidDataException($"Missing or duplicate {kind} id '{id}'");
    }

    void ValidateTerrain()
    {
        if (!Terrain.ContainsKey("industrial_mixed")) throw new InvalidDataException("terrain.json: industrial_mixed is missing");
        foreach (var (id, t) in Terrain)
            if (t.Hills is < 0 or > 1 || t.Water is < 0 or > 1 || t.Swell < 0 || MathF.Abs(t.Heights) > 0.2f || t.Sea is < 0 or > 70 || t.Woods is < 0.3f or > 1 || t.TreeLines < 0 || t.Groves < 0
                || t.Towns.Count < 0 || t.Towns.CountBuiltUp < 0 || t.Towns.Smallest < 4 || t.Towns.Largest < t.Towns.Smallest || t.Towns.LargestBuiltUp < 0 || t.Towns.Apart < 10 || t.Towns.Industrial < 0)
                throw new InvalidDataException($"terrain.json: '{id}' has a figure out of range");
    }

    void ValidateTechs()
    {
        var ids = new HashSet<string>();
        foreach (var t in Techs)
        {
            if (string.IsNullOrEmpty(t.Id) || !ids.Add(t.Id)) throw new InvalidDataException($"Missing or duplicate tech id '{t.Id}'");
        }
        foreach (var t in Techs)
        {
            InvalidDataException Bad(string what) => new($"Tech '{t.Id}': {what}");
            if (t.Tier is < 0 or > 3) throw Bad($"tier must be 0 to 3, not {t.Tier}");
            if (t.Tier > 0 && !TechDef.Branches.Contains(t.Branch)) throw Bad($"unknown branch '{t.Branch}'");
            if (t.Tier > 0 && !(t.Cost > 0)) throw Bad("needs a cost");
            foreach (var need in t.Needs)
                if (!ids.Contains(need)) throw Bad($"needs unknown tech '{need}'");
            foreach (var u in t.Unlocks.Units) Unit(u);
            foreach (var b in t.Unlocks.Buildings) Building(b);
            foreach (var m in t.Modifiers)
                if (!Names(m.Target, m.Stat)) throw Bad($"there is no stat '{m.Stat}' on '{m.Target}'");
        }
        // Nothing may need itself, by however long a way.
        var done = new HashSet<string>();
        void Visit(TechDef t, HashSet<string> path)
        {
            if (done.Contains(t.Id)) return;
            if (!path.Add(t.Id)) throw new InvalidDataException($"Tech '{t.Id}' needs itself");
            foreach (var need in t.Needs) Visit(Techs.Find(o => o.Id == need)!, path);
            path.Remove(t.Id);
            done.Add(t.Id);
        }
        foreach (var t in Techs) Visit(t, new HashSet<string>());
    }

    /// <summary>What keeps a unit or building from being made with these technologies: the first that unlocks it. Null if none
    /// has to, or if one of them is there. The campaign and the battles both go by this.</summary>
    public TechDef? LockedBy(string id, bool building, Func<string, bool> has)
    {
        TechDef? first = null;
        foreach (var t in Techs)
        {
            if (!(building ? t.Unlocks.Buildings : t.Unlocks.Units).Contains(id)) continue;
            if (has(t.Id)) return null;
            first ??= t;
        }
        return first;
    }

    /// <summary>Whether a modifier's target and stat are ones that are read.</summary>
    bool Names(string target, string stat)
    {
        int colon = target.IndexOf(':');
        if (colon < 0) return false;
        string kind = target[..colon], id = target[(colon + 1)..];
        return kind switch
        {
            "unit" => (id == "*" || _unit.ContainsKey(id)) && ResolvedStats.UnitStatNames.Contains(stat),
            "building" => (id == "*" || _building.ContainsKey(id)) && ResolvedStats.BuildingStatNames.Contains(stat),
            "campaign" => ResolvedStats.CampaignStatNames.Any(c => (id == "*" || c.Subject == id) && c.Stat == stat),
            _ => false,
        };
    }

    static int Find(Dictionary<string, int> map, string id, string kind) =>
        map.TryGetValue(id, out int i) ? i : throw new InvalidDataException($"Unknown {kind} '{id}'");

    void Validate()
    {
        foreach (var r in Recipes)
        {
            Amounts(r.Inputs); Amounts(r.Outputs);
            if (r.Deposit != null) Good(r.Deposit);
            if (r.Seconds <= 0) throw new InvalidDataException($"Recipe '{r.Id}' needs seconds > 0");
        }
        foreach (var b in Buildings)
        {
            Amounts(b.Cost);
            if (b.Size.Length != 2 || b.Size[0] < 1 || b.Size[1] < 1) throw new InvalidDataException($"Building '{b.Id}' needs size [w, h]");
            if (b.Recipe != null) Recipe(b.Recipe);
            if (b.Power.Fuel != null) Good(b.Power.Fuel);
            foreach (var u in b.Produces) Unit(u);
            if (b.Shelter is { } s && (s.Radius <= 0 || s.Damage is <= 0 or > 1)) throw new InvalidDataException($"Building '{b.Id}': its shelter needs a radius above 0 and damage from 0 to 1");
        }
        foreach (var u in Units)
        {
            Amounts(u.Cost);
            if (u.Size.Length != 3 || u.Speed <= 0) throw new InvalidDataException($"Unit '{u.Id}' needs size [w, h, l] and speed > 0");
            if (u.Jammer is { } j && (j.Radius <= 0 || j.SpeedFactor is <= 0 or > 1) || u.Detector is { Range: <= 0 })
                throw new InvalidDataException($"Unit '{u.Id}': its jammer or detector has a figure out of range");
        }
        if (Rules.Signals is var sig && (sig.ErrorShare < 0 || sig.LeastError <= 0 || sig.MoveOn <= 0 || sig.ForgetSeconds <= 0))
            throw new InvalidDataException("rules.json: a figure under signals is out of range");
        ValidateTechs();
        ValidateTerrain();
        Amounts(Rules.Road.Cost);
        AiRules.Validate(this);
    }
}

/// <summary>Base stats with tech modifiers applied. The simulation reads these, never the raw definitions.</summary>
public sealed class ResolvedStats
{
    public struct UnitStats
    {
        public float Speed, OffRoadFactor, Accel, TurnRate, Radius, Cargo;
        /// <summary>Zero for vehicles that don't burn fuel.</summary>
        public float FuelCapacity, FuelPerKm, FuelIdle; // FuelIdle is per second
        public bool IsTruck, Autonomous;
        public float Sight, Network, DroneCapacity;
        public float MaxHealth, Range, Damage, Cooldown, AmmoPerShot, AmmoCapacity; // Range is zero for unarmed units
        public float Armor, Piercing; // Cooldown is seconds between shots, from the weapon's rate of fire
        /// <summary>Both 1 to start; tech raises them. Concealment makes trees hide the unit better, scouting lets it see through them better.</summary>
        public float Concealment, Scouting;
    }

    public struct BuildingStats
    {
        public float Sight, Network, MaxHealth, ProductionSpeed, Throughput, PowerOutput, PowerUse, FuelPerSecond, Storage, HubRadius, HubThroughput;
        public int PowerFuel; // good index or -1
        public RecipeDef? Recipe;
        public float[] Inputs, Outputs, Cost;
    }

    /// <summary>What only the strategic layer uses, as multipliers of its own figures. Battles ignore these.</summary>
    public struct CampaignStats
    {
        public float Road, Rail, Port, PowerFuel, Research;
    }

    // Every stat a technology can change. A name that isn't here is refused when the data is loaded.
    public static readonly string[] UnitStatNames =
    {
        "speed", "offRoadFactor", "accel", "turnRate", "cargo", "fuelCapacity", "fuelPerKm", "fuelIdle", "sight", "network",
        "droneCapacity", "health", "range", "damage", "fireRate", "armor", "concealment", "scouting", "piercing", "ammoCapacity",
    };
    public static readonly string[] BuildingStatNames =
        { "health", "sight", "network", "productionSpeed", "throughput", "powerOutput", "powerUse", "fuelPerSecond", "storage" };
    public static readonly (string Subject, string Stat)[] CampaignStatNames =
        { ("road", "capacity"), ("rail", "capacity"), ("port", "capacity"), ("power_fuel", "fuel"), ("research", "points") };

    public readonly CampaignStats Campaign;
    public readonly UnitStats[] Units;
    public readonly BuildingStats[] Buildings;
    public readonly float[][] UnitCosts;
    /// <summary>By type: the technology that would unlock it, or null for what these technologies may already make.</summary>
    public readonly TechDef?[] UnitNeeds, BuildingNeeds;

    public ResolvedStats(GameData data, IEnumerable<string> techIds)
    {
        var mods = new List<ModifierDef>();
        var had = techIds.ToHashSet();
        UnitNeeds = data.Units.Select(u => data.LockedBy(u.Id, false, had.Contains)).ToArray();
        BuildingNeeds = data.Buildings.Select(b => data.LockedBy(b.Id, true, had.Contains)).ToArray();
        foreach (var id in had)
            mods.AddRange((data.Techs.Find(t => t.Id == id) ?? throw new InvalidDataException($"Unknown tech '{id}'")).Modifiers);

        float Apply(string kind, string id, string stat, float value)
        {
            float add = 0, mul = 1;
            foreach (var m in mods)
                if (m.Stat == stat && (m.Target == $"{kind}:{id}" || m.Target == $"{kind}:*")) { add += m.Add; mul *= m.Multiply; }
            return (value + add) * mul;
        }

        Campaign = new CampaignStats
        {
            Road = Apply("campaign", "road", "capacity", 1),
            Rail = Apply("campaign", "rail", "capacity", 1),
            Port = Apply("campaign", "port", "capacity", 1),
            PowerFuel = Apply("campaign", "power_fuel", "fuel", 1),
            Research = Apply("campaign", "research", "points", 1),
        };

        Units = new UnitStats[data.Units.Count];
        UnitCosts = new float[data.Units.Count][];
        for (int i = 0; i < Units.Length; i++)
        {
            var d = data.Units[i];
            Units[i] = new UnitStats
            {
                Speed = Apply("unit", d.Id, "speed", d.Speed),
                OffRoadFactor = Apply("unit", d.Id, "offRoadFactor", d.OffRoadFactor),
                Accel = Apply("unit", d.Id, "accel", d.Accel),
                TurnRate = Apply("unit", d.Id, "turnRate", d.TurnRate),
                Cargo = Apply("unit", d.Id, "cargo", d.Cargo),
                FuelCapacity = d.Drive.Supply == "fuel" ? Apply("unit", d.Id, "fuelCapacity", d.Drive.Capacity) : 0,
                FuelPerKm = Apply("unit", d.Id, "fuelPerKm", d.Drive.PerKm),
                FuelIdle = Apply("unit", d.Id, "fuelIdle", d.Drive.IdlePerMinute / 60),
                Radius = (d.Size[0] + d.Size[2]) * 0.25f * data.Rules.VehicleScale,
                IsTruck = d.Cargo > 0,
                Autonomous = d.Autonomous,
                Sight = Apply("unit", d.Id, "sight", d.Sight),
                Network = Apply("unit", d.Id, "network", d.Network),
                DroneCapacity = Apply("unit", d.Id, "droneCapacity", d.Drones?.Capacity ?? 0),
                MaxHealth = Apply("unit", d.Id, "health", d.Health),
                Range = d.Weapon == null ? 0 : Apply("unit", d.Id, "range", d.Weapon.Range),
                Damage = Apply("unit", d.Id, "damage", d.Weapon?.Damage ?? 0),
                Cooldown = 60 / Apply("unit", d.Id, "fireRate", d.Weapon?.FireRate ?? 60),
                Armor = Apply("unit", d.Id, "armor", d.Armor),
                Concealment = Apply("unit", d.Id, "concealment", 1),
                Scouting = Apply("unit", d.Id, "scouting", 1),
                Piercing = Apply("unit", d.Id, "piercing", d.Weapon?.Piercing ?? 0),
                AmmoPerShot = d.Weapon?.AmmoPerShot ?? 0,
                AmmoCapacity = Apply("unit", d.Id, "ammoCapacity", d.Weapon?.AmmoCapacity ?? 0),
            };
            UnitCosts[i] = data.Amounts(d.Cost);
        }

        Buildings = new BuildingStats[data.Buildings.Count];
        for (int i = 0; i < Buildings.Length; i++)
        {
            var d = data.Buildings[i];
            var recipe = d.Recipe == null ? null : data.Recipe(d.Recipe);
            Buildings[i] = new BuildingStats
            {
                MaxHealth = Apply("building", d.Id, "health", d.Health),
                Sight = Apply("building", d.Id, "sight", d.Sight),
                Network = Apply("building", d.Id, "network", d.Network),
                ProductionSpeed = Apply("building", d.Id, "productionSpeed", 1),
                Throughput = Apply("building", d.Id, "throughput", d.Throughput),
                PowerOutput = Apply("building", d.Id, "powerOutput", d.Power.Output),
                PowerUse = Apply("building", d.Id, "powerUse", d.Power.Use),
                FuelPerSecond = Apply("building", d.Id, "fuelPerSecond", d.Power.FuelPerSecond),
                PowerFuel = d.Power.Fuel == null ? -1 : data.Good(d.Power.Fuel),
                Storage = Apply("building", d.Id, "storage", d.Hub?.StoragePerGood ?? d.ExtraStoragePerGood),
                HubRadius = d.Hub?.Radius ?? 0,
                HubThroughput = d.Hub?.Throughput ?? 0,
                Recipe = recipe,
                Inputs = data.Amounts(recipe?.Inputs ?? new()),
                Outputs = data.Amounts(recipe?.Outputs ?? new()),
                Cost = data.Amounts(d.Cost),
            };
        }
    }
}
