using System.Numerics;
using System.Text.Json.Serialization;

namespace LogRts.Sim;

/// <summary>A ford is shallow water: vehicles cross it slowly, and nothing is built on it.</summary>
public enum Ground : byte { Grass, DryGrass, Dirt, Forest, Urban, Rock, Water, Ford }
public enum RoadKind : byte { None, Existing, Built }

/// <summary>A neutral, weathered structure placed by the generator. Scenery that blocks movement (rail lines don't). The cells of a
/// "railway" or "railway_double" make a line together, over water too.</summary>
public sealed class NeutralStructure
{
    public string Kind { get; set; } = "house";
    public int X { get; set; }
    public int Z { get; set; }
    public int W { get; set; } = 1;
    public int H { get; set; } = 1;
    public float Height { get; set; } = 6;
}

public sealed class EntryPointState
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "road";
    /// <summary>Whose supplies from home arrive here.</summary>
    public int Owner { get; set; } = 1;
    public int X { get; set; }
    public int Z { get; set; }
}

/// <summary>The battle map: a square grid of 8 m cells. World X/Z run from 0 to Size * CellSize.</summary>
public sealed class MapState
{
    public const float CellSize = 8f;
    public const float WaterLevel = 0f;
    /// <summary>How high a bridge's deck stands.</summary>
    public const float DeckHeight = 1.6f;
    public const byte NoDeck = 0, StandingDeck = 1, FallenDeck = 2;

    public int Size { get; set; }
    public byte[] GroundCells { get; set; } = Array.Empty<byte>();
    public byte[] RoadCells { get; set; } = Array.Empty<byte>();
    /// <summary>Water cells spanned by a bridge: <see cref="StandingDeck"/> or <see cref="FallenDeck"/>.</summary>
    public byte[] Deck { get; set; } = Array.Empty<byte>();
    /// <summary>Bumped when decking is laid, falls or goes back up.</summary>
    [JsonIgnore] public int DeckVersion;
    /// <summary>1 where a neutral structure blocks the cell.</summary>
    public byte[] Blocked { get; set; } = Array.Empty<byte>();
    /// <summary>Good index + 1, or 0 for none.</summary>
    public byte[] DepositGood { get; set; } = Array.Empty<byte>();
    public float[] DepositAmount { get; set; } = Array.Empty<float>();
    /// <summary>Id of the building standing on the cell, or 0.</summary>
    public int[] Occupant { get; set; } = Array.Empty<int>();
    /// <summary>(Size + 1)² vertex heights in meters.</summary>
    public float[] Heights { get; set; } = Array.Empty<float>();
    public List<NeutralStructure> Neutrals { get; set; } = new();
    public List<EntryPointState> EntryPoints { get; set; } = new();
    /// <summary>Cells that a road built during the battle filled in or decked over. All were water or rock before.</summary>
    public List<int> Reshaped { get; set; } = new();
    bool _building;
    public int StartX { get; set; }
    public int StartZ { get; set; }
    public int EnemyX { get; set; }
    public int EnemyZ { get; set; }

    /// <summary>Movement cost per cell: 0 is impassable, 10 is open ground. Derived, so not saved.</summary>
    [JsonIgnore] public byte[] Cost = Array.Empty<byte>();
    /// <summary>Bumped when passability or cost changes.</summary>
    [JsonIgnore] public int NavVersion;
    [JsonIgnore] public int RoadVersion;

    public MapState() { }

    public MapState(int size)
    {
        Size = size;
        int n = size * size;
        GroundCells = new byte[n]; RoadCells = new byte[n]; Blocked = new byte[n]; Deck = new byte[n];
        DepositGood = new byte[n]; DepositAmount = new float[n]; Occupant = new int[n];
        Heights = new float[(size + 1) * (size + 1)];
        Cost = new byte[n];
    }

    [JsonIgnore] public float WorldSize => Size * CellSize;

