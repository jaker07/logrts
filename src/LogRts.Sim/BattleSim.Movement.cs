using System.Numerics;

namespace LogRts.Sim;

// Unit movement: flow fields for groups, steering around neighbors, and lane-keeping for trucks on roads.
public sealed partial class BattleSim
{
    const float HashCell = 16, LaneOffset = 2.8f, ArriveDistance = 1.5f, DirectRange = 150;

    public readonly FlowFieldCache Fields = new();

    // Spatial hash: linked lists of unit indices per 16 m cell, rebuilt every tick.
    int _hashSize;
    int[] _hashHead = Array.Empty<int>(), _hashNext = Array.Empty<int>();
    Vector2[] _push = Array.Empty<Vector2>();
    /// <summary>The speed each unit driving in the open asked for this tick; 0 for the rest.</summary>
    float[] _wanted = Array.Empty<float>();

    void InitMovement()
    {
        _hashSize = (int)(Map.WorldSize / HashCell) + 1;
        _hashHead = new int[_hashSize * _hashSize];
    }

    /// <summary>Heading 0 faces -Z (Godot's forward); positive turns left, matching rotation about +Y.</summary>
    static Vector2 Direction(float heading) => new(-MathF.Sin(heading), -MathF.Cos(heading));
    static float HeadingOf(Vector2 d) => MathF.Atan2(-d.X, -d.Y);
    static Vector2 RightOf(Vector2 d) => new(-d.Y, d.X);

    static float WrapAngle(float a)
    {
        while (a > MathF.PI) a -= MathF.Tau;
        while (a < -MathF.PI) a += MathF.Tau;
        return a;
    }

    const string OutOfNetworkError = "Out of network: they take no new orders";

    /// <summary>Sends units to a point, to draw up there in their formation.</summary>
    public string? MoveUnits(IReadOnlyList<int> unitIds, Vector2 target, int owner, Placement how = default)
    {
        var units = new List<int>();
        float radius = 0;
        var center = Vector2.Zero;
        bool deaf = false;
        foreach (int id in unitIds)
        {
            int i = UnitIndex(id);
            if (i < 0 || State.Units[i].Owner != owner || OnHaul(State.Units[i])) continue;
            if (IsOutOfNetwork(State.Units[i])) { deaf = true; continue; }
            units.Add(i);
            radius = MathF.Max(radius, StatsOf(State.Units[i]).Radius);
            center += State.Units[i].Pos;
        }
        if (units.Count == 0) return deaf ? OutOfNetworkError : "Trucks follow convoy routes and can't be ordered directly";
        int goal = Map.Nearest(Map.CellAt(target), 12, Map.Passable);
        if (goal < 0) return "Units can't go there";
        if (goal != Map.CellAt(target)) target = Map.Center(goal);

        // A tender off to refill carries on when its company is ordered about; ordered on its own, it obeys.
        if (units.Any(i => !State.Units[i].Resupplying)) units.RemoveAll(i => State.Units[i].Resupplying);
        LeaveJoiners(units);
        // Where there is no way to it, as over water without a bridge, they go as near as they can.
        if (NearestWithWay(units, goal) is var near && near != goal) target = Map.Center(goal = near);
        if (how.Nudge && how.Shape == null && how.Facing == default && Nudge(units, target)) return null;
        foreach (int i in units)
        {
            if (how.Shape is { } shape) State.Units[i].Shape = shape;
            if (how.Spread > 0) State.Units[i].Spread = how.Spread;
        }
        var forward = Facing(units, target, goal, how);
        foreach (var (group, at) in SideBySide(units, target, forward, how)) March(group, at, forward, how.Facing != default);
        return null;
    }

