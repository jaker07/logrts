using System.Numerics;

namespace LogRts.Sim;

// Traffic on pontoon bridges. Only so many vehicles are on one at a time, all going the same way. The others wait in a
// loose crowd to the right of the way in, so that those coming off have room; the nearest goes next. When vehicles wait at
// both ends, each end sends a few and then lets the other have its turn. Nobody stops or turns round on a pontoon: whatever a
// vehicle's orders are, it first drives off at the far end. Vehicles at an end can also give up the wait and go round.
public sealed partial class BattleSim
{
    /// <summary>How near an end a vehicle joins the queue, where those waiting stand, how far a truck keeps back on the road, and how
    /// far off the end is clear again.</summary>
    const float QueueReach = 45, StandBack = 20, StandAside = 9, LaneBack = 14, ClearOff = 20;
    /// <summary>One that may go but doesn't get there gives its place back; and one leaving has priority at most this long.</summary>
    const float EnterSeconds = 15, LeaveSeconds = 6;
    const int LookAgainTicks = 50, LookAhead = 7;

    sealed class PontoonTraffic
    {
        public required Bridge Bridge;
        public int[] Line = Array.Empty<int>();
        /// <summary>By end: the middle of the bank, the way off the bridge there, and where those waiting to get on gather.</summary>
        public readonly Vector2[] Bank = new Vector2[2], Off = new Vector2[2], Stand = new Vector2[2];
        // This tick.
        public readonly int[] Waiting = new int[2], First = new int[2];
        public readonly float[] FirstAt = new float[2];
        public int Busy;
    }

    readonly List<PontoonTraffic> _pontoons = new();
    /// <summary>By map cell: which pontoon's deck it is, or -1. Empty as long as there is none.</summary>
    int[] _pontoonAt = Array.Empty<int>();
    /// <summary>Every cell of those decks, for the ways that go round them.</summary>
    readonly List<int> _pontoonCells = new();

    int PontoonOn(Vector2 at) => _pontoons.Count == 0 ? -1 : _pontoonAt[Map.CellAt(at)];

    void RefreshPontoons()
    {
        _pontoons.Clear();
        _pontoonCells.Clear();
        foreach (var bridge in State.Bridges)
        {
            if (bridge.Kind != BridgeKind.Pontoon || bridge.Line.Count < 3) continue;
            if (_pontoons.Count == 0)
            {
                if (_pontoonAt.Length != Map.Deck.Length) _pontoonAt = new int[Map.Deck.Length];
                Array.Fill(_pontoonAt, -1);
            }
            var p = new PontoonTraffic { Bridge = bridge, Line = bridge.Line.ToArray() };
            var along = Vector2.Normalize(Map.Center(p.Line[^1]) - Map.Center(p.Line[0]));
            for (int end = 0; end < 2; end++)
            {
                p.Bank[end] = Map.Center(end == 0 ? p.Line[0] : p.Line[^1]);
                p.Off[end] = end == 0 ? -along : along;
                // To the right of those driving on, if there is room.
                var back = p.Bank[end] + p.Off[end] * StandBack;
                var aside = back + RightOf(-p.Off[end]) * StandAside;
                p.Stand[end] = Map.PassableAt(aside) || !Map.PassableAt(back) ? aside : back;
            }
            foreach (int c in bridge.Cells) _pontoonAt[c] = _pontoons.Count;
            _pontoonCells.AddRange(bridge.Cells);
            _pontoons.Add(p);
        }
    }

    // ---- Which way to take ----

    /// <summary>The way a vehicle drives by.</summary>
    FlowField? WayOf(in Unit u) => Fields.Get(Map, u.GoalCell, closed: u.Detour ? _pontoonCells : null);

    /// <summary>The seconds until so many vehicles have gone over a pontoon.</summary>
    float QueueSeconds(PontoonTraffic p, int vehicles) => vehicles * SecondsEach(p);

