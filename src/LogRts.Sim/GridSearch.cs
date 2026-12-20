namespace LogRts.Sim;

/// <summary>Uniform-cost search on the map grid, for roads (trucks, road planning, map generation).</summary>
public sealed class GridSearch
{
    static readonly int[] Dx = { 1, -1, 0, 0, 1, 1, -1, -1 };
    static readonly int[] Dz = { 0, 0, 1, -1, 1, -1, 1, -1 };

    readonly PriorityQueue<int, float> _open = new();
    float[] _dist = Array.Empty<float>();
    int[] _parent = Array.Empty<int>();
    int[] _stamp = Array.Empty<int>();
    int _run;

    /// <summary>
    /// Finds the cheapest path from any start to any goal cell, or null.
    /// <paramref name="cost"/> returns the cost to enter a cell; negative means blocked.
    /// A diagonal step is only taken if <paramref name="corner"/> accepts both cells it passes between.
    /// </summary>
    public int[]? Find(int size, IEnumerable<int> starts, ICollection<int> goals, Func<int, float> cost, bool diagonals, Func<int, bool>? corner = null)
    {
        int n = size * size;
        if (_dist.Length != n) { _dist = new float[n]; _parent = new int[n]; _stamp = new int[n]; _run = 0; }
        _run++;
        _open.Clear();
        foreach (int s in starts)
        {
            _dist[s] = 0; _parent[s] = -1; _stamp[s] = _run;
            _open.Enqueue(s, 0);
        }
        while (_open.TryDequeue(out int c, out float dc))
        {
            if (dc > _dist[c]) continue;
            if (goals.Contains(c))
            {
                var path = new List<int>();
                for (int p = c; p >= 0; p = _parent[p]) path.Add(p);
                path.Reverse();
                return path.ToArray();
            }
            int x = c % size, z = c / size;
            for (int k = 0; k < (diagonals ? 8 : 4); k++)
            {
                int nx = x + Dx[k], nz = z + Dz[k];
                if ((uint)nx >= (uint)size || (uint)nz >= (uint)size) continue;
                int ni = nz * size + nx;
                if (k >= 4 && corner != null && !(corner(z * size + nx) && corner(nz * size + x))) continue;
                float step = cost(ni);
                if (step < 0) continue;
                float nd = dc + (k < 4 ? step : step * 1.4142f);
                if (_stamp[ni] == _run && nd >= _dist[ni]) continue;
                _dist[ni] = nd; _parent[ni] = c; _stamp[ni] = _run;
                _open.Enqueue(ni, nd);
            }
        }
        return null;
    }
}
