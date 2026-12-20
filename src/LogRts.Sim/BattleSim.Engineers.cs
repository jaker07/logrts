using System.Numerics;

namespace LogRts.Sim;

// Nothing gets built without an engineering vehicle beside it. A free one takes the oldest site nobody is working
// on (one in a company stays with it until told otherwise); the player can send more to the same site, which goes up faster for each.
public sealed partial class BattleSim
{
    /// <summary>The build job of an engineer working on the road queue.</summary>
    public const int RoadJob = -1;
    const int AssignTicks = 5, RetryDriveTicks = 20;

    public bool IsEngineer(in Unit u) => Data.Units[u.Type].Role == "engineer";

    /// <summary>One side's engineers that are on a job and close enough to work on it.</summary>
    public int Builders(int job, int owner)
    {
        int n = 0;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.BuildJob == job && u.Owner == owner && u.Health > 0 && AtJob(u)) n++;
        }
        return Math.Min(n, Data.Rules.Construction.MaxBuilders);
    }

    /// <summary>Sends engineers to work on a construction site.</summary>
    public string? AssignBuild(IReadOnlyList<int> unitIds, int buildingId, int owner)
    {
        if (FindBridge(buildingId) is { } bridge)
            return FullSide(owner) && bridge.Health < 1 ? Assign(unitIds, bridge.Id, owner) : "That bridge isn't damaged";
        if (FindBuilding(buildingId) is not { } b || b.Owner != owner || b.Complete) return "That isn't a construction site of yours";
        return Assign(unitIds, buildingId, owner);
    }

    /// <summary>Sends engineers to work on the planned roads.</summary>
    public string? AssignRoads(IReadOnlyList<int> unitIds, int owner) =>
        Roads(owner).Queue.Count == 0 ? "No road is waiting to be built" : Assign(unitIds, RoadJob, owner);

    string? Assign(IReadOnlyList<int> unitIds, int job, int owner)
    {
        bool any = false;
        foreach (int id in unitIds)
        {
            int i = UnitIndex(id);
            if (i < 0 || State.Units[i].Owner != owner || !IsEngineer(State.Units[i])) continue;
            ref var u = ref State.Units[i];
            u.BuildJob = job;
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
        u.BuildJob = 0;
        u.HeldBefore = State.NextId;
    }

    /// <summary>Where an engineer is headed for its job, and how close it has to be. False if the job is over.</summary>
    bool JobSite(in Unit u, out Vector2 at, out float range)
    {
        var rules = Data.Rules.Construction;
        at = default;
        range = 0;
        if (u.BuildJob == RoadJob)
        {
            var queue = Roads(u.Owner).Queue;
            if (queue.Count == 0) return false;
            at = Map.Center(queue[0]);
            range = rules.RoadRange;
            return true;
        }
        if (u.BuildJob == 0) return false;
        if (FindBridge(u.BuildJob) is { Health: < 1 } bridge)
        {
            // Work from whichever end is nearer.
            var from = u.Pos;
            at = Map.Center(bridge.Cells.MinBy(c => Vector2.DistanceSquared(Map.Center(c), from)));
            range = rules.RoadRange;
            return true;
        }
        if (FindBuilding(u.BuildJob) is not { Complete: false } b) return false;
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
        if (u.BuildJob != RoadJob)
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

    void TickEngineers()
    {
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.BuildJob == 0) continue;
            if (!JobSite(u, out var at, out float range)) { u.BuildJob = 0; u.Mode = UnitMode.Idle; continue; }
            float away = Vector2.Distance(u.Pos, at);
            // Stop a little inside the range, so that a shove doesn't put it out of reach.
            if (away <= range * 0.75f) u.Mode = UnitMode.Idle;
            else if (away > range && (u.Mode == UnitMode.Moving || (State.Tick + u.Id) % RetryDriveTicks == 0)) DriveToJob(ref u);
        }
        if (State.Tick % AssignTicks != 0) return;
        foreach (var b in State.Buildings)
            if (!b.Complete && FullSide(b.Owner)) SendFreeEngineer(b.Owner, b.Id, b.Id, b.Center);
        foreach (int owner in Sides)
            if (FullSide(owner) && Roads(owner) is { Queue.Count: > 0 } roads) SendFreeEngineer(owner, RoadJob, roads.Order, Map.Center(roads.Queue[0]));
    }

    /// <summary>Gives a job nobody has to the nearest engineer with nothing to do.</summary>
    void SendFreeEngineer(int owner, int job, int orderedAs, Vector2 at)
    {
        int best = -1;
        float bestD = float.MaxValue;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Owner != owner) continue;
            if (u.BuildJob == job) return;
            if (u.BuildJob != 0 || u.Company != 0 || u.Mode != UnitMode.Idle || orderedAs < u.HeldBefore || !IsEngineer(u)) continue;
            float d = Vector2.DistanceSquared(u.Pos, at);
            if (d < bestD) { best = i; bestD = d; }
        }
        if (best < 0) return;
        State.Units[best].BuildJob = job;
        DriveToJob(ref State.Units[best]);
    }
}
