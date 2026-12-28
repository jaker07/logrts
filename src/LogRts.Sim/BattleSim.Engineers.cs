using System.Numerics;

namespace LogRts.Sim;

// Nothing gets built without an engineering vehicle beside it. A free one takes the oldest site or road nobody is working
// on (one in a company stays with it until told otherwise); the player can send more to the same one, which goes faster for each.
// Engineers also repair damaged buildings, but only when told to. That takes steel, which they carry from a base.
public sealed partial class BattleSim
{
    /// <summary>The build job of an engineer on road work with no road of its own: it helps the nearest one.</summary>
    public const int RoadJob = -1;
    const int AssignTicks = 5, RetryDriveTicks = 20;

    public bool IsEngineer(in Unit u) => Data.Units[u.Type].Role == "engineer";

    /// <summary>A building that was hit a moment ago can't be worked on for repairs.</summary>
    public bool UnderFire(Building b) => b.LastHit > 0 && State.Tick - b.LastHit < Data.Rules.Construction.QuietSeconds / TickSeconds;

    /// <summary>The steel for repairing a building from 0 to 100%; 0 if it can't be repaired.</summary>
    public float RepairSteel(Building b) => StatsOf(b).RepairSteel;

    /// <summary>The steel it takes to make a building whole.</summary>
    public float RepairCost(Building b) => (1 - b.Health) * RepairSteel(b);

    /// <summary>Why engineers can't be sent to repair a building, or null. Whether there is steel for them is checked with the order.</summary>
    public string? RepairRefusal(Building b, int owner) =>
        b.Owner != owner || !b.Complete ? "That building can't be repaired"
        : RepairSteel(b) <= 0 ? $"A {Def(b).Name.ToLowerInvariant()} can't be repaired"
        : b.Health >= 1 ? "That building isn't damaged"
        : UnderFire(b) ? "Under fire" : null;

    /// <summary>The engineers sent to repair a building, wherever they are.</summary>
    public int Repairers(int buildingId)
    {
        int n = 0;
        for (int i = 0; i < State.UnitCount; i++)
            if (State.Units[i].Repairing && State.Units[i].BuildJob == buildingId) n++;
        return n;
    }

    /// <summary>The road job an engineer is working on or heading for, or null.</summary>
    public RoadWork? RoadOf(in Unit u)
    {
        if (u.BuildJob > 0) return FindRoad(u.BuildJob) is { } own && own.Owner == u.Owner ? own : null;
        if (u.BuildJob != RoadJob) return null;
        RoadWork? nearest = null;
        float best = float.MaxValue;
        foreach (var road in State.RoadWorks)
        {
            if (road.Owner != u.Owner || road.Queue.Count == 0 || Waits(road)) continue;
            float d = Vector2.DistanceSquared(u.Pos, Map.Center(road.Queue[0]));
            if (d < best) { nearest = road; best = d; }
        }
        return nearest;
    }

    /// <summary>A road beyond a bridge that isn't built yet.</summary>
    bool Waits(RoadWork road) => road.AfterBridge != 0 && FindBridgeWork(road.AfterBridge) != null;

