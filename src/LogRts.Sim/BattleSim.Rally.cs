using System.Numerics;

namespace LogRts.Sim;

// Rally points and joining. A building that makes vehicles can have a rally point: a place, or one of the side's own
// vehicles, whose company the new ones then join. A vehicle put in a company by any means drives to it by itself; so does a new
// one to a rally point. Both are the same trip (Unit.Joining), and any order given to the vehicle itself ends it.
public sealed partial class BattleSim
{
    /// <summary>Vehicles this close together stand together: support vehicles keep well behind the line they belong to.</summary>
    const float Together = 100;
    /// <summary>A vehicle put in a company that has one of its own this close is with it already.</summary>
    const float Beside = 50;
    /// <summary>A joining vehicle this close to the others takes part in an order to the whole company, which may wait for it.</summary>
    const float TakesPart = 250;
    /// <summary>How far a company has to move before those joining it are sent after it again.</summary>
    const float JoinAgain = 40;
    /// <summary>Between the middles of vehicles that gather in one place.</summary>
    const float GatherSpacing = 12;
    /// <summary>A support vehicle is loaded this full before it leaves a base for its company.</summary>
    const float LoadedShare = 0.95f;

    // ---- Rally points ----

    public bool MakesVehicles(Building b) => Def(b).Produces.Count > 0;

    /// <summary>Sends the vehicles a building will make to a place.</summary>
    public string? SetRally(int buildingId, Vector2 at, int owner)
    {
        if (RallyRefusal(buildingId, at, owner, out int goal) is { } no) return no;
        FindBuilding(buildingId)!.Rally = new RallyPoint { At = goal == Map.CellAt(at) ? at : Map.Center(goal) };
        return null;
    }

    /// <summary>Sends the vehicles a building will make to one of the side's own, and into the company it is in.</summary>
    public string? SetRallyUnit(int buildingId, int unitId, int owner)
    {
        if (UnitIndex(unitId) is not (>= 0 and var i) || State.Units[i].Owner != owner || State.Units[i].Mode == UnitMode.Docked) return "Pick one of your own vehicles";
        ref var u = ref State.Units[i];
        if (u.Company == 0 && OnHaul(u)) return "It is at work on a supply line";
        if (RallyRefusal(buildingId, u.Pos, owner, out _) is { } no) return no;
        FindBuilding(buildingId)!.Rally = new RallyPoint { At = u.Pos, Unit = unitId, Company = u.Company };
        return null;
    }

    public void ClearRally(int buildingId, int owner)
    {
        if (FindBuilding(buildingId) is { } b && b.Owner == owner) b.Rally = null;
    }

    string? RallyRefusal(int buildingId, Vector2 at, int owner, out int goal)
    {
        goal = -1;
        if (FindBuilding(buildingId) is not { } b || b.Owner != owner || !MakesVehicles(b)) return "That building makes no vehicles";
        goal = Map.Nearest(Map.CellAt(at), 12, Map.Passable);
        if (goal < 0) return "Vehicles can't go there";
        return Exit(b) is >= 0 and var exit && Fields.Get(Map, goal, force: true) is { } way && !way.Reaches(exit) ? "There is no way there from this building" : null;
    }

    /// <summary>The open cell where a building's new vehicles appear, or -1.</summary>
    int Exit(Building b) => Map.Nearest(Map.Index(b.X + b.W / 2, b.Z + b.H / 2), 20, Map.Passable);

