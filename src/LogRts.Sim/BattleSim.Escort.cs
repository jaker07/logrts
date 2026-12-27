using System.Numerics;

namespace LogRts.Sim;

// What a line's convoys are made of: the vehicles that carry the loads, armed escorts, and at most one support vehicle.
// With escorts or support a convoy travels whole: losses are replaced from vehicles standing free at a base, and one that
// can't be made whole again doesn't set out. Attacked, the escorts turn on the attacker while the others get out of the way.
public sealed partial class BattleSim
{
    public const int ConvoyLimit = 7;
    const int ThreatTicks = 5;
    /// <summary>How far from where a convoy was attacked its escorts will follow the fight.</summary>
    const float PursuitLimit = 300;
    /// <summary>How long without an attacker close before a convoy carries on.</summary>
    const float ThreatOverSeconds = 5;

    /// <summary>Whether a vehicle type can carry a good: a cargo truck anything solid, tankers and the like their own.</summary>
    public bool CanHaul(int type, int good) =>
        IsTruck(type) ? Data.Goods[good].Carrier == null : Data.Units[type].Hauls.Contains(Data.Goods[good].Id);

    public bool IsEscort(ConvoyRoute route, int type) => !Carries(route, type) && Data.Units[type].Weapon != null;

    /// <summary>A tanker or the like that comes along to look after an ordinary line's convoy, rather than to carry.</summary>
    public bool IsSupportPlace(Place place) => !place.Hauls && IsTender(place.Type);

    /// <summary>
    /// The places of a line's convoy in the order they drive, front first: the first escort leads and the last one
    /// brings up the rear, and any others are spaced evenly through the carriers. Support vehicles count as carriers.
    /// Used both ways, so the front is the front in the direction of travel.
    /// </summary>
    public List<int> DrivingOrder(ConvoyRoute route)
    {
        var escorts = Enumerable.Range(0, route.Places.Count).Where(i => IsEscort(route, route.Places[i].Type)).ToList();
        var carriers = Enumerable.Range(0, route.Places.Count).Where(i => !escorts.Contains(i)).ToList();
        if (escorts.Count == 0) return carriers;
        var middle = escorts.Skip(1).Take(Math.Max(0, escorts.Count - 2)).ToList();
        var order = new List<int> { escorts[0] };
        for (int j = 0; j <= carriers.Count; j++)
        {
            for (int k = 0; k < middle.Count; k++)
                if ((k + 1) * carriers.Count / (middle.Count + 1) == j) order.Add(middle[k]);
            if (j < carriers.Count) order.Add(carriers[j]);
        }
        if (escorts.Count > 1) order.Add(escorts[^1]);
        return order;
    }

    /// <summary>Where a vehicle drives in its line's convoy: 0 for the front, counting back. 0 for one with no place.</summary>
    public int DriveRank(ConvoyRoute route, in Unit u) => u.Place < 0 ? 0 : Math.Max(0, DrivingOrder(route).IndexOf(u.Place));

    /// <summary>The types a line's convoys can be made of: carriers first.</summary>
    public List<int> ConvoyTypes(ConvoyRoute route) =>
        Enumerable.Range(0, Data.Units.Count).Where(t => Carries(route, t) || IsEscort(route, t))
            .OrderByDescending(t => Carries(route, t)).ToList();

    ConvoyRoute? FindRoute(int id, int owner) => State.Routes.Find(r => r.Id == id && r.Owner == owner);

