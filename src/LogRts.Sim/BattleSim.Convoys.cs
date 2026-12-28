using System.Numerics;

namespace LogRts.Sim;

// Supply lines between two places. A line's convoys are all made up alike: vehicles that each carry one good out and one
// good back (either may be nothing), and any escorts. They load together, leave together, and drive only on connected
// roads. They load until the stock runs out and then go, but never with nothing to do at the other end.
public sealed partial class BattleSim
{
    const float RetrySeconds = 3;
    /// <summary>How long a good has to have run out before a vehicle stops loading, and how long it tries to unload where there is no room.</summary>
    const float DrySeconds = 5, FullSeconds = 3;

    /// <summary>A line for one good, with this many vehicles that carry it. More than fit in one convoy make several.</summary>
    public string? CreateRoute(int from, int to, int good, int trucks, int owner)
    {
        if (from == to) return "Pick two different places";
        if (FindBuilding(from) is not { } a || FindBuilding(to) is not { } b || a.Owner != owner || b.Owner != owner) return "No such building";
        if (!CanStartLine(a) || Def(b).Hub == null) return "Convoys run between headquarters, forward operating bases, entry points and remote mines";
        if (Def(b).Id == "entry_point") return "Goods can't be sent back out of the region yet";
        if (CantSend(a, good) is { } reason) return reason;
        // A mine has one line: asking for another moves it.
        if (IsRemote(a)) return SendFromSite(a, b, Math.Max(0, trucks), owner);
        if (State.Routes.Any(r => !r.Auto && r.From == from && r.To == to && r.Goods.Contains(good))) return "That route already exists";
        State.Routes.Add(NewRoute(a, b, good, Math.Max(0, trucks)));
        return null;
    }

    /// <summary>A base or an entry point, or a mine or well that belongs to no base.</summary>
    public bool CanStartLine(Building b) => Def(b).Hub != null || IsRemote(b);

    /// <summary>Whether a good can be loaded at a place at all: anything a base stores, what a mine digs, what home sends to an entry point.</summary>
    public bool Sends(Building from, int good) => CantSend(from, good) == null;

    ConvoyRoute NewRoute(Building from, Building to, int good, int trucks)
    {
        var route = new ConvoyRoute { Id = State.NextId++, Owner = from.Owner, From = from.Id, To = to.Id, Good = good };
        int convoys = Math.Max(1, (trucks + ConvoyLimit - 1) / ConvoyLimit), each = (trucks + convoys - 1) / convoys;
        for (int i = 0; i < each; i++) route.Places.Add(new Place { Type = HaulerFor(good), Out = good });
        for (int i = 0; i < convoys; i++) route.Convoys.Add(new Convoy { Id = State.NextId++ });
        return route;
    }

    /// <summary>The type that usually carries a good: the ordinary truck, or the tanker for what only that can take.</summary>
    public int HaulerFor(int good) => Enumerable.Range(0, Data.Units.Count).First(t => CanHaul(t, good));

    /// <summary>Why a good can't be sent on from a place, or null.</summary>
    string? CantSend(Building from, int good)
    {
        if (good < 0 || good >= Data.Goods.Count) return "No such good";
        if (Def(from).Hub == null) return good == SiteGood(from) ? null : $"Only {Data.Goods[SiteGood(from)].Name.ToLowerInvariant()} comes from here";
        return from.EntryPoint != null && from.Stock[good] < 1 && !Arrivals(from).Any(s => s.Good == good)
            ? $"No {Data.Goods[good].Name.ToLowerInvariant()} arrives at this entry point" : null;
    }

    /// <summary>The line the player set up between two places, whichever way round, or null.</summary>
    public ConvoyRoute? LineBetween(int a, int b, int owner) => State.Routes.Find(r => r.Owner == owner && r.Company == 0 && !r.Auto
        && (r.From == a && r.To == b || r.From == b && r.To == a));

    /// <summary>
    /// Sets what one vehicle of a line's convoys carries out and back, -1 for nothing. A good goes one way only on a line,
    /// since otherwise it would be driven round in circles.
    /// </summary>
    public string? SetLoad(int routeId, int place, int goodOut, int goodBack, int owner)
    {
        if (FindRoute(routeId, owner) is not { Company: 0 } route || place < 0 || place >= route.Places.Count) return "No such supply line";
        if (!route.Places[place].Hauls) return "An escort carries nothing";
        if (CantCarry(route, route.Places[place].Type, place, goodOut, goodBack) is { } reason) return reason;
        route.Places[place].Out = goodOut;
        route.Places[place].Back = goodBack;
        return null;
    }

