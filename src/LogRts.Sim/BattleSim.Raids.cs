using System.Numerics;

namespace LogRts.Sim;

/// <summary>A group of enemy raiders and what it is after.</summary>
public sealed class Raid
{
    public int Id { get; set; }
    public Vector2 Target { get; set; }
    /// <summary>The depot being attacked, or 0 when lying in wait by a road.</summary>
    public int TargetBuilding { get; set; }
    /// <summary>Ticks spent with nothing to shoot at.</summary>
    public int Quiet { get; set; }
    /// <summary>Set for an assault on the headquarters.</summary>
    public bool Assault { get; set; }
}

// Raids come in from the map edge on the setup's schedule and go for the player's depots and convoy roads.
public sealed partial class BattleSim
{
    const int RaidThinkTicks = 20, RaidPatienceTicks = 900;
    const float RaidClearance = 300;

    void TickRaids()
    {
        var specs = State.Setup.Raids;
        for (int i = 0; i < specs.Count; i++)
        {
            if (State.Tick < State.RaidDue[i]) continue;
            State.RaidDue[i] = specs[i].EverySeconds > 0 ? State.RaidDue[i] + (long)(specs[i].EverySeconds / TickSeconds) : long.MaxValue;
            SpawnRaid(specs[i]);
        }
        if (State.Tick % RaidThinkTicks == 0)
            for (int i = State.Raids.Count - 1; i >= 0; i--) Think(State.Raids[i]);
    }

    int Raiders()
    {
        int n = 0;
        for (int i = 0; i < State.UnitCount; i++)
            if (State.Units[i].Raid != 0) n++;
        return n;
    }

    /// <summary>A passable point on a map edge that can reach the base and isn't right beside anything of the player's.</summary>
    Vector2? RaidEntry()
    {
        var hq = _hubs.Find(h => h.Owner == Owners.Player && Def(h).Id == "headquarters");
        var home = hq != null ? hq.Center : Map.Center(Map.Index(Map.StartX, Map.StartZ));
        int goal = Map.Nearest(Map.CellAt(home), 12, Map.Passable);
        if (goal < 0) return null;
        var reach = new FlowField();
        reach.Build(Map, goal);
        for (int attempt = 0; attempt < 40; attempt++)
        {
            int edge = State.Rng.Int(0, 4), along = State.Rng.Int(8, Map.Size - 8);
            int x = edge == 0 ? 3 : edge == 1 ? Map.Size - 4 : along, z = edge == 2 ? 3 : edge == 3 ? Map.Size - 4 : along;
            int cell = Map.Nearest(Map.Index(x, z), 6, c => Map.Passable(c) && reach.Reaches(c));
            if (cell < 0) continue;
            var p = Map.Center(cell);
            if (_hubs.Any(h => h.Owner == Owners.Player && h.EntryPoint == null && Vector2.Distance(h.Center, p) < RaidClearance)) continue;
            return p;
        }
        return null;
    }

    void SpawnRaid(RaidSpec spec)
    {
        if (Raiders() >= State.Setup.MaxRaiders || RaidEntry() is not { } entry) return;
        var raid = new Raid { Id = State.NextId++, Assault = spec.Target == "headquarters" };
        var spots = SpawnSpots(entry, 0, 11).GetEnumerator();
        var ids = new List<int>();
        foreach (var f in spec.Units)
            for (int i = 0; i < f.Count && spots.MoveNext(); i++)
            {
                int unit = AddUnit(Data.Unit(f.Unit), Owners.Enemy, spots.Current, 0);
                State.Units[unit].Raid = raid.Id;
                ids.Add(State.Units[unit].Id);
            }
        State.Raids.Add(raid);
        PickTarget(raid);
        AttackMove(ids, raid.Target, Owners.Enemy);
    }

    /// <summary>A depot, or a spot along a convoy's road. With neither, a supply road into the base.</summary>
    void PickTarget(Raid raid)
    {
        var depots = _hubs.Where(h => h.Owner == Owners.Player && h.EntryPoint == null && Def(h).Id != "headquarters").ToList();
        var roads = State.Routes.Select(RouteCells).OfType<int[]>().ToList();
        raid.Quiet = 0;
        raid.TargetBuilding = 0;
        if (raid.Assault && _hubs.Find(h => h.Owner == Owners.Player && Def(h).Id == "headquarters") is { } home)
        {
            raid.TargetBuilding = home.Id;
            raid.Target = home.Center;
            return;
        }
        int choices = depots.Count + roads.Count;
        if (choices > 0)
        {
            int pick = State.Rng.Int(0, choices);
            if (pick < depots.Count)
            {
                raid.TargetBuilding = depots[pick].Id;
                raid.Target = depots[pick].Center;
                return;
            }
            var road = roads[pick - depots.Count];
            raid.Target = Map.Center(road[(int)(road.Length * State.Rng.Range(0.25f, 0.75f))]);
            return;
        }
        var hubs = _hubs.Where(h => h.Owner == Owners.Player).ToList();
        var hq = hubs.Find(h => Def(h).Id == "headquarters");
        var entries = hubs.Where(h => h.EntryPoint != null).ToList();
        if (hq != null && entries.Count > 0 && RoadPath(RoadAccess(entries[State.Rng.Int(0, entries.Count)]), hq) is { } supply)
            raid.Target = Map.Center(supply[supply.Length / 2]);
        else if (hubs.Count > 0) raid.Target = hubs[State.Rng.Int(0, hubs.Count)].Center;
    }

    void Think(Raid raid)
    {
        var members = new List<int>();
        bool fighting = false;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Raid != raid.Id) continue;
            members.Add(u.Id);
            fighting |= u.Target != 0;
        }
        if (members.Count == 0) { State.Raids.Remove(raid); return; }

        bool gone = raid.TargetBuilding != 0 && FindBuilding(raid.TargetBuilding) == null;
        raid.Quiet = fighting ? 0 : raid.Quiet + RaidThinkTicks;
        if (gone || raid.Quiet >= RaidPatienceTicks)
        {
            PickTarget(raid);
            AttackMove(members, raid.Target, Owners.Enemy);
            return;
        }
        // Anyone left behind, or done with a fight short of the target, gets going again.
        var idle = members.Where(id =>
        {
            var u = State.Units[UnitIndex(id)];
            return u.Mode == UnitMode.Idle && u.Target == 0 && Vector2.Distance(u.Pos, raid.Target) > 90;
        }).ToList();
        if (idle.Count > 0) AttackMove(idle, raid.Target, Owners.Enemy);
    }

    /// <summary>The road cells a route's trucks drive, or null if the two ends aren't connected.</summary>
    public int[]? RouteCells(ConvoyRoute route) =>
        FindBuilding(route.From) is { } from && FindBuilding(route.To) is { } to ? RoadPath(RoadAccess(from), to) : null;
}
