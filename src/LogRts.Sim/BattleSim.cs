using System.Numerics;
using LogRts.Sim.Ai;

namespace LogRts.Sim;

/// <summary>
/// The real-time battle simulation. Runs at a fixed tick, knows nothing about Godot, and is the source of truth:
/// the view only reads <see cref="State"/> and calls the order methods, which return an error text or null.
/// </summary>
public sealed partial class BattleSim
{
    public const float TickSeconds = 0.1f;

    public readonly GameData Data;
    public readonly ResolvedStats Stats;
    public readonly BattleState State;
    public MapState Map => State.Map;

    /// <summary>Bumped when buildings are added, removed or finished.</summary>
    public int BuildingsVersion { get; private set; }
    public int RoadQueueVersion { get; private set; }

    readonly Dictionary<int, Building> _buildingById = new();
    readonly Dictionary<int, int> _unitIndex = new();
    readonly List<Building> _hubs = new();
    readonly GridSearch _search = new();
    readonly float[] _roadCost;
    readonly (Building Entry, int Good, float PerTick)[] _supply;

    /// <summary>The sides played by the AI, if any.</summary>
    public IReadOnlyList<Commander> Commanders { get; }

    static readonly int[] Sides = { Owners.Player, Owners.Enemy };

    /// <summary>A side that follows every rule of supply and money: the player, and the enemy when the sides are
    /// equal. The only place that decides it (AI_OPPONENT.md, section 4.2).</summary>
    public bool FullSide(int owner) => owner == Owners.Player || State.Setup.EqualSides;

    /// <summary>Wraps an existing state (a loaded save, or one just made by <see cref="New"/>).</summary>
    public BattleSim(GameData data, BattleState state)
    {
        Data = data;
        State = state;
        Stats = new ResolvedStats(data, state.Setup.Tech);
        _roadCost = data.Amounts(data.Rules.Road.Cost);
        _fuel = data.Good("fuel");
        _steel = data.Good("steel");
        _parts = data.Good("parts");
        _ammo = data.Good("ammunition");
        _strikeDrones = data.Good("strike_drones");
        Map.RebuildCosts();
        SyncBridges();
        foreach (var b in state.Buildings) _buildingById[b.Id] = b;
        for (int i = 0; i < state.UnitCount; i++) _unitIndex[state.Units[i].Id] = i;
        InitMovement();
        RefreshNetworks();
        BuildCoverage();
        foreach (var b in state.Buildings)
            if (b.Complete) _lookouts.Add(b);
        foreach (int owner in Sides)
            if (FullSide(owner)) LookAround(owner);
        ShowBridges();
        _supply = state.Setup.StrategicSupply.Select(s => (
            state.Buildings.Find(b => b.EntryPoint == s.EntryPoint) ?? throw new InvalidDataException($"Strategic supply: unknown entry point '{s.EntryPoint}'"),
            data.Good(s.Good), s.PerMinute / 60 * TickSeconds)).ToArray();
        Commanders = state.Commanders.Select((c, i) => new Commander(this, c, i)).ToList();
    }

