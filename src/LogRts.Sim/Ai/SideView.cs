using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>
/// What one side may know, and the commander's only source of it. Read-only: what it hands out must not be changed.
/// Every part of the commander reads through this. Adding a member is fine as long as a player of this side could
/// know the answer: its own things, the geography, and what it has seen.
/// </summary>
public sealed class SideView
{
    readonly BattleSim _sim;
    readonly List<Unit> _own = new();
    readonly List<Building> _buildings = new();
    readonly List<ConvoyRoute> _routes = new();
    readonly List<Contact> _contacts = new();
    readonly List<BuildingContact> _enemyBuildings = new();
    readonly List<Contact> _reacted = new();
    readonly List<BuildingContact> _reactedBuildings = new();
    readonly List<SignalContact> _reactedSignals = new();

    public SideView(BattleSim sim, int owner)
    {
        _sim = sim;
        Owner = owner;
        Mission = new Mission(this);
        Supply = sim.State.Setup.StrategicSupply
            .Select(s => (Entry: sim.State.Buildings.Find(b => b.EntryPoint == s.EntryPoint)!, Line: s))
            .Where(x => x.Entry.Owner == owner).Select(x => new HomeSupply(x.Entry, sim.Data.Good(x.Line.Good), x.Line.PerMinute)).ToList();
    }

    public int Owner { get; }
    public long Tick => _sim.State.Tick;
    public float Seconds => Tick * BattleSim.TickSeconds;
    public float SecondsSince(long tick) => (Tick - tick) * BattleSim.TickSeconds;
    public GameData Data => _sim.Data;
    /// <summary>What a vehicle counts as: a variant as its base.</summary>
    public int KindOf(in Unit u) => Data.BaseOf(u.Type);
    /// <summary>What its own vehicles and buildings can do, by type.</summary>
    public ResolvedStats OwnStats => _sim.StatsFor(Owner);
    /// <summary>What the enemy's can, by type: the commander knows its enemy's technologies.</summary>
    public ResolvedStats EnemyStats => _sim.StatsFor(Owners.Other(Owner));
    public ref readonly ResolvedStats.UnitStats StatsOf(in Unit u) => ref _sim.StatsOf(u);
    public ref readonly ResolvedStats.BuildingStats StatsOf(Building b) => ref _sim.StatsOf(b);
    public ref readonly ResolvedStats.UnitStats StatsOf(in Contact c) => ref EnemyStats.Units[c.Type];
    public ref readonly ResolvedStats.BuildingStats StatsOf(in BuildingContact b) => ref EnemyStats.Buildings[b.Type];
    /// <summary>Whether its technologies let it make a vehicle, or put up a building.</summary>
    public bool CanMake(int unit) => OwnStats.UnitNeeds[unit] == null;
    public bool CanBuild(int building) => Data.Buildings[building].Buildable && OwnStats.BuildingNeeds[building] == null;
    public AiRules Rules => Data.AiRules;

    /// <summary>Both sides know both starting corners.</summary>
    public Vector2 Home => Corner(Owner);
    public Vector2 EnemyHome => Corner(Owners.Other(Owner));
    Vector2 Corner(int owner) => Map.Center(owner == Owners.Player ? Map.Index(Map.StartX, Map.StartZ) : Map.Index(Map.EnemyX, Map.EnemyZ));

    // ---- The goal: both sides know it, and the time that is left ----

    public GoalSpec? Goal => _sim.State.Setup.Goal;
    /// <summary>What the attacker has left, or null when there is no limit.</summary>
    public float? SecondsLeft => _sim.SecondsLeft;
    /// <summary>Whether a building it knows of is part of the region's own industry, which was there before the battle.
    /// It doesn't count in a raid, as the interface says too, and doesn't stand in for what this side has to build.</summary>
    public bool OfTheSite(int building)
    {
        foreach (var s in _sim.State.Structures) if (s.Id == building) return !_sim.Restored(building);
        return false;
    }
    /// <summary>Whether a base it knows of is one that doesn't count in a raid, as its label tells a player. It holds for one that
    /// has fallen unseen too, so it doesn't give that away.</summary>
    public bool NoRaidTarget(int building)
    {
        foreach (var s in _sim.State.Structures) if (s.Id == building) return true;
        return false;
    }
    /// <summary>What that asks of this side.</summary>
    public Mission Mission { get; }