    /// <summary>Sets how many of a type each convoy has. More carriers take what the last of their type does, or the good the line is for.</summary>
    public string? SetDesign(int routeId, int type, int count, int owner)
    {
        if (FindRoute(routeId, owner) is not { } route) return "No such supply line";
        if (!Carries(route, type) && !IsEscort(route, type)) return $"{Data.Units[type].Name} can't serve in this convoy";
        bool Counts(Place p) => p.Type == type && (route.Company > 0 || !IsSupportPlace(p));
        var same = route.Places.Where(Counts).ToList();
        var places = route.Places.Where(p => !Counts(p)).Concat(same.Take(Math.Max(0, count))).ToList();
        bool comesBack = places.Exists(p => p.Back == route.Good); // then a new carrier brings it back too, never both ways
        for (int i = same.Count; i < count; i++)
        {
            var like = same.Count > 0 ? same[^1] : null;
            bool hauls = route.Company == 0 && Carries(route, type);
            places.Add(new Place { Type = type, Out = like?.Out ?? (hauls && !comesBack ? route.Good : -1), Back = like?.Back ?? (hauls && comesBack ? route.Good : -1) });
        }
        return SetPlaces(route, places);
    }

    /// <summary>Gives a line's convoys a support vehicle, or with -1 takes it away. One a convoy, among its seven.</summary>
    public string? SetSupport(int routeId, int type, int owner)
    {
        if (FindRoute(routeId, owner) is not { Company: 0 } route) return "No such supply line";
        if (type >= 0 && (type >= Data.Units.Count || !IsTender(type))) return "That isn't a support vehicle";
        var places = route.Places.Where(p => !IsSupportPlace(p)).ToList();
        if (type >= 0) places.Add(new Place { Type = type });
        return SetPlaces(route, places);
    }

    /// <summary>Takes one particular vehicle's place out of a line's convoys, from 0.</summary>
    public string? RemovePlace(int routeId, int place, int owner)
    {
        if (FindRoute(routeId, owner) is not { } route || place < 0 || place >= route.Places.Count) return "No such supply line";
        return SetPlaces(route, route.Places.Where((_, i) => i != place).ToList());
    }

    string? SetPlaces(ConvoyRoute route, List<Place> places)
    {
        if (places.Count > ConvoyLimit && places.Count > route.Places.Count) return $"A convoy has at most {ConvoyLimit} vehicles";
        if (places.Count > 0 && !places.Exists(p => route.Company > 0 ? Carries(route, p.Type) : p.Hauls)) return route.Company > 0 ? "A convoy needs a fuel tanker or a supply truck"
            : $"A convoy needs a vehicle that can carry {Data.Goods[route.Good].Name.ToLowerInvariant()}";
        Reseat(route, places);
        if (places.Count == 0 && route.Company > 0) route.Convoys.Clear();
        StaffRoute(route);
        return null;
    }

    /// <summary>Changes the places of a line's convoys and finds each vehicle its new one. Of those there is none for,
    /// the ones out on a trip finish it first, so that no load ends up in the wrong place.</summary>
    void Reseat(ConvoyRoute route, IEnumerable<Place> places)
    {
        var old = route.Places;
        route.Places = places.OrderByDescending(p => p.Hauls || route.Company > 0 && Carries(route, p.Type)).ToList();
        float pace = Pace(route);
        foreach (var convoy in route.Convoys)
        {
            var members = ConvoyMembers(route, convoy).ConvertAll(UnitIndex);
            var taken = new HashSet<int>();
            // The very place it had if that is still there, otherwise one for its type.
            var seats = members.ToDictionary(i => i, i => route.Places.IndexOf(old[State.Units[i].Place]));
            foreach (int seat in seats.Values) if (seat >= 0) taken.Add(seat);
            foreach (int i in members)
            {
                ref var u = ref State.Units[i];
                int type = u.Type, seat = seats[i];
                if (seat < 0) seat = route.Places.FindIndex(p => Data.Suits(type, p.Type) && !taken.Contains(route.Places.IndexOf(p)));
                if (seat >= 0) { taken.Add(seat); u.Place = seat; u.Pace = pace; }
                else if (route.Company == 0 && u.Mode != UnitMode.Docked && (IsTruck(type) || u.Cargo > 0)) { u.Place = -1; u.Retreating = false; }
                else Release(ref u);
            }
        }
    }

    /// <summary>A convoy keeps to the speed of its slowest vehicle.</summary>
    float Pace(ConvoyRoute route) => route.Places.Count == 0 ? 0 : route.Places.Min(p => StatsFor(route.Owner).Units[p.Type].Speed);

