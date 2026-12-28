using System.Numerics;

namespace LogRts.Sim;

// Fog of war: which ground each full side can see now, which it has seen before, and what it last saw of the other
// side there. Refreshed with sight, twice a second. Scripted enemies keep no such memory. Members that take no
// owner mean the player's fog, which is the one that is drawn.
public sealed partial class BattleSim
{
    /// <summary>By owner: 1 for each map cell in that side's sight. Empty for a side without fog.</summary>
    readonly byte[][] _inSight = { Array.Empty<byte>(), Array.Empty<byte>(), Array.Empty<byte>() };
    readonly HashSet<(int Block, int Eyes)> _looked = new();
    // Lookouts alike in sight and standing close together share one view, taken from the middle of their block
    // of cells. What can be seen from there never changes (woods aren't cleared), so it is only worked out once.
    readonly Dictionary<(int Block, int Eyes), int[]> _views = new();
    const int BlockCells = 2;
    byte[] _marked = Array.Empty<byte>();
    readonly List<int> _lit = new();
    const int MostViews = 12000;

    /// <summary>Goes up every time the player's fog is worked out afresh.</summary>
    public int FogVersion { get; private set; }
    /// <summary>Goes up when the player learns of a road, or of a building's coming or going.</summary>
    public int KnownVersion { get; private set; }

    public bool CellInSight(int cell) => CellInSight(cell, Owners.Player);
    public bool CellInSight(int cell, int owner) => _inSight[owner] is { Length: > 0 } lit && lit[cell] != 0;
    public bool CellExplored(int cell) => CellExplored(cell, Owners.Player);
    public bool CellExplored(int cell, int owner) => FullSide(owner) && State.Memory(owner).Explored is { Length: > 0 } seen && seen[cell] != 0;
    public bool InSight(Vector2 p) => InSight(p, Owners.Player);
    public bool InSight(Vector2 p, int owner) => CellInSight(Map.CellAt(p), owner);
    public bool InSight(Building b) => InSight(b, Owners.Player);

    /// <summary>The side's own, or one it has eyes on right now.</summary>
    public bool InSight(Building b, int owner)
    {
        if (b.Owner == owner) return true;
        for (int z = b.Z; z < b.Z + b.H; z++)
            for (int x = b.X; x < b.X + b.W; x++)
                if (CellInSight(Map.Index(x, z), owner)) return true;
        return false;
    }

    /// <summary>A road a side knows of: one that stood at the start, its own, or one it has seen since.</summary>
    public bool KnownRoad(int cell, int owner = Owners.Player) => KnownRoadKind(cell, owner) != RoadKind.None;

    public RoadKind KnownRoadKind(int cell, int owner = Owners.Player) =>
        Map.RoadCells[cell] == 0 ? RoadKind.None
        : !FullSide(owner) || State.Memory(owner).Roads is not { Length: > 0 } known ? (RoadKind)Map.RoadCells[cell] : (RoadKind)known[cell];

    void LearnRoad(int cell, int owner)
    {
        var known = State.Memory(owner).Roads;
        if (known.Length == 0 || known[cell] == Map.RoadCells[cell]) return;
        known[cell] = Map.RoadCells[cell];
        if (owner == Owners.Player) KnownVersion++;
    }

    void UpdateFog(int owner)
    {
        LookAround(owner);
        var memory = State.Memory(owner);
        byte[] lit = _inSight[owner], explored = memory.Explored, roads = memory.Roads, laid = Map.RoadCells;
        bool learned = false;
        for (int i = 0; i < lit.Length; i++)
        {
            if (lit[i] == 0) continue;
            explored[i] = 1;
            if (roads[i] == laid[i]) continue;
            roads[i] = laid[i];
            learned = true;
        }
        memory.LookedAt = State.Tick;
        Remember(memory);
        if (owner != Owners.Player) return;
        if (learned) KnownVersion++;
        FogVersion++;
    }