    /// <summary>Why <see cref="SetLoad"/> would refuse these goods for a vehicle's place, or null.</summary>
    public string? CantLoad(ConvoyRoute route, int place, int goodOut, int goodBack) =>
        CantCarry(route, route.Places[place].Type, place, goodOut, goodBack);

    string? CantCarry(ConvoyRoute route, int type, int place, int goodOut, int goodBack)
    {
        if (goodOut < 0 && goodBack < 0) return "It has to carry something one way";
        if (goodOut == goodBack) return "It can't bring back what it takes there";
        var from = _buildingById[route.From];
        if (goodOut >= 0 && CantSend(from, goodOut) is { } reason) return reason;
        if (goodBack >= Data.Goods.Count) return "No such good";
        if (goodBack >= 0 && !Stores(from)) return from.EntryPoint != null ? "Goods can't be sent back out of the region yet" : "Nothing can be brought to a mine";
        foreach (int good in new[] { goodOut, goodBack })
            if (good >= 0 && !CanHaul(type, good)) return $"{Data.Units[type].Name} can't carry {Data.Goods[good].Name.ToLowerInvariant()}";
        for (int i = 0; i < route.Places.Count; i++)
            if (i != place && (goodOut >= 0 && route.Places[i].Back == goodOut || goodBack >= 0 && route.Places[i].Out == goodBack))
                return $"{Data.Goods[route.Places[i].Back == goodOut && goodOut >= 0 ? goodOut : goodBack].Name} already goes the other way on this line";
        return null;
    }

    /// <summary>
    /// Puts one more good on a line: on the vehicles that have nothing yet for that way, or if there are none, on this
    /// many more of them.
    /// </summary>
    public string? AddGood(int routeId, int good, bool back, int trucks, int owner)
    {
        if (FindRoute(routeId, owner) is not { Company: 0 } route) return "No such supply line";
        if (good < 0 || good >= Data.Goods.Count) return "No such good";
        if (route.Places.Exists(p => (back ? p.Back : p.Out) == good)) return "That route already exists";
        int type = HaulerFor(good);
        if (CantCarry(route, type, -1, back ? -1 : good, back ? good : -1) is { } reason) return reason;
        var free = route.Places.Where(p => p.Hauls && (back ? p.Back : p.Out) < 0 && CanHaul(p.Type, good)).ToList();
        if (free.Count == 0)
        {
            int room = Math.Min(trucks, ConvoyLimit - route.Places.Count);
            if (room <= 0) return $"A convoy has at most {ConvoyLimit} vehicles";
            for (int i = 0; i < room; i++) free.Add(new Place { Type = type });
            Reseat(route, route.Places.Concat(free));
        }
        foreach (var p in free)
            if (back) p.Back = good; else p.Out = good;
        StaffRoute(route);
        return null;
    }

    /// <summary>Whether a type can haul goods on supply lines at all.</summary>
    public bool IsHauler(int type) => Enumerable.Range(0, Data.Goods.Count).Any(g => CanHaul(type, g));

    /// <summary>
    /// What one more vehicle of a type would carry on a line: the same as the last of its type there, or else what the
    /// line was made for, or else what there is most of. Null when nothing at either end can go on it.
    /// </summary>
    public (int Out, int Back)? LoadFor(ConvoyRoute route, int type)
    {
        if (route.Places.LastOrDefault(p => p.Type == type && p.Hauls) is { } like) return (like.Out, like.Back);
        IEnumerable<int> Goods(int end) => Enumerable.Range(0, Data.Goods.Count).Where(g => CanHaul(type, g))
            .OrderByDescending(g => g == route.Good).ThenByDescending(g => _buildingById[end].Stock[g]);
        foreach (int good in Goods(route.From)) if (CantCarry(route, type, -1, good, -1) == null) return (good, -1);
        foreach (int good in Goods(route.To)) if (CantCarry(route, type, -1, -1, good) == null) return (-1, good);
        return null;
    }

    /// <summary>Puts one more hauling vehicle in each of a line's convoys, whatever the others carry. Its load can be changed after.</summary>
    public string? AddHauler(int routeId, int type, int owner)
    {
        if (FindRoute(routeId, owner) is not { Company: 0 } route) return "No such supply line";
        if (type < 0 || type >= Data.Units.Count || !IsHauler(type)) return "That vehicle can't haul goods";
        if (LoadFor(route, type) is not { } load) return $"Nothing on this line that a {Data.Units[type].Name.ToLowerInvariant()} can carry";
        return SetPlaces(route, route.Places.Append(new Place { Type = type, Out = load.Out, Back = load.Back }).ToList());
    }

