using System.Numerics;

namespace LogRts.Sim;

/// <summary>A bridge as it would be built: where it would run, what it takes, and why it can't be, if it can't.</summary>
public sealed class BridgePlan
{
    public BridgeKind Kind { get; init; }
    /// <summary>The cells it runs over, from bank to bank, both banks included. Empty where there is nothing to show.</summary>
    public int[] Line { get; init; } = Array.Empty<int>();
    public int From => Line.Length > 0 ? Line[0] : -1;
    public int To => Line.Length > 0 ? Line[^1] : -1;
    /// <summary>The width of the water under it.</summary>
    public float Meters { get; init; }
    /// <summary>By good. Paid when it is ordered.</summary>
    public float[] Cost { get; init; } = Array.Empty<float>();
    /// <summary>For one engineering vehicle; more are faster.</summary>
    public float Seconds { get; init; }
    /// <summary>Why it can't be built, in words for the player, or null.</summary>
    public string? Refusal { get; init; }
}

// Bridges that engineers build: a pontoon for this battle, cheap, quick and easily sunk, or one that stays. Both run straight
// from one bank to the other. A road stops at the water; a side's own commander has its roads and the bridges they need
// ordered together, as one chain of jobs.
public sealed partial class BattleSim
{
    const int SpotReach = 4;

    BridgeBuildRules BuildRules(BridgeKind kind) => kind == BridgeKind.Pontoon ? Data.Rules.Bridge.Pontoon : Data.Rules.Bridge.Built;

    /// <summary>The share of its rules' price and time that a bridge of some length takes.</summary>
    float BuildShare(BridgeKind kind, float meters) =>
        meters / (kind == BridgeKind.Pontoon ? Data.Rules.Bridge.Pontoon.MaxMeters : MapState.CellSize);

    float[] BridgeCost(BridgeKind kind, float meters) =>
        Data.Amounts(BuildRules(kind).Cost).Select(a => MathF.Ceiling(a * BuildShare(kind, meters) - 0.001f)).ToArray();

    float BridgeSeconds(BridgeKind kind, float meters) => BuildRules(kind).Seconds * BuildShare(kind, meters);

    /// <summary>The width of the water on a line from bank to bank.</summary>
    float WaterMeters(IReadOnlyList<int> line) =>
        line.Count < 3 ? 0 : Vector2.Distance(Map.Center(line[0]), Map.Center(line[^1])) * (line.Count - 2) / (line.Count - 1);

    static string Named(BridgeKind kind) => kind == BridgeKind.Pontoon ? "a pontoon bridge" : "a bridge";

    /// <summary>A bridge between two places on land, one on either side of the water. It runs from the last firm ground before the
    /// water to the first beyond it.</summary>
    public BridgePlan PlanBridge(BridgeKind kind, int from, int to, int owner = Owners.Player) => PlanBridge(kind, from, to, owner, paid: true);

    /// <summary>The shortest bridge over the water at a spot.</summary>
    public BridgePlan PlanBridge(BridgeKind kind, Vector2 spot, int owner = Owners.Player)
    {
        int water = Map.Nearest(Map.CellAt(spot), SpotReach, c => Map.GroundAt(c) is Ground.Water or Ground.Ford);
        if (water < 0) return new BridgePlan { Kind = kind, Refusal = "There is no water here" };
        if (Map.GroundAt(water) == Ground.Ford) return new BridgePlan { Kind = kind, Refusal = FordRefusal };
        var middle = Map.Center(water);
        float most = BuildRules(kind).MaxMeters + 2 * MapState.CellSize;
        // The first cell that isn't water, or -1 at the edge of the map or too far out.
        int Bank(Vector2 way)
        {
            for (float d = MapState.CellSize / 2; d <= most; d += MapState.CellSize / 2)
            {
                var p = middle + way * d;
                if (p.X < 0 || p.Y < 0 || p.X >= Map.WorldSize || p.Y >= Map.WorldSize) return -1;
                if (Map.GroundAt(Map.CellAt(p)) != Ground.Water) return Map.CellAt(p);
            }
            return -1;
        }
        const int ways = 16;
        var ends = new List<(int A, int B, float Meters)>();
        for (int k = 0; k < ways; k++)
        {
            var (sin, cos) = MathF.SinCos(MathF.PI * k / ways);
            int a = Bank(new Vector2(cos, sin)), b = Bank(new Vector2(-cos, -sin));
            if (a >= 0 && b >= 0 && a != b) ends.Add((a, b, Vector2.Distance(Map.Center(a), Map.Center(b))));
        }
        BridgePlan? refused = null;
        foreach (var (a, b, _) in ends.OrderBy(e => e.Meters))
        {
            var plan = PlanBridge(kind, a, b, owner);
            if (plan.Refusal == null) return plan;
            // Where only the goods are missing, a longer one won't do either.
            if (PlanBridge(kind, a, b, owner, paid: false).Refusal == null) return plan;
            refused ??= plan;
        }
        return refused ?? new BridgePlan { Kind = kind, Refusal = TooWide(kind) };
    }

