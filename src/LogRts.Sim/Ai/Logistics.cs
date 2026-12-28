using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>
/// Roads and convoys (AI_OPPONENT.md, section 7): joins its depots and remote mines to the road, sets up a route for
/// whatever arrives at its entry points, keeps depots stocked, asks for the trucks that takes, and puts escorts on
/// routes that have been raided.
/// </summary>
public sealed class Logistics
{
    readonly CommanderState _state;
    readonly SideView _view;
    readonly Orders _orders;
    readonly CommanderLog _log;
    readonly Quartermaster _quartermaster;
    readonly DangerMap _danger;
    readonly Crossings _crossings;

    public Logistics(CommanderState state, SideView view, Orders orders, CommanderLog log, Quartermaster quartermaster, DangerMap danger, Crossings crossings)
    {
        _danger = danger;
        _crossings = crossings;
        _state = state;
        _view = view;
        _orders = orders;
        _log = log;
        _quartermaster = quartermaster;
    }

    AiRules.LogisticsRules Rules => _view.Rules.Logistics;
    string Good(int good) => _view.Data.Goods[good].Name.ToLowerInvariant();

    public void Think()
    {
        if (Headquarters() is not { } hq) return;
        WatchRoutes();
        SupplyRoutes(hq);
        RemoteRoutes();
        YieldToGroups();
        DepotRoutes(hq);
        Roads(hq);
        Bridges(hq);
        Escorts(hq);
        Upkeep();
        Strays();
    }

    Building? Headquarters() => _view.Bases.MaxBy(b => _view.StatsOf(b).HubRadius);
    Building? Own(int id) => _view.OwnBuildings.FirstOrDefault(b => b.Id == id);
    int Gate(Building b) => _view.Nearest(Math.Min(_view.MapSize - 1, b.Z + b.H) * _view.MapSize + b.X + b.W / 2, 6, _view.Crossable);

    // ---- What has happened to the routes ----

    RouteNote Note(int route)
    {
        if (_state.Routes.Find(n => n.Route == route) is { } note) return note;
        note = new RouteNote { Route = route };
        _state.Routes.Add(note);
        return note;
    }

    /// <summary>Keeps a route's trucks at home while its road isn't safe, and sends them out again after.</summary>
    public void Hold(ConvoyRoute route, bool held)
    {
        var note = Note(route.Id);
        if (held) note.HeldAt = _view.Tick;
        if (held == note.Paused || !held && _view.SecondsSince(note.HeldAt) < Rules.HoldSeconds) return;
        note.Paused = held;
        if (held) note.Trucks = route.Trucks;
        _orders.SetRouteTrucks(route.Id, held ? 0 : note.Trucks);
        _log.Write(held ? $"The {Good(route.Good)} trucks wait: the enemy is on their road" : $"The {Good(route.Good)} trucks go out again", Own(route.From)?.Center);
    }

    /// <summary>A vehicle that was on a route and is no more was lost; a route short of trucks is timed.</summary>
    void WatchRoutes()
    {
        var alive = _view.Own.Select(u => u.Id).ToHashSet();
        _state.Routes.RemoveAll(n => !_view.OwnRoutes.Any(r => r.Id == n.Route));
        foreach (var route in _view.OwnRoutes)
        {
            if (route.Company > 0) continue;
            var note = Note(route.Id);
            var now = _view.Own.Where(u => u.Route == route.Id).Select(u => u.Id).ToList();
            int lost = note.Vehicles.Count(id => !alive.Contains(id));
            if (lost > 0)
            {
                note.RaidedAt = _view.Tick;
                _log.Write($"Lost {lost} from the route for {Good(route.Good)}", Own(route.From)?.Center);
            }
            note.Vehicles = now;
            bool shortNow = route.Escorted ? route.Short : now.Count < route.Trucks;
            if (!shortNow) note.ShortSince = 0;
            else if (note.ShortSince == 0) note.ShortSince = Math.Max(1, _view.Tick);
        }
    }

    bool Raided(RouteNote note) => note.RaidedAt > 0 && _view.SecondsSince(note.RaidedAt) < Rules.RaidedSeconds;

    // ---- Routes ----

