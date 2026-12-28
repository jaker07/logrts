using System.Numerics;

namespace LogRts.Sim;

/// <summary>
/// How a group is to draw up where it is sent. The default is as before: in the formation it has, facing the way it arrives.
/// Nudge moves one that is drawn up already a short way without rearranging it. Whole draws several companies up as one body.
/// </summary>
public readonly record struct Placement(Vector2 Facing = default, float Spread = 0, Formation? Shape = null, bool Nudge = false, bool Whole = false);

/// <summary>Where a vehicle would stand if an order were given.</summary>
public readonly record struct PlannedPlace(int Unit, Vector2 At, float Face, bool Support, bool Hidden);

// The player's formations: a road column, a defensive line and an attack wedge. Each is a set of places around a middle, given out
// by what a vehicle is for: fighting vehicles in front, scouts at the ends, drone launchers behind them, then command post and
// jammer, whose reach is to cover the front, and everything that carries or repairs at the back.
public sealed partial class BattleSim
{
    /// <summary>The farthest apart a formation can be drawn, as a multiple of its normal spacing.</summary>
    public const float MostSpread = 3;
    /// <summary>A company that is drawn up and sent no farther than this keeps its places.</summary>
    const float NudgeDistance = 50;
    /// <summary>The most vehicles in one row of a line, and in one chevron of a wedge.</summary>
    const int LongestRow = 12, LongestWedge = 11;
    /// <summary>A company this short drives in single file.</summary>
    const int SingleFile = 6;
    /// <summary>How far ahead of the company's middle its vehicles aim while holding their places, and how far from it they still do.</summary>
    const float HoldAhead = 30, HoldWithin = 150;

    enum Station { Front, Flank, Fire, Center, Rear }

    readonly Dictionary<int, (Vector2 Sum, int Count, int Goal, bool Detour)> _middles = new();
    /// <summary>For each company marching in line or wedge: a point on the way ahead of its middle, and the way it runs there.</summary>
    readonly Dictionary<int, (Vector2 At, Vector2 Way)> _guides = new();

    Station StationOf(int type)
    {
        var def = Data.Units[type];
        if (def.Drones != null) return Station.Fire;
        if (def.Role is "command" or "jammer") return Station.Center;
        if (IsSupport(type) || def.Weapon == null) return Station.Rear;
        return def.Sight >= 300 ? Station.Flank : Station.Front;
    }

    float Spacing(List<int> units) => units.Max(i => StatsOf(State.Units[i]).Radius) * 2 + 2.5f;
    static int BlockColumns(int count) => (int)MathF.Ceiling(MathF.Sqrt(count * 1.5f));