    const string FordRefusal = "There is a ford here: vehicles can cross without a bridge";
    string TooWide(BridgeKind kind) => $"The water is too wide for {Named(kind)}, which spans at most {BuildRules(kind).MaxMeters:0} m";

    /// <param name="paid">Whether the side has to have the goods for it.</param>
    BridgePlan PlanBridge(BridgeKind kind, int from, int to, int owner, bool paid)
    {
        if (kind == BridgeKind.Steel) kind = BridgeKind.Built;
        if (Map.GroundAt(from) is Ground.Water or Ground.Ford) return new BridgePlan { Kind = kind, Refusal = "Start on firm ground at the bank" };
        // Drawn anew between the banks it finds, until they are its own ends: the same two banks always give the same bridge.
        var way = Line(from, to);
        for (int k = 0; k < 4; k++)
        {
            int wet = Array.FindIndex(way, c => Map.GroundAt(c) is Ground.Water or Ground.Ford);
            int dry = wet < 1 ? -1 : Array.FindIndex(way, wet, c => Map.GroundAt(c) is not (Ground.Water or Ground.Ford));
            if (dry < 0 || wet == 1 && dry == way.Length - 1) break;
            way = Line(way[wet - 1], way[dry]);
        }
        int first = Array.FindIndex(way, c => Map.GroundAt(c) is Ground.Water or Ground.Ford);
        if (first < 0) return new BridgePlan { Kind = kind, Refusal = "There is no water to bridge between those two places" };
        int last = Array.FindIndex(way, first, c => Map.GroundAt(c) is not (Ground.Water or Ground.Ford));
        bool landed = last >= 0;
        var line = way[(first - 1)..(landed ? last + 1 : way.Length)];
        float meters = landed ? WaterMeters(line) : Vector2.Distance(Map.Center(line[0]), Map.Center(line[^1]));
        var cost = BridgeCost(kind, meters);
        string? refusal = line.Any(c => Map.GroundAt(c) == Ground.Ford) ? FordRefusal
            : meters > BuildRules(kind).MaxMeters + 0.01f ? TooWide(kind)
            : !landed ? "It has to end on firm ground on the other bank"
            : GroundRefusal(kind, line, owner);
        if (refusal == null && paid && FullSide(owner) && NearestBase(Map.Center(line[0]), owner, h => CanPay(h, cost, 1)) == null)
            refusal = ShortEverywhere(cost, owner) ?? "No base to pay for it";
        return new BridgePlan { Kind = kind, Line = line, Meters = meters, Cost = cost, Seconds = BridgeSeconds(kind, meters), Refusal = refusal };
    }

    /// <summary>What is in the way of a bridge along a line, as far as a side knows, or null. With no side: whatever is there.</summary>
    string? GroundRefusal(BridgeKind kind, IReadOnlyList<int> line, int owner)
    {
        bool Taken(int c) => Map.Occupant[c] != 0 || Map.Blocked[c] != 0;
        foreach (int bank in new[] { line[0], line[^1] })
        {
            int x = bank % Map.Size, z = bank / Map.Size;
            if (x < 1 || z < 1 || x >= Map.Size - 1 || z >= Map.Size - 1) return "Too close to the edge of the map";
            if (Map.GroundAt(bank) == Ground.Rock && Map.RoadCells[bank] == 0) return "The bank is too steep";
            if (Taken(bank)) return "Something is in the way on the bank";
        }
        for (int i = 1; i < line.Count; i++)
        {
            int a = line[i - 1], b = line[i];
            if (Taken(b) || Taken(Map.Index(a % Map.Size, b / Map.Size)) || Taken(Map.Index(b % Map.Size, a / Map.Size))) return "Something is in the way";
        }
        // The deck of a permanent one is three cells wide, and two bridges that touch would be one.
        int clear = kind == BridgeKind.Pontoon ? 1 : 2;
        bool Near(int c, IReadOnlyList<int> other) => other.Any(o => Math.Abs(o % Map.Size - c % Map.Size) <= clear + 1 && Math.Abs(o / Map.Size - c / Map.Size) <= clear + 1);
        for (int i = 1; i < line.Count - 1; i++)
        {
            int x = line[i] % Map.Size, z = line[i] / Map.Size;
            for (int dz = -clear; dz <= clear; dz++)
                for (int dx = -clear; dx <= clear; dx++)
                    if (Map.InBounds(x + dx, z + dz) && Map.Index(x + dx, z + dz) is var c && Map.Deck[c] != MapState.NoDeck
                        && (owner == 0 || BridgeAt(c) is not { } other || KnowsBridge(other, owner))) return "Too close to another bridge";
            if (owner != 0 && State.BridgeWorks.Exists(w => w.Owner == owner && Near(line[i], w.Line))) return "Too close to a bridge that is on order";
        }
        return null;
    }