    /// <summary>One route for each good that arrives from home, the scarcest first.</summary>
    void SupplyRoutes(Building hq)
    {
        bool adjust = _view.SecondsSince(_state.RoutesAdjustedAt) >= Rules.AdjustSeconds;
        if (adjust) _state.RoutesAdjustedAt = _view.Tick;
        foreach (var line in _view.Supply.OrderBy(l => hq.Stock[l.Good]).ThenBy(l => l.Good))
        {
            var route = _view.OwnRoutes.FirstOrDefault(r => r.From == line.Entry.Id && r.Good == line.Good);
            if (route == null)
            {
                if (_view.RoadConnected(line.Entry, hq) && _orders.CreateRoute(line.Entry.Id, hq.Id, line.Good, Rules.TrucksPerRoute) == null)
                    _log.Write($"Route for {Good(line.Good)} from home", line.Entry.Center);
                continue;
            }
            if (!adjust || route.Escorted || Note(route.Id).Paused) continue;
            // A truck with nothing to fetch, or nowhere to put it, is wanted elsewhere.
            if (route.Status is RouteStatus.DestinationFull or RouteStatus.OriginEmpty && route.Trucks > 1) _orders.SetRouteTrucks(route.Id, route.Trucks - 1);
            else if (GroupsWaitFor(Hauler(route))) continue;
            else if (line.Entry.Stock[line.Good] > Rules.PileUp && route.Status != RouteStatus.DestinationFull && route.Trucks < Rules.MostTrucksPerRoute)
                _orders.SetRouteTrucks(route.Id, route.Trucks + 1);
            else if (route.Trucks < Rules.TrucksPerRoute && line.Entry.Stock[line.Good] > Rules.PileUp / 2) _orders.SetRouteTrucks(route.Id, route.Trucks + 1);
        }
    }

    /// <summary>A remote mine or well has its route set up by itself, with one truck: more if ore piles up there, fewer
    /// again once there is nowhere to put it.</summary>
    void RemoteRoutes()
    {
        if (_view.SecondsSince(_state.RoutesAdjustedAt) != 0) return;
        foreach (var route in _view.OwnRoutes.ToList())
        {
            if (!route.Auto || Note(route.Id).Paused || Own(route.From) is not { } site) continue;
            if (route.Status is RouteStatus.DestinationFull or RouteStatus.OriginEmpty && route.Trucks > 1) _orders.SetRouteTrucks(route.Id, route.Trucks - 1);
            else if (site.Stock[route.Good] >= Rules.RemotePileUp && route.Trucks < Rules.MostTrucksPerRoute && !GroupsWaitFor(Hauler(route)))
                _orders.SetRouteTrucks(route.Id, route.Trucks + 1);
        }
    }

    /// <summary>The kind of vehicle that hauls a route's good.</summary>
    int Hauler(ConvoyRoute route) => _view.Data.Unit(_view.Data.Goods[route.Good].Carrier != null ? "fuel_tanker" : "cargo_truck");

    /// <summary>Whether a group has asked for one of these and is still waiting.</summary>
    bool GroupsWaitFor(int type) => _state.Wants.Exists(w => w.Kind == WantKind.Unit && w.Type == type && w.Reason.StartsWith("for group"));

    /// <summary>
    /// A route takes any idle hauler of its kind at a base, and does so sooner than the groups take on the vehicles
    /// made for them. So while a group waits for one, routes that are short of their number are held to what they have.
    /// </summary>
    void YieldToGroups()
    {
        foreach (var route in _view.OwnRoutes.ToList())
        {
            if (route.Company > 0 || route.Escorted || route.Good < 0 || Note(route.Id).Paused || !GroupsWaitFor(Hauler(route))) continue;
            int there = _view.Own.Count(u => u.Route == route.Id);
            if (route.Trucks > there) _orders.SetRouteTrucks(route.Id, there);
        }
    }