    // ---- Its own side. The lists are refreshed when the commander thinks. ----

    /// <summary>Copies. A side isn't told which of its vehicles the enemy sees, so those marks are cleared.</summary>
    public IReadOnlyList<Unit> Own => _own;
    /// <summary>Its buildings, finished or not, entry points included. Whether the enemy has found one is marked on it,
    /// and isn't for this side to know: a test looks for code that reads it.</summary>
    public IReadOnlyList<Building> OwnBuildings => _buildings;
    public IReadOnlyList<ConvoyRoute> OwnRoutes => _routes;
    /// <summary>What home sends, whether or not anyone collects it.</summary>
    public IReadOnlyList<HomeSupply> Supply { get; }

    /// <summary>A finished headquarters or depot: somewhere goods can be spent from.</summary>
    public bool IsBase(Building b) => b.Complete && StatsOf(b).HubRadius > 0;
    public IEnumerable<Building> Bases => _buildings.Where(IsBase);
    /// <summary>In all its bases together.</summary>
    public float Stock(int good) => Bases.Sum(b => b.Stock[good]);
    public Building? BaseNear(Vector2 at) => Bases.MinBy(b => Vector2.DistanceSquared(b.Center, at));
    /// <summary>The base whose network reaches a place, or null.</summary>
    public Building? BaseCovering(Vector2 at) =>
        BaseNear(at) is { } b && Vector2.Distance(b.Center, at) <= StatsOf(b).HubRadius ? b : null;
    /// <summary>How much of a mine's ground still has something in it.</summary>
    public float DepositShare(Building mine) => _sim.DepositShare(mine);

    /// <summary>Whether two of its buildings are joined by road.</summary>
    public bool RoadConnected(Building a, Building b) => _sim.RoadConnected(a, b);
    /// <summary>The road cells one of its routes runs along, or null.</summary>
    public int[]? RouteCells(ConvoyRoute route) => _sim.RouteCells(route);
    /// <summary>Cells of road and bridge its engineers still have to lay.</summary>
    public int RoadsPlanned => _sim.Roads(Owner).Sum(r => r.Queue.Count) + _sim.State.BridgeWorks.Where(w => w.Owner == Owner).Sum(w => w.Line.Count);
    /// <summary>Why another convoy can't be put on one of its lines just now, or null.</summary>
    public string? ConvoyShortfall(ConvoyRoute route) => _sim.ConvoyShortfall(route);
    /// <summary>Bridges that have fallen, as it last saw them.</summary>
    public IEnumerable<(int Id, Vector2 Center)> FallenBridges =>
        _sim.State.Memory(Owner).Bridges.Where(m => m.Down).Select(m => _sim.FindBridge(m.Id)).OfType<Bridge>().Select(b => (b.Id, _sim.BridgeCenter(b)));
    /// <summary>What a repair of a fallen bridge costs in steel.</summary>
    public float RepairCost(int bridge) => _sim.FindBridge(bridge) is { } b ? _sim.RepairCost(b) : 0;

    /// <summary>Why a building can't go there, its cost included, or null. X and Z are its lowest corner.</summary>
    public string? CheckPlacement(int type, int x, int z) => _sim.CheckPlacement(type, x, z, Owner);
    /// <summary>Whether there is room for it, paid for or not.</summary>
    public bool Fits(int type, int x, int z) => _sim.CheckPlacement(type, x, z, Owner, paid: true) == null;

    // ---- The enemy, as far as it has been seen ----