    /// <summary>
    /// Keeps a rally point with its vehicle, and with the company that is in. If the vehicle is lost the nearest of its company takes its
    /// place. With nobody left there is no rally point any more: new vehicles aren't sent one by one to where the others died.
    /// </summary>
    void FollowRally(Building b)
    {
        if (b.Rally is not { Unit: not 0 } rally) return;
        if (UnitIndex(rally.Unit) < 0)
        {
            int next = 0;
            (bool, float) least = default;
            for (int i = 0; i < State.UnitCount && rally.Company != 0; i++)
            {
                ref var o = ref State.Units[i];
                if (o.Company != rally.Company || o.Owner != b.Owner || o.Mode == UnitMode.Docked) continue;
                var far = (!InPlace(o), Vector2.DistanceSquared(o.Pos, rally.At));
                if (next == 0 || far.CompareTo(least) < 0) (next, least) = (o.Id, far);
            }
            if (next == 0)
            {
                b.Rally = null;
                Events.Add(new BattleEvent(BattleEventKind.RallyLost, b.Type, b.Owner, b.Center));
                return;
            }
            rally.Unit = next;
        }
        ref var u = ref State.Units[UnitIndex(rally.Unit)];
        rally.Company = u.Company;
        if (u.Mode != UnitMode.Docked) rally.At = u.Pos;
    }

    /// <summary>Sends a vehicle a building has just made to its rally point. Cargo trucks stay in the base, where supply lines take them from.</summary>
    void SendToRally(int index, Building b)
    {
        if (OnHaul(State.Units[index])) return;
        FollowRally(b);
        if (b.Rally is not { } rally) return;
        ref var u = ref State.Units[index];
        // A company that has its full number of a type gets no more: the vehicle still goes there, on its own.
        if (rally.Company != 0 && HasRoom(rally.Company, u.Type, u.Owner))
        {
            u.Company = rally.Company;
            StartJoining(index, rally.Unit);
            return;
        }
        u.JoinTo = rally.At;
        StartJoining(index);
    }

    // ---- Who a company is, and where ----

    /// <summary>Where a vehicle stands or is headed; one that is fighting is where it fights.</summary>
    static Vector2 PlaceOf(in Unit u) => u.Mode == UnitMode.Moving && !u.Engaged && u.Order != UnitOrder.Attack ? u.Slot : u.Pos;

    /// <summary>In its place with its company: not on its way to it, or away from it for a while.</summary>
    static bool InPlace(in Unit u) =>
        u.Joining == JoinPhase.None && u.Route == 0 && !u.Resupplying && u.RepairAt == 0 && u.SupplyNeed == SupplyNeed.None;

    /// <summary>The most of some vehicles that stand together, or are headed for the same place. A lone scout doesn't move its company's middle.</summary>
    List<int> MainBody(List<int> indices)
    {
        var body = new List<int>();
        var left = new List<int>(indices);
        while (left.Count > body.Count)
        {
            var group = new List<int> { left[0] };
            left.RemoveAt(0);
            for (int k = 0; k < group.Count; k++)
            {
                var at = PlaceOf(State.Units[group[k]]);
                for (int j = left.Count - 1; j >= 0; j--)
                    if (Vector2.DistanceSquared(PlaceOf(State.Units[left[j]]), at) <= Together * Together) { group.Add(left[j]); left.RemoveAt(j); }
            }
            if (group.Count > body.Count) body = group;
        }
        return body;
    }