    /// <summary>Fuel and ammunition out to the depots, and building materials to one that has buildings of its own,
    /// once the headquarters has some to spare. What collects in a depot comes back.</summary>
    void DepotRoutes(Building hq)
    {
        // Nothing goes out while the headquarters is itself running short of it; more to a depot an assault waits for,
        // and meanwhile nothing to the others, whose trucks it needs.
        bool awaited = _view.Bases.Any(b => b != hq && Awaited(b));
        foreach (var route in _view.OwnRoutes.ToList())
        {
            if (route.Company > 0 || route.Escorted || route.From != hq.Id || Note(route.Id).Paused) continue;
            bool stocking = Own(route.To) is { } to && Awaited(to);
            int trucks = hq.Stock[route.Good] < Rules.DepotKeep ? 0 : stocking ? Rules.ForwardTrucks : awaited ? 0 : 1;
            if (route.Trucks != trucks) _orders.SetRouteTrucks(route.Id, trucks);
        }
        foreach (var depot in _view.Bases.Where(b => b != hq).ToList())
        {
            if (!_view.RoadConnected(hq, depot)) continue;
            // What is to be built there is paid for from there.
            bool built = _view.OwnBuildings.Any(b => b != depot && b.Hub == depot)
                || _state.Wants.Exists(w => w.Kind == WantKind.Building && w.Near is { } near && _view.BaseCovering(near) == depot);
            foreach (string id in built ? Rules.DepotGoods.Concat(Rules.BuildGoods) : Rules.DepotGoods)
            {
                int good = _view.Data.Good(id);
                if (hq.Stock[good] < Rules.DepotKeep || _view.OwnRoutes.Any(r => r.To == depot.Id && r.Good == good)) continue;
                if (_orders.CreateRoute(hq.Id, depot.Id, good, 1) == null) _log.Write($"Route to stock a forward operating base with {Good(good)}", depot.Center);
                return;
            }
            // Ore and the like that remote mines leave here is wanted at the headquarters.
            for (int good = 0; good < depot.Stock.Length; good++)
            {
                string id = _view.Data.Goods[good].Id;
                if (depot.Stock[good] < Rules.DepotSurplus || Rules.DepotGoods.Contains(id) || Rules.BuildGoods.Contains(id)
                    || _view.OwnRoutes.Any(r => r.From == depot.Id && r.Good == good)) continue;
                if (_orders.CreateRoute(depot.Id, hq.Id, good, 1) == null) _log.Write($"Route to bring {Good(good)} home from a forward operating base", depot.Center);
                return;
            }
        }
    }

    /// <summary>A depot an assault is getting ready to fill up at: the one it draws on, or the one it waits for
    /// before it moves up.</summary>
    bool Awaited(Building depot)
    {
        float near = _view.StatsOf(depot).HubRadius * 2;
        return _view.Data.Buildings[depot.Type].Hub != null && _state.Operations.Exists(o => o.Kind == OperationKind.Assault && o.Phase == OperationPhase.Gather
            && (o.Base == depot.Id || o.DepotSite is { } site && Vector2.Distance(site, depot.Center) <= near));
    }

    // ---- Roads and bridges ----

    /// <summary>One road at a time: to whatever of its own has none, if the steel is there. A depot an assault waits
    /// for comes first.</summary>
    void Roads(Building hq)
    {
        foreach (var work in _view.RoadBridges.ToList())
        {
            var at = _view.Center(work.Line[work.Line.Count / 2]);
            if (_danger.At(at) < _view.Rules.Crossings.EngineersAvoid) continue;
            _orders.CancelBridge(work.Id);
            _log.Write("Calls off a bridge: engineers were lost there", at);
        }
        if (_view.RoadsPlanned > 0) return;
        int from = _view.Nearest(Gate(hq), 16, _view.Road);
        if (from < 0) return;
        foreach (var b in _view.OwnBuildings.OrderBy(b => !Awaited(b)))
        {
            bool depot = b != hq && b.EntryPoint == null && _view.Data.Buildings[b.Type].Hub != null;
            bool remote = b.Hub == null && _view.Data.Buildings[b.Type].Recipe != null && _view.BaseCovering(b.Center) == null;
            if (!depot && !remote || _view.RoadConnected(b, hq)) continue;
            // The nearest open cell beside it, from where the road comes.
            int beside = -1;
            float best = float.MaxValue;
            for (int z = b.Z - 1; z <= b.Z + b.H; z++)
                for (int x = b.X - 1; x <= b.X + b.W; x++)
                {
                    bool edge = (x == b.X - 1 || x == b.X + b.W) != (z == b.Z - 1 || z == b.Z + b.H);
                    if (!edge || x < 0 || z < 0 || x >= _view.MapSize || z >= _view.MapSize || !_view.Crossable(z * _view.MapSize + x)) continue;
                    float d = Vector2.DistanceSquared(_view.Center(z * _view.MapSize + x), _view.Center(from));
                    if (d < best) { best = d; beside = z * _view.MapSize + x; }
                }
            if (beside < 0 || _view.PlanRoad(from, beside) is not { } path) continue;
            // Where engineers were lost at the water, the next aren't sent after them.
            if (path.Any(c => _view.GroundAt(c) == Ground.Water && !_view.Road(c) && !_crossings.Safe(_view.Center(c))))
            {
                _log.Again($"The road to the {_view.Data.Buildings[b.Type].Name.ToLowerInvariant()} waits: its crossing is too dangerous for engineers", b.Center);
                continue;
            }
            var cost = _view.RoadCost(path);
            if (cost.Where((need, g) => need > _quartermaster.Unreserved(hq, g)).Any())
            {
                _log.Again($"The road to the {_view.Data.Buildings[b.Type].Name.ToLowerInvariant()} waits for steel", b.Center);
                continue;
            }
            if (_orders.BuildRoad(from, beside) == null) _log.Write($"Road to the {_view.Data.Buildings[b.Type].Name.ToLowerInvariant()}", b.Center);
            return;
        }
    }

