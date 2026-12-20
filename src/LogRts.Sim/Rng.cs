namespace LogRts.Sim;

/// <summary>Small seeded random generator (splitmix64). The state is a single number, so it saves trivially.</summary>
public sealed class Rng
{
    public ulong State { get; set; }

    public Rng() { }
    public Rng(ulong seed) => State = seed;

    public ulong Next()
    {
        ulong z = State += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    public float Float() => (Next() >> 40) * (1f / (1 << 24));
    public float Range(float min, float max) => min + (max - min) * Float();
    /// <summary>Integer in [min, max).</summary>
    public int Int(int min, int max) => min + (int)(Next() % (ulong)(max - min));
    public bool Chance(float p) => Float() < p;
}

/// <summary>Seeded 2D value noise.</summary>
public static class Noise
{
    static float Hash(int x, int y, int seed)
    {
        uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)seed * 2246822519u;
        h = (h ^ (h >> 13)) * 1274126177u;
        return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0xFFFFFF;
    }

    static float Value(float x, float y, int seed)
    {
        int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y);
        float fx = x - xi, fy = y - yi;
        fx = fx * fx * fx * (fx * (fx * 6 - 15) + 10);
        fy = fy * fy * fy * (fy * (fy * 6 - 15) + 10);
        float a = Hash(xi, yi, seed), b = Hash(xi + 1, yi, seed), c = Hash(xi, yi + 1, seed), d = Hash(xi + 1, yi + 1, seed);
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    }

    /// <summary>Fractal noise in roughly 0..1.</summary>
    public static float Fbm(float x, float y, int seed, int octaves)
    {
        float sum = 0, amp = 0.5f, total = 0;
        for (int i = 0; i < octaves; i++)
        {
            sum += Value(x, y, seed + i * 101) * amp;
            total += amp;
            amp *= 0.5f;
            x = x * 2 + 17.3f;
            y = y * 2 - 9.1f;
        }
        return sum / total;
    }
}