    /// <summary>
    /// Ready to join a convoy. For a company's line, any of the company's vehicles not already on it; for any other,
    /// one standing idle at a base and in no company.
    /// </summary>
    bool Available(in Unit u, ConvoyRoute route, int load)
    {
        if (u.Owner != route.Owner || u.Route != 0 || u.BuildJob != 0 || u.RepairAt != 0) return false;
        if (route.Company > 0) return u.Company == route.Company && u.Order == UnitOrder.None;
        return u.Job == TruckJob.None && u.Company == 0 && !u.Resupplying && !u.Serving && (u.Cargo <= 0 || u.CargoGood == load)
            && (u.Mode == UnitMode.Docked || u.Mode == UnitMode.Idle && u.Order == UnitOrder.None && u.Target == 0 && HubCovering(u.Pos, u.Owner) != null);
    }

    public int FreeCount(ConvoyRoute route, int type)
    {
        int n = 0, load = route.Places.Find(p => p.Type == type)?.Out ?? route.Good;
        for (int i = 0; i < State.UnitCount; i++)
            if (Data.Suits(State.Units[i].Type, type) && Available(State.Units[i], route, load)) n++;
        return n;
    }

    /// <summary>What stands in the way of putting another whole convoy on a line, or null.</summary>
    public string? ConvoyShortfall(ConvoyRoute route)
    {
        if (route.Design.Count == 0) return "Design the convoy first";
        var lacking = route.Design.GroupBy(t => t).Select(g => (Type: g.Key, Missing: g.Count() - FreeCount(route, g.Key)))
            .Where(x => x.Missing > 0).Select(x => $"{x.Missing} more {Data.Units[x.Type].Name.ToLowerInvariant()}").ToList();
        return lacking.Count == 0 ? null : "Needs " + string.Join(", ", lacking) + (route.Company > 0 ? " in the company" : " free at a base");
    }

    public string? AddConvoy(int routeId, int owner)
    {
        if (FindRoute(routeId, owner) is not { } route) return "No such supply line";
        if (ConvoyShortfall(route) is { } lack) return lack;
        route.Convoys.Add(new Convoy { Id = State.NextId++ });
        StaffRoute(route);
        return null;
    }

    /// <summary>Takes a convoy off a line, an incomplete one for choice.</summary>
    public void RemoveConvoy(int routeId, int owner)
    {
        if (FindRoute(routeId, owner) is not { } route || route.Convoys.Count == 0) return;
        var gone = route.Convoys.AsEnumerable().Reverse().OrderBy(c => IsFull(route, c)).First();
        route.Convoys.Remove(gone);
        for (int i = 0; i < State.UnitCount; i++)
            if (State.Units[i].Route == route.Id && State.Units[i].Convoy == gone.Id) Release(ref State.Units[i]);
        StaffRoute(route);
    }

    /// <summary>The vehicles in a convoy's places.</summary>
    public List<int> ConvoyMembers(ConvoyRoute route, Convoy convoy)
    {
        var ids = new List<int>();
        for (int i = 0; i < State.UnitCount; i++)
            if (State.Units[i].Route == route.Id && State.Units[i].Convoy == convoy.Id && State.Units[i].Place >= 0) ids.Add(State.Units[i].Id);
        return ids;
    }

    bool IsFull(ConvoyRoute route, Convoy convoy) => ConvoyMembers(route, convoy).Count >= route.Places.Count;

    public int FullConvoys(ConvoyRoute route) => route.Convoys.Count(c => IsFull(route, c));