    /// <summary>One side's engineers that are on a job and close enough to work on it.</summary>
    public int Builders(int job, int owner)
    {
        int n = 0;
        var road = FindRoad(job);
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Owner == owner && u.Health > 0 && (u.BuildJob == job || road != null && RoadOf(u) == road) && AtJob(u)) n++;
        }
        return Math.Min(n, Data.Rules.Construction.MaxBuilders);
    }

    /// <summary>Sends engineers to work on a construction site, a damaged building or bridge, a bridge on order, or one road job.</summary>
    public string? AssignBuild(IReadOnlyList<int> unitIds, int buildingId, int owner)
    {
        if (FindBridge(buildingId) is { } bridge)
            return FullSide(owner) && bridge.Health < 1 ? Assign(unitIds, bridge.Id, owner) : "That bridge isn't damaged";
        if (FindBridgeWork(buildingId) is { } work)
            return work.Owner == owner ? Assign(unitIds, work.Id, owner) : "That isn't a bridge of yours";
        if (FindRoad(buildingId) is { } road)
            return road.Owner == owner ? Assign(unitIds, road.Id, owner) : "That isn't a road of yours";
        if (FindBuilding(buildingId) is not { } b || b.Owner != owner) return "That isn't a construction site of yours";
        if (!b.Complete) return Assign(unitIds, buildingId, owner);
        if (b.UpgradeTo > 0) return Assign(unitIds, buildingId, owner);
        if (RepairRefusal(b, owner) is { } refusal) return refusal;
        var engineers = unitIds.Select(UnitIndex).Where(i => i >= 0 && State.Units[i].Owner == owner && IsEngineer(State.Units[i])).ToList();
        int steel = Data.Good("steel");
        if (engineers.Count > 0 && engineers.All(i => State.Units[i].Store <= NoSteel && SupplySource(State.Units[i], steel) == null && SupplyPoint(State.Units[i], steel) == null))
            return "No steel at a base";
        return Assign(unitIds, buildingId, owner, repair: true);
    }

    /// <summary>Sends engineers to work on the planned roads, whichever is nearest.</summary>
    public string? AssignRoads(IReadOnlyList<int> unitIds, int owner) =>
        !Roads(owner).Any() ? "No road is waiting to be built" : Assign(unitIds, RoadJob, owner);

    string? Assign(IReadOnlyList<int> unitIds, int job, int owner, bool repair = false)
    {
        bool any = false;
        foreach (int id in unitIds)
        {
            int i = UnitIndex(id);
            if (i < 0 || State.Units[i].Owner != owner || !IsEngineer(State.Units[i])) continue;
            ref var u = ref State.Units[i];
            LeaveDepot(ref u);
            u.SupplyDeclined = false;
            u.BuildJob = job;
            u.Repairing = repair;
            u.Fetching = false;
            u.HeldBefore = 0;
            u.Mode = UnitMode.Idle;
            u.Order = UnitOrder.None;
            DriveToJob(ref u);
            any = true;
        }
        return any ? null : "Select an engineering vehicle";
    }

    /// <summary>A move or stop order takes an engineer off its job. It won't pick up older work by itself again.</summary>
    void LeaveJob(ref Unit u)
    {
        LeaveDepot(ref u);
        u.BuildJob = 0;
        u.Repairing = u.Fetching = false;
        u.HeldBefore = State.NextId;
    }

    /// <summary>Where an engineer is headed for its job, and how close it has to be. False if the job is over.</summary>
    bool JobSite(in Unit u, out Vector2 at, out float range)
    {
        var rules = Data.Rules.Construction;
        at = default;
        range = 0;
        if (RoadOf(u) is { } road)
        {
            at = Map.Center(road.Queue[0]);
            range = rules.RoadRange;
            return true;
        }
        if (u.BuildJob <= 0) return false;
        if (FindBridge(u.BuildJob) is { Health: < 1 } bridge)
        {
            // Work from whichever end is nearer.
            var from = u.Pos;
            at = Map.Center(bridge.Cells.MinBy(c => Vector2.DistanceSquared(Map.Center(c), from)));
            range = rules.RoadRange;
            return true;
        }
        if (FindBridgeWork(u.BuildJob) is { } work)
        {
            Vector2 one = Map.Center(work.Line[0]), other = Map.Center(work.Line[^1]);
            at = Vector2.DistanceSquared(u.Pos, one) <= Vector2.DistanceSquared(u.Pos, other) ? one : other;
            range = rules.RoadRange;
            return true;
        }
        if (FindBuilding(u.BuildJob) is not { } b) return false;
        // A construction job ends when the building stands; a repair when it is whole again.
        if (u.Repairing ? b.Owner != u.Owner || !b.Complete || b.Health >= 1 || RepairSteel(b) <= 0 : b.Complete && b.UpgradeTo == 0) return false;
        // The nearest point of the footprint.
        var low = new Vector2(b.X, b.Z) * MapState.CellSize;
        at = Vector2.Clamp(u.Pos, low, low + new Vector2(b.W, b.H) * MapState.CellSize);
        range = rules.Range;
        return true;
    }

    bool AtJob(in Unit u) => JobSite(u, out var at, out float range) && Vector2.DistanceSquared(u.Pos, at) <= range * range;

    void DriveToJob(ref Unit u)
    {
        if (!JobSite(u, out var at, out _)) return;
        if (BridgeBanks(u.BuildJob) is { } banks)
        {
            // The nearer bank may be the one there is no way to.
            var (here, there) = Vector2.DistanceSquared(u.Pos, Map.Center(banks.A)) <= Vector2.DistanceSquared(u.Pos, Map.Center(banks.B)) ? banks : (banks.B, banks.A);
            at = Map.Center(Reachable(u, here) || !Reachable(u, there) ? here : there);
        }
        else if (RoadOf(u) == null)
        {
            // Pull up just outside the walls, on the side it is coming from.
            var away = u.Pos - at;
            at += (away.LengthSquared() < 1 ? new Vector2(0, 1) : Vector2.Normalize(away)) * 6;
        }
        u.Pace = 0;
        u.March = 0;
        u.Arrayed = false;
        Chase(ref u, at);
    }

    /// <summary>The land at either end of a bridge that is on order or stands, or null if the job is no bridge or its ends aren't known.</summary>
    (int A, int B)? BridgeBanks(int job)
    {
        if (job <= 0) return null;
        if (FindBridgeWork(job) is { } work) return (work.Line[0], work.Line[^1]);
        if (FindBridge(job) is not { } bridge) return null;
        if (bridge.Line.Count > 0) return (bridge.Line[0], bridge.Line[^1]);
        // Where the road comes ashore.
        var span = bridge.Cells.ToHashSet();
        var ends = new List<int>();
        foreach (int c in bridge.Cells)
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    if (Map.RoadCells[c] != 0 && Map.InBounds(c % Map.Size + dx, c / Map.Size + dz) && c + dz * Map.Size + dx is var n
                        && !span.Contains(n) && Map.RoadCells[n] != 0 && Map.Passable(n)) ends.Add(n);
        if (ends.Count < 2) return null;
        int a = ends[0], b = ends.MaxBy(e => Vector2.DistanceSquared(Map.Center(e), Map.Center(a)));
        return (a, b);
    }

    /// <summary>Whether a vehicle can drive to a cell; true as long as that hasn't been worked out.</summary>
    bool Reachable(in Unit u, int cell) =>
        Fields.Get(Map, cell) is not { } way || Map.Nearest(Map.CellAt(u.Pos), 20, Map.Passable) is not (>= 0 and var from) || way.Reaches(from);

    void TickEngineers()
    {
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.BuildJob == 0 || u.Evading) continue;
            if (!JobSite(u, out var at, out float range)) { u.BuildJob = 0; u.Repairing = u.Fetching = false; u.Mode = UnitMode.Idle; continue; }
            if (u.Repairing && FetchSteel(ref u)) continue;
            float away = Vector2.Distance(u.Pos, at);
            // Stop a little inside the range, so that a shove doesn't put it out of reach.
            if (away <= range * 0.75f) u.Mode = UnitMode.Idle;
            else if (away > range && (u.Mode == UnitMode.Moving || (State.Tick + u.Id) % RetryDriveTicks == 0)) DriveToJob(ref u);
        }
        if (State.Tick % AssignTicks != 0) return;
        foreach (var b in State.Buildings)
            if ((!b.Complete || b.UpgradeTo > 0) && FullSide(b.Owner)) SendFreeEngineer(b.Owner, b.Id, b.Center);
        foreach (var work in State.BridgeWorks)
            if (FullSide(work.Owner)) SendFreeEngineer(work.Owner, work.Id, Map.Center(work.Line[0]));
        foreach (var road in State.RoadWorks)
            if (road.Queue.Count > 0 && !Waits(road) && FullSide(road.Owner)) SendFreeEngineer(road.Owner, road.Id, Map.Center(road.Queue[0]), road);
    }

    const float NoSteel = 0.01f;

    /// <summary>Takes on steel wherever a base is in reach, and once empty drives to the nearest one that has some.
    /// True while that trip is on.</summary>
    bool FetchSteel(ref Unit u)
    {
        var rules = Data.Rules.Construction;
        int steel = Data.Good("steel");
        var source = SupplySource(u, steel);
        if (source != null && u.Store < rules.CarrySteel)
        {
            float take = MathF.Min(MathF.Min(rules.SteelPerSecond * TickSeconds, rules.CarrySteel - u.Store), Spare(source, steel));
            if (take > 0) { u.Store += take; source.Stock[steel] -= take; }
        }
        if (!u.Fetching)
        {
            if (u.Store > NoSteel || source != null || SupplyPoint(u, steel) == null) return false;
            u.Fetching = true;
        }
        var hub = SupplyPoint(u, steel);
        if (u.Store >= rules.CarrySteel - NoSteel || (source == null && hub == null))
        {
            // Full, or nowhere left to fill up: back to the job.
            u.Fetching = false;
            u.Mode = UnitMode.Idle;
            DriveToJob(ref u);
            return true;
        }
        if (source != null) u.Mode = UnitMode.Idle;
        else if (u.Mode != UnitMode.Moving || (State.Tick + u.Id) % RetryDriveTicks == 0) Chase(ref u, hub!.Center);
        return true;
    }

    /// <summary>Damaged buildings gain health as the engineers beside them use up their steel.</summary>
    void TickRepairs()
    {
        var rules = Data.Rules.Construction;
        List<int>? working = null;
        foreach (var b in State.Buildings)
        {
            if (!b.Complete || b.Health >= 1 || UnderFire(b) || RepairSteel(b) is not (> 0 and var steel)) continue;
            (working ??= new()).Clear();
            for (int i = 0; i < State.UnitCount; i++)
            {
                ref var u = ref State.Units[i];
                if (u.Repairing && u.BuildJob == b.Id && u.Store > NoSteel && AtJob(u)) working.Add(i);
            }
            if (working.Count == 0) continue;
            // As fast as construction: more for each engineer, up to the same number.
            float gain = MathF.Min(1 - b.Health, Math.Min(working.Count, rules.MaxBuilders) * TickSeconds / (Def(b).BuildSeconds * rules.RepairTime));
            float need = gain * steel, left = need;
            foreach (int i in working)
            {
                float take = MathF.Min(left, State.Units[i].Store);
                State.Units[i].Store -= take;
                left -= take;
            }
            b.Health += gain * (need - left) / need;
            if (b.Health > 0.9999f) b.Health = 1;
        }
    }

    /// <summary>Gives a job nobody has to the nearest engineer with nothing to do.</summary>
    void SendFreeEngineer(int owner, int job, Vector2 at, RoadWork? road = null)
    {
        int best = -1;
        float bestD = float.MaxValue;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Owner != owner) continue;
            if (u.BuildJob == job || road != null && u.BuildJob == RoadJob && RoadOf(u) == road) return;
            if (u.BuildJob != 0 || u.Evading || u.RepairAt != 0 || u.Company != 0 || u.Mode != UnitMode.Idle || job < u.HeldBefore || !IsEngineer(u)) continue;
            float d = Vector2.DistanceSquared(u.Pos, at);
            if (d < bestD) { best = i; bestD = d; }
        }
        if (best < 0) return;
        State.Units[best].BuildJob = job;
        DriveToJob(ref State.Units[best]);
    }
}
