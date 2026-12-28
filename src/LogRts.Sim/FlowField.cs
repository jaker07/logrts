using System.Runtime.CompilerServices;

namespace LogRts.Sim;

/// <summary>Directions toward one goal cell for the whole map, shared by every unit heading there.</summary>
public sealed class FlowField
{
    static readonly int[] Dx = { 1, -1, 0, 0, 1, 1, -1, -1 };
    static readonly int[] Dz = { 0, 0, 1, -1, 1, -1, 1, -1 };
    const int Buckets = 64; // must exceed the largest step cost: 42, from corner to corner in a ford

    public int Goal;
    internal int Key;
    /// <summary>What it costs from a cell to the goal: 10 for each cell of open ground, 7 on a road.</summary>
    public int CostFrom(int cell) => _dist[cell];
    public int NavVersion = -1;
    public long LastUsed;
    /// <summary>Next cell on the way to the goal; -1 when unreachable (the goal points to itself).</summary>
    public int[] Next = Array.Empty<int>();

    int[] _dist = Array.Empty<int>();
    readonly List<int>[] _buckets = Enumerable.Range(0, Buckets).Select(_ => new List<int>(512)).ToArray();

    /// <summary>Bucketed Dijkstra (Dial's algorithm) outward from the goal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)] // skip the slow first-run compile, which stuttered early orders
    public void Build(MapState map, int goal, IReadOnlyCollection<int>? closed = null)
    {
        int size = map.Size, n = size * size;
        if (Next.Length != n) { Next = new int[n]; _dist = new int[n]; }
        Array.Fill(Next, -1);
        Array.Fill(_dist, int.MaxValue);
        Goal = goal;
        NavVersion = map.NavVersion;
        var cost = map.Cost;
        if (closed is { Count: > 0 })
        {
            cost = (byte[])cost.Clone();
            foreach (int c in closed) cost[c] = 0;
        }
        if (cost[goal] == 0) return;

        _dist[goal] = 0;
        Next[goal] = goal;
        _buckets[0].Add(goal);
        int pending = 1;
        Span<int> offset = stackalloc int[8];
        for (int k = 0; k < 8; k++) offset[k] = Dz[k] * size + Dx[k];

        for (int d = 0; pending > 0; d++)
        {
            var bucket = _buckets[d % Buckets];
            for (int bi = 0; bi < bucket.Count; bi++)
            {
                int c = bucket[bi];
                pending--;
                if (_dist[c] != d) continue;
                int x = c % size, z = c / size;
                int leave = cost[c];
                for (int k = 0; k < 8; k++)
                {
                    int nx = x + Dx[k], nz = z + Dz[k];
                    if ((uint)nx >= (uint)size || (uint)nz >= (uint)size) continue;
                    int ni = c + offset[k];
                    int nc = cost[ni];
                    if (nc == 0) continue;
                    int step = (leave + nc) / 2;
                    if (k >= 4)
                    {
                        if (cost[z * size + nx] == 0 || cost[nz * size + x] == 0) continue; // no corner cutting
                        step = step * 14 / 10;
                    }
                    int nd = d + step;
                    if (nd >= _dist[ni]) continue;
                    _dist[ni] = nd;
                    Next[ni] = c;
                    _buckets[nd % Buckets].Add(ni);
                    pending++;
                }
            }
            bucket.Clear();
        }
    }

    public bool Reaches(int cell) => Next[cell] >= 0;

    /// <summary>The length of the way from a cell to the goal, in meters.</summary>
    public float Meters(MapState map, int cell)
    {
        float length = 0;
        for (int steps = 0; cell != Goal && Next[cell] >= 0 && steps < Next.Length; steps++)
        {
            int next = Next[cell];
            length += next % map.Size != cell % map.Size && next / map.Size != cell / map.Size ? 1.414f : 1;
            cell = next;
        }
        return length * MapState.CellSize;
    }
}

/// <summary>Keeps recently used flow fields and limits how many are built per tick.</summary>
public sealed class FlowFieldCache
{
    const int Capacity = 96;
    readonly Dictionary<int, FlowField> _fields = new();
    long _clock;
    int _budget;

    public int BuildsPerTick = 2;
    public int Count => _fields.Count;

    public void BeginTick() => _budget = BuildsPerTick;

    /// <summary>
    /// The field for a goal, or null if it must wait for build budget. A stale field (the map changed) keeps
    /// being used until its turn to rebuild comes.
    /// </summary>
    /// <param name="closed">Cells to keep off, always the same ones as long as the map doesn't change.</param>
    public FlowField? Get(MapState map, int goal, bool force = false, IReadOnlyCollection<int>? closed = null)
    {
        int key = closed is { Count: > 0 } ? ~goal : goal;
        _clock++;
        bool found = _fields.TryGetValue(key, out var f);
        if (found) f!.LastUsed = _clock;
        if (found && f!.NavVersion == map.NavVersion) return f;
        if (_budget <= 0 && !force) return found ? f : null;
        _budget--;
        if (!found)
        {
            if (_fields.Count >= Capacity)
            {
                var oldest = _fields.Values.MinBy(v => v.LastUsed)!;
                _fields.Remove(oldest.Key);
                f = oldest;
            }
            else f = new FlowField();
            _fields[key] = f;
            f.Key = key;
            f.LastUsed = _clock;
        }
        f!.Build(map, goal, closed);
        return f;
    }
}
