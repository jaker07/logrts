using System.Numerics;

namespace LogRts.Sim;

// Convoy designs. A supply line with a design is served only by whole convoys made to it: the vehicles that carry
// the load, and armed escorts. A convoy travels together; attacked, the escorts turn on the attacker while the
// carriers get out of the way. Losses are replaced from vehicles standing free at a base, and a convoy that can't
// be made whole again doesn't set out.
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
        Stats.Units[type].IsTruck ? Data.Goods[good].Carrier == null : Data.Units[type].Hauls.Contains(Data.Goods[good].Id);

    public bool IsEscort(ConvoyRoute route, int type) => !Carries(route, type) && Stats.Units[type].Range > 0;

    /// <summary>The types a line's convoys can be made of: carriers first.</summary>
    public List<int> ConvoyTypes(ConvoyRoute route) =>
        Enumerable.Range(0, Data.Units.Count).Where(t => Carries(route, t) || IsEscort(route, t))
            .OrderByDescending(t => Carries(route, t)).ToList();

    ConvoyRoute? FindRoute(int id, int owner) => State.Routes.Find(r => r.Id == id && r.Owner == owner);

    public string? SetDesign(int routeId, int type, int count, int owner)
    {
        if (FindRoute(routeId, owner) is not { } route) return "No such supply line";
        if (!Carries(route, type) && !IsEscort(route, type)) return $"{Data.Units[type].Name} can't serve in this convoy";
        count = Math.Max(0, count);
        var design = route.Design.Where(t => t != type).ToList();
        design.AddRange(Enumerable.Repeat(type, count));
        if (design.Count > ConvoyLimit) return $"A convoy has at most {ConvoyLimit} vehicles";
        if (design.Count > 0 && !design.Any(t => Carries(route, t))) return route.Company > 0 ? "A convoy needs a fuel tanker or a supply truck"
            : $"A convoy needs a vehicle that can carry {Data.Goods[route.Good].Name.ToLowerInvariant()}";
        bool first = route.Design.Count == 0;
        route.Design = design.OrderByDescending(t => Carries(route, t)).ThenBy(t => t).ToList();
        if (design.Count == 0) route.Convoys.Clear();

        // Whoever the new design has no place for stands down; on the first design, that is the line's plain trucks.
        var places = new Dictionary<(int Convoy, int Type), int>();
        float pace = Pace(route);
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Route != route.Id) continue;
            int type_ = u.Type;
            var key = (u.Convoy, type_);
            places[key] = places.GetValueOrDefault(key) + 1;
            if (first || design.Count == 0 || places[key] > design.Count(t => t == type_)) Release(ref u);
            else u.Pace = pace;
        }
        StaffRoute(route);
        return null;
    }

    /// <summary>A convoy keeps to the speed of its slowest vehicle.</summary>
    float Pace(ConvoyRoute route) => route.Design.Count == 0 ? 0 : route.Design.Min(t => Stats.Units[t].Speed);

    /// <summary>
    /// Ready to join a convoy. For a company's line, any of the company's vehicles not already on it; for any other,
    /// one standing idle at a base and in no company.
    /// </summary>
    bool Available(in Unit u, ConvoyRoute route)
    {
        if (u.Owner != route.Owner || u.Route != 0 || u.BuildJob != 0) return false;
        if (route.Company > 0) return u.Company == route.Company && u.Order == UnitOrder.None;
        return u.Job == TruckJob.None && u.Company == 0 && !u.Resupplying && !u.Serving && (u.Cargo <= 0 || u.CargoGood == route.Good)
            && (u.Mode == UnitMode.Docked || u.Mode == UnitMode.Idle && u.Order == UnitOrder.None && u.Target == 0 && HubCovering(u.Pos, u.Owner) != null);
    }

    public int FreeCount(ConvoyRoute route, int type)
    {
        int n = 0;
        for (int i = 0; i < State.UnitCount; i++)
            if (State.Units[i].Type == type && Available(State.Units[i], route)) n++;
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

    public List<int> ConvoyMembers(ConvoyRoute route, Convoy convoy)
    {
        var ids = new List<int>();
        for (int i = 0; i < State.UnitCount; i++)
            if (State.Units[i].Route == route.Id && State.Units[i].Convoy == convoy.Id) ids.Add(State.Units[i].Id);
        return ids;
    }

    bool IsFull(ConvoyRoute route, Convoy convoy) => ConvoyMembers(route, convoy).Count >= route.Design.Count;

    public int FullConvoys(ConvoyRoute route) => route.Convoys.Count(c => IsFull(route, c));

    /// <summary>Fills every convoy's empty places with whatever is free, and raises the alarm if some stay empty.</summary>
    void StaffConvoys(ConvoyRoute route)
    {
        var from = _buildingById[route.From];
        float pace = Pace(route);
        // Vehicles taken out of the company leave its line with it.
        if (route.Company > 0)
            for (int i = 0; i < State.UnitCount; i++)
                if (State.Units[i].Route == route.Id && State.Units[i].Company != route.Company) Release(ref State.Units[i]);
        bool shortNow = false;
        foreach (var convoy in route.Convoys)
        {
            var have = ConvoyMembers(route, convoy).Select(id => State.Units[UnitIndex(id)].Type).ToList();
            foreach (int type in route.Design)
            {
                if (have.Remove(type)) continue;
                int best = -1;
                float bestD = float.MaxValue;
                for (int i = 0; i < State.UnitCount; i++)
                {
                    ref var u = ref State.Units[i];
                    if (u.Type != type || !Available(u, route)) continue;
                    float d = Vector2.DistanceSquared(u.Pos, from.Center);
                    if (d < bestD) { best = i; bestD = d; }
                }
                if (best < 0) { shortNow = true; continue; }
                ref var joining = ref State.Units[best];
                joining.Route = route.Id;
                joining.Convoy = convoy.Id;
                joining.Job = TruckJob.ToOrigin;
                joining.Timer = 0;
                joining.Pace = pace;
                joining.March = 0;
                joining.Resupplying = false;
                joining.Mode = joining.Mode == UnitMode.Docked ? joining.Mode : UnitMode.Idle;
                joining.Arrayed = false;
            }
        }
        if (shortNow && !route.Short) Events.Add(new BattleEvent(BattleEventKind.ConvoyShort, route.Company > 0 ? -route.Company : route.Good, route.Owner, from.Center));
        route.Short = shortNow;
        if (route.Convoys.Count == 0) route.Status = RouteStatus.NoTrucks;
        else if (route.Status == RouteStatus.NoTrucks) route.Status = RouteStatus.Ok;
    }

    /// <summary>A whole convoy sets off once every one of its vehicles is ready at the loading end.</summary>
    void DispatchDesigned(ConvoyRoute route)
    {
        foreach (var convoy in route.Convoys)
        {
            if (convoy.Threatened) continue;
            var members = ConvoyMembers(route, convoy);
            if (members.Count < route.Design.Count || members.Any(id => State.Units[UnitIndex(id)].Job != TruckJob.Waiting)) continue;
            foreach (int id in members)
            {
                ref var u = ref State.Units[UnitIndex(id)];
                u.Job = TruckJob.ToDestination;
                u.Timer = 0;
            }
        }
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
                var members = ConvoyMembers(route, convoy).Select(id => State.Units[UnitIndex(id)]).Where(u => u.Mode != UnitMode.Docked).ToList();
                Vector2 near = default, attacked = default;
                float best = float.MaxValue;
                for (int i = 0; i < State.UnitCount; i++)
                {
                    ref var e = ref State.Units[i];
                    if (e.Owner == route.Owner || e.Health <= 0 || e.Mode == UnitMode.Docked || Stats.Units[e.Type].Range <= 0) continue;
                    float reach = Stats.Units[e.Type].Range + 20;
                    bool follows = convoy.Threatened && Vector2.DistanceSquared(e.Pos, convoy.Anchor) <= PursuitLimit * PursuitLimit;
                    foreach (var m in members)
                    {
                        // Once the fight is on, the escorts going after someone doesn't make it last for ever.
                        float d = Vector2.DistanceSquared(e.Pos, m.Pos);
                        bool shoots = d <= reach * reach && (!convoy.Threatened || Carries(route, m.Type));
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
        if (!CanHaul(u.Type, route.Good)) return EscortFights(ref u, convoy);

        if (!convoy.Threatened)
        {
            if (u.Retreating) { u.Retreating = false; u.Path = null; u.Timer = 0; }
            return false;
        }
        bool outbound = u.Job is TruckJob.ToDestination or TruckJob.Unloading;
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
        if (Vector2.DistanceSquared(u.Pos, convoy.ThreatAt) > MathF.Pow(Stats.Units[u.Type].Range * 0.8f, 2) || u.Target == 0)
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

    /// <summary>Whether any carrier in an escort's convoy still has its load to deliver.</summary>
    bool CarriersStillDelivering(ConvoyRoute route, int convoy)
    {
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Route == route.Id && u.Convoy == convoy && Carries(route, u.Type) && u.Job is TruckJob.ToDestination or TruckJob.Unloading) return true;
        }
        return false;
    }
}
