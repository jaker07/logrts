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
    // By owner. There is no way to ask for figures without saying whose: each side has its own technologies.
    readonly ResolvedStats[] _stats;

    /// <summary>A side's own figures, for what isn't on the map yet or is known by its type alone.</summary>
    public ResolvedStats StatsFor(int owner) => _stats[owner];
    /// <summary>A vehicle's figures, by its owner's technologies.</summary>
    public ref readonly ResolvedStats.UnitStats StatsOf(in Unit u) => ref _stats[u.Owner].Units[u.Type];
    /// <summary>A building's figures, by its owner's technologies.</summary>
    public ref readonly ResolvedStats.BuildingStats StatsOf(Building b) => ref _stats[b.Owner].Levels[b.Type][b.Level - 1];

    /// <summary>Why a side's technologies keep it from making a vehicle, or null.</summary>
    public string? UnitLocked(int type, int owner) => LockText(StatsFor(owner).UnitNeeds[type]);
    /// <summary>Why a side's technologies keep it from putting up a building, or null.</summary>
    public string? BuildingLocked(int type, int owner) => LockText(StatsFor(owner).BuildingNeeds[type]);
    static string? LockText(TechDef? needed) => needed == null ? null : $"Needs the technology {needed.Name}";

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
    readonly (Building Entry, int Good, float PerTick, float Total, string Source)[] _supply;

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
        var mine = new ResolvedStats(data, state.Setup.Tech);
        _stats = new ResolvedStats[Math.Max(Owners.Player, Owners.Enemy) + 1];
        _stats[Owners.Player] = mine;
        _stats[Owners.Enemy] = state.Setup.EnemyTech == null ? mine : new ResolvedStats(data, state.Setup.EnemyTech);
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
            data.Good(s.Good), s.PerMinute / 60 * TickSeconds, s.Total, s.Source)).ToArray();
        if (state.Arrived.Length != _supply.Length) state.Arrived = new double[_supply.Length];
        FindLate();
        Commanders = state.Commanders.Select((c, i) => new Commander(this, c, i)).ToList();
    }

    public void Tick()
    {
        Events.Clear();
        // A finished battle stands still.
        if (State.Outcome != BattleOutcome.None) return;
        TickSupply();
        TickLate();
        TickConstruction();
        TickUpgrades();
        TickEngineers();
        TickRepairs();
        TickVehicleRepairs();
        TickBridges();
        TickBridgeWorks();
        TickRoads();
        TickEconomy();
        TickConvoys();
        foreach (var commander in Commanders) commander.Think();
        TickSafety();
        TickJoining();
        TickMovement();
        TickFuel();
        TickCharge();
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
        ref readonly var stats = ref StatsFor(owner).Units[type];
        State.Units[i] = new Unit
        {
            Id = State.NextId++, Type = type, Owner = owner, Pos = pos, PrevPos = pos, Heading = heading, PrevHeading = heading, CargoGood = -1,
            // Forces arrive with full tanks.
            Fuel = stats.FuelCapacity,
            Charge = stats.ChargeCapacity,
            Health = 1,
            Ammo = stats.AmmoCapacity,
        };
        _unitIndex[State.Units[i].Id] = i;
        State.Units[i].Drones = stats.DroneCapacity;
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
    public string? CheckPlacement(int type, int x0, int z0, int owner, bool paid = false, int turn = 0)
    {
        var def = Data.Buildings[type];
        if (!def.Buildable) return $"{def.Name} can't be built";
        if (BuildingLocked(type, owner) is { } locked) return locked;
        var (w, h) = def.Footprint(1, turn);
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
                if (Map.GroundAt(i) == Ground.Ford) return "Can't build on a ford";
                if (Map.GroundAt(i) is Ground.Water or Ground.Rock) return "Can't build on water or steep ground";
                // A deposit this side hasn't found doesn't count: the answer must not give it away.
                if (DepositKnown(i, owner))
                {
                    if (Map.DepositGood[i] != wanted) return $"This would cover a {Data.Goods[Map.DepositGood[i] - 1].Name.ToLowerInvariant()} deposit";
                    if (Map.DepositAmount[i] > 0) onDeposit = true;
                }
                float height = Map.HeightAt(Map.Center(i));
                low = MathF.Min(low, height); high = MathF.Max(high, height);
            }
        if (high - low > 5) return "The ground is too uneven";
        if (wanted != 0 && !onDeposit) return $"Must be placed on a {Data.Goods[wanted - 1].Name.ToLowerInvariant()} deposit";

        var center = new Vector2((x0 + w * 0.5f) * MapState.CellSize, (z0 + h * 0.5f) * MapState.CellSize);
        if (def.Hub != null)
        {
            foreach (var hub in _hubs)
                if (hub.Owner == owner && Vector2.Distance(hub.Center, center) < StatsOf(hub).HubRadius + StatsFor(owner).Buildings[type].HubRadius)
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
    bool Planned(int cell, int owner) => State.RoadWorks.Exists(r => r.Owner == owner && r.Queue.Contains(cell))
        || State.BridgeWorks.Exists(w => w.Owner == owner && w.Line.Contains(cell));

    /// <summary>True for a cell that a diagonal road passes beside; building on it could cut the road.</summary>
    bool IsRoadCorner(int x, int z, int owner)
    {
        bool Road(int dx, int dz) => Map.InBounds(x + dx, z + dz) && (Map.RoadCells[Map.Index(x + dx, z + dz)] != 0 || Planned(Map.Index(x + dx, z + dz), owner));
        for (int dz = -1; dz <= 1; dz += 2)
            for (int dx = -1; dx <= 1; dx += 2)
                if (Road(dx, 0) && Road(0, dz) && !Road(dx, dz)) return true;
        return false;
    }

    public string? PlaceBuilding(int type, int x0, int z0, int owner, int turn = 0)
    {
        if (CheckPlacement(type, x0, z0, owner, turn: turn) is { } error) return error;
        var def = Data.Buildings[type];
        var (w, h) = def.Footprint(1, turn);
        var b = new Building
        {
            Id = State.NextId++, Type = type, Owner = owner, X = x0, Z = z0, W = w, H = h, Turn = turn & 3,
            Stock = new float[Data.Goods.Count], Status = BuildingStatus.WaitingForEngineer, Paid = true,
        };
        // The goods are set aside the moment the site is marked out.
        if (FullSide(owner) && Payer(type, b.Center, owner, out _) is { } payer)
        {
            Pay(payer, StatsFor(owner).Buildings[type].Cost);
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
        var cost = StatsOf(b).Cost;
        if (!b.Complete) return b.PaidFrom != 0 ? cost : new float[cost.Length];
        var back = StandingReturned(b, b.Level);
        // An upgrade that isn't done yet is called off with it.
        if (b.UpgradeTo > 0) { var paid = UpgradeCost(b); for (int g = 0; g < back.Length; g++) back[g] += paid[g]; }
        return back;
    }

    /// <summary>What comes back of a finished building at a level: a share of its price and of the upgrades up to that level.</summary>
    float[] StandingReturned(Building b, int level)
    {
        float paid = 1 + Def(b).Levels.Take(level - 1).Sum(l => l.CostShare);
        return StatsOf(b).Cost.Select(v => MathF.Floor(v * paid * Data.Rules.DemolishReturn)).ToArray();
    }

    /// <summary>The level a building had when the battle began: one put up in it began at the first.</summary>
    int StartLevel(Building b) => State.Structures.FindIndex(s => s.Id == b.Id) is >= 0 and var k ? State.Setup.Structures[k].Level : 1;

    /// <summary>The goods that demolishing a building puts back in a base: its own share, and all of what it has on order.</summary>
    public float[] DemolitionReturns(Building b)
    {
        var back = new float[Data.Goods.Count];
        // With no other base there is nowhere to put them.
        if (NearestBase(b.Center, b.Owner, h => h != b) == null) return back;
        void Add(float[] cost) { for (int g = 0; g < back.Length; g++) back[g] += cost[g]; }
        Add(CostReturned(b));
        foreach (int type in b.Queue) Add(StatsFor(b.Owner).UnitCosts[type]);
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
        var back = CostReturned(b);
        // Nothing was paid in this battle for what stood here when it began, at the level it had then.
        if (b.Id < State.FirstBuiltId && NearestBase(b.Center, owner) != null)
        {
            var before = StandingReturned(b, StartLevel(b));
            for (int g = 0; g < before.Length; g++) Account(owner).Granted[g] += before[g];
        }
        Refund(paidFrom, b.Center, owner, back);
        foreach (int type in queued) Refund(hub == b ? null : hub, b.Center, owner, StatsFor(owner).UnitCosts[type]);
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

    /// <summary>What crossing water where there is no bridge counts for against a way round, for each cell of it.</summary>
    const float NewBridge = 20;

    /// <summary>What a cell adds to a road that is being planned, or -1 where none can go. Water stops one, unless bridges are to be built with it.</summary>
    float RoadPlanCost(int i, int owner, bool bridges = false)
    {
        if (Map.Occupant[i] != 0 || Map.Blocked[i] != 0) return -1;
        if (KnownRoad(i, owner)) return 0.4f;
        int x = i % Map.Size, z = i / Map.Size;
        if (x < 1 || z < 1 || x >= Map.Size - 1 || z >= Map.Size - 1) return -1;
        if (DepositKnown(i, owner)) return 4;
        return Map.GroundAt(i) switch { Ground.Rock or Ground.Ford => -1, Ground.Water => bridges ? NewBridge : -1, Ground.Forest => 1.4f, _ => 1 };
    }

    /// <summary>The route a road between two cells would take, or null if there is none. It makes use of the roads
    /// that the side knows of, bridges included, and stops at water that has none.</summary>
    /// <param name="bridges">Let it cross water where a permanent bridge can be built.</param>
    public int[]? PlanRoad(int from, int to, int owner = Owners.Player, bool bridges = false)
    {
        if (RoadPlanCost(from, owner) < 0 || RoadPlanCost(to, owner) < 0) return null;
        if (bridges && FindRoadPath(from, to, owner, true) is { } over && Bridgeable(over, owner)) return over;
        return FindRoadPath(from, to, owner, false);
    }

    int[]? FindRoadPath(int from, int to, int owner, bool bridges)
    {
        float Cost(int c) => RoadPlanCost(c, owner, bridges);
        bool Open(int c) => Map.Occupant[c] == 0 && Map.Blocked[c] == 0;
        var path = _search.Find(Map.Size, new[] { from }, new[] { to }, Cost, diagonals: true, corner: Open);
        // A straight run at whatever angle, unless going round is clearly cheaper.
        var line = Line(from, to);
        return path != null && line.All(c => Cost(c) >= 0) && Enumerable.Range(1, line.Length - 1).All(i =>
            Open(Map.Index(line[i] % Map.Size, line[i - 1] / Map.Size)) && Open(Map.Index(line[i - 1] % Map.Size, line[i] / Map.Size))) && PathCost(line, owner, bridges) <= PathCost(path, owner, bridges) * 1.15f ? line : path;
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

    float PathCost(int[] cells, int owner, bool bridges)
    {
        float cost = 0;
        for (int i = 1; i < cells.Length; i++) cost += RoadPlanCost(cells[i], owner, bridges) * StepLength(cells[i - 1], cells[i]);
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

    /// <summary>Goods needed for the cells of a planned road that aren't road yet, as far as the side knows, and for the bridges on it.</summary>
    public float[] RoadCost(int[] cells, int owner = Owners.Player)
    {
        float factor = 0;
        for (int i = 0; i < cells.Length; i++)
            if (!KnownRoad(cells[i], owner) && Map.GroundAt(cells[i]) != Ground.Water) factor += i == 0 ? 1 : StepLength(cells[i - 1], cells[i]);
        var cost = _roadCost.Select(a => a * factor).ToArray();
        foreach (var (from, to) in Crossings(cells, owner))
            foreach (var (need, g) in PlanBridge(BridgeKind.Built, from, to, owner, paid: false).Cost.Select((v, g) => (v, g))) cost[g] += need;
        return cost;
    }

    /// <summary>Orders a road, as a job of its own. A cell it shares with another job is in both, and paid for by whichever gets there first.</summary>
    /// <param name="bridges">Build the permanent bridges it needs too, which are paid for at once. Otherwise it stays on its side of the water.</param>
    public string? BuildRoad(int from, int to, int owner, bool bridges = false)
    {
        if (PlanRoad(from, to, owner, bridges) is not { } path) return NoRoad(from, to, owner);
        if (bridges && Crossings(path, owner).Count > 0) return BuildRoadWithBridges(path, owner);
        var queue = path.Where(c => !KnownRoad(c, owner)).ToList();
        var planned = PlannedRoad(owner);
        // Nothing that isn't on order already.
        if (queue.All(planned.Contains)) return null;
        State.RoadWorks.Add(new RoadWork { Owner = owner, Id = State.NextId++, Queue = queue, Length = RoadLength(queue.ToArray()) });
        RoadQueueVersion++;
        return null;
    }

    /// <summary>Why no road can be built between two cells: often because there is water in between.</summary>
    public string NoRoad(int from, int to, int owner) =>
        Map.GroundAt(to) is Ground.Water or Ground.Ford || RoadPlanCost(from, owner) >= 0 && RoadPlanCost(to, owner) >= 0 && FindRoadPath(from, to, owner, true) != null
            ? "A road stops at the water: build a bridge there" : "No way to build a road there";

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
                float factor = RoadStretch(cell);
                if (!PayFromNearestHub(Map.Center(cell), road.Owner, _roadCost, factor)) { road.Stalled = true; road.Progress = 1; break; }
                Map.SetRoad(cell, RoadKind.Built);
                LearnRoad(cell, road.Owner);
                if (road.Owner == Owners.Player) State.RoadsBuilt++;
                State.RoadsLaid.Add(new LaidRoad { Cell = cell, Owner = road.Owner });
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