    /// <summary>Enemy vehicles seen now or remembered.</summary>
    public IReadOnlyList<Contact> Contacts => _contacts;
    /// <summary>Enemy buildings as last seen.</summary>
    public IReadOnlyList<BuildingContact> EnemyBuildings => _enemyBuildings;
    /// <summary>What the strategist and the operations act on: those of <see cref="Contacts"/> and
    /// <see cref="EnemyBuildings"/> that it has had time to react to, which on a level with a delay leaves out what it
    /// has only just seen. The parts that look after the vehicles themselves read the whole lists.</summary>
    public IReadOnlyList<Contact> Reacted => _reacted;
    public IReadOnlyList<BuildingContact> ReactedBuildings => _reactedBuildings;
    /// <summary>The other side's transmitters its signals detection has located: a rough one is a place and no more.</summary>
    public IReadOnlyList<SignalContact> Signals => _sim.SignalsOf(Owner).ToList();
    /// <summary>Those of <see cref="Signals"/> it has had time to react to.</summary>
    public IReadOnlyList<SignalContact> ReactedSignals => _reactedSignals;
    /// <summary>Whether one of its own vehicles is cut off by jamming: the sign a player sees on it.</summary>
    public bool Jammed(in Unit own) => own.Owner == Owner && _sim.IsJammed(own);
    /// <summary>Where it sees the enemy's strike drones, as a player would.</summary>
    public IEnumerable<Vector2> EnemyDrones => _sim.State.Drones.Where(d => d.Owner != Owner && _sim.CellInSight(_sim.Map.CellAt(d.Pos), Owner)).Select(d => d.Pos);
    internal Reaction? Reaction { get; set; }
    /// <summary>It plays for the end: the headquarters is the goal and little is kept at home. From a certain minute on, or
    /// where the battle has a goal, in the last hour of the side that has one.</summary>
    public bool Pushing => Goal == null ? Seconds >= Rules.Pacing.PushMinute * 60 : Mission.AllIn;
    public bool Explored(int cell) => _sim.CellExplored(cell, Owner);
    public bool InSight(int cell) => _sim.CellInSight(cell, Owner);

    // ---- Geography: everyone knows it ----

    MapState Map => _sim.Map;
    /// <summary>Cells along one side of the map, and the width of one in meters.</summary>
    public int MapSize => Map.Size;
    public float CellSize => MapState.CellSize;
    public int CellAt(Vector2 p) => Map.CellAt(p);
    public Vector2 Center(int cell) => Map.Center(cell);
    /// <summary>The nearest cell that passes a test, at most so many cells away, or -1.</summary>
    public int Nearest(int cell, int reach, Func<int, bool> test) => Map.Nearest(cell, reach, test);
    public Ground GroundAt(int cell) => Map.GroundAt(cell);
    public float HeightAt(Vector2 p) => Map.HeightAt(p);
    /// <summary>The good it knows of in the ground, or -1: deposits are found by exploring them, as a player finds them.</summary>
    public int Deposit(int cell) => _sim.DepositKnown(cell, Owner) ? Map.DepositGood[cell] - 1 : -1;
    /// <summary>Goes up when it finds more.</summary>
    public int KnownDepositCells => _sim.KnownDepositCells(Owner);
    public IReadOnlyList<EntryPointState> EntryPoints => Map.EntryPoints;
    /// <summary>Ground a vehicle could cross as the battle began, leaving buildings out: what a map tells anyone. An old road
    /// may be cut through ground too steep to drive on elsewhere.</summary>
    public bool Crossable(int cell) => Map.Blocked[cell] == 0 && (Map.Deck[cell] != MapState.NoDeck || OldRoad(cell) || Map.GroundAt(cell) is not (Ground.Water or Ground.Rock))
        && !Reshaped.Contains(cell);
    /// <summary>How slow it is to cross, 1 for open ground.</summary>
    public float GroundCost(int cell) => Map.RoadCells[cell] == (byte)RoadKind.Existing ? 0.7f : Map.GroundAt(cell) switch { Ground.Forest => 1.8f, Ground.Ford => 3, _ => 1 };
    /// <summary>A road that was there before the battle.</summary>
    public bool OldRoad(int cell) => Map.RoadCells[cell] == (byte)RoadKind.Existing;
    /// <summary>A bridge that was there before the battle. Those that were built are for the other side to find.</summary>
    public bool Bridged(int cell) => Map.Deck[cell] != MapState.NoDeck && !Reshaped.Contains(cell);
    HashSet<int>? _reshaped;
    int _reshapedCount = -1;
    HashSet<int> Reshaped
    {
        get
        {
            if (_reshaped == null || _reshapedCount != Map.Reshaped.Count) { _reshaped = Map.Reshaped.ToHashSet(); _reshapedCount = Map.Reshaped.Count; }
            return _reshaped;
        }
    }
    // ---- Bridges as this side knows them ----