    /// <summary>Starts a battle from a battle setup.</summary>
    public static BattleSim New(GameData data, BattleSetup setup)
    {
        RollSupply(data, setup);
        var map = MapGenerator.Generate(setup.Region, data);
        var state = new BattleState { Setup = setup, Map = map, Rng = new Rng((ulong)setup.Region.Seed) };
        if (setup.Commanders.Select(c => c.Owner).Distinct().Count(Sides.Contains) != setup.Commanders.Count) throw new InvalidDataException("Each commander needs a side of its own");
        state.Commanders = setup.Commanders.Select(c => CommanderState.New(c, data, setup.Region.Seed)).ToList();

        int AddStarting(string type, int cx, int cz, string? entry, int owner = Owners.Player)
        {
            var def = data.Buildings[data.Building(type)];
            var b = new Building
            {
                Id = state.NextId++, Type = data.Building(type), Owner = owner,
                X = cx - def.Size[0] / 2, Z = cz - def.Size[1] / 2, W = def.Size[0], H = def.Size[1],
                Paid = true, Complete = true, Progress = 1, Stock = new float[data.Goods.Count], EntryPoint = entry,
            };
            map.Level(b.X, b.Z, b.W, b.H);
            for (int z = b.Z; z < b.Z + b.H; z++)
                for (int x = b.X; x < b.X + b.W; x++) map.Occupant[map.Index(x, z)] = b.Id;
            state.Buildings.Add(b);
            return b.Id;
        }

        // The player's headquarters is put up first: it is the first hub.
        AddStarting("headquarters", map.StartX, map.StartZ, null);
        state.Buildings[^1].Stock = StartingGoods(data, setup, Owners.Player);
        state.EnemyHeadquarters = setup.EqualSides && setup.Region.Layout == "even";
        if (state.EnemyHeadquarters)
        {
            AddStarting("headquarters", map.EnemyX, map.EnemyZ, null, Owners.Enemy);
            state.Buildings[^1].Stock = StartingGoods(data, setup, Owners.Enemy);
        }
        foreach (var e in map.EntryPoints) AddStarting("entry_point", e.X, e.Z, e.Id, e.Owner);

        var sim = new BattleSim(data, state);
        // A point on the line from the headquarters (0) to the enemy's corner (1), or off to one side of it.
        Vector2 Along(float at, float side)
        {
            var home = map.Center(map.Index(map.StartX, map.StartZ));
            var line = map.Center(map.Index(map.EnemyX, map.EnemyZ)) - home;
            var p = home + line * at + new Vector2(-line.Y, line.X) * side;
            return Vector2.Clamp(p, new Vector2(64), new Vector2(map.WorldSize - 64));
        }
        // Outposts and their guards only go where the base can get to them.
        var reach = new FlowField();
        reach.Build(map, map.Nearest(map.CellAt(map.Center(map.Index(map.StartX, map.StartZ))), 12, map.Passable));
        foreach (var spec in setup.Buildings)
        {
            var def = data.Buildings[data.Building(spec.Type)];
            int w = def.Size[0], h = def.Size[1];
            bool Free(int cell)
            {
                int x0 = cell % map.Size - w / 2, z0 = cell / map.Size - h / 2;
                if (!reach.Reaches(cell)) return false;
                for (int z = z0 - 1; z <= z0 + h; z++)
                    for (int x = x0 - 1; x <= x0 + w; x++)
                        if (!map.InBounds(x, z) || !map.Passable(map.Index(x, z)) || map.RoadCells[map.Index(x, z)] != 0) return false;
                return true;
            }
            int spot = map.Nearest(map.CellAt(Along(spec.At, spec.Side)), 60, Free);
            if (spot < 0) throw new InvalidDataException($"No room on the map for the {def.Name}");
            AddStarting(spec.Type, spot % map.Size, spot / map.Size, null, spec.Owner);
            map.RebuildCosts();
        }
        // The buildings above are new to the simulation made earlier.
        if (setup.Buildings.Count > 0) sim = new BattleSim(data, state);
        // What a campaign sends may come damaged, or short of supplies.
        void Arrive(int unit, ForceSpec as_)
        {
            ref var u = ref state.Units[unit];
            u.Health = Math.Clamp(as_.Health, 0.05f, 1);
            u.Fuel *= Math.Clamp(as_.Fuel, 0.25f, 1); // enough to get somewhere
            u.Ammo *= Math.Clamp(as_.Ammunition, 0, 1);
            u.Drones *= Math.Clamp(as_.Ammunition, 0, 1);
        }
        foreach (var group in setup.Forces.GroupBy(f => (f.Owner, At: f.At ?? (f.Owner == Owners.Player ? 0f : 1f), f.Side)))
        {
            int owner = group.Key.Owner;
            // Whoever starts around a headquarters leaves room for it.
            bool atHome = group.Key.Side == 0 && (group.Key.At == 0 || group.Key.At == 1 && owner == Owners.Enemy && state.EnemyHeadquarters);
            var spots = sim.SpawnSpots(Along(group.Key.At, group.Key.Side), atHome ? 48 : 0, 15)
                .Where(p => owner == Owners.Player || reach.Reaches(map.CellAt(p))).GetEnumerator();
            foreach (var f in group)
            {
                int type = data.Unit(f.Unit);
                for (int i = 0; i < f.Count; i++)
                {
                    // A side with a headquarters and an economy of its own starts with its trucks inside.
                    if (sim.Stats.Units[type].IsTruck && sim.FullSide(owner)
                        && state.Buildings.Find(b => b.Owner == owner && data.Buildings[b.Type].Id == "headquarters") is { } own)
                    { Arrive(sim.AddDockedTruck(type, owner, own), f); continue; }
                    if (!spots.MoveNext()) throw new InvalidDataException("No room on the map for all starting forces");
                    Arrive(sim.AddUnit(type, owner, spots.Current, 0), f);
                }
            }
        }
        sim.RefreshSight();
        // Where there is an enemy headquarters, it alone decides the battle: there are no outposts to count.
        state.Outposts = state.EnemyHeadquarters ? 0 : sim.OutpostsLeft;
        state.FirstBuiltId = state.NextId;
        if (setup.Goal is { Raid: > 0 }) state.RaidTargets = sim.RaidTargetsLeft;
        state.UnitsLost = new int[data.Units.Count];
        state.EnemyUnitsLost = new int[data.Units.Count];
        return sim;
    }