    /// <summary>The goal itself, or if most of some vehicles can't get there, the place nearest to it that they can.</summary>
    int NearestWithWay(List<int> units, int goal)
    {
        var way = Fields.Get(Map, goal, force: true)!;
        int from = -1, cut = 0;
        foreach (int i in units)
        {
            int cell = Map.Nearest(Map.CellAt(State.Units[i].Pos), 20, Map.Passable);
            if (cell < 0 || way.Reaches(cell)) continue;
            cut++;
            if (from < 0) from = cell;
        }
        if (cut * 2 <= units.Count) return goal;
        var around = Fields.Get(Map, from, force: true)!;
        return Map.Nearest(goal, Map.Size, around.Reaches) is >= 0 and var near ? near : goal;
    }

    /// <summary>Whether there is no way for most of some vehicles to a point, so that an order there ends somewhere else.</summary>
    public bool NoWayTo(IReadOnlyList<int> unitIds, Vector2 target)
    {
        var units = unitIds.Select(UnitIndex).Where(i => i >= 0 && !OnHaul(State.Units[i])).ToList();
        int goal = Map.Nearest(Map.CellAt(target), 12, Map.Passable);
        return units.Count > 0 && goal >= 0 && NearestWithWay(units, goal) != goal;
    }

    /// <summary>
    /// Sends vehicles to places around a point, facing a direction. A company goes together; it halts in its formation, or in
    /// ranks: heaviest armor in front, support vehicles behind.
    /// </summary>
    void March(List<int> units, Vector2 target, Vector2 forward, bool turned = false)
    {
        int goal = Map.Nearest(Map.CellAt(target), 12, Map.Passable);
        if (goal < 0) return;
        if (goal != Map.CellAt(target)) target = Map.Center(goal);
        float pace = Pace(units);
        bool together = pace > 0 && units.Count > 1;
        int march = together ? State.NextId++ : 0;
        var (shape, spread) = ShapeOf(units);
        ChooseWay(units, goal, pace);
        foreach (var (i, slot) in Arrange(units, target, forward, shape, spread, together))
        {
            State.Units[i].Shape = shape;
            State.Units[i].Spread = spread;
            SendTo(i, slot, target, forward, goal, pace, march, together || turned);
        }
    }

    void SendTo(int i, Vector2 slot, Vector2 target, Vector2 forward, int goal, float pace, int march, bool arrayed)
    {
        ref var u = ref State.Units[i];
        u.Mode = UnitMode.Moving;
        u.Order = UnitOrder.None;
        u.OrderTarget = 0;
        u.Engaged = false;
        u.Salvo = 0;
        u.Resupplying = false;
        LeaveJob(ref u);
        if (march != 0) u.SupplyDeclined = false;
        u.Slot = slot;
        u.Pace = pace;
        u.March = march;
        u.Depth = Vector2.Dot(slot - target, forward);
        u.Lane = Vector2.Dot(slot - target, RightOf(forward));
        u.Arrayed = arrayed;
        u.Face = HeadingOf(forward);
        u.GoalCell = goal;
        u.Stuck = 0;
    }

    /// <summary>The plain block: rows by rank, each filled from whoever is already farthest forward.</summary>
    List<(int Index, Vector2 At)> Block(List<int> units, Vector2 target, Vector2 forward, float spread, bool together)
    {
        var places = new List<(int, Vector2)>();
        var right = RightOf(forward);
        float spacing = Spacing(units) * spread;
        int columns = BlockColumns(units.Count);

        // Front row first: by rank in a company, then whoever is already farthest forward.
        (int, float) RankOf(int i) => together ? Rank(State.Units[i].Type) : default;
        units = units.OrderBy(RankOf).ThenByDescending(i => Vector2.Dot(State.Units[i].Pos, forward)).ToList();
        // Each rank starts a row of its own.
        int rows = units.GroupBy(RankOf).Sum(g => (g.Count() + columns - 1) / columns);

        // Positions on blocked ground are skipped and made up for in extra rows behind.
        int next = 0;
        for (int row = 0; row < rows * 4 && next < units.Count; row++)
        {
            var rank = RankOf(units[next]);
            var slots = new List<Vector2>();
            for (int c = 0; c < columns && next + slots.Count < units.Count && RankOf(units[next + slots.Count]).Equals(rank); c++)
            {
                int inRank = 0;
                while (inRank < columns && next + inRank < units.Count && RankOf(units[next + inRank]).Equals(rank)) inRank++;
                var p = target + forward * ((rows - 1) * 0.5f - row) * spacing + right * (c - (inRank - 1) * 0.5f) * spacing;
                if (Map.PassableAt(p) && Map.LineClear(target, p)) slots.Add(p);
            }
            var inRow = units.GetRange(next, slots.Count);
            inRow.Sort((a, b) => Vector2.Dot(State.Units[a].Pos, right).CompareTo(Vector2.Dot(State.Units[b].Pos, right)));
            for (int k = 0; k < slots.Count; k++) places.Add((inRow[k], slots[k]));
            next += slots.Count;
        }
        for (; next < units.Count; next++) places.Add((units[next], target));
        return places;
    }