    /// <summary>A route cut by a fallen bridge gets an engineer sent to it, if the steel is there.</summary>
    void Bridges(Building hq)
    {
        if (!_view.OwnRoutes.Any(r => r.Status == RouteStatus.NoRoad)) return;
        int steel = _view.Data.Good("steel");
        foreach (var (id, center) in _view.FallenBridges.OrderBy(b => Vector2.DistanceSquared(b.Center, _view.Home)).ToList())
        {
            if (!_crossings.Safe(center)) continue;
            if (_view.RepairCost(id) > _quartermaster.Unreserved(hq, steel)) continue;
            var free = _view.Own.Where(u => _view.Data.Units[u.Type].Role == "engineer" && u.BuildJob == 0 && u.Company == 0 && u.RepairAt == 0)
                .OrderBy(u => Vector2.DistanceSquared(u.Pos, center)).Select(u => u.Id).Take(1).ToList();
            if (free.Count == 0) return;
            if (_orders.AssignBuild(free, id) == null) _log.Write("Sends an engineer to mend a bridge", center);
            return;
        }
    }

    // ---- Escorts ----

    bool IdleAtBase(in Unit u) => u.Company == 0 && u.Route == 0 && !_state.ScoutIds.Contains(u.Id) && u.Mode != UnitMode.Moving
        && u.Order == UnitOrder.None && _view.BaseCovering(u.Pos) != null;

    int? EscortType()
    {
        foreach (string id in new[] { "recon_vehicle", "main_battle_tank" })
            if (_view.Data.Units.FindIndex(u => u.Id == id) is >= 0 and var type) return type;
        return null;
    }

    /// <summary>Whether its road goes through a place where the side has been hurt lately.</summary>
    bool Dangerous(ConvoyRoute route) => _view.RouteCells(route) is { } cells && cells.Any(c => _danger.At(_view.Center(c)) >= _view.Rules.Danger.Escort);

    /// <summary>A raided route, or one whose road is dangerous, goes over to convoys with an escort, and back to plain
    /// trucks once it has been quiet.</summary>
    void Escorts(Building hq)
    {
        int wanted = 0;
        if (EscortType() is not { } escort) return;
        int truck = _view.Data.Unit("cargo_truck");
        foreach (var route in _view.OwnRoutes.ToList())
        {
            if (route.Company > 0 || route.Auto) continue;
            var note = Note(route.Id);
            bool raided = Raided(note) || Dangerous(route);
            if (route.Escorted)
            {
                if (!raided)
                {
                    _orders.SetDesign(route.Id, escort, 0);
                    _orders.SetRouteTrucks(route.Id, Math.Min(route.Trucks, Rules.TrucksPerRoute));
                    _log.Write($"The route for {Good(route.Good)} has been quiet: plain trucks again");
                }
                else
                {
                    if (route.Convoys.Count == 0 && _view.ConvoyShortfall(route) == null) _orders.AddConvoy(route.Id);
                    if (route.Convoys.Count == 0 || route.Short) wanted += Rules.Escorts;
                }
                continue;
            }
            if (!raided || _view.Data.Goods[route.Good].Carrier != null) continue;
            wanted += Rules.Escorts;
            if (_view.Own.Count(u => _view.KindOf(u) == escort && IdleAtBase(u)) < Rules.Escorts) continue;
            // A convoy only as big as can be filled: one waiting for trucks that don't exist would carry nothing.
            int trucks = Math.Min(Rules.ConvoyTrucks, _view.Own.Count(u => _view.KindOf(u) == truck && (u.Route == route.Id || IdleAtBase(u))));
            if (trucks == 0 || _orders.SetDesign(route.Id, truck, trucks) != null) continue;
            _orders.SetDesign(route.Id, escort, Rules.Escorts);
            _log.Write($"Escorts for the route for {Good(route.Good)}: {(Raided(note) ? "it was raided" : "its road is dangerous")}", Own(route.From)?.Center);
        }
        _state.EscortsWanted = wanted;
        if (wanted > _view.Own.Count(u => _view.KindOf(u) == escort && u.Company == 0 && !_state.ScoutIds.Contains(u.Id)) && wanted > 0)
            _quartermaster.Ask(new Want { Kind = WantKind.Unit, Type = escort, Count = Have(escort) + 1, Reason = "to escort a raided route" });
    }

