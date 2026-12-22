using System.Numerics;

namespace LogRts.Sim;

// Convoy routes between hubs. Trucks load together, leave together, and drive only on connected roads.
public sealed partial class BattleSim
{
    const float RetrySeconds = 3;

    public string? CreateRoute(int from, int to, int good, int trucks, int owner)
    {
        if (from == to) return "Pick two different places";
        if (FindBuilding(from) is not { } a || FindBuilding(to) is not { } b || a.Owner != owner || b.Owner != owner) return "No such building";
        if (Def(a).Hub == null || Def(b).Hub == null) return "Convoys run between headquarters, forward operating bases and entry points";
        if (Def(b).Id == "entry_point") return "Goods can't be sent back out of the region yet";
        if (good < 0 || good >= Data.Goods.Count) return "No such good";
        if (a.EntryPoint != null && a.Stock[good] < 1 && !Arrivals(a).Any(s => s.Good == good))
            return $"No {Data.Goods[good].Name.ToLowerInvariant()} arrives at this entry point";
        if (State.Routes.Any(r => r.From == from && r.To == to && r.Good == good)) return "That route already exists";
        State.Routes.Add(new ConvoyRoute { Id = State.NextId++, Owner = owner, From = from, To = to, Good = good, Trucks = Math.Max(0, trucks) });
        return null;
    }

    public void SetRouteTrucks(int id, int trucks, int owner)
    {
        if (State.Routes.Find(r => r.Id == id && r.Owner == owner) is { } route) route.Trucks = Math.Max(0, trucks);
    }

    /// <summary>Sets how much of its good the destination may hold before the line stops delivering. Zero is no limit.</summary>
    public void SetRouteMax(int id, float max, int owner)
    {
        if (State.Routes.Find(r => r.Id == id && r.Owner == owner && r.Company == 0) is { } route) route.Max = MathF.Max(0, MathF.Floor(max));
    }

    /// <summary>The goods home sends to an entry point, and how many a minute.</summary>
    public IEnumerable<(int Good, float PerMinute)> Arrivals(Building entry) =>
        _supply.Where(s => s.Entry == entry).Select(s => (s.Good, s.PerTick / TickSeconds * 60));

    /// <summary>The destination holds as much as the line was told to deliver.</summary>
    public bool AtMaximum(ConvoyRoute route) =>
        route is { Max: > 0, Company: 0 } && _buildingById.TryGetValue(route.To, out var to) && to.Stock[route.Good] >= route.Max;

    /// <summary>A loaded vehicle waits this far from the destination's center while it is at its maximum.</summary>
    bool HoldsOutside(in Unit u)
    {
        if (u.Job != TruckJob.ToDestination || u.Route == 0) return false;
        int id = u.Route;
        var route = State.Routes.Find(r => r.Id == id);
        if (route == null || !AtMaximum(route)) return false;
        var to = _buildingById[route.To];
        float reach = MathF.Max(to.W, to.H) * MapState.CellSize * 0.5f + HoldMargin;
        return Vector2.DistanceSquared(u.Pos, to.Center) < reach * reach;
    }

    const float HoldMargin = 22;