    /// <summary>Works out what a side has in sight from where everything stands, with room in its memory for it.</summary>
    void LookAround(int owner)
    {
        int cells = Map.Size * Map.Size;
        var memory = State.Memory(owner);
        if (_inSight[owner].Length != cells) _inSight[owner] = new byte[cells];
        if (memory.Explored.Length != cells) memory.Explored = new byte[cells];
        // Everyone knows the roads that are there when a battle begins, but for those the player built in an earlier one.
        if (memory.Roads.Length != cells) memory.Roads = Map.RoadCells.Select(kind => kind == (byte)RoadKind.Built ? (byte)RoadKind.None : kind).ToArray();
        var lit = _inSight[owner];
        Array.Clear(lit);
        _looked.Clear();
        if (_views.Count > MostViews) _views.Clear();

        foreach (var b in _lookouts)
            if (b.Owner == owner) LookOut(lit, b.Center, StatsOf(b).Sight, 1, false);
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Owner == owner && u.Mode != UnitMode.Docked) LookOut(lit, u.Pos, StatsOf(u).Sight, StatsOf(u).Scouting, false);
        }
        foreach (var d in State.Drones)
            if (d.Owner == owner) LookOut(lit, d.Pos, Data.Units[d.Launcher].Drones!.Sight, 1, true);
    }

    /// <summary>Lights the ground seen from where a lookout is.</summary>
    void LookOut(byte[] inSight, Vector2 at, float sight, float scouting, bool fromAbove)
    {
        int cell = Map.CellAt(at), x = cell % Map.Size / BlockCells, z = cell / Map.Size / BlockCells;
        var key = (z * Map.Size + x, HashCode.Combine(sight, scouting, fromAbove));
        if (!_looked.Add(key)) return;
        if (!_views.TryGetValue(key, out var view))
            _views[key] = view = ViewFrom((new Vector2(x, z) + new Vector2(0.5f)) * (BlockCells * MapState.CellSize), sight, scouting, fromAbove);
        foreach (int lit in view) inSight[lit] = 1;
        inSight[cell] = 1; // always the ground underfoot
    }

    /// <summary>The cells one lookout can see, trees hiding them as they hide vehicles (see <see cref="CoverFactor"/>).</summary>
    int[] ViewFrom(Vector2 from, float sight, float scouting, bool fromAbove)
    {
        var cover = Data.Rules.Cover;
        float Reach(float share) => sight * (1 - Math.Clamp((1 - share) / scouting, 0, 0.9f));
        float open = sight, inTrees = Reach(cover.InTrees), behind = Reach(cover.BehindTrees);
        float size = Map.WorldSize;
        from = Vector2.Clamp(from, Vector2.Zero, new Vector2(size - 1));
        int home = Map.CellAt(from);
        if (_marked.Length != Map.Size * Map.Size) _marked = new byte[Map.Size * Map.Size];
        _lit.Clear();
        _lit.Add(home);
        _marked[home] = 1;
        // Lines of sight fanned out closely enough that no cell at the rim falls between two.
        int rays = (int)MathF.Ceiling(MathF.Tau * sight / (MapState.CellSize * 0.85f));
        float step = MapState.CellSize * 0.7f;
        for (int r = 0; r < rays; r++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * r / rays);
            bool screened = false;
            for (float d = step; d <= sight; d += step)
            {
                var p = from + new Vector2(cos, sin) * d;
                if (p.X < 0 || p.Y < 0 || p.X >= size || p.Y >= size) break;
                int cell = Map.CellAt(p);
                bool forest = Map.GroundAt(cell) == Ground.Forest;
                if (_marked[cell] == 0 && d <= (forest ? inTrees : screened && !fromAbove ? behind : open))
                {
                    _marked[cell] = 1;
                    _lit.Add(cell);
                }
                if (forest && d >= 12) screened = true;
            }
        }
        foreach (int cell in _lit) _marked[cell] = 0;
        return _lit.ToArray();
    }

    /// <summary>Keeps what a side has in sight up to date; what isn't stays as it was last seen.</summary>
    void Remember(SideMemory memory)
    {
        int owner = memory.Owner;
        bool changed = false;
        foreach (var b in State.Buildings)
        {
            if (b.Owner == owner || !InSight(b, owner)) continue;
            b.Seen = true;
            var copy = new Building
            {
                Id = b.Id, Type = b.Type, Owner = b.Owner, X = b.X, Z = b.Z, W = b.W, H = b.H, Turn = b.Turn, SeenAt = State.Tick,
                Health = b.Health, Progress = b.Progress, Complete = b.Complete, Status = b.Status, EntryPoint = b.EntryPoint, Seen = true,
            };
            int at = memory.Memories.FindIndex(m => m.Id == b.Id);
            if (at < 0) { memory.Memories.Add(copy); changed = true; } else memory.Memories[at] = copy;
        }
        // Gone, and someone has looked.
        changed |= memory.Memories.RemoveAll(m => !_buildingById.ContainsKey(m.Id) && InSight(m, owner)) > 0;
        if (changed && owner == Owners.Player) KnownVersion++;

        // A ghost goes when its ground is looked at again, or when the vehicle it stood for turns up anywhere.
        memory.Ghosts.RemoveAll(g => InSight(g.Pos, owner) || (UnitIndex(g.Id) is >= 0 and var i && State.Units[i].Spotted));
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Owner == owner || !u.Spotted) continue;
            memory.Ghosts.Add(new Ghost { Id = u.Id, Type = u.Type, Pos = u.Pos, Heading = u.Heading, Health = u.Health, SeenAt = State.Tick });
        }

        foreach (var bridge in State.Bridges)
        {
            if (!bridge.Cells.Exists(c => CellInSight(c, owner))) continue;
            var seen = memory.Bridges.Find(m => m.Id == bridge.Id);
            if (seen == null) memory.Bridges.Add(seen = new BridgeMemory { Id = bridge.Id });
            seen.Health = bridge.Health;
            seen.Down = bridge.Down;
        }
        if (owner != Owners.Player) return;
        ShowBridges();
        bool survey = memory.Deposits.Count == 0;
        foreach (int cell in DepositCells)
            if (survey || CellInSight(cell, owner)) memory.Deposits[cell] = Map.DepositAmount[cell];
    }

    /// <summary>Puts the player's memory of each bridge where the views look for it.</summary>
    void ShowBridges()
    {
        foreach (var bridge in State.Bridges)
        {
            var seen = State.Memory(Owners.Player).Bridges.Find(m => m.Id == bridge.Id);
            bridge.SeenHealth = seen?.Health ?? 1;
            bridge.SeenDown = seen?.Down ?? false;
            bridge.Known = seen != null || KnowsBridge(bridge, Owners.Player);
        }
    }
}
