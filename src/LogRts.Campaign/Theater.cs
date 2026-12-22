using System.Numerics;

namespace LogRts.Campaign;

/// <summary>game/data/campaign/theater.json as it is written.</summary>
public sealed class TheaterDef
{
    /// <summary>The map, one string per row and one character per cell: a region's <see cref="RegionDef.Cell"/>, or '.' for sea.</summary>
    public List<string> Rows { get; set; } = new();
    public List<RegionDef> Regions { get; set; } = new();
}

public sealed class RegionDef
{
    /// <summary>The character that marks the region in the rows.</summary>
    public string Cell { get; set; } = "";
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Terrain { get; set; } = "";
    /// <summary>Nation id.</summary>
    public string Owner { get; set; } = "";
    /// <summary>The major nation whose goods come in from home here; null for none.</summary>
    public string? Entry { get; set; }
    /// <summary>0 to 1.</summary>
    public float Urbanization { get; set; }
    /// <summary>0 to 3.</summary>
    public int Fortification { get; set; }
    /// <summary>Counts for victory.</summary>
    public bool Key { get; set; }
    /// <summary>Size 1 to 3 by good.</summary>
    public Dictionary<string, int> Deposits { get; set; } = new();
    public int Road { get; set; }
    public int Rail { get; set; }
    public int Port { get; set; }
    /// <summary>Level by building id.</summary>
    public Dictionary<string, int> Facilities { get; set; } = new();
    /// <summary>In thousands.</summary>
    public int Population { get; set; }
    /// <summary>The seed of the battle map, so that the ground is the same every time.</summary>
    public int Seed { get; set; }
}

/// <summary>A region with its ids resolved and its shape worked out.</summary>
public sealed class Region
{
    public required RegionDef Def { get; init; }
    public required int Index { get; init; }
    /// <summary>Nation at the start.</summary>
    public required int Owner { get; init; }
    /// <summary>The nation that brings goods from home here; -1 for none.</summary>
    public required int Entry { get; init; }
    /// <summary>Size of the deposit by good; zero for none.</summary>
    public required int[] Deposits { get; init; }
    /// <summary>Level of the facility by building type at the start; zero for none.</summary>
    public required int[] Facilities { get; init; }

    public int Cells { get; internal set; }
    /// <summary>A point well inside the region, in cells: for its name and its marks.</summary>
    public Vector2 Center { get; internal set; }
    public bool Coastal { get; internal set; }
    public bool AtMapEdge { get; internal set; }
    /// <summary>Regions that share a border with this one, by index.</summary>
    public int[] Neighbors { get; internal set; } = Array.Empty<int>();
    /// <summary>The bodies of water this region borders.</summary>
    internal HashSet<int> Seas { get; } = new();
    /// <summary>Whether two regions lie on one body of water, so that ports in both can be linked by ship.</summary>
    public bool SharesSea(Region other) => other != this && Seas.Overlaps(other.Seas);
    /// <summary>Ports this one reaches by sea at the start, by index.</summary>
    public int[] SeaLinks { get; internal set; } = Array.Empty<int>();
    /// <summary>The smoothed edge of the region as a closed ring (the first point is not repeated), in cells.</summary>
    public Vector2[] Outline { get; internal set; } = Array.Empty<Vector2>();
}

/// <summary>
/// A stretch of border between two regions, between a region and the sea, or between a region and the edge of the map.
/// The smoothed line is shared by both sides, so their shapes fit together.
/// </summary>
/// <param name="A">A region.</param>
/// <param name="B">The region on the other side, <see cref="Theater.Sea"/> or <see cref="Theater.OffMap"/>.</param>
public sealed record BorderLine(int A, int B, Vector2[] Points, bool Closed);

/// <summary>The theater map: which cell is which region, and everything that follows from that.</summary>
public sealed class Theater
{
    public const int Sea = -1, OffMap = -2;
    /// <summary>Cell edges two regions must share to count as neighbors, so that a single touching step is no border.</summary>
    public const int MinBorder = 2;