    // ---- Vehicles to keep it going ----

    int Have(int type) => _view.Own.Count(u => _view.KindOf(u) == type) + _view.OwnBuildings.Sum(b => b.Queue.Count(t => _view.Data.BaseOf(t) == type));

    void Keep(string unit, int count, string why)
    {
        int type = _view.Data.Unit(unit);
        if (Have(type) < count) _quartermaster.Ask(new Want { Kind = WantKind.Unit, Type = type, Count = Have(type) + 1, Reason = why });
    }

    /// <summary>A hauler that a route let go of out in the open waits there, where no route can take it on again:
    /// it drives back to the nearest base.</summary>
    void Strays()
    {
        foreach (var u in _view.Own)
        {
            if (u.Company != 0 || u.Route != 0 || u.Mode != UnitMode.Idle || u.Resupplying || _view.Data.Units[u.Type].Haul <= 0) continue;
            if (_view.BaseCovering(u.Pos) != null || _view.BaseNear(u.Pos) is not { } hub) continue;
            _orders.Move(new List<int> { u.Id }, hub.Center);
            return; // one a turn: each is a group order
        }
    }

    void Upkeep()
    {
        bool depot = _view.Bases.Count(b => _view.Data.Buildings[b.Type].Hub != null) > 1;
        Keep("engineering_vehicle", depot ? Rules.EngineersWithDepot : Rules.Engineers, "it takes engineers to build");
        foreach (var route in _view.OwnRoutes)
        {
            if (route.Company > 0 || Note(route.Id) is not { ShortSince: > 0 } note || _view.SecondsSince(note.ShortSince) < Rules.ShortSeconds) continue;
            // More haulers don't help a route with nothing to load, or nowhere to put it.
            if (route.Status is RouteStatus.OriginEmpty or RouteStatus.DestinationFull) continue;
            bool tanker = _view.Data.Goods[route.Good].Carrier != null;
            string unit = tanker ? "fuel_tanker" : "cargo_truck";
            int type = _view.Data.Unit(unit);
            if (_view.OwnBuildings.Any(b => b.Queue.Contains(type))) continue;
            // Those that belong to groups haul nothing.
            if (Have(type) - _view.Own.Count(u => _view.KindOf(u) == type && u.Company != 0) >= (tanker ? Rules.MostTankers : Rules.MostTrucks)) continue;
            _quartermaster.Ask(new Want { Kind = WantKind.Unit, Type = type, Count = Have(type) + 1, Reason = $"the route for {Good(route.Good)} is short" });
            // One at a time: give it a while to get to work before asking again.
            note.ShortSince = _view.Tick;
        }
        if (_state.OpeningDoneAt == 0) return;
        Keep("fuel_tanker", Rules.Tankers, "to fuel the army in the field");
        Keep("supply_truck", Rules.SupplyTrucks, "to rearm the army in the field");
    }
}

/// <summary>What Logistics remembers about one of its routes.</summary>
public sealed class RouteNote
{
    public int Route { get; set; }
    /// <summary>The vehicles on it at the last look: one that has gone since was lost.</summary>
    public List<int> Vehicles { get; set; } = new();
    public long RaidedAt { get; set; }
    public long ShortSince { get; set; }
    /// <summary>Held back while there is an enemy on its road, and how many trucks it had.</summary>
    public bool Paused { get; set; }
    public long HeldAt { get; set; }
    public int Trucks { get; set; }
}