    public void StopUnits(IReadOnlyList<int> unitIds, int owner)
    {
        var halted = new List<int>();
        // Those still on their way to a company that is told to stop go on to where it stops.
        var told = unitIds.Select(UnitIndex).Where(i => i >= 0 && State.Units[i].Owner == owner).ToList();
        LeaveJoiners(told);
        bool onlyTenders = unitIds.All(id => UnitIndex(id) is not (>= 0 and var i) || IsTender(State.Units[i].Type));
        foreach (int id in unitIds)
        {
            int i = UnitIndex(id);
            if (i < 0 || State.Units[i].Owner != owner || OnHaul(State.Units[i])) continue;
            ref var u = ref State.Units[i];
            if (IsOutOfNetwork(u) || !told.Contains(i)) continue;
            if (u.Resupplying && !onlyTenders) continue;
            halted.Add(i);
            u.Resupplying = false;
            u.March = 0;
            u.Arrayed = false;
            u.Order = UnitOrder.None;
            u.OrderTarget = 0;
            u.Engaged = false;
            u.Salvo = 0;
            LeaveJob(ref u);
            if (u.Mode == UnitMode.Moving) u.Mode = UnitMode.Idle;
        }
        // A company doesn't just stop where it is: it draws up.
        if (halted.Count > 1 && Pace(halted) > 0) FormUp(halted);
    }

    void BuildHash()
    {
        var units = State.Units;
        int n = State.UnitCount;
        if (_hashNext.Length < n) { _hashNext = new int[units.Length]; _push = new Vector2[units.Length]; _wanted = new float[units.Length]; }
        Array.Fill(_hashHead, -1);
        for (int i = 0; i < n; i++)
        {
            if (units[i].Mode == UnitMode.Docked) continue;
            int h = (int)(units[i].Pos.Y / HashCell) * _hashSize + (int)(units[i].Pos.X / HashCell);
            _hashNext[i] = _hashHead[h];
            _hashHead[h] = i;
        }
    }

    void TickMovement()
    {
        Fields.BeginTick();
        BuildHash();
        TickPontoons();
        UpdateMarches();
        int n = State.UnitCount;
        for (int i = 0; i < n; i++)
        {
            ref var u = ref State.Units[i];
            _push[i] = Vector2.Zero;
            _wanted[i] = 0;
            u.PrevPos = u.Pos;
            u.PrevHeading = u.Heading;
            if (u.Mode == UnitMode.Docked) continue;
            if (u.Mode == UnitMode.Road) StepRoad(ref u, i);
            else StepOpen(ref u, i);
        }
        for (int i = 0; i < n; i++)
            if (_push[i] != Vector2.Zero) TryMove(ref State.Units[i], _push[i]);
        for (int i = 0; i < n; i++)
            if (_wanted[i] > 0) CheckWedged(ref State.Units[i], _wanted[i]);
    }