    public static readonly string[] Terrains = { "plains", "industrial_mixed", "hills", "forest", "desert", "urban", "coast" };

    public int Width { get; }
    public int Height { get; }
    public IReadOnlyList<Region> Regions { get; }
    public IReadOnlyList<BorderLine> Borders { get; }

    readonly int[] _cells;
    readonly Dictionary<string, int> _id = new();

    /// <summary>The region of a cell, or <see cref="Sea"/>, or <see cref="OffMap"/> outside the rows.</summary>
    public int At(int x, int y) => x < 0 || y < 0 || x >= Width || y >= Height ? OffMap : _cells[x + y * Width];

    public int Region(string id) => _id.TryGetValue(id, out int i) ? i : throw new InvalidDataException($"Unknown region '{id}'");

    /// <param name="regions">Already resolved, in the order of the file.</param>
    /// <param name="wrong">Makes the error for something wrong in the file.</param>
    internal Theater(List<string> rows, List<Region> regions, Func<string, InvalidDataException> wrong)
    {
        Regions = regions;
        if (rows.Count == 0 || rows[0] == null || rows[0].Length == 0) throw wrong("there are no rows");
        Width = rows[0].Length;
        Height = rows.Count;

        var byCell = new Dictionary<char, int>();
        foreach (var r in regions)
        {
            if (!_id.TryAdd(r.Def.Id, r.Index) || r.Def.Id == "") throw wrong($"missing or duplicate region id '{r.Def.Id}'");
            if (r.Def.Cell is not { Length: 1 } || r.Def.Cell == "." || !byCell.TryAdd(r.Def.Cell[0], r.Index))
                throw wrong($"region '{r.Def.Id}' needs a cell of its own, one character, not '{r.Def.Cell}'");
        }
        _cells = new int[Width * Height];
        for (int y = 0; y < Height; y++)
        {
            if (rows[y]?.Length != Width) throw wrong($"row {y} is not {Width} wide");
            for (int x = 0; x < Width; x++)
                _cells[x + y * Width] = rows[y][x] == '.' ? Sea : byCell.TryGetValue(rows[y][x], out int r) ? r
                    : throw wrong($"row {y} column {x}: no region has the cell '{rows[y][x]}'");
        }

        CheckShapes(wrong);
        FindNeighbors();
        FindSeaLinks();
        FindCenters();
        Borders = TraceBorders();
        BuildOutlines(wrong);
    }

    static readonly (int X, int Y)[] Sides = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    /// <summary>The connected pieces of the cells that match, by 4-neighbor steps.</summary>
    int[] Pieces(Func<int, bool> match, out int count)
    {
        var piece = new int[_cells.Length];
        Array.Fill(piece, -1);
        count = 0;
        var open = new Stack<int>();
        for (int i = 0; i < _cells.Length; i++)
        {
            if (piece[i] >= 0 || !match(_cells[i])) continue;
            open.Push(i);
            piece[i] = count;
            while (open.Count > 0)
            {
                int c = open.Pop(), x = c % Width, y = c / Width;
                foreach (var (dx, dy) in Sides)
                {
                    int u = x + dx, v = y + dy, n = u + v * Width;
                    if (At(u, v) == OffMap || piece[n] >= 0 || _cells[n] != _cells[c]) continue;
                    piece[n] = count;
                    open.Push(n);
                }
            }
            count++;
        }
        return piece;
    }

    void CheckShapes(Func<string, InvalidDataException> wrong)
    {
        foreach (var r in Regions)
        {
            Pieces(c => c == r.Index, out int count);
            if (count != 1) throw wrong($"region '{r.Def.Id}' is in {count} pieces");
        }
        // A region that touches itself only at a corner has no single outline.
        for (int y = 0; y < Height - 1; y++)
            for (int x = 0; x < Width - 1; x++)
            {
                int p = At(x, y), q = At(x + 1, y + 1), r = At(x + 1, y), s = At(x, y + 1);
                int pinched = p == q && p != Sea && r != p && s != p ? p : r == s && r != Sea && p != r && q != r ? r : Sea;
                if (pinched != Sea) throw wrong($"region '{Regions[pinched].Def.Id}' touches itself only at a corner at row {y} column {x}");
            }
    }