    /// <summary>One vehicle every so often, when it is busy: the time over it and off the far end, shared by those on it together.</summary>
    float SecondsEach(PontoonTraffic p) => (WaterMeters(p.Line) + 30) / 7 / Data.Rules.Bridge.Pontoon.Vehicles;

    /// <summary>What a queue adds to the way of a truck, in cells of road.</summary>
    float QueueCells(int cell)
    {
        if (_pontoons.Count == 0 || _pontoonAt[cell] is not (>= 0 and var k)) return 0;
        var p = _pontoons[k];
        const float TruckSpeed = 12;
        return QueueSeconds(p, p.Waiting[0] + p.Waiting[1] + 1) * TruckSpeed / MapState.CellSize / Math.Max(1, p.Line.Length - 2);
    }

    /// <summary>The first pontoon on a way from a cell to its goal, or null.</summary>
    PontoonTraffic? PontoonOnWay(FlowField way, int cell)
    {
        for (int steps = 0; way.Reaches(cell) && steps < Map.Size * 8; steps++)
        {
            if (_pontoonAt[cell] is >= 0 and var k) return _pontoons[k];
            if (cell == way.Goal) return null;
            cell = way.Next[cell];
        }
        return null;
    }

    /// <summary>Whether going round is quicker for vehicles than the pontoon on their way, with those before them in the queue.</summary>
    bool RoundIsQuicker(Vector2 from, int goal, float speed, int before, int count, float margin, bool force)
    {
        if (_pontoons.Count == 0) return false;
        int cell = Map.Nearest(Map.CellAt(from), 20, Map.Passable);
        if (cell < 0 || Fields.Get(Map, goal, force) is not { } way || PontoonOnWay(way, cell) is not { } p) return false;
        if (Fields.Get(Map, goal, force, _pontoonCells) is not { } round || !round.Reaches(cell)) return false;
        // On a road a cell costs 7, and that is where a vehicle makes its full speed.
        float Seconds(FlowField f) => f.CostFrom(cell) / 7f * MapState.CellSize / MathF.Max(1, speed);
        if (before < 0) before = p.Waiting[0] + p.Waiting[1] + p.Busy;
        return Seconds(round) + margin < Seconds(way) + QueueSeconds(p, before + count);
    }

    /// <summary>For vehicles that are sent off together: all of them over the pontoon, or all of them round.</summary>
    void ChooseWay(List<int> units, int goal, float pace)
    {
        bool round = false;
        if (_pontoons.Count > 0)
        {
            var middle = units.Aggregate(Vector2.Zero, (sum, i) => sum + State.Units[i].Pos) / units.Count;
            var from = State.Units[units.MinBy(i => Vector2.DistanceSquared(State.Units[i].Pos, middle))].Pos;
            float speed = pace > 0 ? pace : units.Min(i => StatsOf(State.Units[i]).Speed);
            round = RoundIsQuicker(from, goal, speed, -1, units.Count, 0, force: true);
        }
        foreach (int i in units) State.Units[i].Detour = round;
    }

    // ---- The queue ----

    /// <summary>Whether a straight line soon runs over a pontoon, and which.</summary>
    int PontoonOnLine(Vector2 from, Vector2 to)
    {
        var way = to - from;
        float length = way.Length();
        for (float d = 4; d < length; d += 4)
            if (PontoonOn(from + way * (d / length)) is >= 0 and var k) return k;
        return -1;
    }

    /// <summary>The pontoon a vehicle near one is about to drive onto, or -1.</summary>
    int HeadsOnto(in Unit u)
    {
        if (u.Mode == UnitMode.Road)
        {
            if (u.Path == null) return -1;
            for (int k = u.PathPos; k < Math.Min(u.Path.Length, u.PathPos + LookAhead); k++)
                if (_pontoonAt[u.Path[k]] is >= 0 and var over) return over;
            return -1;
        }
        if (u.Mode != UnitMode.Moving || u.Engaged || u.HoldsBack) return -1;
        if (GoesStraight(u)) return PontoonOnLine(u.Pos, u.Slot);
        int cell = Map.CellAt(u.Pos);
        if (WayOf(u) is not { } way || !way.Reaches(cell)) return -1;
        for (int k = 0; k < LookAhead; k++)
            if (_pontoonAt[cell = way.Next[cell]] is >= 0 and var on) return on;
        return -1;
    }