    /// <summary>Fills every convoy's empty places with whatever is free, and raises the alarm if one that can't go incomplete keeps some.</summary>
    void StaffRoute(ConvoyRoute route)
    {
        var from = _buildingById[route.From];
        float pace = Pace(route);
        // Vehicles taken out of the company leave its line with it.
        if (route.Company > 0)
            for (int i = 0; i < State.UnitCount; i++)
                if (State.Units[i].Route == route.Id && State.Units[i].Company != route.Company) Release(ref State.Units[i]);
        bool whole = route.Company > 0 || route.Escorted, shortNow = false;
        // Its trucks gave up for want of anything to load: none are sent again until there is some.
        bool dry = !whole && route.Status == RouteStatus.OriginEmpty && !HasLoads(route);
        int assigned = 0;
        foreach (var convoy in route.Convoys)
        {
            var members = ConvoyMembers(route, convoy);
            assigned += members.Count;
            if (members.Count == route.Places.Count || dry) continue;
            var seated = members.Select(id => State.Units[UnitIndex(id)].Place).ToHashSet();
            for (int k = 0; k < route.Places.Count; k++)
            {
                if (seated.Contains(k)) continue;
                var place = route.Places[k];
                int best = -1;
                float bestD = float.MaxValue;
                for (int i = 0; i < State.UnitCount; i++)
                {
                    ref var u = ref State.Units[i];
                    if (!Data.Suits(u.Type, place.Type) || !Available(u, route, place.Out)) continue;
                    float d = Vector2.DistanceSquared(u.Pos, from.Center);
                    if (d < bestD) { best = i; bestD = d; }
                }
                if (best < 0) { shortNow = whole; continue; }
                ref var joining = ref State.Units[best];
                joining.Route = route.Id;
                joining.Convoy = convoy.Id;
                joining.Place = k;
                joining.Job = TruckJob.ToOrigin;
                joining.Timer = 0;
                joining.Pace = pace;
                joining.March = 0;
                joining.Resupplying = false;
                EndTrip(ref joining);
                EndJoining(ref joining);
                joining.RepairOrder = 0;
                joining.Mode = joining.Mode == UnitMode.Docked ? joining.Mode : UnitMode.Idle;
                joining.Arrayed = false;
                assigned++;
            }
        }
        if (shortNow && !route.Short) Events.Add(new BattleEvent(BattleEventKind.ConvoyShort, route.Company > 0 ? -route.Company : route.Good, route.Owner, from.Center));
        route.Short = shortNow;
        if (assigned == 0 && !dry) route.Status = RouteStatus.NoTrucks;
        else if (route.Status == RouteStatus.NoTrucks) route.Status = RouteStatus.Ok;
    }

    /// <summary>A support vehicle on an ordinary line: it fills up while it is inside a base, and looks after its convoy on the way.</summary>
    void Support(ref Unit u, ConvoyRoute route)
    {
        if (Data.Units[u.Type].Tender is not { } t) return;
        int good = TenderGood(t);
        u.Serving = false;
        if (t.RepairsTo > 0) FieldRepair(ref u, t);
        var dock = u.Mode == UnitMode.Docked ? _buildingById[u.Dock] : null;
        // Where they wait, at a mine for one, those of its convoy that the place itself has nothing for.
        if (t.RepairsTo <= 0 && u.Store > 0 && (dock == null || Holds(dock, good) <= 0)) Serve(ref u, t, good);
        if (dock == null) return;
        if (!Stores(dock)) return;
        LoadTender(ref u, t, dock, good);
        if (t.Good2 != null) LoadSecond(ref u, t, dock, Data.Good(t.Good2));
    }