    /// <summary>The share more goods a side gets from the level its commander plays at (AI_OPPONENT.md, section 12); only
    /// Hard has any. It counts for what the side starts with and for what home sends it.</summary>
    static float GoodsBonus(GameData data, BattleSetup setup, int owner) =>
        setup.Commanders.Find(c => c.Owner == owner) is { } c && data.AiRules.Difficulties.TryGetValue(c.Difficulty, out var level) ? level.GoodsBonus : 0;

    static float[] StartingGoods(GameData data, BattleSetup setup, int owner)
    {
        var goods = data.Amounts(owner == Owners.Enemy && setup.EnemyStartingGoods != null ? setup.EnemyStartingGoods : setup.StartingGoods);
        float bonus = GoodsBonus(data, setup, owner);
        for (int i = 0; i < goods.Length; i++) goods[i] = MathF.Round(goods[i] * (1 + bonus));
        return goods;
    }

    /// <summary>What comes in from home. Until the campaign has an economy to say, it is rolled: how strong the
    /// economy is sets every rate, and chance which extras are on offer.</summary>
    static void RollSupply(GameData data, BattleSetup setup)
    {
        if (setup.Economy is not { } economy) return;
        var rules = data.Rules.Supply;
        var rng = new Rng((ulong)(economy.Seed ?? setup.Region.Seed));
        if (economy.Strength <= 0) economy.Strength = rng.Range(rules.MinStrength, rules.MaxStrength);
        // Each side has its own entry points, and both are sent the same: the first line at each side's first, and so on.
        var sides = setup.Region.EntryPoints.GroupBy(e => e.Owner).OrderBy(e => e.Key).Select(e => e.ToList()).ToList();
        var entries = sides.Count > 0 ? sides[0] : new List<EntrySpec>();
        setup.StrategicSupply = new();
        foreach (var line in rules.Lines)
        {
            bool offered = rng.Range(0, 1) <= line.Chance;
            float rate = MathF.Round(line.PerMinute * economy.Strength * rng.Range(0.75f, 1.25f));
            int at = line.Entry >= 0 ? Math.Min(line.Entry, entries.Count - 1) : (int)rng.Range(0, entries.Count - 0.001f);
            if (!offered) continue;
            foreach (var side in sides)
                setup.StrategicSupply.Add(new SupplySpec
                {
                    EntryPoint = side[Math.Min(at, side.Count - 1)].Id, Good = line.Good, PerMinute = MathF.Round(rate * (1 + GoodsBonus(data, setup, side[0].Owner))),
                });
        }
    }

    public void Tick()
    {
        Events.Clear();
        // A finished battle stands still.
        if (State.Outcome != BattleOutcome.None) return;
        TickSupply();
        TickConstruction();
        TickEngineers();
        TickRepairs();
        TickVehicleRepairs();
        TickBridges();
        TickRoads();
        TickEconomy();
        TickConvoys();
        foreach (var commander in Commanders) commander.Think();
        TickJoining();
        TickMovement();
        TickFuel();
        TickSupplies();
        TickTenders();
        TickCombat();
        CheckOutcome();
        State.Tick++;
    }

    // ---- Lookup ----