    /// <summary>
    /// Gives up when wedged: quickly if already near the destination, slowly otherwise. Judged after neighbors
    /// have shoved, so a unit that is pushed back as fast as it drives doesn't count as getting anywhere.
    /// </summary>
    void CheckWedged(ref Unit u, float speed)
    {
        float before = Vector2.Distance(u.PrevPos, u.Slot);
        if (Vector2.Distance(u.PrevPos, u.Pos) < 0.15f * speed * TickSeconds || (before < 25 && Vector2.Distance(u.Pos, u.Slot) >= before - 0.02f)) u.Stuck += TickSeconds;
        else u.Stuck = MathF.Max(0, u.Stuck - TickSeconds * 0.5f);
        if (u.Stuck > (before < 25 ? 2f : 20f)) u.Mode = UnitMode.Idle;
    }

    /// <summary>Moves a unit, sliding along blocked cells instead of entering them.</summary>
    void TryMove(ref Unit u, Vector2 delta)
    {
        var p = u.Pos + delta;
        // A unit already inside a blocked cell (a building was placed on it) may always move, so it can get out.
        // A truck on a road follows its lane: where a road runs corner to corner, the lane can clip the cell beside it.
        // A pontoon bridge out of turn is as good as blocked, for all of them.
        var alongX = new Vector2(p.X, u.Pos.Y);
        var alongZ = new Vector2(u.Pos.X, p.Y);
        bool free = u.Mode == UnitMode.Road || !Map.PassableAt(u.Pos);
        if ((free || Map.PassableAt(p)) && !KeptOff(u, p)) { }
        else if ((free || Map.PassableAt(alongX)) && !KeptOff(u, alongX)) p = alongX;
        else if ((free || Map.PassableAt(alongZ)) && !KeptOff(u, alongZ)) p = alongZ;
        else return;
        float max = Map.WorldSize - 1;
        u.Pos = new Vector2(Math.Clamp(p.X, 1, max), Math.Clamp(p.Y, 1, max));
    }

    /// <summary>Where a moving unit should head right now; false when it has no way to go this tick.</summary>
    bool FindHeading(ref Unit u, out Vector2 dir)
    {
        dir = default;
        var toSlot = u.Slot - u.Pos;
        float dist = toSlot.Length();
        if (dist < ArriveDistance) { u.Mode = UnitMode.Idle; return false; }
        int cell = Map.CellAt(u.Pos);
        if (!Map.Passable(cell))
        {
            int exit = Map.Nearest(cell, 20, Map.Passable);
            if (exit < 0) return false;
            dir = Vector2.Normalize(Map.Center(exit) - u.Pos);
            return true;
        }
        if (GoesStraight(u)) { dir = toSlot / dist; return true; }
        if (HoldPlace(u, out dir)) return true;

        if (WayOf(u) is not { } field) return false; // waiting for the field to be built
        if (!field.Reaches(cell))
        {
            // The way round is gone: whatever there is now will do.
            if (u.Detour) { u.Detour = false; return false; }
            u.Mode = UnitMode.Idle;
            return false;
        }
        if (cell == u.GoalCell) { dir = toSlot / dist; return true; }
        // Aim for the farthest visible cell along the field, which rounds off the grid's zigzags.
        int c1 = field.Next[cell], c2 = field.Next[c1], c4 = field.Next[field.Next[c2]], c8 = c4;
        for (int k = 0; k < 4; k++) c8 = field.Next[c8];
        int aim = OpenLine(u, Map.Center(c8)) ? c8 : OpenLine(u, Map.Center(c4)) ? c4 : OpenLine(u, Map.Center(c2)) ? c2 : c1;
        var d = Map.Center(aim) - u.Pos;
        dir = d.LengthSquared() < 0.01f ? toSlot / dist : Vector2.Normalize(d);
        return true;
    }