    /// <summary>
    /// A convoy's repair vehicle that is out of something the end of the line it stands at can't give it. It leaves from
    /// there for the closest base with both its goods, fills up, and joins its convoy again at the start of the line.
    /// Meanwhile it keeps its place and the convoy runs without it. True while it is away.
    /// </summary>
    bool FillsUpElsewhere(ref Unit u, int index, ConvoyRoute route)
    {
        if (Data.Units[u.Type].Tender is not { RepairsTo: > 0, Good2: { } second } t) return false;
        int good = TenderGood(t), other = Data.Good(second);
        if (!u.Resupplying)
        {
            if (u.Mode != UnitMode.Docked || !TenderEmpty(u) || ConvoyThreatened(route.Id, u.Convoy)) return false;
            var dock = _buildingById[u.Dock];
            bool Gives(int g) => Stores(dock) && Spare(dock, g) > 0.5f;
            if ((u.Store >= 1 || Gives(good)) && (u.Store2 >= 1 || Gives(other)) || SupplyPoint(u, t) == null) return false;
            u.Resupplying = true;
            u.Serving = false;
            u.Patient = 0;
            u.Pace = 0;
            u.Job = TruckJob.ToHub;
            StepOutside(ref u, dock);
        }
        bool check = u.Mode == UnitMode.Idle || (State.Tick + u.Id) % RetryDriveTicks == 0;
        if (u.Job == TruckJob.ToHub)
        {
            if (SupplySource(u, good) is { } a) LoadTender(ref u, t, a, good);
            if (SupplySource(u, other) is { } b) LoadSecond(ref u, t, b, other);
            bool full = u.Store >= t.Capacity - 0.01f && u.Store2 >= t.Capacity2 - 0.01f;
            if (!full && SupplyPoint(u, t) is { } hub)
            {
                float near = StatsOf(hub).HubRadius * 0.6f;
                if (Vector2.DistanceSquared(u.Pos, hub.Center) <= near * near) u.Mode = UnitMode.Idle;
                else if (check) Chase(ref u, hub.Center);
                return true;
            }
            // Full, or as full as anywhere can make it.
            u.Job = TruckJob.ToOrigin;
            u.Timer = 0;
            check = true;
        }
        // Across country to the door, as it came: a base it filled up at may have no road to the line.
        var from = _buildingById[route.From];
        if (u.Mode is UnitMode.Idle or UnitMode.Moving)
        {
            if (!check) return true;
            var access = RoadAccess(from);
            if (access.Count > 0 && Vector2.Distance(Map.Center(access[0]), u.Pos) > 3 * MapState.CellSize)
            {
                Chase(ref u, Map.Center(access[0]));
                return true;
            }
        }
        if (!Drive(ref u, index, from, route)) return true;
        u.Resupplying = false;
        u.Pace = Pace(route);
        u.Job = TruckJob.Loading;
        u.Timer = 0;
        return false;
    }

    /// <summary>Whether the player's vehicle at a spot belongs to a convoy.</summary>
    public bool InConvoyAt(Vector2 pos)
    {
        for (int i = 0; i < State.UnitCount; i++)
            if (State.Units[i].Convoy != 0 && State.Units[i].Pos == pos) return true;
        return false;
    }

    bool ConvoyThreatened(int routeId, int convoy) => State.Routes.Find(r => r.Id == routeId)?.Convoys.Find(c => c.Id == convoy)?.Threatened == true;

    /// <summary>Looks for attackers: any enemy close enough to shoot at one of a convoy's vehicles.</summary>
    void TickThreats()
    {
        if (State.Tick % ThreatTicks != 0) return;
        foreach (var route in State.Routes)
            foreach (var convoy in route.Convoys)
            {
                // Without escorts to deal with an attacker, turning back would only leave the line standing: the trucks drive on.
                if (route.Company == 0 && !route.Escorted) { convoy.Threatened = false; continue; }
                var members = ConvoyMembers(route, convoy).Select(id => State.Units[UnitIndex(id)]).Where(u => u.Mode != UnitMode.Docked && !u.Resupplying).ToList();
                Vector2 near = default, attacked = default;
                float best = float.MaxValue;
                for (int i = 0; i < State.UnitCount; i++)
                {
                    ref var e = ref State.Units[i];
                    if (e.Owner == route.Owner || e.Health <= 0 || e.Mode == UnitMode.Docked || StatsOf(e).Range <= 0) continue;
                    float reach = StatsOf(e).Range + 20;
                    bool follows = convoy.Threatened && Vector2.DistanceSquared(e.Pos, convoy.Anchor) <= PursuitLimit * PursuitLimit;
                    foreach (var m in members)
                    {
                        // Once the fight is on, the escorts going after someone doesn't make it last for ever.
                        float d = Vector2.DistanceSquared(e.Pos, m.Pos);
                        bool shoots = d <= reach * reach && (!convoy.Threatened || !Fights(route, m));
                        if ((shoots || follows) && d < best) { best = d; near = e.Pos; attacked = m.Pos; }
                    }
                    if (follows && members.Count == 0) near = e.Pos;
                }
                if (best < float.MaxValue)
                {
                    if (!convoy.Threatened) { convoy.Threatened = true; convoy.Anchor = attacked; }
                    convoy.ThreatAt = near;
                    convoy.Quiet = 0;
                }
                else if (convoy.Threatened && (convoy.Quiet += ThreatTicks * TickSeconds) >= ThreatOverSeconds) convoy.Threatened = false;
            }
    }

