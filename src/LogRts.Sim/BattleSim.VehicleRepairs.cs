using System.Numerics;

namespace LogRts.Sim;

// Repairing vehicles. The rule itself (what it costs, how long it takes, when it stops) is RepairVehicle, and whatever
// repairs a vehicle calls it with its own stock of steel and parts, its own limit and its own speed. The Vehicle Repair
// Depot is below it: it keeps steel and parts from its base, works on as many vehicles as it has bays, and idle damaged
// vehicles in the base's reach come to it by themselves.
public sealed partial class BattleSim
{
    /// <summary>A vehicle that was hit or fired a moment ago can't be worked on.</summary>
    public bool InFight(in Unit u) => u.LastFight > 0 && State.Tick - u.LastFight < Data.Rules.Construction.QuietSeconds / TickSeconds;

    /// <summary>The steel and parts it takes to restore this much health: a share of the vehicle's price, in proportion.</summary>
    public (float Steel, float Parts) VehicleRepairCost(in Unit u, float health)
    {
        float share = health * Data.Rules.VehicleRepair.CostShare;
        var price = StatsFor(u.Owner).UnitCosts[u.Type];
        return (price[_steel] * share, price[_parts] * share);
    }

    /// <summary>
    /// One tick of work on a vehicle, paid from the stock given. Health rises towards the limit, and only as far as the
    /// steel and parts go. Speed is 1 in the field, where 0 to 100% takes the type's repairSeconds.
    /// </summary>
    /// <returns>True if any health was restored.</returns>
    bool RepairVehicle(ref Unit u, ref float steel, ref float parts, float limit, float speed)
    {
        float seconds = Data.Units[u.Type].RepairSeconds;
        if (seconds <= 0 || u.Health >= limit || InFight(u)) return false;
        float gain = MathF.Min(limit - u.Health, TickSeconds * speed / seconds);
        var (s, p) = VehicleRepairCost(u, gain);
        float share = MathF.Min(s > 0 ? MathF.Min(1, steel / s) : 1, p > 0 ? MathF.Min(1, parts / p) : 1);
        if (share <= 0.001f) return false;
        steel = MathF.Max(0, steel - s * share);
        parts = MathF.Max(0, parts - p * share);
        u.Health += gain * share;
        if (u.Health > limit - 0.0001f) u.Health = limit;
        return true;
    }

    // ---- The depot ----

    public bool IsRepairDepot(Building b) => Data.Buildings[b.Type].Repair != null;

    /// <summary>The vehicles sent to a depot or come to it, wherever they are.</summary>
    public int Coming(int depot)
    {
        int n = 0;
        for (int i = 0; i < State.UnitCount; i++)
            if (State.Units[i].RepairAt == depot) n++;
        return n;
    }

