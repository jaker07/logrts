using System.Numerics;

namespace LogRts.Sim;

// Fog of war: which ground the player can see now, which they have seen before, and what they last saw of the
// enemy there. Refreshed with sight, twice a second. The enemy keeps no such memory.
public sealed partial class BattleSim
{
    byte[] _inSight = Array.Empty<byte>();
    readonly HashSet<(int Block, int Eyes)> _looked = new();
    // Lookouts alike in sight and standing close together share one view, taken from the middle of their block
    // of cells. What can be seen from there never changes (woods aren't cleared), so it is only worked out once.
    readonly Dictionary<(int Block, int Eyes), int[]> _views = new();
    const int BlockCells = 2;
    byte[] _marked = Array.Empty<byte>();
    readonly List<int> _lit = new();
    const int MostViews = 12000;

    /// <summary>Goes up every time the fog is worked out afresh.</summary>
    public int FogVersion { get; private set; }

    public bool CellInSight(int cell) => _inSight[cell] != 0;
    public bool CellExplored(int cell) => State.Explored[cell] != 0;
    public bool InSight(Vector2 p) => CellInSight(Map.CellAt(p));

    /// <summary>The player's own, or one they have eyes on right now.</summary>
    public bool InSight(Building b)
    {
        if (b.Owner == Owners.Player) return true;
        for (int z = b.Z; z < b.Z + b.H; z++)
            for (int x = b.X; x < b.X + b.W; x++)
                if (CellInSight(Map.Index(x, z))) return true;
        return false;
    }

    void UpdateFog()
    {
        LookAround();
        for (int i = 0; i < _inSight.Length; i++) State.Explored[i] |= _inSight[i];
        Remember();
        FogVersion++;
    }

    /// <summary>Works out what is in sight from where everything stands. Changes nothing that gets saved.</summary>
    void LookAround()
    {
        int cells = Map.Size * Map.Size;
        if (_inSight.Length != cells) _inSight = new byte[cells];
        if (State.Explored.Length != cells) State.Explored = new byte[cells];
        Array.Clear(_inSight);
        _looked.Clear();
        if (_views.Count > MostViews) _views.Clear();

        foreach (var b in _lookouts)
            if (b.Owner == Owners.Player) LookOut(b.Center, Stats.Buildings[b.Type].Sight, 1, false);
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Owner == Owners.Player && u.Mode != UnitMode.Docked) LookOut(u.Pos, Stats.Units[u.Type].Sight, Stats.Units[u.Type].Scouting, false);
        }
        foreach (var d in State.Drones)
            if (d.Owner == Owners.Player) LookOut(d.Pos, Data.Units[d.Launcher].Drones!.Sight, 1, true);
    }

    /// <summary>Lights the ground seen from where a lookout is.</summary>
    void LookOut(Vector2 at, float sight, float scouting, bool fromAbove)
    {
        int cell = Map.CellAt(at), x = cell % Map.Size / BlockCells, z = cell / Map.Size / BlockCells;
        var key = (z * Map.Size + x, HashCode.Combine(sight, scouting, fromAbove));
        if (!_looked.Add(key)) return;
        if (!_views.TryGetValue(key, out var view))
            _views[key] = view = ViewFrom((new Vector2(x, z) + new Vector2(0.5f)) * (BlockCells * MapState.CellSize), sight, scouting, fromAbove);
        foreach (int lit in view) _inSight[lit] = 1;
        _inSight[cell] = 1; // always the ground underfoot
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
        if (_marked.Length != _inSight.Length) _marked = new byte[_inSight.Length];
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

    /// <summary>Keeps what is in sight up to date; what isn't stays as it was last seen.</summary>
    void Remember()
    {
        foreach (var b in State.Buildings)
        {
            if (b.Owner == Owners.Player || !InSight(b)) continue;
            b.Seen = true;
            var copy = new Building
            {
                Id = b.Id, Type = b.Type, Owner = b.Owner, X = b.X, Z = b.Z, W = b.W, H = b.H,
                Health = b.Health, Progress = b.Progress, Complete = b.Complete, Status = b.Status, EntryPoint = b.EntryPoint, Seen = true,
            };
            int at = State.Memories.FindIndex(m => m.Id == b.Id);
            if (at < 0) State.Memories.Add(copy); else State.Memories[at] = copy;
        }
        // Gone, and someone has looked.
        State.Memories.RemoveAll(m => !_buildingById.ContainsKey(m.Id) && InSight(m));

        // A ghost goes when its ground is looked at again, or when the vehicle it stood for turns up anywhere.
        State.Ghosts.RemoveAll(g => InSight(g.Pos) || (UnitIndex(g.Id) is >= 0 and var i && State.Units[i].Spotted));
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Owner == Owners.Player || !u.Spotted) continue;
            State.Ghosts.Add(new Ghost { Id = u.Id, Type = u.Type, Pos = u.Pos, Heading = u.Heading });
        }

        foreach (var bridge in State.Bridges)
        {
            if (!bridge.Cells.Exists(CellInSight)) continue;
            bridge.SeenHealth = bridge.Health;
            bridge.SeenDown = bridge.Down;
        }
    }
}