    /// <summary>Sets how many vehicles of each convoy carry what the line was made for. Those left over finish their trip.</summary>
    public void SetRouteTrucks(int id, int trucks, int owner)
    {
        if (FindRoute(id, owner) is not { Company: 0 } route) return;
        var plain = route.Places.Where(p => p.Hauls && p.Back < 0 && p.Out == route.Good).ToList();
        var others = route.Places.Except(plain).ToList();
        trucks = Math.Clamp(trucks, 0, ConvoyLimit - others.Count);
        // Escorts with nothing to guard would only stand about.
        if (trucks == 0 && !others.Exists(p => p.Hauls)) others.Clear();
        var kept = plain.Take(trucks).ToList();
        while (kept.Count < trucks) kept.Add(new Place { Type = HaulerFor(route.Good), Out = route.Good });
        if (route.Convoys.Count == 0) route.Convoys.Add(new Convoy { Id = State.NextId++ });
        Reseat(route, kept.Concat(others));
    }

    CargoRule RuleFor(ConvoyRoute route, int good)
    {
        if (route.Rules.Find(r => r.Good == good) is { } rule) return rule;
        rule = new CargoRule { Good = good };
        route.Rules.Add(rule);
        return rule;
    }

    /// <summary>Sets how much of a good its destination may hold before the line stops delivering it. Zero is no limit.
    /// Without a good, it is the one the line was made for.</summary>
    public void SetRouteMax(int id, float max, int owner, int good = -1)
    {
        if (FindRoute(id, owner) is { Company: 0 } route) RuleFor(route, good < 0 ? route.Good : good).Max = MathF.Max(0, MathF.Floor(max));
    }

    /// <summary>Whether the line's convoys wait until every vehicle carrying a good is full of it.</summary>
    public void SetWaitUntilFull(int id, int good, bool wait, int owner)
    {
        if (FindRoute(id, owner) is { Company: 0 } route && good >= 0 && good < Data.Goods.Count) RuleFor(route, good).Full = wait;
    }

    /// <summary>The goods home sends to an entry point, and how many a minute.</summary>
    public IEnumerable<(int Good, float PerMinute)> Arrivals(Building entry) =>
        _supply.Where(s => s.Entry == entry).Select(s => (s.Good, s.PerTick / TickSeconds * 60));

    /// <summary>A base, where goods can be put down. Not a mine, and not an entry point.</summary>
    bool Stores(Building b) => Def(b).Hub != null && b.EntryPoint == null;

    /// <summary>More than one good, or goods both ways. Its vehicles bring back what there is no room for, since waiting
    /// with it would hold up the rest.</summary>
    static bool Mixed(ConvoyRoute route)
    {
        int only = -1;
        foreach (var p in route.Places)
        {
            if (p.Back >= 0 || p.Out >= 0 && only >= 0 && p.Out != only) return true;
            if (p.Out >= 0) only = p.Out;
        }
        return false;
    }

    /// <summary>How much of a good a line may still put down at one of its ends.</summary>
    float Room(ConvoyRoute route, Building at, int good)
    {
        if (!Stores(at)) return 0;
        float room = at.Capacity - at.Stock[good];
        bool ends = at.Id == (route.IsBack(good) ? route.From : route.To);
        return ends && route.MaxOf(good) is > 0 and var max ? MathF.Min(room, max - at.Stock[good]) : room;
    }

    /// <summary>The destination of a good holds as much as the line was told to deliver.</summary>
    bool AtMaximum(ConvoyRoute route, int good) => route.Company == 0 && route.MaxOf(good) is > 0 and var max
        && _buildingById.TryGetValue(route.IsBack(good) ? route.From : route.To, out var to) && to.Stock[good] >= max;

    /// <summary>On a line for a single good, a loaded vehicle waits by the road close to the destination while that is at its maximum.
    /// One that has pulled over stays there, a little farther off; one whose convoy is attacked doesn't stop.</summary>
    bool HoldsOutside(in Unit u, ConvoyRoute route)
    {
        if (u.Cargo <= 0 || u.Mode == UnitMode.Docked || !AtMaximum(route, u.CargoGood) || Mixed(route) || ConvoyThreatened(route.Id, u.Convoy)) return false;
        var to = _buildingById[route.To];
        float reach = MathF.Max(to.W, to.H) * MapState.CellSize * 0.5f + HoldMargin + (u.Mode == UnitMode.Road ? 0 : PullOverCells * 2 * MapState.CellSize);
        return Vector2.DistanceSquared(u.Pos, to.Center) < reach * reach;
    }