    public int Index(int x, int z) => z * Size + x;
    public bool InBounds(int x, int z) => (uint)x < (uint)Size && (uint)z < (uint)Size;
    public int CellAt(Vector2 p) =>
        Index(Math.Clamp((int)(p.X / CellSize), 0, Size - 1), Math.Clamp((int)(p.Y / CellSize), 0, Size - 1));
    public Vector2 Center(int cell) => new((cell % Size + 0.5f) * CellSize, (cell / Size + 0.5f) * CellSize);
    public Ground GroundAt(int cell) => (Ground)GroundCells[cell];
    public bool Passable(int cell) => Cost[cell] != 0;
    public bool PassableAt(Vector2 p) =>
        p.X >= 0 && p.Y >= 0 && p.X < WorldSize && p.Y < WorldSize && Cost[CellAt(p)] != 0;

    public float HeightAt(Vector2 p)
    {
        float gx = Math.Clamp(p.X / CellSize, 0, Size - 0.001f), gz = Math.Clamp(p.Y / CellSize, 0, Size - 0.001f);
        int x = (int)gx, z = (int)gz, w = Size + 1;
        float fx = gx - x, fz = gz - z;
        float a = Heights[z * w + x], b = Heights[z * w + x + 1], c = Heights[(z + 1) * w + x], d = Heights[(z + 1) * w + x + 1];
        return a + (b - a) * fx + (c - a) * fz + (a - b - c + d) * fx * fz;
    }

    /// <summary>What a vehicle stands on: the ground, or a bridge's deck above it.</summary>
    public float SurfaceAt(Vector2 p) => Deck[CellAt(p)] switch
    {
        StandingDeck => MathF.Max(HeightAt(p), DeckHeight),
        FallenDeck => MathF.Max(HeightAt(p), WaterLevel),
        _ => HeightAt(p),
    };

    /// <summary>Largest height difference across a cell, in meters.</summary>
    public float Steepness(int x, int z)
    {
        int w = Size + 1;
        float a = Heights[z * w + x], b = Heights[z * w + x + 1], c = Heights[(z + 1) * w + x], d = Heights[(z + 1) * w + x + 1];
        return MathF.Max(MathF.Max(a, b), MathF.Max(c, d)) - MathF.Min(MathF.Min(a, b), MathF.Min(c, d));
    }

    byte ComputeCost(int i)
    {
        if (Occupant[i] != 0 || Blocked[i] != 0 || Deck[i] == FallenDeck) return 0;
        if (RoadCells[i] != 0) return 7;
        if (Deck[i] == StandingDeck) return 10;
        return (Ground)GroundCells[i] switch
        {
            Ground.Water or Ground.Rock => 0,
            Ground.Forest => 18,
            Ground.Ford => 30,
            _ => 10,
        };
    }

    public void RefreshCost(int cell)
    {
        byte c = ComputeCost(cell);
        if (c == Cost[cell]) return;
        Cost[cell] = c;
        NavVersion++;
    }

    public void RebuildCosts()
    {
        if (Cost.Length != Size * Size) Cost = new byte[Size * Size];
        for (int i = 0; i < Cost.Length; i++) Cost[i] = ComputeCost(i);
        NavVersion++;
        RoadVersion++;
    }

    /// <summary>Terrain chunks (32x32 cells) whose heights or ground changed since the view last looked.</summary>
    [JsonIgnore] public readonly HashSet<int> DirtyChunks = new();
    public const int ChunkCells = 32;

    public void MarkDirty(int x, int z)
    {
        int chunks = Size / ChunkCells;
        // A cell's corners are shared with its neighbors, which may sit in another chunk.
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                if (InBounds(x + dx, z + dz)) DirtyChunks.Add((z + dz) / ChunkCells * chunks + (x + dx) / ChunkCells);
    }