    /// <summary>A bridge it knows of. Built: by engineers in this battle or an earlier one. The ends are the banks of one built in this
    /// battle, and otherwise empty.</summary>
    public sealed record KnownDeck(int Id, bool Built, bool Down, Vector2 Center, IReadOnlyList<int> Cells, IReadOnlyList<int> Line)
    {
        public bool Ends(int a, int b) => Line.Count > 0 && (Line[0] == a && Line[^1] == b || Line[0] == b && Line[^1] == a);
    }

    readonly List<KnownDeck> _decks = new();
    readonly HashSet<int> _fallen = new(), _laid = new(), _pontoons = new();
    long _decksAt = -1;

    /// <summary>Every bridge it knows of, down or not as it last saw it.</summary>
    public IReadOnlyList<KnownDeck> Decks
    {
        get
        {
            if (_decksAt == Tick) return _decks;
            _decksAt = Tick;
            _decks.Clear();
            _fallen.Clear();
            _laid.Clear();
            _pontoons.Clear();
            var seen = _sim.State.Memory(Owner).Bridges;
            foreach (var b in _sim.State.Bridges)
            {
                if (!_sim.KnowsBridge(b, Owner)) continue;
                bool down = seen.Find(m => m.Id == b.Id)?.Down ?? false;
                _decks.Add(new KnownDeck(b.Id, b.Kind != BridgeKind.Steel, down, _sim.BridgeCenter(b), b.Cells, b.Line));
                if (down) _fallen.UnionWith(b.Cells);
                else if (b.Kind != BridgeKind.Steel) { _laid.UnionWith(b.Cells); _laid.UnionWith(b.Line); }
                if (b.Kind == BridgeKind.Pontoon) _pontoons.UnionWith(b.Cells);
            }
            return _decks;
        }
    }

    /// <summary>Ground a vehicle can cross as far as this side knows: not over a bridge it has seen fallen, but over one it has
    /// built, or seen built.</summary>
    public bool Passable(int cell)
    {
        _ = Decks;
        return !_fallen.Contains(cell) && (Crossable(cell) || _laid.Contains(cell));
    }
    /// <summary>The deck of a pontoon bridge it knows of, which few vehicles cross at a time.</summary>
    public bool Laid(int cell) { _ = Decks; return _pontoons.Contains(cell); }

    /// <summary>A pontoon bridge between two banks as it would be laid, or why it can't be.</summary>
    public BridgePlan PlanPontoon(int from, int to) => _sim.PlanBridge(BridgeKind.Pontoon, from, to, Owner);
    /// <summary>Its own bridges on order, the pontoons and the permanent ones of its roads.</summary>
    public IEnumerable<BridgeWork> PontoonWorks => _sim.State.BridgeWorks.Where(w => w.Owner == Owner && w.Kind == BridgeKind.Pontoon);
    public IEnumerable<BridgeWork> RoadBridges => _sim.State.BridgeWorks.Where(w => w.Owner == Owner && w.Kind != BridgeKind.Pontoon);
    /// <summary>Whether an order to go there would end somewhere else for want of a way: what the interface shows while a player aims.</summary>
    public bool NoWay(IReadOnlyList<int> units, Vector2 to) => _sim.NoWayTo(units, to);

