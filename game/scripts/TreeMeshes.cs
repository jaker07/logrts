using System;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>
/// Trees, bushes and grass built in code: textured trunks and branches, and crowns made of many small cards cut out
/// of photographed leaves (see tools/assets/make_foliage.py).
/// </summary>
public static class TreeMeshes
{
    /// <summary>The atlas's tiles, three across and two down.</summary>
    public const int Maple = 0, Lime = 1, Oak = 2, Fir = 3, Grass = 4, Shrub = 5;

    static ShaderMaterial? _leaves, _grass;
    static StandardMaterial3D? _bark;

    /// <summary>Loads a texture with mipmaps made here, whatever the import settings say.</summary>
    public static ImageTexture Load(string file, bool normal = false)
    {
        var image = GD.Load<Texture2D>($"res://assets/textures/{file}").GetImage();
        if (image.IsCompressed()) image.Decompress();
        image.GenerateMipmaps(normal);
        return ImageTexture.CreateFromImage(image);
    }

    static ShaderMaterial Foliage(float sway)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/foliage.gdshader") };
        m.SetShaderParameter("atlas", Load("foliage.png"));
        m.SetShaderParameter("sway", sway);
        return m;
    }

    static ShaderMaterial Leaves => _leaves ??= Foliage(0.1f);
    static StandardMaterial3D Bark => _bark ??= new()
    {
        AlbedoTexture = Load("bark_color.jpg"), NormalEnabled = true, NormalTexture = Load("bark_normal.jpg", true),
        AlbedoColor = new Color(0.62f, 0.58f, 0.54f), Roughness = 1, MetallicSpecular = 0.1f,
    };

    public static ArrayMesh Broadleaf(int seed, int leaves, float spread, float height)
    {
        var rng = new Rng((ulong)seed);
        SurfaceTool wood = Begin(), crown = Begin();
        var center = new Vector3(0, height, 0);
        var radii = new Vector3(spread, spread * 0.85f, spread);
        Limb(wood, new Vector3(0, -0.2f, 0), new Vector3(rng.Range(-0.2f, 0.2f), height - 0.6f, rng.Range(-0.2f, 0.2f)), 0.42f, 0.16f);
        for (int k = 0; k < 5; k++)
        {
            float a = Mathf.Tau * k / 5 + rng.Range(-0.4f, 0.4f);
            Limb(wood, new Vector3(0, rng.Range(height * 0.4f, height * 0.65f), 0),
                center + new Vector3(Mathf.Cos(a) * spread * 0.7f, rng.Range(-0.8f, 0.8f), Mathf.Sin(a) * spread * 0.7f), 0.16f, 0.04f);
        }
        // A few separate masses rather than one ball, for a ragged outline.
        for (int lobe = 0; lobe < 6; lobe++)
        {
            float a = Mathf.Tau * lobe / 5 + rng.Range(-0.4f, 0.4f);
            var at = lobe == 5 ? center + Vector3.Up * radii.Y * 0.5f
                : center + new Vector3(Mathf.Cos(a) * radii.X * 0.58f, rng.Range(-0.5f, 0.5f) * radii.Y, Mathf.Sin(a) * radii.Z * 0.58f);
            for (int k = 0; k < 9; k++)
            {
                var dir = new Vector3(rng.Range(-1, 1), rng.Range(-0.8f, 1), rng.Range(-1, 1)).Normalized();
                var p = at + dir * radii * rng.Range(0.3f, 0.55f);
                var outward = (p - center).Normalized();
                float shade = Math.Clamp(0.72f + (p.Y - center.Y) / radii.Y * 0.3f + rng.Range(-0.08f, 0.08f), 0.4f, 1.1f);
                var face = (outward + Vector3.Up * 0.8f + dir * 0.5f).Normalized();
                Card(crown, rng, p, face, spread * rng.Range(0.62f, 0.92f), leaves, (outward + Vector3.Up * 0.5f).Normalized(), shade);
            }
        }
        return End(wood, crown);
    }

    public static ArrayMesh Conifer(int seed, float spread, float height)
    {
        var rng = new Rng((ulong)seed);
        SurfaceTool wood = Begin(), crown = Begin();
        Limb(wood, new Vector3(0, -0.2f, 0), new Vector3(0, height, 0), 0.34f, 0.05f);
        const int tiers = 8;
        for (int t = 0; t < tiers; t++)
        {
            float f = t / (float)(tiers - 1);
            float y = Mathf.Lerp(height * 0.2f, height * 0.93f, f), radius = Mathf.Lerp(spread, spread * 0.22f, f);
            int boughs = t < 5 ? 6 : 4;
            for (int b = 0; b < boughs; b++)
            {
                float a = Mathf.Tau * b / boughs + t * 0.9f + rng.Range(-0.25f, 0.25f);
                var out_ = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var p = out_ * radius * 0.55f + Vector3.Up * (y - radius * 0.18f);
                var face = (Vector3.Up + out_ * 0.55f).Normalized();
                Card(crown, rng, p, face, radius * rng.Range(1.25f, 1.55f), Fir, (out_ * 0.6f + Vector3.Up).Normalized(), 0.62f + 0.4f * f + rng.Range(-0.06f, 0.06f));
            }
        }
        for (int k = 0; k < 3; k++)
        {
            float a = Mathf.Pi * k / 3;
            Card(crown, rng, new Vector3(0, height, 0), new Vector3(Mathf.Cos(a), 0.15f, Mathf.Sin(a)).Normalized(), spread * 0.75f, Fir, Vector3.Up, 1);
        }
        return End(wood, crown);
    }

    public static ArrayMesh Bush(int seed, int leaves)
    {
        var rng = new Rng((ulong)seed);
        var crown = Begin();
        for (int k = 0; k < 14; k++)
        {
            var p = new Vector3(rng.Range(-1.1f, 1.1f), rng.Range(0.3f, 1.2f), rng.Range(-1.1f, 1.1f));
            var outward = (p - new Vector3(0, 0.2f, 0)).Normalized();
            Card(crown, rng, p, (outward + Vector3.Up * 0.6f).Normalized(), rng.Range(1.1f, 1.6f), leaves, (outward + Vector3.Up).Normalized(), 0.55f + p.Y * 0.35f);
        }
        return End(null, crown);
    }

    /// <summary>A tuft of long grass: two crossed upright cards, lit like the ground it stands on.</summary>
    public static ArrayMesh Tuft()
    {
        var st = Begin();
        for (int k = 0; k < 3; k++)
        {
            float a = Mathf.Pi * k / 3;
            var side = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.9f;
            Quad(st, -side, side, side + Vector3.Up * 1.1f, -side + Vector3.Up * 1.1f, Grass, Vector3.Up, 0.75f, 1.05f);
        }
        st.Index();
        var mesh = st.Commit();
        mesh.SurfaceSetMaterial(0, _grass ??= Foliage(0.06f));
        return mesh;
    }

    static SurfaceTool Begin()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        return st;
    }

    static ArrayMesh End(SurfaceTool? wood, SurfaceTool crown)
    {
        var mesh = new ArrayMesh();
        if (wood != null)
        {
            wood.Index();
            wood.GenerateTangents();
            wood.Commit(mesh);
            mesh.SurfaceSetMaterial(0, Bark);
        }
        crown.Index();
        crown.Commit(mesh);
        mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, Leaves);
        return mesh;
    }

    static void Corner(SurfaceTool st, Vector3 p, Vector2 uv, Vector3 normal, float shade)
    {
        st.SetColor(new Color(shade, shade, shade));
        st.SetUV(uv);
        st.SetNormal(normal);
        st.AddVertex(p);
    }

    /// <summary>Four corners, counted round from the bottom left, showing one tile of the atlas.</summary>
    static void Quad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, int tile, Vector3 normal, float low, float high)
    {
        var at = new Vector2(tile % 3 / 3f, tile / 3 / 2f);
        var size = new Vector2(1 / 3f, 1 / 2f);
        // Stay a little inside the tile, so that small mipmaps don't pick up the neighbor.
        Vector2 Uv(float u, float v) => at + size * new Vector2(0.01f + 0.98f * u, 0.01f + 0.98f * v);
        Corner(st, a, Uv(0, 1), normal, low);
        Corner(st, c, Uv(1, 0), normal, high);
        Corner(st, b, Uv(1, 1), normal, low);
        Corner(st, a, Uv(0, 1), normal, low);
        Corner(st, d, Uv(0, 0), normal, high);
        Corner(st, c, Uv(1, 0), normal, high);
    }

    /// <summary>A square of leaves facing one way, lit as though it faced another: the crown's outward side.</summary>
    static void Card(SurfaceTool st, Rng rng, Vector3 center, Vector3 face, float size, int tile, Vector3 normal, float shade)
    {
        var x = face.Cross(Mathf.Abs(face.Y) > 0.95f ? Vector3.Right : Vector3.Up).Normalized().Rotated(face, rng.Range(0, Mathf.Tau)) * (size / 2);
        var y = face.Cross(x).Normalized() * (size / 2);
        Quad(st, center - x - y, center + x - y, center + x + y, center - x + y, tile, normal, shade, shade);
    }

    /// <summary>A tapering round limb with bark wrapped round it.</summary>
    static void Limb(SurfaceTool st, Vector3 from, Vector3 to, float thick, float thin)
    {
        const int sides = 6;
        var along = (to - from).Normalized();
        var x = along.Cross(Mathf.Abs(along.Y) > 0.95f ? Vector3.Right : Vector3.Up).Normalized();
        var z = along.Cross(x);
        float length = (to - from).Length() / 3;
        for (int k = 0; k < sides; k++)
        {
            float a = Mathf.Tau * k / sides, b = Mathf.Tau * (k + 1) / sides;
            Vector3 d0 = x * Mathf.Cos(a) + z * Mathf.Sin(a), d1 = x * Mathf.Cos(b) + z * Mathf.Sin(b);
            float u0 = k / (float)sides * 2, u1 = (k + 1) / (float)sides * 2;
            Corner(st, from + d0 * thick, new(u0, length), d0, 1);
            Corner(st, from + d1 * thick, new(u1, length), d1, 1);
            Corner(st, to + d1 * thin, new(u1, 0), d1, 1);
            Corner(st, from + d0 * thick, new(u0, length), d0, 1);
            Corner(st, to + d1 * thin, new(u1, 0), d1, 1);
            Corner(st, to + d0 * thin, new(u0, 0), d0, 1);
        }
    }
}