    public void SetRoad(int cell, RoadKind kind)
    {
        if (RoadCells[cell] == (byte)kind) return;
        RoadCells[cell] = (byte)kind;
        _building = kind == RoadKind.Built;
        int x = cell % Size, z = cell / Size;
        if ((Ground)GroundCells[cell] == Ground.Water)
        {
            // A bridge, with decking either side of the road so opposing traffic has room to pass.
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    if (InBounds(x + dx, z + dz) && (Ground)GroundCells[Index(x + dx, z + dz)] == Ground.Water) Span(x + dx, z + dz);
        }
        // Units don't cut between blocked corners, so a road going corner to corner opens both of them.
        for (int dz = -1; dz <= 1; dz += 2)
            for (int dx = -1; dx <= 1; dx += 2)
            {
                if (!InBounds(x + dx, z + dz) || RoadCells[Index(x + dx, z + dz)] == 0) continue;
                // Over water the corners are decked too; on land, water beside the road is filled in.
                bool bridging = (Ground)GroundCells[cell] == Ground.Water || (Ground)GroundCells[Index(x + dx, z + dz)] == Ground.Water;
                Open(x + dx, z, bridging);
                Open(x, z + dz, bridging);
            }
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                if (InBounds(x + dx, z + dz)) BuildAbutment(Index(x + dx, z + dz));
        RefreshCost(cell);
        RoadVersion++;
    }

    /// <summary>Floats a single lane from bank to bank. The banks are the first and last cell, and become road.</summary>
    public void LayPontoon(IReadOnlyList<int> line)
    {
        _building = true;
        foreach (int c in line.Skip(1).SkipLast(1))
        {
            RoadCells[c] = (byte)RoadKind.Built;
            Span(c % Size, c / Size);
            RefreshCost(c);
        }
        for (int i = 1; i < line.Count; i++)
        {
            // Units don't cut between blocked corners, so a step corner to corner opens both of them.
            int a = line[i - 1], b = line[i];
            if (a % Size == b % Size || a / Size == b / Size) continue;
            Open(a % Size, b / Size, true);
            Open(b % Size, a / Size, true);
        }
        foreach (int bank in new[] { line[0], line[^1] })
            if (RoadCells[bank] == 0) SetRoad(bank, RoadKind.Built);
            else BuildAbutment(bank);
        RoadVersion++;
    }

    /// <summary>Takes a bridge's deck and the road on it away. The banks stay as they are.</summary>
    public void RemoveDeck(IEnumerable<int> cells)
    {
        foreach (int c in cells)
        {
            Deck[c] = NoDeck;
            RoadCells[c] = 0;
            RefreshCost(c);
        }
        DeckVersion++;
        RoadVersion++;
    }

    void Open(int x, int z, bool bridging)
    {
        var ground = (Ground)GroundCells[Index(x, z)];
        if (ground == Ground.Water && bridging) Span(x, z);
        else if (ground is Ground.Water or Ground.Rock) Fill(x, z);
    }

    /// <summary>How high a road on land stands above the water, at least.</summary>
    const float DryRoad = WaterLevel + 1;
    /// <summary>How far round a bridge's end the bank is built up: a little wider than the deck.</summary>
    const float AbutmentReach = 14;

    /// <summary>
    /// Keeps a road on land out of the water, and builds up the bank wherever one meets a bridge, so that both ends of
    /// every bridge stand on dry ground.
    /// </summary>
    public void BuildAbutment(int cell)
    {
        if (RoadCells[cell] == 0 || (Ground)GroundCells[cell] == Ground.Water) return;
        int x = cell % Size, z = cell / Size;
        bool end = false;
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                if (InBounds(x + dx, z + dz) && Index(x + dx, z + dz) is var n && RoadCells[n] != 0 && (Ground)GroundCells[n] == Ground.Water) end = true;
        var center = Center(cell);
        float reach = end ? AbutmentReach : CellSize * 0.75f; // a road away from a bridge only needs its own corners
        for (int vz = Math.Max(0, z - 2); vz <= Math.Min(Size, z + 3); vz++)
            for (int vx = Math.Max(0, x - 2); vx <= Math.Min(Size, x + 3); vx++)
            {
                ref float h = ref Heights[vz * (Size + 1) + vx];
                // At a bridge the bank is graded level, clear of the underside of the deck; elsewhere it is only ever raised.
                float level = end ? DeckHeight - 0.8f : DryRoad;
                if ((end ? h == level : h >= level) || Vector2.Distance(new Vector2(vx, vz) * CellSize, center) > reach) continue;
                h = level;
                MarkDirty(Math.Min(vx, Size - 1), Math.Min(vz, Size - 1));
            }
    }