    /// <summary>The vehicles standing at a depot, first come first: the first of them, as many as there are bays, are
    /// being worked on. One in a fight gives up its turn.</summary>
    public List<int> AtDepot(Building b)
    {
        var there = new List<(long At, int Id)>();
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.RepairAt == b.Id && u.ArrivedAt > 0 && !InFight(u)) there.Add((u.ArrivedAt, u.Id));
        }
        there.Sort();
        return there.Select(t => t.Id).ToList();
    }

    /// <summary>Why a vehicle can't go to be repaired, or null.</summary>
    string? CantRepair(in Unit u) =>
        u.Health >= 1 || Data.Units[u.Type].RepairSeconds <= 0 ? "Nothing selected is damaged"
        : u.Route != 0 || u.Job is not (TruckJob.None or TruckJob.ToHub) ? "It is at work on a supply line"
        : IsOutOfNetwork(u) ? OutOfNetworkError : null;

    /// <summary>Whether a right click on a depot would send this vehicle to be repaired.</summary>
    public bool CanSendToRepair(int unitId, int owner) =>
        UnitIndex(unitId) is >= 0 and var i && State.Units[i].Owner == owner && CantRepair(State.Units[i]) == null;

    /// <summary>Sends damaged vehicles to a Vehicle Repair Depot.</summary>
    public string? SendToRepair(IReadOnlyList<int> unitIds, int depotId, int owner)
    {
        if (FindBuilding(depotId) is not { } b || b.Owner != owner || !IsRepairDepot(b) || !b.Complete) return "That can't repair vehicles";
        if (b.Hub == null) return "Not connected to a base";
        string? why = null;
        bool any = false;
        foreach (int id in unitIds)
        {
            int i = UnitIndex(id);
            if (i < 0 || State.Units[i].Owner != owner) continue;
            ref var u = ref State.Units[i];
            if (CantRepair(u) is { } no) { if (why == null || u.Health < 1) why = no; continue; }
            any = true;
            if (u.RepairAt == depotId) continue;
            u.Order = UnitOrder.None;
            u.OrderTarget = 0;
            u.Engaged = false;
            u.Salvo = 0;
            u.Resupplying = false;
            LeaveJob(ref u);
            Enter(ref u, b, goBack: false);
        }
        return any ? null : why ?? "Select a damaged vehicle";
    }

    void Enter(ref Unit u, Building depot, bool goBack)
    {
        u.RepairAt = depot.Id;
        u.ArrivedAt = 0;
        u.RepairDeclined = false;
        u.RepairReturn = goBack;
        // From a trip to a maintenance vehicle it goes back to the place it had before that.
        if (u.SupplyNeed == SupplyNeed.None) u.Home = u.Pos;
        EndTrip(ref u);
        u.SupplyDeclined = false;
        u.Job = TruckJob.None;
        u.Timer = 0;
        u.Path = null;
        u.Pace = 0;
        u.March = 0;
        u.Arrayed = false;
        if (u.Mode == UnitMode.Docked)
        {
            // Out of the shed it goes, by the road at the door.
            var doors = RoadAccess(_buildingById[u.Dock]);
            int cell = Map.Nearest(doors.Count > 0 ? doors[0] : Map.CellAt(u.Pos), 20, Map.Passable);
            if (cell >= 0) u.Pos = u.PrevPos = Map.Center(cell);
        }
        u.Mode = UnitMode.Idle;
    }

    /// <summary>Whatever else a vehicle is told to do comes before its repair, and it isn't fetched back. It comes before joining its company too.</summary>
    void LeaveDepot(ref Unit u)
    {
        LeaveTrip(ref u);
        EndJoining(ref u);
        u.RepairOrder = 0;
        u.Evading = u.ComingBack = false;
        if (HeadsHome(u)) StayOut(ref u);
        if (u.RepairAt == 0) return;
        u.RepairAt = 0;
        u.ArrivedAt = 0;
        u.RepairDeclined = true;
    }

    /// <summary>The nearest point of a depot to a vehicle, and how close it has to be to it.</summary>
    bool AtDoor(in Unit u, Building b, float slack, out Vector2 at)
    {
        var low = new Vector2(b.X, b.Z) * MapState.CellSize;
        at = Vector2.Clamp(u.Pos, low, low + new Vector2(b.W, b.H) * MapState.CellSize);
        float range = Data.Buildings[b.Type].Repair!.Range * slack;
        return Vector2.DistanceSquared(u.Pos, at) <= range * range;
    }

    /// <summary>Whether a damaged vehicle with nothing to do would come to a depot by itself. The depot comes before a field
    /// maintenance vehicle, even one at work on it: it is faster, goes on to 100% and leaves the goods in the field alone.</summary>
    bool Idle(in Unit u, Building depot) =>
        u.Owner == depot.Owner && u.Health > 0 && u.Health < 0.999f && u.RepairAt == 0 && !u.RepairDeclined && Data.Units[u.Type].RepairSeconds > 0
        && u.Route == 0 && u.Job == TruckJob.None && u.BuildJob == 0 && u.Order == UnitOrder.None && u.Salvo == 0 && !StillMarching(u.March)
        && !u.Resupplying && !u.Serving && u.SupplyNeed is SupplyNeed.None or SupplyNeed.Repair && !InFight(u) && !IsOutOfNetwork(u)
        && (u.Mode == UnitMode.Idle && InReach(u.Pos, depot.Hub!) || u.Mode == UnitMode.Docked && u.Dock == depot.Hub!.Id && u.Cargo <= 0);

    /// <summary>Whether any of those it set off with is still on the way. Nobody leaves a march for repairs.</summary>
    bool StillMarching(int march)
    {
        if (march == 0) return false;
        for (int i = 0; i < State.UnitCount; i++)
            if (State.Units[i].March == march && State.Units[i].Mode == UnitMode.Moving) return true;
        return false;
    }

    bool InReach(Vector2 pos, Building hub) => Vector2.Distance(pos, hub.Center) <= StatsOf(hub).HubRadius;

    void TickVehicleRepairs()
    {
        List<Building>? depots = null;
        foreach (var b in State.Buildings)
            if (IsRepairDepot(b) && b.Complete)
            {
                (depots ??= new()).Add(b);
                b.Working = false;
                if (b.Hub != null) b.Status = BuildingStatus.Idle;
            }

        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.RepairAt == 0)
            {
                // One sent away from a depot is fetched again only after it has been out of the base's reach, or hit.
                if (u.RepairDeclined && (u.Health >= 1 || depots == null || !InAnyReach(u, depots))) u.RepairDeclined = false;
                continue;
            }
            var depot = FindBuilding(u.RepairAt);
            if (depot == null || depot.Owner != u.Owner || depot.Hub == null) { u.RepairAt = 0; u.ArrivedAt = 0; u.Mode = UnitMode.Idle; continue; }
            if (u.Health >= 1) { Leave(ref u); continue; }
            if (AtDoor(u, depot, u.ArrivedAt > 0 ? 1.5f : 1, out var at))
            {
                if (u.ArrivedAt == 0) u.ArrivedAt = State.Tick + 1;
                u.Mode = UnitMode.Idle;
            }
            else
            {
                u.ArrivedAt = 0;
                if (u.Mode != UnitMode.Moving || (State.Tick + u.Id) % RetryDriveTicks == 0)
                {
                    var away = u.Pos - at;
                    Chase(ref u, at + (away.LengthSquared() < 1 ? new Vector2(0, 1) : Vector2.Normalize(away)) * 8);
                }
            }
        }
        if (depots == null) return;

        int steel = _steel, parts = _parts;
        foreach (var b in depots)
        {
            if (b.Hub == null) continue;
            var repair = Data.Buildings[b.Type].Repair!;
            var there = AtDepot(b);
            bool short_ = false;
            for (int k = 0; k < Math.Min(repair.Bays, there.Count); k++)
            {
                ref var u = ref State.Units[UnitIndex(there[k])];
                if (RepairVehicle(ref u, ref b.Stock[steel], ref b.Stock[parts], 1, repair.Speed)) b.Working = true;
                else short_ = true;
            }
            if (b.Working) b.Status = BuildingStatus.Working;
            else if (short_) b.Status = BuildingStatus.MissingInputs;
        }

        if (State.Tick % AssignTicks != 0) return;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.RepairAt != 0 || u.Health >= 1 || !FullSide(u.Owner)) continue;
            // The depot with the fewest on their way, then the nearest. An empty one calls nobody.
            Building? best = null;
            (int, float) least = default;
            foreach (var b in depots)
            {
                if (b.Hub == null || b.Stock[steel] < 0.1f && b.Stock[parts] < 0.1f || !Idle(u, b)) continue;
                var load = (Coming(b.Id), Vector2.DistanceSquared(u.Pos, b.Center));
                if (best == null || load.CompareTo(least) < 0) (best, least) = (b, load);
            }
            if (best != null) Enter(ref u, best, goBack: true);
        }
    }

    bool InAnyReach(in Unit u, List<Building> depots)
    {
        foreach (var b in depots)
            if (b.Owner == u.Owner && b.Hub != null && InReach(u.Pos, b.Hub)) return true;
        return false;
    }

    /// <summary>Whole again: one that came by itself goes back where it stood. A truck drives back to a base as any idle one does.</summary>
    void Leave(ref Unit u)
    {
        u.RepairAt = 0;
        u.ArrivedAt = 0;
        u.Mode = UnitMode.Idle;
        if (u.RepairReturn && !StatsOf(u).IsTruck) Chase(ref u, u.Home);
    }
}