    void StepOpen(ref Unit u, int index)
    {
        ref readonly var s = ref StatsOf(u);
        if (u.Mode == UnitMode.Idle && !Map.PassableAt(u.Pos) && Map.Nearest(Map.CellAt(u.Pos), 20, Map.Passable) is >= 0 and var exit)
        {
            // Something was built on top of it: step aside.
            u.Mode = UnitMode.Moving;
            u.GoalCell = exit;
            u.Slot = Map.Center(exit);
            u.Stuck = 0;
        }
        var dir = Vector2.Zero;
        // At a pontoon bridge the traffic there decides.
        float most = float.MaxValue;
        bool led = _pontoons.Count > 0 && FollowPontoon(ref u, index, out dir, out most), over = u.PontoonStep != PontoonStep.None;
        bool moving = led ? most > 0 : u.Mode == UnitMode.Moving && !u.Engaged && !u.HoldsBack && FindHeading(ref u, out dir);
        var steer = Vector2.Zero;
        var push = Vector2.Zero;
        var right = RightOf(dir);

        int hx = (int)(u.Pos.X / HashCell), hz = (int)(u.Pos.Y / HashCell);
        for (int z = Math.Max(0, hz - 1); z <= Math.Min(_hashSize - 1, hz + 1); z++)
            for (int x = Math.Max(0, hx - 1); x <= Math.Min(_hashSize - 1, hx + 1); x++)
                for (int j = _hashHead[z * _hashSize + x]; j >= 0; j = _hashNext[j])
                {
                    if (j == index) continue;
                    ref var o = ref State.Units[j];
                    var d = o.Pos - u.Pos;
                    float reach = s.Radius + StatsOf(o).Radius, look = reach + 8, dd = d.LengthSquared();
                    if (dd > look * look) continue;
                    float dist = MathF.Sqrt(dd);
                    if (dist < reach)
                    {
                        // Exactly overlapping units still need a direction to part in.
                        var away = dist > 0.01f ? -d / dist : Direction(index * 2.4f);
                        // Trucks keep to their lane, and those on or at a pontoon bridge have to get over, so the other vehicle does all the yielding.
                        push += away * (reach - dist) * (over ? 0 : o.Mode == UnitMode.Road || o.PontoonStep != PontoonStep.None ? 0.9f : 0.45f);
                    }
                    if (!moving || led || Vector2.Dot(dir, d) <= 0) continue;
                    float side = Vector2.Dot(right, d);
                    if (MathF.Abs(side) > reach + 1) continue;
                    bool sameWay = o.Speed > u.Speed * 0.7f && Vector2.Dot(Direction(o.Heading), dir) > 0.7f;
                    float sign = MathF.Abs(side) < 0.1f ? 1 : MathF.Sign(side);
                    steer -= right * sign * (1 - dist / look) * (sameWay ? 0.3f : 1.1f);
                }

        if (moving)
        {
            var wanted = dir + steer;
            if (wanted.LengthSquared() > 0.01f) dir = Vector2.Normalize(wanted);
            int cell = Map.CellAt(u.Pos);
            float speed = (led ? s.Speed : MarchSpeed(u, s.Speed)) * SpeedFactor(u) * (IsJamming(u) ? Data.Units[u.Type].Jammer!.SpeedFactor : 1) * (Map.RoadCells[cell] != 0 ? 1 : s.OffRoadFactor) * (Map.GroundAt(cell) switch { Ground.Forest => 0.7f, Ground.Ford => Data.Rules.FordSpeed, _ => 1 });
            speed = MathF.Min(speed, led ? most : 1 + Vector2.Distance(u.Pos, u.Slot) * 0.8f);
            Advance(ref u, s, dir, speed);
            if (!led) _wanted[index] = speed;
        }
        else if (u.Arrayed && u.Mode == UnitMode.Idle && u.Speed <= 0 && !u.Engaged && u.OrderTarget == 0)
        {
            // Drawn up: turn to face the way the company was heading.
            float turn = WrapAngle(u.Face - u.Heading), max = s.TurnRate * TickSeconds;
            u.Heading = WrapAngle(u.Heading + Math.Clamp(turn, -max, max));
        }
        else if (u.Speed > 0)
        {
            u.Speed = MathF.Max(0, u.Speed - s.Accel * 2 * TickSeconds);
            TryMove(ref u, Direction(u.Heading) * u.Speed * TickSeconds);
        }

        float length = push.Length();
        if (length > 1.2f) push *= 1.2f / length;
        _push[index] = push;
    }