    void Span(int x, int z)
    {
        int i = Index(x, z);
        if (Deck[i] != NoDeck) return;
        Deck[i] = StandingDeck;
        if (_building && !Reshaped.Contains(i)) Reshaped.Add(i);
        DeckVersion++;
        RefreshCost(i);
    }

    /// <summary>Cuts a way through rock.</summary>
    void Fill(int x, int z)
    {
        int w = Size + 1, i = Index(x, z);
        if (_building) Reshaped.Add(i);
        GroundCells[i] = (byte)Ground.Dirt;
        for (int v = 0; v < 4; v++)
        {
            ref float h = ref Heights[(z + v / 2) * w + x + v % 2];
            h = MathF.Max(h, WaterLevel + 1.2f);
        }
        RefreshCost(i);
        MarkDirty(x, z);
    }

    /// <summary>Levels a building footprint to its average height.</summary>
    public void Level(int x0, int z0, int w, int h)
    {
        int stride = Size + 1;
        float sum = 0;
        for (int z = z0; z <= z0 + h; z++)
            for (int x = x0; x <= x0 + w; x++) sum += Heights[z * stride + x];
        float avg = sum / ((w + 1) * (h + 1));
        for (int z = z0; z <= z0 + h; z++)
            for (int x = x0; x <= x0 + w; x++) Heights[z * stride + x] = avg;
        for (int z = z0; z < z0 + h; z++)
            for (int x = x0; x < x0 + w; x++) MarkDirty(x, z);
    }

    /// <summary>Nearest cell to <paramref name="cell"/> that satisfies the test, searching square rings outward; -1 if none.</summary>
    public int Nearest(int cell, int maxRing, Func<int, bool> test)
    {
        int cx = cell % Size, cz = cell / Size;
        for (int r = 0; r <= maxRing; r++)
        {
            int best = -1, bestD = int.MaxValue;
            for (int dz = -r; dz <= r; dz++)
            {
                int step = Math.Abs(dz) == r ? 1 : Math.Max(1, 2 * r);
                for (int dx = -r; dx <= r; dx += step)
                {
                    int x = cx + dx, z = cz + dz;
                    if (!InBounds(x, z)) continue;
                    int d = dx * dx + dz * dz, i = Index(x, z);
                    if (d < bestD && test(i)) { best = i; bestD = d; }
                }
            }
            if (best >= 0) return best;
        }
        return -1;
    }

    /// <summary>True if a straight line between two points only crosses passable cells.</summary>
    public bool LineClear(Vector2 a, Vector2 b)
    {
        var d = b - a;
        int steps = (int)(MathF.Max(MathF.Abs(d.X), MathF.Abs(d.Y)) / (CellSize * 0.45f)) + 1;
        // Two parallel rays keep wide vehicles from clipping corners.
        var side = d.LengthSquared() < 0.01f ? Vector2.Zero : Vector2.Normalize(new Vector2(-d.Y, d.X)) * 2.5f;
        for (int i = 1; i <= steps; i++)
        {
            var p = a + d * (i / (float)steps);
            if (!PassableAt(p + side) || !PassableAt(p - side)) return false;
        }
        return true;
    }
}