    void FindNeighbors()
    {
        var shared = new int[Regions.Count, Regions.Count];
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                int a = At(x, y);
                if (a == Sea) continue;
                Regions[a].Cells++;
                foreach (var (dx, dy) in Sides)
                {
                    int b = At(x + dx, y + dy);
                    if (b == Sea) Regions[a].Coastal = true;
                    else if (b == OffMap) Regions[a].AtMapEdge = true;
                    else if (b != a) shared[a, b]++;
                }
            }
        foreach (var r in Regions)
            r.Neighbors = Enumerable.Range(0, Regions.Count).Where(b => shared[r.Index, b] >= MinBorder).ToArray();
    }

    /// <summary>Two ports are linked when they lie on the same body of water. Ports built later link the same way.</summary>
    void FindSeaLinks()
    {
        var water = Pieces(c => c == Sea, out _);
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                int a = At(x, y);
                if (a == Sea) continue;
                foreach (var (dx, dy) in Sides)
                    if (At(x + dx, y + dy) == Sea) Regions[a].Seas.Add(water[x + dx + (y + dy) * Width]);
            }
        foreach (var r in Regions)
            r.SeaLinks = r.Def.Port < 1 ? Array.Empty<int>() : Regions.Where(o => o.Def.Port >= 1 && r.SharesSea(o)).Select(o => o.Index).ToArray();
    }

    /// <summary>The cell farthest from the region's edge; among equals, the one nearest its middle.</summary>
    void FindCenters()
    {
        // Steps to the nearest cell of something else, by breadth-first search from all edges at once.
        var depth = new int[_cells.Length];
        var open = new Queue<int>();
        for (int i = 0; i < _cells.Length; i++)
        {
            if (_cells[i] == Sea) continue;
            if (Sides.Any(s => At(i % Width + s.X, i / Width + s.Y) != _cells[i])) { depth[i] = 1; open.Enqueue(i); }
        }
        while (open.Count > 0)
        {
            int c = open.Dequeue();
            foreach (var (dx, dy) in Sides)
            {
                int u = c % Width + dx, v = c / Width + dy, n = u + v * Width;
                if (At(u, v) != _cells[c] || depth[n] != 0) continue;
                depth[n] = depth[c] + 1;
                open.Enqueue(n);
            }
        }
        foreach (var r in Regions)
        {
            var cells = Enumerable.Range(0, _cells.Length).Where(i => _cells[i] == r.Index).ToList();
            var middle = cells.Aggregate(Vector2.Zero, (sum, i) => sum + CellCenter(i)) / cells.Count;
            r.Center = CellCenter(cells.OrderByDescending(i => depth[i]).ThenBy(i => Vector2.DistanceSquared(CellCenter(i), middle)).First());
        }
    }

    Vector2 CellCenter(int cell) => new(cell % Width + 0.5f, cell / Width + 0.5f);

    // ---- Borders ----

    /// <summary>
    /// Follows the cell edges between different things from one meeting point to the next, and smooths each stretch once,
    /// so that both sides of a border get the same line.
    /// </summary>
    List<BorderLine> TraceBorders()
    {
        // The corners of the cells are numbered row by row. Each edge between two of them that has different things
        // on its two sides is kept with that pair.
        int across = Width + 1;
        var edges = new List<(int From, int To, int A, int B)>();
        void Edge(int from, int to, int a, int b)
        {
            if (a == b || (a < 0 && b < 0)) return;
            // The region first; between two regions, the lower index.
            if (a < 0 || (b >= 0 && b < a)) (a, b) = (b, a);
            edges.Add((from, to, a, b));
        }
        for (int y = 0; y <= Height; y++)
            for (int x = 0; x <= Width; x++)
            {
                int corner = x + y * across;
                if (x < Width) Edge(corner, corner + 1, At(x, y - 1), At(x, y));
                if (y < Height) Edge(corner, corner + across, At(x - 1, y), At(x, y));
            }

        var at = new Dictionary<int, List<int>>();
        for (int e = 0; e < edges.Count; e++)
            foreach (int c in new[] { edges[e].From, edges[e].To })
                (at.TryGetValue(c, out var list) ? list : at[c] = new()).Add(e);

        bool Meeting(int corner)
        {
            var here = at[corner];
            int x = corner % across, y = corner / across;
            return here.Count != 2 || (edges[here[0]].A, edges[here[0]].B) != (edges[here[1]].A, edges[here[1]].B)
                || (x == 0 || x == Width) && (y == 0 || y == Height); // the corners of the map stay square
        }

        var used = new bool[edges.Count];
        var lines = new List<BorderLine>();
        Vector2 Point(int corner) => new(corner % across, corner / across);

        void Follow(int start, int first)
        {
            var path = new List<Vector2> { Point(start) };
            int corner = start, edge = first;
            while (true)
            {
                used[edge] = true;
                corner = edges[edge].From == corner ? edges[edge].To : edges[edge].From;
                path.Add(Point(corner));
                if (corner == start || Meeting(corner)) break;
                edge = at[corner][0] == edge ? at[corner][1] : at[corner][0];
            }
            // A ring with no meeting point on it: an island, say.
            bool closed = corner == start && !Meeting(start);
            if (closed) path.RemoveAt(path.Count - 1);
            lines.Add(new BorderLine(edges[first].A, edges[first].B, Smooth(path, closed), closed));
        }

        foreach (int corner in at.Keys.Where(Meeting).Order())
            foreach (int e in at[corner])
                if (!used[e]) Follow(corner, e);
        for (int e = 0; e < edges.Count; e++)
            if (!used[e]) Follow(edges[e].From, e);
        return lines;
    }

    /// <summary>Cuts the steps of the grid: through the middle of each edge, then the corners rounded off twice. The ends stay.</summary>
    static Vector2[] Smooth(List<Vector2> path, bool closed)
    {
        var points = new List<Vector2>();
        if (closed)
            for (int i = 0; i < path.Count; i++) points.Add((path[i] + path[(i + 1) % path.Count]) / 2);
        else
        {
            points.Add(path[0]);
            for (int i = 0; i + 1 < path.Count; i++) points.Add((path[i] + path[i + 1]) / 2);
            points.Add(path[^1]);
        }
        for (int pass = 0; pass < 2; pass++)
        {
            var round = new List<Vector2>();
            int count = closed ? points.Count : points.Count - 1;
            if (!closed) round.Add(points[0]);
            for (int i = 0; i < count; i++)
            {
                Vector2 a = points[i], b = points[(i + 1) % points.Count];
                round.Add(Vector2.Lerp(a, b, 0.25f));
                round.Add(Vector2.Lerp(a, b, 0.75f));
            }
            if (!closed) round.Add(points[^1]);
            points = round;
        }
        return points.ToArray();
    }

    /// <summary>Joins each region's stretches of border end to end into its ring.</summary>
    void BuildOutlines(Func<string, InvalidDataException> wrong)
    {
        foreach (var r in Regions)
        {
            var left = Borders.Where(b => b.A == r.Index || b.B == r.Index).ToList();
            var ring = new List<Vector2>(left[0].Points);
            bool ringIsClosed = left[0].Closed;
            left.RemoveAt(0);
            while (!ringIsClosed && left.Count > 0)
            {
                var end = ring[^1];
                if (end == ring[0]) break;
                int next = left.FindIndex(b => !b.Closed && (b.Points[0] == end || b.Points[^1] == end));
                if (next < 0) break;
                var points = left[next].Points;
                ring.AddRange((points[0] == end ? points : points.Reverse()).Skip(1));
                left.RemoveAt(next);
            }
            // Anything left over is a second ring: a lake or another region inside this one.
            if (left.Count > 0) throw wrong($"region '{r.Def.Id}' surrounds a lake or another region");
            if (!ringIsClosed) ring.RemoveAt(ring.Count - 1); // the last point is the first again
            r.Outline = ring.ToArray();
        }
    }
}
