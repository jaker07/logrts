using System.Numerics;

namespace LogRts.Sim;

/// <summary>
/// Roads are stored as cells but drawn and driven as smooth lines. Cells connect side to side, or corner to corner
/// where no side-to-side way round exists; runs of cells between junctions are smoothed into curves.
/// </summary>
public static class RoadGeometry
{
    /// <summary>Takes the steps and kinks out of a line. Both ends stay where they are.</summary>
    public static Vector2[] Smooth(IReadOnlyList<Vector2> points)
    {
        var smooth = new Vector2[points.Count];
        for (int k = 0; k < smooth.Length; k++) smooth[k] = SmoothedPoint(points.Count, i => points[i], k);
        return smooth;
    }

    /// <summary>One point of the smoothed line: a weighted average of up to two neighbors on each side.</summary>
    public static Vector2 SmoothedPoint(int count, Func<int, Vector2> point, int k) =>
        Math.Min(2, Math.Min(k, count - 1 - k)) switch
        {
            0 => point(k),
            1 => (point(k - 1) + point(k) * 2 + point(k + 1)) / 4,
            _ => (point(k - 2) + point(k - 1) * 4 + point(k) * 6 + point(k + 1) * 4 + point(k + 2)) / 16,
        };

    /// <summary>
    /// The road network as runs of cells from junction to junction (or end). A lone cell is a run of one, and a
    /// ring with no junction comes out closed, its first cell repeated at the end.
    /// </summary>
    public static List<List<int>> Runs(int size, Func<int, bool> isRoad)
    {
        var links = new Dictionary<int, List<int>>();
        bool Road(int x, int z) => (uint)x < (uint)size && (uint)z < (uint)size && isRoad(z * size + x);
        for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                if (!isRoad(z * size + x)) continue;
                var near = new List<int>(4);
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        if ((dx != 0 || dz != 0) && Road(x + dx, z + dz) && (dx == 0 || dz == 0 || (!Road(x + dx, z) && !Road(x, z + dz))))
                            near.Add((z + dz) * size + x + dx);
                links[z * size + x] = near;
            }

        var runs = new List<List<int>>();
        var walked = new HashSet<(int, int)>();
        static (int, int) Link(int a, int b) => a < b ? (a, b) : (b, a);
        void Walk(int start, int next)
        {
            if (!walked.Add(Link(start, next))) return;
            var run = new List<int> { start, next };
            int from = start, at = next;
            while (at != start && links[at].Count == 2)
            {
                int on = links[at][0] == from ? links[at][1] : links[at][0];
                if (!walked.Add(Link(at, on))) break;
                run.Add(on);
                from = at;
                at = on;
            }
            runs.Add(run);
        }
        foreach (var (cell, near) in links)
        {
            if (near.Count == 0) runs.Add(new List<int> { cell });
            else if (near.Count != 2)
                foreach (int n in near) Walk(cell, n);
        }
        // What is left has no junction or end anywhere on it.
        foreach (var (cell, near) in links)
            if (near.Count == 2) Walk(cell, near[0]);
        return runs;
    }
}