    /// <summary>The formation most of a group is in, and how far apart it stands.</summary>
    (Formation Shape, float Spread) ShapeOf(List<int> units)
    {
        if (units.Count == 0) return (Formation.Block, 1);
        var most = units.GroupBy(i => (State.Units[i].Shape, Spread: MathF.Max(1, State.Units[i].Spread))).OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Shape).ThenBy(g => g.Key.Spread).First().Key;
        return (most.Shape, most.Spread);
    }

    /// <summary>The formation of the selected vehicles.</summary>
    public Formation ShapeOf(IReadOnlyList<int> unitIds) => ShapeOf(unitIds.Select(UnitIndex).Where(i => i >= 0).ToList()).Shape;

    /// <summary>A newcomer takes on the formation of the company it joins.</summary>
    void TakeShape(int index, List<int> company)
    {
        if (company.Count == 0) return;
        (State.Units[index].Shape, State.Units[index].Spread) = ShapeOf(company);
    }

    /// <summary>
    /// Gives vehicles a formation, at its normal spacing. A company draws up in it at once, where it stands or where it is going;
    /// vehicles in no company with their next order.
    /// </summary>
    public string? SetFormation(IReadOnlyList<int> unitIds, Formation shape, int owner)
    {
        var units = unitIds.Select(UnitIndex).Where(i => i >= 0 && State.Units[i].Owner == owner && !OnHaul(State.Units[i])).ToList();
        if (units.Count == 0) return "Trucks follow convoy routes and can't be ordered directly";
        foreach (int i in units) (State.Units[i].Shape, State.Units[i].Spread) = (shape, 1);
        foreach (var company in units.Where(i => State.Units[i].Company != 0).GroupBy(i => State.Units[i].Company).ToList())
        {
            // Those with something else to do carry on with it, and take their place with the next order.
            var free = company.Where(i => Unoccupied(State.Units[i])).ToList();
            if (free.Count < 2) continue;
            var orders = free.ToDictionary(i => i, i => State.Units[i].Order);
            int lead = free.FindIndex(i => State.Units[i].Mode == UnitMode.Moving && State.Units[i].March != 0);
            if (lead < 0) { FormUp(free); continue; }
            var u = State.Units[free[lead]];
            var forward = Direction(u.Face);
            March(free, u.Slot - forward * u.Depth - RightOf(forward) * u.Lane, forward);
            foreach (var (i, order) in orders)
                if (order == UnitOrder.AttackMove) State.Units[i].Order = order;
        }
        return null;
    }

    bool Unoccupied(in Unit u) => !IsOutOfNetwork(u) && !u.Resupplying && u.BuildJob == 0 && u.RepairAt == 0 && u.SupplyNeed == SupplyNeed.None
        && u.Joining == JoinPhase.None && !u.Evading && u.Order != UnitOrder.Attack && u.Salvo == 0;

    /// <summary>Where vehicles would stand if they were sent to a point, without sending them.</summary>
    public List<PlannedPlace> PlanMove(IReadOnlyList<int> unitIds, Vector2 target, int owner, Placement how)
    {
        var units = unitIds.Select(UnitIndex).Where(i => i >= 0 && State.Units[i].Owner == owner && !OnHaul(State.Units[i]) && !IsOutOfNetwork(State.Units[i])).ToList();
        if (units.Any(i => !State.Units[i].Resupplying)) units.RemoveAll(i => State.Units[i].Resupplying);
        LeaveJoiners(units);
        var places = new List<PlannedPlace>();
        int goal = Map.Nearest(Map.CellAt(target), 12, Map.Passable);
        if (units.Count == 0 || goal < 0) return places;
        if (goal != Map.CellAt(target)) target = Map.Center(goal);
        if (NearestWithWay(units, goal) is var near && near != goal) target = Map.Center(goal = near);
        var forward = Facing(units, target, goal, how);
        foreach (var (group, at) in SideBySide(units, target, forward, how))
        {
            int cell = Map.Nearest(Map.CellAt(at), 12, Map.Passable);
            if (cell < 0) continue;
            var (shape, spread) = Wanted(group, how);
            foreach (var (i, slot) in Arrange(group, cell == Map.CellAt(at) ? at : Map.Center(cell), forward, shape, spread, Pace(group) > 0 && group.Count > 1))
                places.Add(new(State.Units[i].Id, slot, HeadingOf(forward), StationOf(State.Units[i].Type) is Station.Rear or Station.Center, Map.GroundAt(Map.CellAt(slot)) == Ground.Forest));
        }
        return places;
    }

    (Formation Shape, float Spread) Wanted(List<int> units, Placement how)
    {
        var (shape, spread) = ShapeOf(units);
        return (how.Shape ?? shape, how.Spread > 0 ? how.Spread : spread);
    }

    /// <summary>The way a group faces when it gets there: as ordered, or the way it arrives, which round water or a town isn't the way it sets off.</summary>
    Vector2 Facing(List<int> units, Vector2 target, int goal, Placement how)
    {
        if (how.Facing.LengthSquared() > 0.0001f) return Vector2.Normalize(how.Facing);
        var center = Middle(units);
        var forward = target - (Pace(units) > 0 && units.Count > 1 ? ApproachFrom(center, goal) : center);
        return forward.LengthSquared() < 1 ? new Vector2(0, -1) : Vector2.Normalize(forward);
    }

    Vector2 Middle(List<int> units) => units.Aggregate(Vector2.Zero, (sum, i) => sum + State.Units[i].Pos) / units.Count;

    /// <summary>
    /// Several companies sent to one point stand beside each other, in the order they are in now, with the vehicles in none as one more
    /// group. Loose vehicles with one company in the plain block stay one group with it.
    /// </summary>
    List<(List<int> Units, Vector2 At)> SideBySide(List<int> units, Vector2 target, Vector2 forward, Placement how)
    {
        var right = RightOf(forward);
        var groups = units.GroupBy(i => State.Units[i].Company).Select(g => g.ToList()).ToList();
        // An order without a word on placement keeps everybody in one block.
        bool plain = groups.All(g => Wanted(g, how).Shape == Formation.Block) && (how == default || how.Facing == default && groups.Count(g => State.Units[g[0]].Company != 0) < 2);
        if (groups.Count < 2 || plain || how.Whole) return new() { (units, target) };
        groups = groups.OrderBy(g => Vector2.Dot(Middle(g), right)).ToList();
        float gap = Spacing(units) * 2;
        var widths = groups.Select(g => WidthOf(g, how)).ToList();
        float from = -(widths.Sum() + gap * (groups.Count - 1)) / 2;
        var placed = new List<(List<int>, Vector2)>();
        for (int k = 0; k < groups.Count; from += widths[k++] + gap)
        {
            var at = target + right * (from + widths[k] / 2);
            placed.Add((groups[k], Stands(at, target, Way(target)) ? at : NearPlace(at, target, Way(target), Spacing(units), new()) ?? target));
        }
        return placed;
    }

    float WidthOf(List<int> units, Placement how)
    {
        var (shape, spread) = Wanted(units, how);
        float spacing = Spacing(units);
        if (shape == Formation.Block) return Math.Min(units.Count, BlockColumns(units.Count)) * spacing * spread;
        var places = Layout(units, shape, spacing * spread);
        return places.Max(p => p.Side) - places.Min(p => p.Side) + spacing;
    }

    /// <summary>Sends a company that is drawn up a short way as it stands. False if it isn't, or it is farther, or something is in the way.</summary>
    bool Nudge(List<int> units, Vector2 target)
    {
        float face = State.Units[units[0]].Face;
        foreach (int i in units)
        {
            var u = State.Units[i];
            if (u.Company == 0 || !u.Arrayed || u.Mode != UnitMode.Idle || MathF.Abs(WrapAngle(u.Face - face)) > 0.01f || Vector2.DistanceSquared(u.Pos, u.Slot) > 8 * 8) return false;
        }
        var by = target - Middle(units);
        if (by.LengthSquared() > NudgeDistance * NudgeDistance) return false;
        foreach (int i in units)
            if (!Map.PassableAt(State.Units[i].Slot + by) || !Map.LineClear(State.Units[i].Pos, State.Units[i].Slot + by)) return false;
        foreach (var company in units.GroupBy(i => State.Units[i].Company))
        {
            var members = company.ToList();
            float pace = Pace(members);
            int march = members.Count > 1 ? State.NextId++ : 0;
            var middle = members.Aggregate(Vector2.Zero, (sum, i) => sum + State.Units[i].Slot) / members.Count + by;
            int goal = Map.Nearest(Map.CellAt(middle), 12, Map.Passable);
            foreach (int i in members) SendTo(i, State.Units[i].Slot + by, middle, Direction(face), goal < 0 ? Map.CellAt(State.Units[i].Slot + by) : goal, pace, march, true);
        }
        return true;
    }

    // ---- Places ----

    /// <summary>Gives every vehicle a place around a point.</summary>
    List<(int Index, Vector2 At)> Arrange(List<int> units, Vector2 target, Vector2 forward, Formation shape, float spread, bool together)
    {
        if (shape == Formation.Block) return Block(units, target, forward, spread, together);
        var right = RightOf(forward);
        float normal = Spacing(units);
        var way = Way(target);
        var taken = new List<Vector2>();
        var places = new List<(int Index, Vector2 At)>();
        foreach (var kind in Layout(units, shape, normal * spread).GroupBy(p => p.Kind))
        {
            var slots = new List<Vector2>();
            foreach (var place in kind)
            {
                var p = target + right * place.Side + forward * place.Ahead;
                if (!Stands(p, target, way) || Crowded(p, taken, normal)) p = NearPlace(p, target, way, normal, taken) ?? target;
                if (shape == Formation.Line && place.Kind.Station <= Station.Fire) p = AmongTrees(p, target, way, normal, taken);
                taken.Add(p);
                slots.Add(p);
            }
            places.AddRange(Share(kind.Select(p => p.Index).ToList(), slots));
        }
        return places;
    }

    FlowField Way(Vector2 target) => Fields.Get(Map, Map.CellAt(target), force: true)!;

    /// <summary>Whether a vehicle can stand at a point and belongs with those at the target: not across a river or round a town from them.</summary>
    bool Stands(Vector2 p, Vector2 target, FlowField way) =>
        Map.PassableAt(p) && (Map.LineClear(target, p) || Map.CellAt(p) is var cell && way.Reaches(cell) && way.Meters(Map, cell) <= Vector2.Distance(p, target) * 1.15f + 16);

    static bool Crowded(Vector2 p, List<Vector2> taken, float spacing) => taken.Exists(t => Vector2.DistanceSquared(t, p) < spacing * spacing * 0.6f);

    Vector2? NearPlace(Vector2 at, Vector2 target, FlowField way, float spacing, List<Vector2> taken)
    {
        const int directions = 12;
        for (int ring = 1; ring <= 12; ring++)
        {
            Vector2? best = null;
            for (int k = 0; k < directions; k++)
            {
                var p = at + Direction(MathF.Tau * k / directions) * ring * spacing * 0.75f;
                if (Stands(p, target, way) && !Crowded(p, taken, spacing) && (best is not { } b || Vector2.DistanceSquared(p, target) < Vector2.DistanceSquared(b, target))) best = p;
            }
            if (best != null) return best;
        }
        return null;
    }

    /// <summary>The nearest wooded place within two cells, where the enemy finds it harder to see; or the place itself.</summary>
    Vector2 AmongTrees(Vector2 at, Vector2 target, FlowField way, float spacing, List<Vector2> taken)
    {
        int cell = Map.CellAt(at);
        if (Map.GroundAt(cell) == Ground.Forest) return at;
        var best = at;
        float bestD = float.MaxValue;
        for (int z = -2; z <= 2; z++)
            for (int x = -2; x <= 2; x++)
            {
                var p = Map.Center(cell) + new Vector2(x, z) * MapState.CellSize;
                float d = Vector2.DistanceSquared(p, at);
                if (d >= bestD || !Map.PassableAt(p) || Map.GroundAt(Map.CellAt(p)) != Ground.Forest || !Stands(p, target, way) || Crowded(p, taken, spacing)) continue;
                (best, bestD) = (p, d);
            }
        return best;
    }

    /// <summary>
    /// Shares places among vehicles of a kind so that nobody has to cross another's path: the least sum of squared distances that swapping
    /// two at a time finds.
    /// </summary>
    IEnumerable<(int, Vector2)> Share(List<int> units, List<Vector2> slots)
    {
        for (bool better = true; better;)
        {
            better = false;
            for (int a = 0; a < units.Count; a++)
                for (int b = a + 1; b < units.Count; b++)
                {
                    // Of two pairings, |p-s|^2 + |q-t|^2 against |p-t|^2 + |q-s|^2, all but this cancels out.
                    if (Vector2.Dot(State.Units[units[a]].Pos - State.Units[units[b]].Pos, slots[a] - slots[b]) >= -0.01f) continue;
                    (units[a], units[b]) = (units[b], units[a]);
                    better = true;
                }
        }
        return units.Zip(slots);
    }

    readonly record struct Berth(int Index, (Station Station, float Armor, int Part) Kind, float Side, float Ahead);

    /// <summary>
    /// The places of a formation around its middle, in meters to the right and ahead, the most important first. Vehicles of one kind can
    /// have each other's places.
    /// </summary>
    List<Berth> Layout(List<int> units, Formation shape, float s)
    {
        float Armor(int i) => Data.Units[State.Units[i].Type].Armor;
        var order = units.Select(i => (Index: i, Station: StationOf(State.Units[i].Type))).OrderBy(u => u.Station).ThenByDescending(u => Armor(u.Index)).ToList();
        var places = new List<Berth>();
        void Put((int Index, Station Station) u, float side, float ahead, int part = 0) => places.Add(new(u.Index, (u.Station, Armor(u.Index), part), side, ahead));

        if (shape == Formation.Column)
        {
            int files = units.Count > SingleFile ? 2 : 1;
            // Scouts lead, the armor follows, then what it protects, and one of the armor brings up the rear.
            var line = order.OrderBy(u => u.Station == Station.Flank ? 0 : 1).ToList();
            int fighters = line.Count(u => u.Station <= Station.Flank);
            int guard = fighters > 1 && fighters < line.Count ? line.FindLastIndex(u => u.Station == Station.Front) : -1;
            if (guard < 0 && fighters > 1 && fighters < line.Count) guard = fighters - 1;
            var last = guard >= 0 ? line[guard] : default;
            if (guard >= 0) line.RemoveAt(guard);
            int rows = (line.Count + files - 1) / files;
            for (int k = 0; k < line.Count; k++)
            {
                bool alone = k == line.Count - 1 && k % files == 0;
                Put(line[k], alone ? 0 : (k % files - (files - 1) * 0.5f) * s, -(k / files) * s * 1.4f);
            }
            if (guard >= 0) Put(last, 0, -rows * s * 1.4f, 1);
        }
        else
        {
            var front = order.Where(u => u.Station <= Station.Flank).ToList();
            var slots = new List<(float Side, float Ahead)>();
            if (shape == Formation.Line)
            {
                int rows = (front.Count + LongestRow - 1) / LongestRow;
                for (int row = 0, left = front.Count; row < rows; row++)
                {
                    int count = (left + rows - row - 1) / (rows - row);
                    left -= count;
                    float half = MathF.Max(1, (count - 1) * 0.5f);
                    for (int k = 0; k < count; k++)
                    {
                        float x = k - (count - 1) * 0.5f;
                        slots.Add((x * 1.5f * s, x * x / (half * half) * s - (k % 2) * 0.3f * s - row * 1.6f * s));
                    }
                }
            }
            else
                for (int k = 0; k < front.Count; k++)
                {
                    int step = (k % LongestWedge + 1) / 2;
                    slots.Add((step * (k % 2 == (k / LongestWedge) % 2 ? 1 : -1) * 1.1f * s, -step * 0.8f * s - k / LongestWedge * 1.7f * s));
                }
            // The middle, or the tip, goes to the heaviest armor and the ends to the scouts.
            slots = slots.OrderBy(p => MathF.Round(MathF.Abs(p.Side) / s, 1)).ThenByDescending(p => p.Ahead).ToList();
            for (int k = 0; k < front.Count; k++) Put(front[k], slots[k].Side, slots[k].Ahead);

            float width = slots.Count > 0 ? slots.Max(p => p.Side) - slots.Min(p => p.Side) : 0;
            float middle = slots.Count > 0 ? (slots.Max(p => p.Side) + slots.Min(p => p.Side)) / 2 : 0;
            float back = slots.Count > 0 ? slots.Min(p => p.Ahead) - 1.4f * s : 0;
            foreach (var tier in order.Where(u => u.Station > Station.Flank).GroupBy(u => u.Station))
            {
                var rear = tier.ToList();
                // Never as wide as the front, so that nobody stands on a flank.
                int across = front.Count > 0 ? Math.Max(1, (int)(width / (1.2f * s))) : BlockColumns(units.Count);
                for (int k = 0; k < rear.Count; k += across, back -= 1.3f * s)
                    for (int c = 0, count = Math.Min(across, rear.Count - k); c < count; c++) Put(rear[k + c], middle + (c - (count - 1) * 0.5f) * 1.2f * s, back);
            }
        }
        float shift = (places.Max(p => p.Ahead) + places.Min(p => p.Ahead)) / 2;
        return places.ConvertAll(p => p with { Ahead = p.Ahead - shift });
    }

    // ---- On the way ----

    static bool Holds(in Unit u) => u.March != 0 && u.Shape is Formation.Line or Formation.Wedge;

    /// <summary>Looks along the way from the middle of each company that marches in line or wedge.</summary>
    void UpdateGuides()
    {
        _middles.Clear();
        _guides.Clear();
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Mode != UnitMode.Moving || !Holds(u) || !WaitedFor(u)) continue;
            var m = _middles.GetValueOrDefault(u.March);
            _middles[u.March] = (m.Sum + u.Pos, m.Count + 1, u.GoalCell, u.Detour);
        }
        foreach (var (march, m) in _middles)
        {
            var middle = m.Sum / m.Count;
            int cell = Map.CellAt(middle);
            if (m.Count < 2 || Fields.Get(Map, m.Goal, closed: m.Detour ? _pontoonCells : null) is not { } way || !way.Reaches(cell)) continue;
            int near = cell;
            for (int k = 0; k < 4; k++) near = way.Next[near];
            int far = near;
            for (int k = 0; k < 8; k++) far = way.Next[far];
            var along = Map.Center(far) - middle;
            if (along.LengthSquared() > 40 * 40) _guides[march] = (Map.Center(near), Vector2.Normalize(along));
        }
    }

    /// <summary>
    /// Where a vehicle of a company in line or wedge heads to keep its place beside the others. False where there is no room for that, as
    /// at a bridge or between houses: then it takes the common way until there is.
    /// </summary>
    bool HoldPlace(in Unit u, out Vector2 dir)
    {
        dir = default;
        if (!Holds(u) || !_guides.TryGetValue(u.March, out var guide) || Vector2.DistanceSquared(u.Pos, guide.At) > HoldWithin * HoldWithin) return false;
        var right = RightOf(guide.Way);
        foreach (float share in stackalloc[] { 1f, 0.5f })
        {
            var p = guide.At + right * u.Lane * share;
            float ahead = Vector2.Dot(p - u.Pos, guide.Way);
            p += guide.Way * (HoldAhead - ahead);
            if (!Map.PassableAt(p) || !Map.LineClear(u.Pos, p)) continue;
            dir = Vector2.Normalize(p - u.Pos);
            return true;
        }
        return false;
    }
}