    /// <summary>The main body of a company, leaving out those that are away or still joining; empty if there is nobody else.</summary>
    List<int> CompanyBody(int number, int owner)
    {
        List<int> there = new(), away = new();
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Company != number || u.Owner != owner) continue;
            if (InPlace(u)) there.Add(i);
            else if (u.Joining == JoinPhase.None && u.Route == 0) away.Add(i);
        }
        return MainBody(there.Count > 0 ? there : away);
    }

    Vector2 MiddleOf(List<int> indices)
    {
        var sum = Vector2.Zero;
        foreach (int i in indices) sum += PlaceOf(State.Units[i]);
        return sum / indices.Count;
    }

    // ---- Joining ----

    /// <summary>Has vehicles that were just put in a company drive to it, unless they are with it already. Of a new company, those that
    /// stand apart drive to where most of them are.</summary>
    void Gather(int number, int owner, List<int> added)
    {
        foreach (int i in added)
        {
            ref var u = ref State.Units[i];
            // On its way to another company, or to a rally point.
            if (u.Joining == JoinPhase.OnTheWay) u.Mode = UnitMode.Idle;
            u.Joining = JoinPhase.None;
        }
        var old = new List<int>();
        for (int i = 0; i < State.UnitCount; i++)
            if (State.Units[i].Company == number && State.Units[i].Owner == owner && !added.Contains(i) && InPlace(State.Units[i])) old.Add(i);
        var body = old.Count > 0 ? MainBody(old) : CompanyBody(number, owner);
        if (body.Count == 0) return;
        var coming = added.Where(i => !body.Contains(i) && !body.Exists(o =>
            Vector2.DistanceSquared(PlaceOf(State.Units[o]), PlaceOf(State.Units[i])) <= Beside * Beside)).ToList();
        foreach (int i in coming) StartJoining(i);
    }

    /// <summary>Takes the place of whatever move or attack it was on; work it is doing it finishes first (see <see cref="Occupied(in Unit)"/>).</summary>
    void StartJoining(int index, int unit = 0)
    {
        ref var u = ref State.Units[index];
        EndTrip(ref u);
        u.SupplyDeclined = false;
        u.Joining = JoinPhase.Waiting;
        u.JoinUnit = unit;
        if (!Occupied(u)) Join(ref u);
    }

    /// <summary>In the middle of work that comes before joining: building or repairing, being repaired, refilling, launching drones.</summary>
    static bool Occupied(in Unit u) => u.BuildJob != 0 || u.RepairAt != 0 || u.Resupplying || u.Salvo > 0;

    static void EndJoining(ref Unit u)
    {
        u.Joining = JoinPhase.None;
        u.JoinUnit = 0;
    }

    /// <summary>A support vehicle in reach of a base with something for it: it loads before it leaves.</summary>
    bool StillLoading(in Unit u)
    {
        if (!FullSide(u.Owner) || Data.Units[u.Type].Tender is not { } t) return false;
        bool Gets(in Unit v, int good) => SupplySource(v, good) is { } hub && Spare(hub, good) > 0.5f;
        return u.Store < t.Capacity * LoadedShare && Gets(u, TenderGood(t)) || t.Good2 != null && u.Store2 < t.Capacity2 * LoadedShare && Gets(u, Data.Good(t.Good2));
    }

    /// <summary>Where a joining vehicle is to go now; false if there is nobody to join.</summary>
    bool JoinAim(ref Unit u, out Vector2 at)
    {
        at = u.JoinTo;
        if (u.Company == 0) return true;
        if (u.JoinUnit != 0)
        {
            if (UnitIndex(u.JoinUnit) is >= 0 and var i && State.Units[i].Company == u.Company && State.Units[i].Owner == u.Owner && InPlace(State.Units[i]))
            {
                at = PlaceOf(State.Units[i]);
                return true;
            }
            u.JoinUnit = 0;
        }
        var body = CompanyBody(u.Company, u.Owner);
        if (body.Count == 0) return false;
        at = MiddleOf(body);
        return true;
    }

    /// <summary>One look at a vehicle that is joining: sets it off, sends it after a company that has moved on, and sees whether it is there.</summary>
    void Join(ref Unit u)
    {
        // With nobody else there, the others come to this one.
        if (!JoinAim(ref u, out var at)) { EndJoining(ref u); return; }
        bool same = u.Joining == JoinPhase.OnTheWay && Vector2.DistanceSquared(u.JoinTo, at) <= JoinAgain * JoinAgain;
        if (same && u.Mode == UnitMode.Moving) return;
        // There, or as close as the crowd lets it.
        if (same && (Vector2.DistanceSquared(u.Pos, u.Slot) <= GatherSpacing * GatherSpacing || Vector2.DistanceSquared(u.Pos, at) <= Together * Together)) { EndJoining(ref u); return; }
        // Without the network it takes no new orders; it sets off once it is back in it.
        if (IsOutOfNetwork(u)) return;
        u.Order = UnitOrder.None;
        u.OrderTarget = 0;
        u.Engaged = false;
        u.March = 0;
        u.Pace = 0;
        u.Arrayed = false;
        if (u.Joining == JoinPhase.Waiting && StillLoading(u)) { u.Mode = UnitMode.Idle; return; }
        int goal = Map.Nearest(Map.CellAt(at), 12, Map.Passable);
        if (goal < 0) return;
        u.Joining = JoinPhase.OnTheWay;
        u.JoinTo = at;
        u.Mode = UnitMode.Moving;
        u.GoalCell = goal;
        u.Slot = FreePlace(goal == Map.CellAt(at) ? at : Map.Center(goal), u);
        u.Stuck = 0;
    }

    /// <summary>The nearest place around a point where nobody stands or is headed, off the road, on the side a vehicle comes from first.</summary>
    Vector2 FreePlace(Vector2 at, in Unit u)
    {
        var from = u.Pos - at;
        float first = from.LengthSquared() < 1 ? 0 : MathF.Atan2(from.Y, from.X);
        for (int ring = 0; ring <= 8; ring++)
        {
            int around = Math.Max(1, ring * 6);
            for (int k = 0; k < around; k++)
            {
                float angle = first + (k % 2 == 0 ? k / 2 : -(k + 1) / 2) * MathF.Tau / around;
                var p = at + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * ring * GatherSpacing;
                if (p.X < 1 || p.Y < 1 || p.X >= Map.WorldSize - 1 || p.Y >= Map.WorldSize - 1) continue;
                if (Map.PassableAt(p) && Map.RoadCells[Map.CellAt(p)] == 0 && Map.LineClear(at, p) && !Claimed(p, u.Id)) return p;
            }
        }
        return at;
    }

    bool Claimed(Vector2 p, int except)
    {
        const float room = GatherSpacing * 0.85f;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var o = ref State.Units[i];
            if (o.Id != except && o.Mode != UnitMode.Docked && Vector2.DistanceSquared(PlaceOf(o), p) < room * room) return true;
        }
        return false;
    }

    /// <summary>
    /// Takes those still on their way to a company out of an order given to all the rest of it: they go on, to wherever it is now
    /// headed, and it doesn't wait for them. One that has nearly caught up goes along with the others, and an order to only some of the
    /// company is for exactly those.
    /// </summary>
    void LeaveJoiners(List<int> units)
    {
        List<(int Company, int Owner)>? checkedFor = null;
        for (int k = units.Count - 1; k >= 0; k--)
        {
            ref var u = ref State.Units[units[k]];
            if (u.Joining == JoinPhase.None || u.Company == 0) continue;
            var key = (u.Company, u.Owner);
            if (checkedFor?.Contains(key) != true)
            {
                bool whole = false;
                for (int i = 0; i < State.UnitCount; i++)
                {
                    ref var o = ref State.Units[i];
                    if (o.Company != key.Company || o.Owner != key.Owner || !InPlace(o) || IsOutOfNetwork(o)) continue;
                    whole = units.Contains(i);
                    if (!whole) break;
                }
                if (!whole) continue;
                (checkedFor ??= new()).Add(key);
            }
            var pos = u.Pos;
            if (!units.Exists(i => State.Units[i] is var o && o.Company == key.Company && o.Joining == JoinPhase.None && Vector2.DistanceSquared(o.Pos, pos) <= TakesPart * TakesPart))
                units.RemoveAt(k);
        }
    }

    void TickJoining()
    {
        if (State.Tick % AssignTicks != 0) return;
        foreach (var b in State.Buildings) FollowRally(b);
        bool look = State.Tick % RetryDriveTicks == 0;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Joining == JoinPhase.None || u.Health <= 0) continue;
            // Whatever takes it off its way for a while, it sets off again afterwards.
            if (Occupied(u)) u.Joining = JoinPhase.Waiting;
            else if (look || u.Joining == JoinPhase.Waiting) Join(ref u);
        }
    }
}