    /// <summary>Orders a bridge, with the banks as <see cref="PlanBridge(BridgeKind, int, int, int)"/> gives them. It is paid for now, and free
    /// engineers go to build it.</summary>
    public string? BuildBridge(BridgeKind kind, int from, int to, int owner) => BuildBridge(kind, from, to, owner, out _);

    string? BuildBridge(BridgeKind kind, int from, int to, int owner, out BridgeWork? work)
    {
        work = null;
        var plan = PlanBridge(kind, from, to, owner);
        if (plan.Refusal != null) return plan.Refusal;
        work = new BridgeWork { Id = State.NextId++, Owner = owner, Kind = plan.Kind, Line = plan.Line.ToList() };
        if (FullSide(owner) && NearestBase(Map.Center(plan.From), owner, h => CanPay(h, plan.Cost, 1)) is { } payer)
        {
            Pay(payer, plan.Cost);
            work.PaidFrom = payer.Id;
        }
        State.BridgeWorks.Add(work);
        return null;
    }

    public BridgeWork? FindBridgeWork(int id) => State.BridgeWorks.Find(w => w.Id == id);

    /// <summary>A bridge a side has on order at or right beside a spot, or null.</summary>
    public BridgeWork? BridgeWorkAt(Vector2 at, int owner) =>
        State.BridgeWorks.Where(w => w.Owner == owner).Select(w => (Work: w, Away: w.Line.Min(c => Vector2.Distance(Map.Center(c), at))))
            .Where(w => w.Away <= MapState.CellSize).OrderBy(w => w.Away).Select(w => w.Work).FirstOrDefault();

    /// <summary>The seconds of one engineer's work left on a bridge.</summary>
    public float SecondsLeftOn(BridgeWork work) => (1 - work.Progress) * BridgeSeconds(work.Kind, WaterMeters(work.Line));

    /// <summary>Calls off a bridge that isn't finished. All that was paid comes back.</summary>
    public void CancelBridge(int id, int owner)
    {
        if (FindBridgeWork(id) is not { } work || work.Owner != owner) return;
        State.BridgeWorks.Remove(work);
        if (work.PaidFrom != 0) Refund(FindBuilding(work.PaidFrom), Map.Center(work.Line[0]), owner, BridgeCost(work.Kind, WaterMeters(work.Line)));
        // The road beyond it can't be reached.
        foreach (var road in Roads(owner).Where(r => r.AfterBridge == id).ToList()) EndRoad(road);
    }

    void TickBridgeWorks()
    {
        for (int k = State.BridgeWorks.Count - 1; k >= 0; k--)
        {
            // Calling one off can take others with it.
            if (k >= State.BridgeWorks.Count) continue;
            var work = State.BridgeWorks[k];
            int builders = Builders(work.Id, work.Owner);
            if (builders == 0) continue;
            // Something the side didn't know of, or that came since: those on the spot can see it.
            if (GroundRefusal(work.Kind, work.Line, 0) != null) { CancelBridge(work.Id, work.Owner); continue; }
            work.Progress += builders * TickSeconds / BridgeSeconds(work.Kind, WaterMeters(work.Line));
            if (work.Progress < 1) continue;
            State.BridgeWorks.RemoveAt(k);
            Finish(work);
        }
    }

