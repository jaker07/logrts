namespace LogRts.Sim;

// A building can be placed turned by quarter turns (Building.Turn). Its front faces south at 0, west at 1, north at 2 and east
// at 3: vehicles come out there, and a factory's higher levels reach further that way. X and Z stay the footprint's lowest corner.
public sealed partial class BattleSim
{
    /// <summary>A building's footprint with its depth, front to back, grown to so many cells.</summary>
    static (int X, int Z, int W, int H) Grown(Building b, int depth) => Grown(b.X, b.Z, b.W, b.H, b.Turn, depth);

    /// <summary>The same for a footprint that is only being placed: its back stays where it is, and its front moves out.</summary>
    public static (int X, int Z, int W, int H) Grown(int x, int z, int w, int h, int turn, int depth) => (turn & 3) switch
    {
        1 => (x + w - depth, z, depth, h),
        2 => (x, z + h - depth, w, depth),
        3 => (x, z, depth, h),
        _ => (x, z, w, depth),
    };

    /// <summary>The cells that growing to a depth adds, row by row.</summary>
    static IEnumerable<(int X, int Z)> Added(Building b, int depth)
    {
        var (x0, z0, w, h) = Grown(b, depth);
        for (int z = z0; z < z0 + h; z++)
            for (int x = x0; x < x0 + w; x++)
                if (x < b.X || x >= b.X + b.W || z < b.Z || z >= b.Z + b.H) yield return (x, z);
    }

    /// <summary>Where the search for the cell new vehicles appear on begins: the middle, or just outside a turned building's front.</summary>
    int ExitFrom(Building b)
    {
        int x = b.X + b.W / 2, z = b.Z + b.H / 2;
        if (b.Turn == 1) x = b.X - 1;
        else if (b.Turn == 2) z = b.Z - 1;
        else if (b.Turn == 3) x = b.X + b.W;
        return Map.Index(Math.Clamp(x, 0, Map.Size - 1), Math.Clamp(z, 0, Map.Size - 1));
    }
}