    public Building? FindBuilding(int id) => _buildingById.GetValueOrDefault(id);
    public int UnitIndex(int id) => _unitIndex.TryGetValue(id, out int i) ? i : -1;
    public BuildingDef Def(Building b) => Data.Buildings[b.Type];
    public IReadOnlyList<Building> Hubs => _hubs;

    // ---- Units ----

    /// <summary>Open spots around a point, nearest first, at least <paramref name="clear"/> meters away from it.</summary>
    IEnumerable<Vector2> SpawnSpots(Vector2 center, float clear, float spacing)
    {
        const int reach = 60;
        return from z in Enumerable.Range(-reach, 2 * reach + 1)
               from x in Enumerable.Range(-reach, 2 * reach + 1)
               let offset = new Vector2(x, z) * spacing
               where offset.Length() >= clear
               orderby offset.LengthSquared()
               let p = center + offset
               where Map.PassableAt(p) && Map.RoadCells[Map.CellAt(p)] == 0
               select p;
    }

    public int AddUnit(int type, int owner, Vector2 pos, float heading)
    {
        if (State.UnitCount == State.Units.Length)
        {
            var bigger = new Unit[Math.Max(64, State.Units.Length * 2)];
            Array.Copy(State.Units, bigger, State.UnitCount);
            State.Units = bigger;
        }
        int i = State.UnitCount++;
        State.Units[i] = new Unit
        {
            Id = State.NextId++, Type = type, Owner = owner, Pos = pos, PrevPos = pos, Heading = heading, PrevHeading = heading, CargoGood = -1,
            // Forces arrive with full tanks.
            Fuel = Stats.Units[type].FuelCapacity,
            Health = 1,
            Ammo = Stats.Units[type].AmmoCapacity,
        };
        _unitIndex[State.Units[i].Id] = i;
        State.Units[i].Drones = Stats.Units[type].DroneCapacity;
        State.Units[i].Store = Data.Units[type].Tender?.Capacity ?? 0;
        State.Units[i].Store2 = Data.Units[type].Tender?.Capacity2 ?? 0;
        State.Units[i].Linked = InCoverage(pos, owner);
        return i;
    }

    int AddDockedTruck(int type, int owner, Building hub)
    {
        int i = AddUnit(type, owner, hub.Center, 0);
        State.Units[i].Mode = UnitMode.Docked;
        State.Units[i].Dock = hub.Id;
        return i;
    }

    // ---- Building and road orders ----

    /// <summary>Why a building can't go here, or null if it can. X and Z are the footprint's lowest corner.</summary>
    /// <param name="paid">Leave out whether the side can pay for it.</param>
    public string? CheckPlacement(int type, int x0, int z0, int owner, bool paid = false)
    {
        var def = Data.Buildings[type];
        if (!def.Buildable) return $"{def.Name} can't be built";
        int w = def.Size[0], h = def.Size[1];
        if (x0 < 1 || z0 < 1 || x0 + w >= Map.Size || z0 + h >= Map.Size) return "Outside the map";

        string? depositId = def.Recipe == null ? null : Data.Recipe(def.Recipe).Deposit;
        int wanted = depositId == null ? 0 : Data.Good(depositId) + 1;
        bool onDeposit = false;
        float low = float.MaxValue, high = float.MinValue;
        for (int z = z0; z < z0 + h; z++)
            for (int x = x0; x < x0 + w; x++)
            {
                int i = Map.Index(x, z);
                if (Map.Occupant[i] != 0 || Map.Blocked[i] != 0) return "Something is in the way";
                if (Map.RoadCells[i] != 0 || Planned(i, owner) || IsRoadCorner(x, z, owner)) return "A road is in the way";
                if (Map.GroundAt(i) is Ground.Water or Ground.Rock) return "Can't build on water or steep ground";
                if (Map.DepositGood[i] != 0 && Map.DepositGood[i] != wanted) return $"This would cover a {Data.Goods[Map.DepositGood[i] - 1].Name.ToLowerInvariant()} deposit";
                if (wanted != 0 && Map.DepositGood[i] == wanted && Map.DepositAmount[i] > 0) onDeposit = true;
                float height = Map.HeightAt(Map.Center(i));
                low = MathF.Min(low, height); high = MathF.Max(high, height);
            }
        if (high - low > 5) return "The ground is too uneven";
        if (wanted != 0 && !onDeposit) return $"Must be placed on a {Data.Goods[wanted - 1].Name.ToLowerInvariant()} deposit";

        var center = new Vector2((x0 + w * 0.5f) * MapState.CellSize, (z0 + h * 0.5f) * MapState.CellSize);
        if (def.Hub != null)
        {
            foreach (var hub in _hubs)
                if (hub.Owner == owner && Vector2.Distance(hub.Center, center) < Stats.Buildings[hub.Type].HubRadius + Stats.Buildings[type].HubRadius)
                    return "Too close to another base or forward operating base";
        }
        else if (!IsExtractor(type) && HubCovering(center, owner) == null) return "Must be near a headquarters or forward operating base";
        string? lack = null;
        if (FullSide(owner) && !paid) Payer(type, center, owner, out lack);
        return lack;
    }