    void Finish(BridgeWork work)
    {
        if (work.Kind == BridgeKind.Pontoon) Map.LayPontoon(work.Line);
        else
            foreach (int c in work.Line)
            {
                if (Map.RoadCells[c] != 0) continue;
                Map.SetRoad(c, RoadKind.Built);
                // This is what makes it stay for the next battle.
                State.RoadsLaid.Add(new LaidRoad { Cell = c, Owner = work.Owner });
                if (work.Owner == Owners.Player) State.RoadsBuilt++;
            }
        foreach (int c in work.Line) LearnRoad(c, work.Owner);
        SyncBridges();
        var bridge = BridgeAt(work.Line[1])!;
        bridge.Kind = work.Kind;
        bridge.Line = work.Line;
        RefreshPontoons();
        NoteBridge(bridge, work.Owner);
        RoadsChanged();
        ShowBridges();
    }

    /// <summary>Puts a bridge in a side's memory.</summary>
    void NoteBridge(Bridge bridge, int owner)
    {
        if (!FullSide(owner)) return;
        var known = State.Memory(owner).Bridges;
        if (known.Find(m => m.Id == bridge.Id) is not { } seen) known.Add(seen = new BridgeMemory { Id = bridge.Id });
        (seen.Health, seen.Down) = (bridge.Health, bridge.Down);
    }

    // ---- Roads with their bridges, for a commander ----

    /// <summary>The stretches of a road that need a bridge: the banks on either side of water that has none.</summary>
    List<(int From, int To)> Crossings(int[] path, int owner)
    {
        var found = new List<(int, int)>();
        for (int i = 1; i < path.Length - 1; i++)
        {
            if (Map.GroundAt(path[i]) != Ground.Water || KnownRoad(path[i], owner)) continue;
            int from = path[i - 1];
            while (i < path.Length - 1 && Map.GroundAt(path[i]) == Ground.Water && !KnownRoad(path[i], owner)) i++;
            found.Add((from, path[i]));
        }
        return found;
    }

    /// <summary>Whether every crossing of a road can have a bridge, straight over from where the road reaches the water.</summary>
    bool Bridgeable(int[] path, int owner) => Crossings(path, owner).All(c =>
        PlanBridge(BridgeKind.Built, c.From, c.To, owner, paid: false) is { Refusal: null } plan && Line(c.From, c.To).SkipWhile(x => x != plan.To).All(x => RoadPlanCost(x, owner) >= 0)
        && Line(c.From, c.To).TakeWhile(x => x != plan.From).All(x => RoadPlanCost(x, owner) >= 0));

    /// <summary>Orders a road and the bridges on its way as jobs that wait for each other.</summary>
    string? BuildRoadWithBridges(int[] path, int owner)
    {
        var crossings = Crossings(path, owner);
        // All or nothing: half a road is no use.
        var total = new float[Data.Goods.Count];
        foreach (var (a, b) in crossings)
            foreach (var (need, g) in PlanBridge(BridgeKind.Built, a, b, owner, paid: false).Cost.Select((v, g) => (v, g))) total[g] += need;
        if (FullSide(owner) && NearestBase(Map.Center(path[0]), owner, h => CanPay(h, total, 1)) == null) return ShortEverywhere(total, owner) ?? "No base to pay for it";
        int start = 0, after = 0, before = State.NextId;
        var ordered = new List<int>();
        void Lay(IEnumerable<int> cells)
        {
            var planned = PlannedRoad(owner);
            var queue = cells.Where(c => !KnownRoad(c, owner) && !planned.Contains(c)).Distinct().ToList();
            if (queue.Count == 0) return;
            State.RoadWorks.Add(new RoadWork { Owner = owner, Id = State.NextId++, Queue = queue, Length = RoadLength(queue.ToArray()), AfterBridge = after });
            RoadQueueVersion++;
        }
        IEnumerable<int> landing = Array.Empty<int>();
        foreach (var (a, b) in crossings)
        {
            var line = Line(a, b);
            if (BuildBridge(BridgeKind.Built, a, b, owner, out var work) is { } error)
            {
                foreach (int id in ordered) CancelBridge(id, owner);
                foreach (var road in Roads(owner).Where(r => r.Id >= before).ToList()) EndRoad(road);
                return error;
            }
            ordered.Add(work!.Id);
            int near = Array.IndexOf(path, a, start);
            Lay(landing.Concat(path[start..(near + 1)]).Concat(line.TakeWhile(c => c != work!.Line[0])));
            landing = line.SkipWhile(c => c != work!.Line[^1]).Skip(1);
            start = Array.IndexOf(path, b, near);
            after = work!.Id;
        }
        Lay(landing.Concat(path[start..]));
        return null;
    }
}