    public void DeleteRoute(int id, int owner)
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
        return goals.Count == 0 ? null : _search.Find(Map.Size, starts, goals, i => Drivable(i) ? 1 : -1, diagonals: true);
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
                else if (r.Design.Count > 0) DispatchDesigned(r);
                else DispatchConvoy(r);
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (OnHaul(u) && FullSide(u.Owner)) TickTruck(ref u, i);
        }
    }

    /// <summary>Adds idle trucks to a route, or releases extra ones once they are back in a hub.</summary>
    void StaffRoute(ConvoyRoute route)
    {
        if (route.Design.Count > 0) { StaffConvoys(route); return; }
        route.Short = false;
        // A company's line has no plain trucks: its tenders see to themselves until a convoy is designed.
        if (route.Company > 0) { route.Status = RouteStatus.NoTrucks; return; }
        int assigned = 0;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Route != route.Id) continue;
            if (assigned >= route.Trucks && (u.Mode == UnitMode.Docked || !Stats.Units[u.Type].IsTruck)) Release(ref u);
            else assigned++;
        }
        var from = _buildingById[route.From];
        // Its trucks gave up for want of anything to load: none are sent again until there is some.
        bool dry = route.Status == RouteStatus.OriginEmpty && Spare(from, route.Good) < 1;
        while (assigned < route.Trucks && !dry)
        {
            int best = -1;
            float bestD = float.MaxValue;
            for (int i = 0; i < State.UnitCount; i++)
            {
                ref var u = ref State.Units[i];
                if (!FreeFor(u, route)) continue;
                float d = Vector2.DistanceSquared(u.Pos, from.Center);
                if (d < bestD) { best = i; bestD = d; }
            }
            if (best < 0) break;
            State.Units[best].Route = route.Id;
            State.Units[best].Job = TruckJob.ToOrigin;
            State.Units[best].Timer = 0;
            assigned++;
        }
        if (assigned == 0 && !dry) route.Status = RouteStatus.NoTrucks;
        else if (route.Status == RouteStatus.NoTrucks) route.Status = RouteStatus.Ok;
    }

    /// <summary>Sends the waiting trucks off together, once the whole convoy is loaded or has waited long enough.</summary>
    void DispatchConvoy(ConvoyRoute route)
    {
        int total = 0, waiting = 0;
        float longest = 0;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Route != route.Id) continue;
            total++;
            if (u.Job != TruckJob.Waiting) continue;
            waiting++;
            longest = MathF.Max(longest, u.Timer);
        }
        if (waiting == 0 || (waiting < total && longest < Data.Rules.ConvoyMaxWaitSeconds)) return;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Route == route.Id && u.Job == TruckJob.Waiting) { u.Job = TruckJob.ToDestination; u.Timer = 0; }
        }
    }

    void TickTruck(ref Unit u, int index)
    {
        int routeId = u.Route;
        var route = routeId == 0 ? null : State.Routes.Find(r => r.Id == routeId);
        if (route is { Company: > 0 }) { TickCompanyConvoy(ref u, route); return; }
        float load = Data.Rules.TruckLoadPerSecond * TickSeconds;
        bool escort = false;
        if (route != null && u.Convoy != 0)
        {
            if (ReactToThreat(ref u, index, route)) return;
            escort = !CanHaul(u.Type, route.Good);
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
                var pos = u.Pos;
                int side = u.Owner;
                var nearest = _hubs.Where(h => h.Complete && h.Owner == side && h.EntryPoint == null).MinBy(h => Vector2.DistanceSquared(h.Center, pos));
                if (nearest == null || Drive(ref u, index, nearest, null)) u.Job = TruckJob.None;
                break;

            case TruckJob.ToOrigin:
                if (Drive(ref u, index, _buildingById[route!.From], route)) { u.Job = TruckJob.Loading; u.Timer = 0; }
                break;

            case TruckJob.Loading:
                if (escort) { u.Job = TruckJob.Waiting; u.Timer = 0; break; }
                var from = _buildingById[route!.From];
                if (u.Cargo > 0 && u.CargoGood != route.Good) { Unload(ref u, from, load); break; }
                u.CargoGood = route.Good;
                float space = CarryCapacity(u) - u.Cargo;
                float take = MathF.Min(MathF.Min(space, load), Spare(from, route.Good));
                from.Stock[route.Good] -= take;
                u.Cargo += take;
                u.Timer = take > 0 ? 0 : u.Timer + TickSeconds;
                if (space - take <= 1e-3f) { u.Job = TruckJob.Waiting; u.Timer = 0; route.Status = RouteStatus.Ok; }
                else if (u.Timer > 5)
                {
                    route.Status = RouteStatus.OriginEmpty;
                    // Part loads still go, but only after a fair wait for more goods.
                    if (u.Cargo >= 1 && u.Timer > Data.Rules.ConvoyMaxWaitSeconds) { u.Job = TruckJob.Waiting; u.Timer = 0; }
                    // Nothing at all to load: it stops waiting and goes back to a base, free for other work.
                    else if (u.Cargo < 1 && u.Timer > Data.Rules.ConvoyGiveUpSeconds && route.Design.Count == 0 && Stats.Units[u.Type].IsTruck)
                    {
                        Release(ref u);
                        u.Job = TruckJob.ToHub;
                    }
                }
                break;

            case TruckJob.Waiting:
                u.Timer += TickSeconds;
                break;

            case TruckJob.ToDestination:
                if (Drive(ref u, index, _buildingById[route!.To], route)) { u.Job = TruckJob.Unloading; u.Timer = 0; }
                else if (u.Mode == UnitMode.Road && HoldsOutside(u)) route.Status = RouteStatus.AtMaximum;
                else if (route.Status == RouteStatus.AtMaximum && !AtMaximum(route)) route.Status = RouteStatus.Ok;
                break;

            case TruckJob.Unloading:
                // Escorts wait for the loads to be off before starting back.
                if (escort)
                {
                    if (!CarriersStillDelivering(route!, u.Convoy)) u.Job = TruckJob.ToOrigin;
                    break;
                }
                float moved = Unload(ref u, _buildingById[route!.To], load, route.Max);
                route.Delivered += moved;
                u.Timer = moved > 0 ? 0 : u.Timer + TickSeconds;
                if (u.Cargo <= 0) { u.Job = TruckJob.ToOrigin; u.Timer = 0; route.Status = RouteStatus.Ok; }
                else if (u.Timer > 3) route.Status = AtMaximum(route) ? RouteStatus.AtMaximum : RouteStatus.DestinationFull;
                break;
        }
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
            // Trucks leave one at a time, which strings the convoy out along the road.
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

    bool TruckNear(Vector2 p, float distance, int except)
    {
        for (int i = 0; i < State.UnitCount; i++)
            if (i != except && State.Units[i].Mode == UnitMode.Road && Vector2.DistanceSquared(State.Units[i].Pos, p) < distance * distance) return true;
        return false;
    }
}