    const float HoldMargin = 40;
    const int PullOverCells = 5;

    /// <summary>Takes a vehicle off the road to the nearest free place beside it, so that it isn't in the way of those going in and out.
    /// False if there is none.</summary>
    bool PullOver(ref Unit u)
    {
        int cell = Map.CellAt(u.Pos), x0 = cell % Map.Size, z0 = cell / Map.Size;
        Vector2? best = null;
        float bestD = float.MaxValue;
        for (int z = z0 - PullOverCells; z <= z0 + PullOverCells; z++)
            for (int x = x0 - PullOverCells; x <= x0 + PullOverCells; x++)
            {
                if (!Map.InBounds(x, z) || Map.Index(x, z) is var c && (!Map.Passable(c) || Map.RoadCells[c] != 0)) continue;
                var p = Map.Center(Map.Index(x, z));
                float d = Vector2.DistanceSquared(p, u.Pos);
                if (d >= bestD || Claimed(p, u.Id) || !Map.LineClear(u.Pos, p)) continue;
                (best, bestD) = (p, d);
            }
        if (best is not { } at) return false;
        u.Path = null;
        u.Timer = 0;
        u.Mode = UnitMode.Idle;
        Chase(ref u, at);
        return true;
    }

    /// <summary>What a line's convoys have empty places for with nothing free to fill them, by type.</summary>
    public List<(int Type, int Count)> Lacking(ConvoyRoute route)
    {
        var empty = new Dictionary<int, int>();
        foreach (var convoy in route.Convoys)
        {
            var seated = ConvoyMembers(route, convoy).Select(id => State.Units[UnitIndex(id)].Place).ToHashSet();
            for (int k = 0; k < route.Places.Count; k++)
                if (!seated.Contains(k)) empty[route.Places[k].Type] = empty.GetValueOrDefault(route.Places[k].Type) + 1;
        }
        return empty.Select(e => (e.Key, e.Value - FreeCount(route, e.Key))).Where(e => e.Item2 > 0).ToList();
    }

    /// <summary>The player takes a line away. A mine left without one stays so until it is given another.</summary>
    public void DeleteRoute(int id, int owner)
    {
        if (State.Routes.Find(r => r.Id == id && r.Owner == owner) is not { } route) return;
        if (FindBuilding(route.From) is { } site && IsExtractor(site.Type)) site.NoLine = true;
        DropRoute(id, owner);
    }

    /// <summary>Sends a line somewhere else, as the player's choice. Its vehicles turn for the new base with what they carry.</summary>
    public string? SetRouteTarget(int routeId, int baseId, int owner)
    {
        if (FindRoute(routeId, owner) is not { Company: 0 } route) return "No such supply line";
        if (FindBuilding(baseId) is not { } to || to.Owner != owner || !Stores(to)) return "Click a headquarters or forward operating base";
        if (to.Id == route.From) return "Pick a different destination";
        if (State.Routes.Exists(r => r != route && !r.Auto && r.Owner == owner && r.From == route.From && r.To == to.Id && r.Goods.Intersect(route.Goods).Any()))
            return "That route already exists";
        Redirect(route, to);
        route.Chosen = true;
        route.ChoiceLost = false;
        return null;
    }