    /// <summary>A side's road jobs, oldest first.</summary>
    public IEnumerable<RoadWork> Roads(int owner) => State.RoadWorks.Where(r => r.Owner == owner && r.Queue.Count > 0);

    public RoadWork? FindRoad(int id) => State.RoadWorks.Find(r => r.Id == id && r.Queue.Count > 0);

    /// <summary>Every cell a side has waiting to be built; one that two roads cross on appears once.</summary>
    public HashSet<int> PlannedRoad(int owner) => Roads(owner).SelectMany(r => r.Queue).ToHashSet();

    /// <summary>A side's road jobs with a cell waiting at or right beside a spot, those right under it first.</summary>
    public List<RoadWork> RoadsAt(Vector2 at, int owner)
    {
        int cell = Map.CellAt(at);
        float Away(RoadWork r) => r.Queue.Contains(cell) ? 0 : r.Queue.Min(c => Vector2.Distance(Map.Center(c), at));
        return Roads(owner).Where(r => Away(r) <= MapState.CellSize).OrderBy(r => r.Queue.Contains(cell) ? 0 : 1).ThenBy(r => r.Id).ToList();
    }

    /// <summary>Waiting to be built by this side. The other side's plans are never looked at, so a refusal can't give them away.</summary>
    bool Planned(int cell, int owner) => State.RoadWorks.Exists(r => r.Owner == owner && r.Queue.Contains(cell));

    /// <summary>True for a cell that a diagonal road passes beside; building on it could cut the road.</summary>
    bool IsRoadCorner(int x, int z, int owner)
    {
        bool Road(int dx, int dz) => Map.InBounds(x + dx, z + dz) && (Map.RoadCells[Map.Index(x + dx, z + dz)] != 0 || Planned(Map.Index(x + dx, z + dz), owner));
        for (int dz = -1; dz <= 1; dz += 2)
            for (int dx = -1; dx <= 1; dx += 2)
                if (Road(dx, 0) && Road(0, dz) && !Road(dx, dz)) return true;
        return false;
    }

    public string? PlaceBuilding(int type, int x0, int z0, int owner)
    {
        if (CheckPlacement(type, x0, z0, owner) is { } error) return error;
        var def = Data.Buildings[type];
        var b = new Building
        {
            Id = State.NextId++, Type = type, Owner = owner, X = x0, Z = z0, W = def.Size[0], H = def.Size[1],
            Stock = new float[Data.Goods.Count], Status = BuildingStatus.WaitingForEngineer, Paid = true,
        };
        // The goods are set aside the moment the site is marked out.
        if (FullSide(owner) && Payer(type, b.Center, owner, out _) is { } payer)
        {
            Pay(payer, Stats.Buildings[type].Cost);
            b.PaidFrom = payer.Id;
        }
        State.Buildings.Add(b);
        _buildingById[b.Id] = b;
        Map.Level(x0, z0, b.W, b.H);
        for (int z = z0; z < z0 + b.H; z++)
            for (int x = x0; x < x0 + b.W; x++)
            {
                Map.Occupant[Map.Index(x, z)] = b.Id;
                Map.RefreshCost(Map.Index(x, z));
            }
        RefreshNetworks();
        return null;
    }

    /// <summary>Why a building can't be demolished, or null.</summary>
    public string? CheckDemolish(int id, int owner) =>
        FindBuilding(id) is not { } b || b.Owner != owner ? "No such building" : !Def(b).Buildable ? $"{Def(b).Name} can't be demolished" : null;