    /// <summary>
    /// What a convoy's vehicle does about an attacker. True if that is all it does this tick: an escort fighting, or
    /// a carrier backing away.
    /// </summary>
    bool ReactToThreat(ref Unit u, int index, ConvoyRoute route)
    {
        int id = u.Convoy;
        if (route.Convoys.Find(c => c.Id == id) is not { } convoy) return false;
        if (Fights(route, u)) return EscortFights(ref u, convoy);

        if (!convoy.Threatened)
        {
            if (u.Retreating) { u.Retreating = false; u.Path = null; u.Timer = 0; }
            return false;
        }
        bool outbound = u.Job is TruckJob.ToDestination or TruckJob.Unloading or TruckJob.WaitingBack;
        if (!u.Retreating)
        {
            // Turns back only if the road ahead leads closer to the attacker; otherwise it is already getting away.
            if (u.Mode != UnitMode.Road || u.Path == null || !LeadsToward(u, convoy.ThreatAt)) return false;
            u.Retreating = true;
            u.Path = null;
            u.Timer = 0;
        }
        Drive(ref u, index, _buildingById[outbound ? route.From : route.To], route);
        return true;
    }

    /// <summary>Takes an escort after its convoy's attacker; false once there is none, and it has its place to get back to.</summary>
    bool EscortFights(ref Unit u, Convoy convoy)
    {
        if (!convoy.Threatened || u.Mode == UnitMode.Docked)
        {
            if (u.Order == UnitOrder.AttackMove) { u.Order = UnitOrder.None; u.Mode = UnitMode.Idle; }
            return false;
        }
        u.Path = null;
        u.Timer = 0;
        if (u.Mode == UnitMode.Road) { u.Mode = UnitMode.Idle; u.Speed = 0; }
        if (Vector2.DistanceSquared(u.Pos, convoy.ThreatAt) > MathF.Pow(StatsOf(u).Range * 0.8f, 2) || u.Target == 0)
        {
            Chase(ref u, convoy.ThreatAt);
            u.Order = UnitOrder.AttackMove;
        }
        return true;
    }

    bool LeadsToward(in Unit u, Vector2 threat)
    {
        float now = Vector2.Distance(u.Pos, threat), closest = now;
        for (int k = u.PathPos; k < u.Path!.Length; k++) closest = MathF.Min(closest, Vector2.Distance(Map.Center(u.Path[k]), threat));
        return closest < now - 20 && closest < 260;
    }

    /// <summary>One of a convoy's armed escorts, not something that carries or supports.</summary>
    bool Fights(ConvoyRoute route, in Unit u) => route.Company > 0 ? !IsTender(u.Type) : u.Place >= 0 && !route.Places[u.Place].Hauls && !IsTender(u.Type);

    /// <summary>Whether any carrier in an escort's convoy still has its load to deliver.</summary>
    bool CarriersStillDelivering(ConvoyRoute route, int convoy)
    {
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Route == route.Id && u.Convoy == convoy && u.Place >= 0 && route.Places[u.Place].Hauls && u.Job is TruckJob.ToDestination or TruckJob.Unloading) return true;
        }
        return false;
    }
}