    void Redirect(ConvoyRoute route, Building to)
    {
        if (route.To == to.Id) return;
        route.To = to.Id;
        if (route.Status is RouteStatus.DestinationFull or RouteStatus.AtMaximum or RouteStatus.NoRoad) route.Status = RouteStatus.Ok;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Route != route.Id) continue;
            // At the old base: what hasn't been delivered goes to the new one, anything else back to be loaded.
            if (u.Job is TruckJob.Unloading or TruckJob.WaitingBack)
            {
                u.Job = u.Cargo > 0 && !route.IsBack(u.CargoGood) ? TruckJob.ToDestination : TruckJob.ToOrigin;
                u.Timer = 0;
            }
            else if (u.Job == TruckJob.ToDestination && u.Mode == UnitMode.Road)
            {
                u.Path = null; // find the way again from here
                u.Timer = 0;
            }
        }
    }

    void DropRoute(int id, int owner)
    {
        if (State.Routes.Find(r => r.Id == id && r.Owner == owner) is not { } route) return;
        State.Routes.Remove(route);
        for (int i = 0; i < State.UnitCount; i++)
            if (State.Units[i].Route == id) Release(ref State.Units[i]);
    }

    /// <summary>Road cells touching a building's walls.</summary>
    List<int> RoadAccess(Building b)
    {
        var cells = new List<int>();
        void Add(int x, int z)
        {
            if (Map.InBounds(x, z) && Drivable(Map.Index(x, z))) cells.Add(Map.Index(x, z));
        }
        for (int x = b.X; x < b.X + b.W; x++) { Add(x, b.Z - 1); Add(x, b.Z + b.H); }
        for (int z = b.Z; z < b.Z + b.H; z++) { Add(b.X - 1, z); Add(b.X + b.W, z); }
        return cells;
    }

    bool Drivable(int cell) => Map.RoadCells[cell] != 0 && Map.Deck[cell] != MapState.FallenDeck;

    int[]? RoadPath(IEnumerable<int> starts, Building to)
    {
        var goals = RoadAccess(to);
        return goals.Count == 0 ? null : _search.Find(Map.Size, starts, goals, i => Drivable(i) ? 1 + QueueCells(i) : -1, diagonals: true);
    }

    /// <summary>The road cells a route's trucks drive, or null if the two ends aren't connected.</summary>
    public int[]? RouteCells(ConvoyRoute route) =>
        FindBuilding(route.From) is { } from && FindBuilding(route.To) is { } to ? RoadPath(RoadAccess(from), to) : null;

    public bool RoadConnected(Building a, Building b) => RoadPath(RoadAccess(a), b) != null;

    public int CountTrucks(int owner, Func<Unit, bool> test)
    {
        int n = 0;
        for (int i = 0; i < State.UnitCount; i++)
            if (State.Units[i].Owner == owner && OnHaul(State.Units[i]) && test(State.Units[i])) n++;
        return n;
    }

    void TickConvoys()
    {
        if (State.Tick % 10 == 0)
        {
            TickRemoteRoutes();
            TickCompanyLines();
        }
        TickThreats();
        if (State.Tick % 10 == 0)
            foreach (var r in State.Routes) StaffRoute(r);
        if (State.Tick % 5 == 0)
            foreach (var r in State.Routes)
                if (r.Company > 0) DispatchCompany(r);
                else DispatchLine(r);
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            // A vehicle with nothing to do but drive home is ticked too, tankers included.
            if ((OnHaul(u) || u.Job == TruckJob.ToHub) && FullSide(u.Owner)) TickTruck(ref u, i);
        }
    }

    /// <summary>Whether there is anything at all for a line to carry, either way.</summary>
    bool HasLoads(ConvoyRoute route)
    {
        Building from = _buildingById[route.From], to = _buildingById[route.To];
        return route.Goods.Exists(g => Spare(route.IsBack(g) ? to : from, g) >= 1);
    }

    /// <summary>Sends each convoy off from whichever end it is at, once it is ready there.</summary>
    void DispatchLine(ConvoyRoute route)
    {
        bool twoWay = route.TwoWay, escorted = route.Escorted;
        foreach (var convoy in route.Convoys)
        {
            if (convoy.Threatened) continue;
            var members = ConvoyMembers(route, convoy).ConvertAll(UnitIndex);
            Leave(route, convoy, members, false, escorted);
            if (twoWay) Leave(route, convoy, members, true, escorted);
        }
    }

    /// <summary>
    /// Sends off the part of a convoy that is at one end. All of it there has to be ready. With escorts it waits for the
    /// whole convoy to leave the loading end; without, only a while for those still on their way. One that is away to fill
    /// up is never waited for.
    /// </summary>
    void Leave(ConvoyRoute route, Convoy convoy, List<int> members, bool far, bool escorted)
    {
        var ready = far ? TruckJob.WaitingBack : TruckJob.Waiting;
        var busy = far ? TruckJob.Unloading : TruckJob.Loading;
        int here = 0, coming = 0, away = 0;
        float longest = 0;
        foreach (int i in members)
        {
            ref var u = ref State.Units[i];
            if (u.Resupplying) { away++; continue; }
            if (u.Job == busy) return;
            if (u.Job == ready) { here++; longest = MathF.Max(longest, u.Timer); }
            else if (!far || u.Job == TruckJob.ToDestination) coming++;
        }
        if (here == 0) return;
        if (escorted ? coming > 0 || !far && here + away < route.Places.Count : coming > 0 && longest < Data.Rules.ConvoyMaxWaitSeconds) return;

        if (!WorthLeaving(route, members, ready, far, out bool empty))
        {
            route.Status = empty ? RouteStatus.OriginEmpty : RouteStatus.DestinationFull;
            // Nothing to carry for a long time: plain trucks go back to a base, free for other work.
            if (!empty || escorted || longest < Data.Rules.ConvoyGiveUpSeconds) return;
            foreach (int i in members)
            {
                ref var u = ref State.Units[i];
                if (u.Job != ready || !StatsOf(u).IsTruck) continue;
                Release(ref u);
                u.Job = TruckJob.ToHub;
            }
            return;
        }
        if (route.Status is RouteStatus.OriginEmpty or RouteStatus.DestinationFull or RouteStatus.AtMaximum) route.Status = RouteStatus.Ok;
        foreach (int i in members)
        {
            ref var u = ref State.Units[i];
            if (u.Job != ready) continue;
            u.Job = far ? TruckJob.ToOrigin : TruckJob.ToDestination;
            u.Timer = 0;
        }
    }

    /// <summary>Something aboard that can be put down at the other end, or something there to fetch. Without this rule a
    /// line with nothing to carry would drive to and fro, and one that waited for loads here would never fetch those there.</summary>
    bool WorthLeaving(ConvoyRoute route, List<int> members, TruckJob ready, bool far, out bool empty)
    {
        Building here = _buildingById[far ? route.To : route.From], there = _buildingById[far ? route.From : route.To];
        bool mixed = Mixed(route);
        empty = true;
        foreach (int i in members)
        {
            ref var u = ref State.Units[i];
            if (u.Job != ready || u.Cargo < 1) continue;
            empty = false;
            if (!mixed || Room(route, there, u.CargoGood) >= 1) return true;
        }
        if (!mixed) return false;
        foreach (var p in route.Places)
        {
            int good = far ? p.Out : p.Back;
            if (good >= 0 && Spare(there, good) >= 1 && Room(route, here, good) >= 1) return true;
        }
        return false;
    }

    /// <summary>What a line's convoys are held up for by "wait until full": the good, how much is aboard and how much there has to be.</summary>
    public (int Good, float Have, float Want)? WaitingFor(ConvoyRoute route)
    {
        if (route.Company > 0 || !route.Rules.Exists(r => r.Full)) return null;
        foreach (var convoy in route.Convoys)
        {
            var members = ConvoyMembers(route, convoy).Select(id => State.Units[UnitIndex(id)]).ToList();
            foreach (bool far in new[] { false, true })
            {
                TruckJob loading = far ? TruckJob.Unloading : TruckJob.Loading, ready = far ? TruckJob.WaitingBack : TruckJob.Waiting;
                int Load(in Unit u) => far ? route.Places[u.Place].Back : route.Places[u.Place].Out;
                foreach (int good in route.Goods.Where(g => route.IsBack(g) == far && route.WaitsUntilFull(g)))
                {
                    var with = members.Where(u => (u.Job == loading || u.Job == ready) && Load(u) == good && (u.Cargo <= 0 || u.CargoGood == good)).ToList();
                    float have = with.Sum(u => u.Cargo), want = with.Sum(u => CarryCapacity(u));
                    if (have < want - 0.5f && with.Exists(u => u.Job == loading)) return (good, have, want);
                }
            }
        }
        return null;
    }

    void TickTruck(ref Unit u, int index)
    {
        int routeId = u.Route;
        var route = routeId == 0 ? null : State.Routes.Find(r => r.Id == routeId);
        if (route is { Company: > 0 }) { TickCompanyConvoy(ref u, route); return; }
        // At the depot, or on the way there.
        if (route == null && u.RepairAt != 0) return;
        float load = Data.Rules.TruckLoadPerSecond * TickSeconds;
        Place? place = null;
        if (route != null)
        {
            // No place for it any more: it takes its load to where it was going, and stands down there.
            if (u.Place < 0) { if (u.Mode == UnitMode.Docked) { Release(ref u); return; } }
            else
            {
                place = route.Places[u.Place];
                if (FillsUpElsewhere(ref u, index, route) || ReactToThreat(ref u, index, route)) return;
                if (!place.Hauls) Support(ref u, route);
            }
        }
        switch (u.Job)
        {
            case TruckJob.None:
                if (u.Mode == UnitMode.Docked)
                {
                    if (u.Cargo > 0) Unload(ref u, _buildingById[u.Dock], load);
                }
                else if ((u.Timer -= TickSeconds) <= 0) { u.Job = TruckJob.ToHub; u.Timer = 0; }
                break;

            case TruckJob.ToHub:
                bool vehicle = HeadsHome(u);
                if (vehicle && u.Company != 0) { StayOut(ref u); break; }
                var pos = u.Pos;
                int side = u.Owner;
                var nearest = _hubs.Where(h => h.Complete && h.Owner == side && h.EntryPoint == null).MinBy(h => Vector2.DistanceSquared(h.Center, pos));
                if (nearest == null || Drive(ref u, index, nearest, null)) u.Job = TruckJob.None;
                // Only cargo trucks wait inside; the others stand beside the base, their load in its stock.
                if (vehicle && u.Job == TruckJob.None && u.Mode == UnitMode.Docked) Unassign(ref u);
                break;

            case TruckJob.ToOrigin:
                if (Drive(ref u, index, _buildingById[route!.From], route)) { u.Job = TruckJob.Loading; u.Timer = 0; }
                break;

            case TruckJob.Loading:
                if (!place!.Hauls || WorkAt(ref u, route!, place, false, load)) { u.Job = TruckJob.Waiting; u.Timer = 0; }
                break;

            case TruckJob.Waiting or TruckJob.WaitingBack:
                // Goods that turn up meanwhile still go aboard, and what found no room may find it now.
                float waited = u.Timer + TickSeconds;
                if (place!.Hauls) WorkAt(ref u, route!, place, u.Job == TruckJob.WaitingBack, load);
                u.Timer = waited;
                break;

            case TruckJob.ToDestination:
                // With no place by the road it goes in, and waits inside.
                if (HoldsOutside(u, route!) && (u.Mode != UnitMode.Road || PullOver(ref u))) { route!.Status = RouteStatus.AtMaximum; break; }
                if (Drive(ref u, index, _buildingById[route!.To], route)) { u.Job = TruckJob.Unloading; u.Timer = 0; }
                else if (route.Status == RouteStatus.AtMaximum && !AtMaximum(route, u.CargoGood)) route.Status = RouteStatus.Ok;
                break;

            case TruckJob.Unloading:
                // Where nothing is fetched each goes home by itself, and the escorts once the loads are off. Otherwise they go together.
                bool done = place!.Hauls ? WorkAt(ref u, route!, place, true, load) : route!.TwoWay || !CarriersStillDelivering(route, u.Convoy);
                if (done) { u.Job = route!.TwoWay ? TruckJob.WaitingBack : TruckJob.ToOrigin; u.Timer = 0; }
                break;
        }
    }

    /// <summary>
    /// One tick of a vehicle's work at an end of its line: first off with what it brought, then on with what it takes
    /// along. True once it is ready to leave.
    /// </summary>
    bool WorkAt(ref Unit u, ConvoyRoute route, Place place, bool far, float load)
    {
        Building here = _buildingById[far ? route.To : route.From], there = _buildingById[far ? route.From : route.To];
        int want = far ? place.Back : place.Out;
        bool mixed = Mixed(route);
        if (u.Cargo > 0 && u.CargoGood != want)
        {
            // A load it can't put down here, left from before its orders changed, goes along to where it can.
            if (!Stores(here)) return true;
            int good = u.CargoGood;
            bool arrived = far != route.IsBack(good);
            float moved = Unload(ref u, here, load, arrived ? route.MaxOf(good) : 0);
            if (arrived) route.Delivered += moved;
            u.Timer = moved > 0 ? 0 : u.Timer + TickSeconds;
            if (u.Cargo > 0)
            {
                if (u.Timer <= FullSeconds) return false;
                route.Status = AtMaximum(route, good) ? RouteStatus.AtMaximum : RouteStatus.DestinationFull;
                return mixed;
            }
            u.Timer = 0;
            route.Status = RouteStatus.Ok;
            return want < 0;
        }
        if (want < 0) return true;
        // On a line with other goods to see to, what there is no room for at the other end isn't waited for. What is already
        // aboard goes back into store, or there would be no space for the load the other way.
        if (mixed && Room(route, there, want) < 1)
        {
            if (u.Cargo <= 0 || !Stores(here)) return true;
            u.Timer = Unload(ref u, here, load) > 0 ? 0 : u.Timer + TickSeconds;
            return u.Cargo <= 0 || u.Timer > FullSeconds;
        }
        u.CargoGood = want;
        float space = CarryCapacity(u) - u.Cargo;
        float take = MathF.Max(0, MathF.Min(MathF.Min(space, load), Spare(here, want)));
        here.Stock[want] -= take;
        u.Cargo += take;
        if (space - take <= 1e-3f) return true;
        u.Timer = Spare(here, want) < 1 ? u.Timer + TickSeconds : 0;
        return u.Timer > DrySeconds && !route.WaitsUntilFull(want);
    }

    static float Unload(ref Unit u, Building hub, float amount, float max = 0)
    {
        float room = hub.Capacity - hub.Stock[u.CargoGood];
        if (max > 0) room = MathF.Min(room, max - hub.Stock[u.CargoGood]);
        float move = MathF.Max(0, MathF.Min(MathF.Min(u.Cargo, amount), room));
        hub.Stock[u.CargoGood] += move;
        u.Cargo -= move;
        if (u.Cargo <= 1e-3f) u.Cargo = 0;
        return move;
    }

    /// <summary>Moves a truck toward a hub over roads. Returns true once it is docked there.</summary>
    bool Drive(ref Unit u, int index, Building target, ConvoyRoute? route)
    {
        if (u.Mode == UnitMode.Docked && u.Dock == target.Id) return true;
        if (u.Mode == UnitMode.Moving) return false; // still making its way to the road
        if (u.Mode == UnitMode.Road && u.Path != null)
        {
            if (u.PathPos < u.Path.Length) return false;
            u.Path = null;
            var at = u.Pos;
            if (RoadAccess(target).Any(c => Vector2.Distance(Map.Center(c), at) < MapState.CellSize))
            {
                u.Mode = UnitMode.Docked;
                u.Dock = target.Id;
                u.Speed = 0;
                u.Pos = u.PrevPos = target.Center;
                return true;
            }
        }
        if ((u.Timer -= TickSeconds) > 0) return false;

        int[]? path;
        if (u.Mode == UnitMode.Docked) path = RoadPath(RoadAccess(_buildingById[u.Dock]), target);
        else
        {
            int road = Map.Nearest(Map.CellAt(u.Pos), 40, Drivable);
            // Off in a field: across to the road first, since a truck on a road ignores what is in the way.
            if (road >= 0 && Vector2.Distance(Map.Center(road), u.Pos) > 2 * MapState.CellSize)
            {
                u.Mode = UnitMode.Idle;
                Chase(ref u, Map.Center(road));
                u.Order = UnitOrder.None;
                return false;
            }
            path = road < 0 ? null : RoadPath(new[] { road }, target);
        }
        if (path == null)
        {
            if (route != null) route.Status = RouteStatus.NoRoad;
            u.Timer = RetrySeconds;
            return false;
        }
        if (u.Mode == UnitMode.Docked)
        {
            // Trucks leave one at a time, which strings the convoy out along the road, and each in its driving order.
            if (route != null && AheadAtDock(u, route)) return false;
            var heading = path.Length > 1 ? Vector2.Normalize(Map.Center(path[1]) - Map.Center(path[0])) : new Vector2(0, -1);
            var exit = Map.Center(path[0]) + RightOf(heading) * LaneOffset;
            if (TruckNear(exit, 19, index)) { u.Timer = 0.3f; return false; }
            u.Pos = u.PrevPos = exit;
            u.Heading = u.PrevHeading = HeadingOf(heading);
            u.Dock = 0;
        }
        u.Mode = UnitMode.Road;
        u.Path = path;
        u.PathPos = 0;
        u.Timer = 0;
        if (route is { Status: RouteStatus.NoRoad }) route.Status = RouteStatus.Ok;
        return false;
    }

    /// <summary>
    /// Whether a convoy's vehicle still waits because one ahead of it in driving order is still there: at the same dock on
    /// the same job, or, on the way back, still unloading at the far end or not yet arrived. The front one never waits,
    /// so the rest always get away in turn, and in the order of the line both ways. Without escorts there is no order to
    /// keep: plain trucks don't wait for each other here.
    /// </summary>
    bool AheadAtDock(in Unit u, ConvoyRoute route)
    {
        if (route.Company > 0 || u.Place < 0 || !route.Places.Exists(p => IsEscort(route, p.Type))) return false;
        int rank = DriveRank(route, u);
        if (rank == 0) return false;
        for (int i = 0; i < State.UnitCount; i++)
        {
            var a = State.Units[i];
            if (a.Route != route.Id || a.Convoy != u.Convoy || a.Place < 0 || DriveRank(route, a) >= rank) continue;
            if (a.Mode == UnitMode.Docked && a.Dock == u.Dock && a.Job == u.Job) return true;
            if (u.Job == TruckJob.ToOrigin && a.Job is TruckJob.Unloading or TruckJob.ToDestination) return true;
        }
        return false;
    }

    bool TruckNear(Vector2 p, float distance, int except)
    {
        for (int i = 0; i < State.UnitCount; i++)
            if (i != except && State.Units[i].Mode == UnitMode.Road && Vector2.DistanceSquared(State.Units[i].Pos, p) < distance * distance) return true;
        return false;
    }
}