    /// <summary>What comes back of a building's own cost: all of it while unfinished, part of it once it stands.</summary>
    float[] CostReturned(Building b)
    {
        var cost = Stats.Buildings[b.Type].Cost;
        return b.Complete ? cost.Select(v => MathF.Floor(v * Data.Rules.DemolishReturn)).ToArray() : b.PaidFrom != 0 ? cost : new float[cost.Length];
    }

    /// <summary>The goods that demolishing a building puts back in a base: its own share, and all of what it has on order.</summary>
    public float[] DemolitionReturns(Building b)
    {
        var back = new float[Data.Goods.Count];
        // With no other base there is nowhere to put them.
        if (NearestBase(b.Center, b.Owner, h => h != b) == null) return back;
        void Add(float[] cost) { for (int g = 0; g < back.Length; g++) back[g] += cost[g]; }
        Add(CostReturned(b));
        foreach (int type in b.Queue) Add(Stats.UnitCosts[type]);
        return back;
    }

    public string? Demolish(int id, int owner)
    {
        if (CheckDemolish(id, owner) is { } error) return error;
        var b = FindBuilding(id)!;
        // Nothing unfinished is lost by calling it off. (What the enemy destroys is.)
        var hub = b.Hub;
        var queued = b.Queue.ToList();
        var paidFrom = FindBuilding(b.PaidFrom);
        RemoveBuilding(b);
        Refund(paidFrom, b.Center, owner, CostReturned(b));
        foreach (int type in queued) Refund(hub == b ? null : hub, b.Center, owner, Stats.UnitCosts[type]);
        return null;
    }