    /// <summary>Turns toward a direction and drives forward, slowing down for sharp turns.</summary>
    void Advance(ref Unit u, in ResolvedStats.UnitStats s, Vector2 dir, float speed)
    {
        float turn = WrapAngle(HeadingOf(dir) - u.Heading), maxTurn = s.TurnRate * TickSeconds;
        u.Heading = WrapAngle(u.Heading + Math.Clamp(turn, -maxTurn, maxTurn));
        float target = speed * MathF.Max(0, MathF.Cos(turn));
        float change = s.Accel * TickSeconds;
        u.Speed += Math.Clamp(target - u.Speed, -change * 2.5f, change);
        TryMove(ref u, Direction(u.Heading) * u.Speed * TickSeconds);
    }

    /// <summary>Center of the right-hand lane at a point of a road path, following the smoothed line of the road.</summary>
    Vector2 LanePoint(int[] path, int k)
    {
        Vector2 At(int i) => RoadGeometry.SmoothedPoint(path.Length, j => Map.Center(path[j]), i);
        var along = At(Math.Min(path.Length - 1, k + 1)) - At(Math.Max(0, k - 1));
        return At(k) + (along.LengthSquared() < 0.01f ? Vector2.Zero : RightOf(Vector2.Normalize(along)) * LaneOffset);
    }

    void StepRoad(ref Unit u, int index)
    {
        ref readonly var s = ref StatsOf(u);
        float most = float.MaxValue;
        if (_pontoons.Count > 0 && FollowPontoonByRoad(ref u, ref most, out var dir)) { Advance(ref u, s, dir, s.Speed * SpeedFactor(u)); return; }
        if (u.Path == null || u.PathPos >= u.Path.Length) { u.Speed = 0; return; }
        var target = LanePoint(u.Path, u.PathPos);
        while (Vector2.DistanceSquared(u.Pos, target) < 5 * 5)
        {
            if (++u.PathPos >= u.Path.Length) return; // arrived; the convoy logic takes over
            target = LanePoint(u.Path, u.PathPos);
        }

        var forward = Direction(u.Heading);
        float speed = MathF.Min(most, s.Speed * SpeedFactor(u));
        // A convoy drives together, until its carriers have to get away.
        if (u.Pace > 0 && !u.Retreating && !(u.Convoy != 0 && ConvoyThreatened(u.Route, u.Convoy))) speed = MathF.Min(speed, u.Pace);
        int hx = (int)(u.Pos.X / HashCell), hz = (int)(u.Pos.Y / HashCell);
        for (int z = Math.Max(0, hz - 1); z <= Math.Min(_hashSize - 1, hz + 1); z++)
            for (int x = Math.Max(0, hx - 1); x <= Math.Min(_hashSize - 1, hx + 1); x++)
                for (int j = _hashHead[z * _hashSize + x]; j >= 0; j = _hashNext[j])
                {
                    ref var o = ref State.Units[j];
                    if (j == index || o.Mode != UnitMode.Road) continue;
                    var d = o.Pos - u.Pos;
                    float ahead = Vector2.Dot(d, forward);
                    if (ahead <= 0.5f || ahead > 26 || MathF.Abs(Vector2.Dot(d, RightOf(forward))) > 2.4f || Vector2.Dot(Direction(o.Heading), forward) < 0.5f) continue;
                    // Keep a truck length plus a gap behind the one in front.
                    speed = MathF.Min(speed, MathF.Max(0, o.Speed + (ahead - 15) * 0.7f));
                }
        Advance(ref u, s, Vector2.Normalize(target - u.Pos), speed);
    }
}