    /// <summary>Close enough to where it is going to drive there directly.</summary>
    bool GoesStraight(in Unit u) => Vector2.DistanceSquared(u.Pos, u.Slot) < DirectRange * DirectRange && OpenLine(u, u.Slot);

    /// <summary>Nothing in the way of a straight line, which for one that goes round a pontoon includes the pontoon.</summary>
    bool OpenLine(in Unit u, Vector2 to) => Map.LineClear(u.Pos, to) && !(u.Detour && _pontoons.Count > 0 && PontoonOnLine(u.Pos, to) >= 0);

    int EndNear(PontoonTraffic p, Vector2 at) => Vector2.DistanceSquared(at, p.Bank[0]) <= Vector2.DistanceSquared(at, p.Bank[1]) ? 0 : 1;

    static void LeaveQueue(ref Unit u) { u.Pontoon = 0; u.PontoonStep = PontoonStep.None; u.PontoonSince = 0; }

    void TickPontoons()
    {
        foreach (var p in _pontoons)
        {
            p.Busy = p.Waiting[0] = p.Waiting[1] = 0;
            p.First[0] = p.First[1] = -1;
        }
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (_pontoons.Count == 0 || u.Mode == UnitMode.Docked) { if (u.Pontoon != 0) LeaveQueue(ref u); continue; }
            int on = PontoonOn(u.Pos);
            if (on >= 0)
            {
                var p = _pontoons[on];
                // One that was put there some other way goes off at the nearer end, if nobody else is on it.
                if (p.Busy == 0 && (u.Pontoon != p.Bridge.Id || u.PontoonStep != PontoonStep.Crossing && u.PontoonStep != PontoonStep.Entering) && !AnyoneOn(p, i))
                    p.Bridge.Side = 1 - EndNear(p, u.Pos);
                if (u.PontoonStep != PontoonStep.Crossing || u.Pontoon != p.Bridge.Id) u.PontoonSince = State.Tick;
                u.Pontoon = p.Bridge.Id;
                u.PontoonStep = PontoonStep.Crossing;
                p.Busy++;
                continue;
            }
            if (u.PontoonStep != PontoonStep.None)
            {
                int id = u.Pontoon;
                var p = _pontoons.Find(p => p.Bridge.Id == id);
                float since = (State.Tick - u.PontoonSince) * TickSeconds;
                if (p == null) LeaveQueue(ref u);
                else if (u.PontoonStep == PontoonStep.Crossing) { u.PontoonStep = PontoonStep.Leaving; u.PontoonSince = State.Tick; }
                else if (u.PontoonStep == PontoonStep.Leaving)
                {
                    if (since > LeaveSeconds || Vector2.Distance(u.Pos, p.Bank[EndNear(p, u.Pos)]) > ClearOff) LeaveQueue(ref u);
                }
                else if (since > EnterSeconds || HeadsOnto(u) is not (>= 0 and var still) || _pontoons[still] != p) LeaveQueue(ref u);
                else p.Busy++;
                if (u.PontoonStep != PontoonStep.None) continue;
            }
            Queue(ref u, i);
        }
        foreach (var p in _pontoons) Admit(p);
    }

    bool AnyoneOn(PontoonTraffic p, int except)
    {
        for (int i = 0; i < State.UnitCount; i++)
            if (i != except && State.Units[i].Pontoon == p.Bridge.Id && State.Units[i].PontoonStep is PontoonStep.Entering or PontoonStep.Crossing) return true;
        return false;
    }

    /// <summary>Lines a vehicle up if it is at an end of a pontoon it wants to go over.</summary>
    void Queue(ref Unit u, int index)
    {
        bool near = false;
        foreach (var p in _pontoons)
            near |= Vector2.DistanceSquared(u.Pos, p.Bank[EndNear(p, u.Pos)]) < QueueReach * QueueReach;
        if (!near || HeadsOnto(u) is not (>= 0 and var k)) { LeaveQueue(ref u); return; }
        var wanted = _pontoons[k];
        int end = EndNear(wanted, u.Pos);
        float away = Vector2.Distance(u.Pos, wanted.Bank[end]);
        if (away > QueueReach) { LeaveQueue(ref u); return; }
        u.Pontoon = wanted.Bridge.Id;
        if (u.PontoonSince == 0) u.PontoonSince = Math.Max(1, State.Tick);
        // Now and then it looks whether another way has become quicker; those at the front of the queue have the least reason to.
        if (u.Mode == UnitMode.Moving && !u.Detour && (State.Tick + u.Id) % LookAgainTicks == 0)
        {
            int before = 0;
            for (int j = 0; j < State.UnitCount; j++)
                if (j != index && State.Units[j].Pontoon == u.Pontoon && State.Units[j].PontoonStep != PontoonStep.Leaving
                    && (State.Units[j].PontoonStep != PontoonStep.None || Vector2.Distance(State.Units[j].Pos, wanted.Bank[EndNear(wanted, State.Units[j].Pos)]) < away)) before++;
            if (RoundIsQuicker(u.Pos, u.GoalCell, StatsOf(u).Speed, before, 1, 10, force: false))
            {
                // By itself: its company's formation would pull it back to the pontoon.
                u.Detour = true;
                u.March = 0;
                u.Pace = 0;
                LeaveQueue(ref u);
                return;
            }
        }
        wanted.Waiting[end]++;
        if (wanted.First[end] >= 0 && away >= wanted.FirstAt[end]) return;
        wanted.First[end] = index;
        wanted.FirstAt[end] = away;
    }

    /// <summary>Lets the next one go, if there is room for it: one a tick.</summary>
    void Admit(PontoonTraffic p)
    {
        var rules = Data.Rules.Bridge.Pontoon;
        var b = p.Bridge;
        int other = 1 - b.Side;
        if (p.Waiting[other] > 0 && (p.Waiting[b.Side] == 0 || b.Passed >= rules.Turn))
        {
            // The other end's turn, once this one's are off.
            if (p.Busy > 0) return;
            b.Side = other;
            b.Passed = 0;
        }
        if (p.Busy >= rules.Vehicles || p.Waiting[b.Side] == 0) return;
        ref var u = ref State.Units[p.First[b.Side]];
        u.PontoonStep = PontoonStep.Entering;
        u.PontoonSince = State.Tick;
        p.Waiting[b.Side]--;
        p.Busy++;
        b.Passed++;
    }

    PontoonTraffic? TrafficOf(in Unit u)
    {
        if (u.Pontoon == 0) return null;
        foreach (var p in _pontoons) if (p.Bridge.Id == u.Pontoon) return p;
        return null;
    }

    /// <summary>Nobody gets onto a pontoon out of turn, not even shoved.</summary>
    bool KeptOff(in Unit u, Vector2 to) =>
        _pontoons.Count > 0 && _pontoonAt[Map.CellAt(to)] is >= 0 and var k && _pontoonAt[Map.CellAt(u.Pos)] != k
        && !(u.Pontoon == _pontoons[k].Bridge.Id && u.PontoonStep is PontoonStep.Entering or PontoonStep.Crossing);

    /// <summary>The way along the deck to the far end, or onto it from the bank.</summary>
    Vector2 AlongDeck(PontoonTraffic p, Vector2 at)
    {
        int step = p.Bridge.Side == 0 ? 1 : -1, near = 0;
        float best = float.MaxValue;
        for (int k = 0; k < p.Line.Length; k++)
            if (Vector2.DistanceSquared(Map.Center(p.Line[k]), at) is var d && d < best) { best = d; near = k; }
        int next = near + step;
        // At the far bank, straight on.
        var aim = next >= 0 && next < p.Line.Length ? Map.Center(p.Line[next]) : Map.Center(p.Line[near]) + p.Off[1 - p.Bridge.Side] * 16;
        return Vector2.Normalize(aim - at);
    }

    /// <summary>What a pontoon asks of a vehicle that isn't on a supply line: where to head, and how fast at most. False where it can do as it likes.</summary>
    bool FollowPontoon(ref Unit u, int index, out Vector2 dir, out float most)
    {
        dir = default;
        most = float.MaxValue;
        if (TrafficOf(u) is { } p)
        {
            switch (u.PontoonStep)
            {
                case PontoonStep.Crossing:
                    dir = AlongDeck(p, u.Pos);
                    return true;
                case PontoonStep.Entering:
                    var bank = p.Bank[p.Bridge.Side];
                    var to = Vector2.Distance(u.Pos, bank) < 6 ? AlongDeck(p, bank) : bank - u.Pos;
                    dir = Vector2.Normalize(to);
                    return Map.LineClear(u.Pos, bank);
                case PontoonStep.None:
                    var stand = p.Stand[EndNear(p, u.Pos)];
                    float left = Vector2.Distance(u.Pos, stand);
                    most = left < 6 || BehindAnother(u, index, stand) ? 0 : 1 + (left - 5) * 0.8f;
                    dir = left < 0.1f ? Direction(u.Heading) : (stand - u.Pos) / left;
                    // From behind a house or a bend of the bank it takes its usual way.
                    return most == 0 || Map.LineClear(u.Pos, stand);
            }
            return false;
        }
        if (u.Mode != UnitMode.Idle || u.OrderTarget != 0) return false;
        // Standing right at the end of one that is in use: out of the way.
        foreach (var other in _pontoons)
        {
            if (other.Busy + other.Waiting[0] + other.Waiting[1] == 0) continue;
            int end = EndNear(other, u.Pos);
            var away = u.Pos - other.Bank[end];
            if (away.LengthSquared() > 14 * 14) continue;
            dir = Vector2.Normalize(other.Off[end] + RightOf(-other.Off[end]) * (Vector2.Dot(away, RightOf(-other.Off[end])) >= 0 ? 1 : -1));
            most = 4;
            return true;
        }
        return false;
    }

    /// <summary>Whether one that is waiting too stands right before it.</summary>
    bool BehindAnother(in Unit u, int index, Vector2 stand)
    {
        var way = stand - u.Pos;
        float radius = StatsOf(u).Radius;
        for (int j = 0; j < State.UnitCount; j++)
        {
            ref var o = ref State.Units[j];
            if (j == index || o.Pontoon != u.Pontoon || o.PontoonStep != PontoonStep.None) continue;
            var d = o.Pos - u.Pos;
            float reach = radius + StatsOf(o).Radius + 2;
            if (d.LengthSquared() < reach * reach && Vector2.Dot(d, way) > 0.6f * d.Length() * way.Length()) return true;
        }
        return false;
    }

    /// <summary>The same for a truck on its road. True if it is being driven over the deck, whatever its own path says.</summary>
    bool FollowPontoonByRoad(ref Unit u, ref float most, out Vector2 dir)
    {
        dir = default;
        if (TrafficOf(u) is not { } p) return false;
        if (u.PontoonStep == PontoonStep.None)
        {
            most = MathF.Max(0, (Vector2.Distance(u.Pos, p.Bank[EndNear(p, u.Pos)]) - LaneBack) * 0.7f);
            return false;
        }
        if (u.PontoonStep != PontoonStep.Crossing) return false;
        // Its own path will do if it leads off at the right end.
        if (u.Path != null)
            for (int k = u.PathPos; k < u.Path.Length; k++)
                if (_pontoonAt[u.Path[k]] < 0)
                {
                    if (EndNear(p, Map.Center(u.Path[k])) != p.Bridge.Side) return false;
                    break;
                }
        dir = AlongDeck(p, u.Pos);
        return true;
    }
}