    /// <summary>Neutral houses, works and tracks.</summary>
    public IReadOnlyList<NeutralStructure> Towns => Map.Neutrals;

    // ---- Roads as this side knows them ----

    public bool Road(int cell) => _sim.KnownRoad(cell, Owner);
    /// <summary>With bridges wherever it meets water; <see cref="RoadCost"/> counts them.</summary>
    public int[]? PlanRoad(int from, int to) => _sim.PlanRoad(from, to, Owner, bridges: true);
    public float[] RoadCost(int[] cells) => _sim.RoadCost(cells, Owner);

    /// <summary>Keeps its own list right after a vehicle has changed groups, until the next look.</summary>
    internal void Joined(int unit, int company)
    {
        int i = _own.FindIndex(u => u.Id == unit);
        if (i < 0) return;
        var changed = _own[i];
        changed.Company = company;
        _own[i] = changed;
    }

    /// <summary>
    /// A rough report of the enemy, for when it has found nothing (AI_OPPONENT.md, section 8): a point somewhere
    /// near one of the enemy's buildings, never the building itself. Null unless it has been blind long enough.
    /// </summary>
    public Vector2? Hint(Rng rng, long lastSight, long lastHint)
    {
        var rules = Rules.Scouting;
        bool none = _sim.State.Memory(Owner).Memories.Count == 0 && Seconds >= rules.HintMinute * 60;
        bool blind = SecondsSince(lastSight) >= rules.BlindMinutes * 60;
        if (!none && !blind || lastHint > 0 && SecondsSince(lastHint) < rules.BlindMinutes * 60) return null;
        var theirs = _sim.State.Buildings.Where(b => b.Owner == Owners.Other(Owner) && b.EntryPoint == null).ToList();
        if (theirs.Count == 0) return null;
        var about = theirs[Math.Min(theirs.Count - 1, (int)rng.Range(0, theirs.Count))].Center;
        float angle = rng.Range(0, MathF.Tau), meters = rng.Range(rules.HintMeters / 3, rules.HintMeters);
        var at = about + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * meters;
        return Vector2.Clamp(at, Vector2.Zero, new Vector2(Map.WorldSize - 1));
    }

    /// <summary>Called by the commander before one of its parts thinks.</summary>
    internal void Refresh()
    {
        var state = _sim.State;
        _own.Clear();
        for (int i = 0; i < state.UnitCount; i++)
        {
            if (state.Units[i].Owner != Owner) continue;
            var u = state.Units[i];
            u.Spotted = u.Shared = false;
            _own.Add(u);
        }
        _buildings.Clear();
        _buildings.AddRange(state.Buildings.Where(b => b.Owner == Owner));
        _routes.Clear();
        _routes.AddRange(state.Routes.Where(r => r.Owner == Owner));
        var memory = state.Memory(Owner);
        _contacts.Clear();
        foreach (var g in memory.Ghosts) _contacts.Add(new Contact(g.Id, g.Type, g.Pos, g.Health, g.SeenAt, g.SeenAt == memory.LookedAt));
        _enemyBuildings.Clear();
        foreach (var b in memory.Memories) _enemyBuildings.Add(new BuildingContact(b.Id, b.Type, b.Center, b.Health, b.Complete, b.SeenAt == memory.LookedAt));
        _reacted.Clear();
        _reactedBuildings.Clear();
        _reactedSignals.Clear();
        var signals = Signals;
        if (Reaction == null) { _reacted.AddRange(_contacts); _reactedBuildings.AddRange(_enemyBuildings); _reactedSignals.AddRange(signals); }
        else Reaction.Apply(_contacts, _enemyBuildings, signals, _reacted, _reactedBuildings, _reactedSignals);
    }
}