    /// <summary>Takes a building off the map, along with its routes. Trucks inside are left standing there.</summary>
    void RemoveBuilding(Building b)
    {
        int id = b.Id, owner = b.Owner;
        for (int z = b.Z; z < b.Z + b.H; z++)
            for (int x = b.X; x < b.X + b.W; x++)
            {
                Map.Occupant[Map.Index(x, z)] = 0;
                Map.RefreshCost(Map.Index(x, z));
            }
        State.Buildings.Remove(b);
        _buildingById.Remove(id);
        var moved = new HashSet<int>();
        foreach (var r in State.Routes.Where(r => r.From == id || r.To == id).ToList())
        {
            // A mine's line that loses the base it was sent to goes back to picking its own.
            if (r.Chosen && r.To == id && r.From != id && FindBuilding(r.From) is { } site && IsRemote(site)
                && NearestBase(site.Center, r.Owner, h => h != b) is { } next)
            {
                r.Chosen = false;
                r.ChoiceLost = true;
                Redirect(r, next);
                moved.Add(r.Id);
            }
            else DropRoute(r.Id, r.Owner);
        }
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Dock != id) continue;
            // Left standing where the hub was; it will look for another hub by itself.
            if (u.Mode == UnitMode.Docked) { u.Mode = UnitMode.Idle; u.PrevPos = u.Pos; }
            u.Dock = 0;
            u.Path = null;
            if (!moved.Contains(u.Route)) u.Job = TruckJob.None;
        }
        RefreshNetworks();
    }

    float RoadPlanCost(int i, int owner)
    {
        if (Map.Occupant[i] != 0 || Map.Blocked[i] != 0) return -1;
        if (KnownRoad(i, owner)) return 0.4f;
        int x = i % Map.Size, z = i / Map.Size;
        if (x < 1 || z < 1 || x >= Map.Size - 1 || z >= Map.Size - 1) return -1;
        if (Map.DepositGood[i] != 0) return 4;
        return Map.GroundAt(i) switch { Ground.Rock => -1, Ground.Water => 4, Ground.Forest => 1.4f, _ => 1 };
    }

    /// <summary>The route a road between two cells would take, or null if there is none. It makes use of the roads
    /// that the side knows of.</summary>
    public int[]? PlanRoad(int from, int to, int owner = Owners.Player)
    {
        float Cost(int c) => RoadPlanCost(c, owner);
        if (Cost(from) < 0 || Cost(to) < 0) return null;
        bool Open(int c) => Map.Occupant[c] == 0 && Map.Blocked[c] == 0;
        var path = _search.Find(Map.Size, new[] { from }, new[] { to }, Cost, diagonals: true, corner: Open);
        // A straight run at whatever angle, unless going round is clearly cheaper.
        var line = Line(from, to);
        return path != null && line.All(c => Cost(c) >= 0) && Enumerable.Range(1, line.Length - 1).All(i =>
            Open(Map.Index(line[i] % Map.Size, line[i - 1] / Map.Size)) && Open(Map.Index(line[i - 1] % Map.Size, line[i] / Map.Size))) && PathCost(line, owner) <= PathCost(path, owner) * 1.15f ? line : path;
    }

    /// <summary>The cells a straight line crosses, one step along its longer axis at a time.</summary>
    int[] Line(int from, int to)
    {
        int n = Map.Size, x0 = from % n, z0 = from / n, dx = to % n - x0, dz = to / n - z0;
        int steps = Math.Max(Math.Abs(dx), Math.Abs(dz));
        var cells = new int[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            float t = steps == 0 ? 0 : i / (float)steps;
            cells[i] = Map.Index(x0 + (int)MathF.Floor(dx * t + 0.5f), z0 + (int)MathF.Floor(dz * t + 0.5f));
        }
        return cells;
    }

    /// <summary>1 for a step to the side, more for a step corner to corner.</summary>
    float StepLength(int a, int b) => a % Map.Size != b % Map.Size && a / Map.Size != b / Map.Size ? 1.41421f : 1;

    float PathCost(int[] cells, int owner)
    {
        float cost = 0;
        for (int i = 1; i < cells.Length; i++) cost += RoadPlanCost(cells[i], owner) * StepLength(cells[i - 1], cells[i]);
        return cost;
    }

    /// <summary>Length of a planned road in meters.</summary>
    public float RoadLength(int[] cells) => (1 + Enumerable.Range(1, cells.Length - 1).Sum(i => StepLength(cells[i - 1], cells[i]))) * MapState.CellSize;

    /// <summary>How much road a cell adds: more where it only joins the rest corner to corner.</summary>
    float RoadStretch(int cell)
    {
        int x = cell % Map.Size, z = cell / Map.Size;
        bool Road(int dx, int dz) => Map.InBounds(x + dx, z + dz) && Map.RoadCells[Map.Index(x + dx, z + dz)] != 0;
        if (Road(1, 0) || Road(-1, 0) || Road(0, 1) || Road(0, -1)) return 1;
        return Road(1, 1) || Road(-1, 1) || Road(1, -1) || Road(-1, -1) ? 1.41421f : 1;
    }

    float RoadCellCostFactor(int cell) => Map.GroundAt(cell) == Ground.Water ? Data.Rules.Road.BridgeCostMultiplier : 1;

    /// <summary>Goods needed for the cells of a planned road that aren't road yet, as far as the side knows.</summary>
    public float[] RoadCost(int[] cells, int owner = Owners.Player)
    {
        float factor = 0;
        for (int i = 0; i < cells.Length; i++)
            if (!KnownRoad(cells[i], owner)) factor += RoadCellCostFactor(cells[i]) * (i == 0 ? 1 : StepLength(cells[i - 1], cells[i]));
        return _roadCost.Select(a => a * factor).ToArray();
    }

    /// <summary>Orders a road, as a job of its own. A cell it shares with another job is in both, and paid for by whichever gets there first.</summary>
    public string? BuildRoad(int from, int to, int owner)
    {
        if (PlanRoad(from, to, owner) is not { } path) return "No way to build a road there";
        var queue = path.Where(c => !KnownRoad(c, owner)).ToList();
        var planned = PlannedRoad(owner);
        // Nothing that isn't on order already.
        if (queue.All(planned.Contains)) return null;
        State.RoadWorks.Add(new RoadWork { Owner = owner, Id = State.NextId++, Queue = queue, Length = RoadLength(queue.ToArray()) });
        RoadQueueVersion++;
        return null;
    }

    /// <summary>Calls off one road job; the others go on.</summary>
    public void CancelRoad(int id, int owner)
    {
        if (FindRoad(id) is { } road && road.Owner == owner) EndRoad(road);
    }

    public void CancelRoads(int owner)
    {
        foreach (var road in Roads(owner).ToList()) EndRoad(road);
    }

    /// <summary>A job is over. Its engineers go on to the nearest of the rest, if there is one.</summary>
    void EndRoad(RoadWork road)
    {
        State.RoadWorks.Remove(road);
        for (int i = 0; i < State.UnitCount; i++)
            if (State.Units[i].BuildJob == road.Id) State.Units[i].BuildJob = RoadJob;
        RoadQueueVersion++;
    }

    /// <summary>Is one of the engineers on this road close enough to lay this cell?</summary>
    bool Workers(int cell, RoadWork road)
    {
        float reach = Data.Rules.Construction.RoadRange;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Health > 0 && RoadOf(u) == road && Vector2.DistanceSquared(u.Pos, Map.Center(cell)) <= reach * reach) return true;
        }
        return false;
    }

    /// <summary>The next cells of a queue have been built on, which the other side does without knowing of the plan:
    /// they come out, and a way round joins what is on either side of them.</summary>
    void GoRound(RoadWork roads, int at)
    {
        var queue = roads.Queue;
        int end = at;
        while (end < queue.Count && Map.RoadCells[queue[end]] == 0 && Map.Occupant[queue[end]] != 0
            && (end == at || Touching(queue[end - 1], queue[end]))) end++;
        int first = queue[at], last = queue[end - 1];
        // Either side of them is more of the plan, or a road it was to join.
        int before = at > 0 && Touching(queue[at - 1], first) ? queue[at - 1] : Beside(first, -1);
        int after = end < queue.Count && Touching(last, queue[end]) ? queue[end] : Beside(last, before);
        queue.RemoveRange(at, end - at);
        RoadQueueVersion++;
        if (before < 0 || after < 0 || PlanRoad(before, after, roads.Owner) is not { } round) return;
        queue.InsertRange(at, round.Where(c => !KnownRoad(c, roads.Owner) && !queue.Contains(c)).ToList());

        bool Touching(int a, int b) => Math.Abs(a % Map.Size - b % Map.Size) <= 1 && Math.Abs(a / Map.Size - b / Map.Size) <= 1;
        int Beside(int cell, int not) => Map.Nearest(cell, 1, c => c != not && KnownRoad(c, roads.Owner));
    }

    void TickRoads()
    {
        foreach (int owner in Sides)
            if (FullSide(owner))
                foreach (var road in Roads(owner).ToList()) TickRoad(road);
    }

    void TickRoad(RoadWork road)
    {
        var queue = road.Queue;
        // What it shares with a road that has been laid since needs no one.
        int laid = 0;
        while (laid < queue.Count && KnownRoad(queue[laid], road.Owner)) laid++;
        if (laid > 0)
        {
            queue.RemoveRange(0, laid);
            RoadQueueVersion++;
            if (queue.Count == 0) { EndRoad(road); return; }
        }
        int builders = Builders(road.Id, road.Owner);
        road.Progress = MathF.Min(road.Progress + Data.Rules.Road.CellsPerSecond * builders * TickSeconds, MathF.Max(1, builders));
        int done = 0;
        road.Stalled = false;
        while (road.Progress >= 1 && done < queue.Count)
        {
            if (Map.RoadCells[queue[done]] == 0 && Map.Occupant[queue[done]] != 0) GoRound(road, done);
            if (done >= queue.Count) break;
            int cell = queue[done];
            // Already road (the other side may have laid it): nothing to do.
            if (Map.RoadCells[cell] == 0)
            {
                // Someone has to be there to lay it.
                if (!Workers(cell, road)) break;
                float factor = RoadCellCostFactor(cell) * RoadStretch(cell);
                if (!PayFromNearestHub(Map.Center(cell), road.Owner, _roadCost, factor)) { road.Stalled = true; road.Progress = 1; break; }
                Map.SetRoad(cell, RoadKind.Built);
                LearnRoad(cell, road.Owner);
                if (road.Owner == Owners.Player) State.RoadsBuilt++;
            }
            road.Progress -= 1;
            done++;
        }
        if (done > 0)
        {
            SyncBridges();
            queue.RemoveRange(0, done);
            RoadQueueVersion++;
        }
        if (queue.Count == 0) EndRoad(road);
    }
}
