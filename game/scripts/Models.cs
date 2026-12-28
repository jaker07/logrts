using System.Collections.Generic;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>Builds the gray-box placeholder meshes out of boxes and cylinders, for anything without a generated model yet.</summary>
public sealed class MeshBuilder
{
    readonly List<Vector3> _vertices = new(), _normals = new();
    readonly List<Color> _colors = new();
    readonly List<int> _indices = new();

    /// <param name="y">Height of the box's underside.</param>
    /// <param name="team">How much of the team color shows, 0..1.</param>
    public MeshBuilder Box(float x, float y, float z, float w, float h, float d, string color, float team = 0)
    {
        var c = Palette.Linear(color, team);
        var min = new Vector3(x - w / 2, y, z - d / 2);
        var size = new Vector3(w, h, d);
        foreach (var n in new[] { Vector3.Right, Vector3.Left, Vector3.Up, Vector3.Forward, Vector3.Back })
        {
            var u = n.Y != 0 ? Vector3.Right : Vector3.Up;
            var v = n.Cross(u);
            var center = min + size / 2 + n * size / 2;
            Quad(center, u * size / 2, v * size / 2, n, c);
        }
        return this;
    }

    void Quad(Vector3 center, Vector3 u, Vector3 v, Vector3 n, Color c)
    {
        int i = _vertices.Count;
        _vertices.AddRange(new[] { center - u - v, center + u - v, center + u + v, center - u + v });
        for (int k = 0; k < 4; k++) { _normals.Add(n); _colors.Add(c); }
        _indices.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 }); // Godot front faces wind clockwise
    }

    /// <summary>Upright cylinder or cone (top radius 0).</summary>
    public MeshBuilder Cylinder(float x, float y, float z, float bottom, float top, float h, string color, int sides = 10, float team = 0)
    {
        var c = Palette.Linear(color, team);
        for (int k = 0; k < sides; k++)
        {
            float a0 = Mathf.Tau * k / sides, a1 = Mathf.Tau * (k + 1) / sides;
            Vector3 d0 = new(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new(Mathf.Cos(a1), 0, Mathf.Sin(a1));
            Vector3 o = new(x, y, z), up = Vector3.Up * h;
            int i = _vertices.Count;
            _vertices.AddRange(new[] { o + d0 * bottom, o + d1 * bottom, o + up + d1 * top, o + up + d0 * top, o + up, o + up + d0 * top, o + up + d1 * top });
            float slope = (bottom - top) / h;
            Vector3 n0 = (d0 + Vector3.Up * slope).Normalized(), n1 = (d1 + Vector3.Up * slope).Normalized();
            _normals.AddRange(new[] { n0, n1, n1, n0, Vector3.Up, Vector3.Up, Vector3.Up });
            for (int j = 0; j < 7; j++) _colors.Add(c);
            _indices.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3, i + 4, i + 5, i + 6 });
        }
        return this;
    }

    public ArrayMesh Build(Material material)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = _vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = _colors.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = _indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        System.GC.KeepAlive(arrays); // as in TerrainView: the engine still reads it
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }
}

public static class Palette
{
    // Style guide section 4
    public const string Paint = "#6B6E5A", Trim = "#2E3033", Concrete = "#B5AEA2", Roof = "#7C7F82", Hazard = "#C9A43A", Metal = "#8A8D91";
    public static readonly Color Player = Color.FromHtml("#2F80ED"), Enemy = Color.FromHtml("#E5484D");

    public static Color Team(int owner) => owner == Owners.Enemy ? Enemy : Player;

    public static Color Linear(string html, float alpha = 1)
    {
        var c = Color.FromHtml(html).SrgbToLinear();
        c.A = alpha;
        return c;
    }
}

public static class Models
{
    public static readonly Shader Shader = GD.Load<Shader>("res://shaders/model.gdshader");

    /// <summary>For MultiMeshes: the team color comes from each instance's custom data.</summary>
    public static readonly ShaderMaterial Instanced = new() { Shader = Shader };

    static readonly Dictionary<int, ShaderMaterial> Owned = new();
    static readonly Dictionary<(string, int, int), ArrayMesh> Buildings = new();

    static ShaderMaterial OwnedMaterial(int owner)
    {
        if (Owned.TryGetValue(owner, out var m)) return m;
        m = new ShaderMaterial { Shader = Shader };
        m.SetShaderParameter("instanced", false);
        m.SetShaderParameter("team_color", Palette.Team(owner));
        return Owned[owner] = m;
    }

    public static ArrayMesh Unit(UnitDef def)
    {
        float w = def.Size[0], h = def.Size[1], l = def.Size[2];
        var b = new MeshBuilder();
        switch (def.VariantOf ?? def.Id)
        {
            case "cargo_truck":
                b.Box(0, 0.3f, 0, w * 0.85f, 1.0f, l, Palette.Trim)
                    .Box(0, 1.1f, -l * 0.36f, w, h - 1.1f, l * 0.26f, Palette.Paint)
                    .Box(0, h, -l * 0.36f, w * 0.8f, 0.15f, l * 0.2f, Palette.Paint, 1)
                    .Box(0, 1.3f, l * 0.14f, w, 0.35f, l * 0.70f, Palette.Paint);
                break;
            case "main_battle_tank":
                b.Box(-w * 0.38f, 0.1f, 0, w * 0.24f, 1.3f, l * 0.82f, Palette.Trim)
                    .Box(w * 0.38f, 0.1f, 0, w * 0.24f, 1.3f, l * 0.82f, Palette.Trim)
                    .Box(0, 0.6f, 0, w * 0.96f, 1.2f, l * 0.78f, Palette.Paint)
                    .Box(0, 1.8f, l * 0.05f, w * 0.66f, 1.1f, l * 0.42f, Palette.Paint)
                    .Box(0, 2.9f, l * 0.10f, w * 0.5f, 0.12f, l * 0.22f, Palette.Paint, 1)
                    .Box(0, 2.2f, -l * 0.36f, 0.42f, 0.42f, l * 0.46f, Palette.Trim);
                break;
            case "recon_vehicle":
                for (int i = 0; i < 3; i++)
                    b.Box(-w * 0.42f, 0, l * (0.32f - 0.32f * i), w * 0.18f, 1.3f, 1.5f, Palette.Trim).Box(w * 0.42f, 0, l * (0.32f - 0.32f * i), w * 0.18f, 1.3f, 1.5f, Palette.Trim);
                b.Box(0, 0.7f, 0, w * 0.9f, 1.3f, l, Palette.Paint)
                    .Box(0, 2.0f, l * 0.22f, w * 0.75f, 0.14f, l * 0.38f, Palette.Paint, 1)
                    .Box(0, 2.0f, -l * 0.08f, w * 0.45f, 0.8f, 1.8f, Palette.Paint)
                    .Box(0, 2.3f, -l * 0.30f, 0.25f, 0.25f, 2.4f, Palette.Trim)
                    .Box(w * 0.3f, 2.0f, l * 0.42f, 0.2f, 2.0f, 0.2f, Palette.Trim);
                break;
            case "drone_launcher":
                for (int i = 0; i < 4; i++)
                    b.Box(-w * 0.42f, 0, l * (0.36f - 0.24f * i), w * 0.18f, 1.2f, 1.4f, Palette.Trim).Box(w * 0.42f, 0, l * (0.36f - 0.24f * i), w * 0.18f, 1.2f, 1.4f, Palette.Trim);
                b.Box(0, 0.7f, 0, w * 0.9f, 0.9f, l, Palette.Paint)
                    .Box(0, 1.6f, -l * 0.36f, w * 0.85f, 1.4f, l * 0.24f, Palette.Paint);
                // Rows of launch cells on the bed.
                for (int row = 0; row < 3; row++)
                    for (int col = -1; col <= 1; col++)
                        b.Box(col * w * 0.29f, 1.6f, l * (-0.02f + 0.19f * row), w * 0.25f, 1.5f, l * 0.16f, Palette.Paint)
                            .Box(col * w * 0.29f, 3.1f, l * (-0.02f + 0.19f * row), w * 0.19f, 0.12f, l * 0.11f, Palette.Trim);
                break;
            case "engineering_vehicle":
                for (int i = 0; i < 3; i++)
                    b.Box(-w * 0.42f, 0, l * (0.3f - 0.28f * i), w * 0.18f, 1.2f, 1.4f, Palette.Trim).Box(w * 0.42f, 0, l * (0.3f - 0.28f * i), w * 0.18f, 1.2f, 1.4f, Palette.Trim);
                b.Box(0, 0.7f, 0, w * 0.9f, 1.0f, l * 0.9f, Palette.Paint)
                    .Box(0, 1.7f, -l * 0.26f, w * 0.8f, 1.3f, l * 0.24f, Palette.Paint)
                    // A dozer blade in front and a folded crane on the back.
                    .Box(0, 0.2f, -l * 0.52f, w * 1.15f, 1.4f, 0.35f, Palette.Hazard)
                    .Box(0, 1.7f, l * 0.3f, 1.4f, 1.0f, 1.4f, Palette.Trim)
                    .Box(0, 2.7f, l * 0.1f, 0.5f, 0.5f, l * 0.55f, Palette.Hazard)
                    .Box(0, 1.9f, -l * 0.14f, 0.3f, 0.9f, 0.3f, Palette.Trim);
                break;
            case "fuel_tanker":
                for (int i = 0; i < 3; i++)
                    b.Box(-w * 0.42f, 0, l * (0.32f - 0.3f * i), w * 0.18f, 1.2f, 1.4f, Palette.Trim).Box(w * 0.42f, 0, l * (0.32f - 0.3f * i), w * 0.18f, 1.2f, 1.4f, Palette.Trim);
                b.Box(0, 0.7f, 0, w * 0.85f, 0.7f, l, Palette.Trim)
                    .Box(0, 1.4f, -l * 0.36f, w * 0.85f, 1.5f, l * 0.24f, Palette.Paint)
                    // A long rounded tank, stepped to suggest the curve.
                    .Box(0, 1.4f, l * 0.15f, w * 0.95f, 1.1f, l * 0.66f, Palette.Paint)
                    .Box(0, 2.5f, l * 0.15f, w * 0.7f, 0.7f, l * 0.62f, Palette.Paint)
                    .Box(0, 1.9f, l * 0.15f, w * 0.98f, 0.25f, l * 0.1f, Palette.Hazard);
                break;
            case "supply_truck":
                for (int i = 0; i < 3; i++)
                    b.Box(-w * 0.42f, 0, l * (0.32f - 0.3f * i), w * 0.18f, 1.2f, 1.4f, Palette.Trim).Box(w * 0.42f, 0, l * (0.32f - 0.3f * i), w * 0.18f, 1.2f, 1.4f, Palette.Trim);
                b.Box(0, 0.7f, 0, w * 0.9f, 0.8f, l, Palette.Paint)
                    .Box(0, 1.5f, -l * 0.36f, w * 0.85f, 1.4f, l * 0.24f, Palette.Paint);
                // Stacked crates on an open bed.
                for (int row = 0; row < 3; row++)
                    for (int col = -1; col <= 1; col += 2)
                        b.Box(col * w * 0.22f, 1.5f, l * (-0.04f + 0.19f * row), w * 0.36f, row == 1 ? 1.5f : 1.0f, l * 0.15f, Palette.Trim)
                            .Box(col * w * 0.22f, row == 1 ? 3.0f : 2.5f, l * (-0.04f + 0.19f * row), w * 0.36f, 0.12f, l * 0.04f, Palette.Hazard);
                break;
            case "field_maintenance_vehicle":
                for (int i = 0; i < 3; i++)
                    b.Box(-w * 0.42f, 0, l * (0.32f - 0.3f * i), w * 0.18f, 1.2f, 1.4f, Palette.Trim).Box(w * 0.42f, 0, l * (0.32f - 0.3f * i), w * 0.18f, 1.2f, 1.4f, Palette.Trim);
                // A closed workshop body, spare wheels on top and a small crane at the back.
                b.Box(0, 0.7f, 0, w * 0.9f, 0.8f, l, Palette.Paint)
                    .Box(0, 1.5f, -l * 0.36f, w * 0.85f, 1.4f, l * 0.24f, Palette.Paint)
                    .Box(0, 1.5f, l * 0.06f, w * 0.95f, 1.6f, l * 0.48f, Palette.Paint)
                    .Box(0, 3.1f, -l * 0.04f, 1.4f, 0.4f, 1.4f, Palette.Trim)
                    // Its side's color on the cab's roof and in front of the spare wheels.
                    .Box(0, 2.9f, -l * 0.36f, w * 0.6f, 0.08f, l * 0.15f, Palette.Paint, 1)
                    .Box(0, 3.1f, -l * 0.145f, w * 0.7f, 0.08f, l * 0.05f, Palette.Paint, 1)
                    .Box(0, 1.5f, l * 0.40f, 0.8f, 2.4f, 0.8f, Palette.Hazard)
                    .Box(0, 3.9f, l * 0.24f, 0.45f, 0.45f, l * 0.40f, Palette.Hazard)
                    .Box(0, 2.9f, l * 0.06f, 0.2f, 1.0f, 0.2f, Palette.Trim)
                    .Box(-w * 0.485f, 2.0f, l * 0.06f, 0.06f, 0.35f, l * 0.44f, Palette.Hazard)
                    .Box(w * 0.485f, 2.0f, l * 0.06f, 0.06f, 0.35f, l * 0.44f, Palette.Hazard);
                break;
            case "mobile_command_post":
                for (int i = 0; i < 4; i++)
                    b.Box(-w * 0.42f, 0, l * (0.36f - 0.24f * i), w * 0.18f, 1.2f, 1.4f, Palette.Trim).Box(w * 0.42f, 0, l * (0.36f - 0.24f * i), w * 0.18f, 1.2f, 1.4f, Palette.Trim);
                b.Box(0, 0.7f, 0, w * 0.9f, 0.9f, l, Palette.Paint)
                    .Box(0, 1.6f, -l * 0.36f, w * 0.85f, 1.1f, l * 0.24f, Palette.Paint)
                    .Box(0, 1.6f, l * 0.16f, w * 0.95f, 1.8f, l * 0.62f, Palette.Paint)
                    .Box(0, 3.4f, l * 0.16f, w * 0.7f, 0.12f, l * 0.4f, Palette.Paint, 1)
                    .Box(0, 3.4f, l * 0.42f, 0.25f, 3.2f, 0.25f, Palette.Trim)
                    .Box(0, 6.4f, l * 0.42f, 2.2f, 0.25f, 0.25f, Palette.Trim)
                    .Box(0, 3.5f, -l * 0.04f, 1.8f, 0.9f, 0.3f, Palette.Trim);
                break;
            case "jammer_vehicle":
                for (int i = 0; i < 3; i++)
                    b.Box(-w * 0.42f, 0, l * (0.32f - 0.3f * i), w * 0.18f, 1.2f, 1.4f, Palette.Trim).Box(w * 0.42f, 0, l * (0.32f - 0.3f * i), w * 0.18f, 1.2f, 1.4f, Palette.Trim);
                // A low body with a row of tall flat antenna panels across the back.
                b.Box(0, 0.7f, 0, w * 0.9f, 0.9f, l, Palette.Paint)
                    .Box(0, 1.6f, -l * 0.36f, w * 0.85f, 1.2f, l * 0.24f, Palette.Paint)
                    .Box(0, 1.6f, l * 0.14f, w * 0.8f, 0.7f, l * 0.55f, Palette.Paint)
                    .Box(0, 2.3f, l * 0.14f, w * 0.6f, 0.12f, l * 0.3f, Palette.Paint, 1);
                for (int k = -1; k <= 1; k++)
                    b.Box(k * w * 0.33f, 2.3f, l * 0.36f, w * 0.26f, 3.0f, 0.3f, Palette.Trim);
                break;
            case "signals_vehicle":
                for (int i = 0; i < 3; i++)
                    b.Box(-w * 0.42f, 0, l * (0.32f - 0.3f * i), w * 0.18f, 1.2f, 1.4f, Palette.Trim).Box(w * 0.42f, 0, l * (0.32f - 0.3f * i), w * 0.18f, 1.2f, 1.4f, Palette.Trim);
                // A closed body with a mast and a ring of short antennas at its head.
                b.Box(0, 0.7f, 0, w * 0.9f, 0.9f, l, Palette.Paint)
                    .Box(0, 1.6f, -l * 0.36f, w * 0.85f, 1.2f, l * 0.24f, Palette.Paint)
                    .Box(0, 1.6f, l * 0.14f, w * 0.85f, 1.3f, l * 0.5f, Palette.Paint)
                    .Box(0, 2.9f, l * 0.14f, w * 0.6f, 0.12f, l * 0.3f, Palette.Paint, 1)
                    .Box(0, 2.9f, l * 0.38f, 0.3f, 3.6f, 0.3f, Palette.Trim)
                    .Box(0, 6.5f, l * 0.38f, 2.4f, 0.2f, 0.2f, Palette.Trim)
                    .Box(0, 6.5f, l * 0.38f, 0.2f, 0.2f, 2.4f, Palette.Trim);
                for (int k = -1; k <= 1; k += 2)
                    b.Box(k * 1.1f, 6.5f, l * 0.38f, 0.16f, 1.0f, 0.16f, Palette.Trim).Box(0, 6.5f, l * 0.38f + k * 1.1f, 0.16f, 1.0f, 0.16f, Palette.Trim);
                break;
            default:
                b.Box(-w * 0.4f, 0, 0, w * 0.22f, 0.8f, l, Palette.Trim).Box(w * 0.4f, 0, 0, w * 0.22f, 0.8f, l, Palette.Trim)
                    .Box(0, 0.35f, 0, w * 0.7f, 0.7f, l * 0.9f, Palette.Paint)
                    .Box(0, 1.05f, l * 0.15f, w * 0.7f, 0.12f, l * 0.5f, Palette.Paint, 1)
                    .Box(0, 1.05f, -l * 0.18f, 0.7f, h - 1.05f, 0.9f, Palette.Trim);
                break;
        }
        return b.Build(Instanced);
    }

    /// <summary>The building's generated model if it has one, otherwise its gray box, with its loading bays.</summary>
    public static Node3D BuildingNode(BuildingDef def, GameData data, int owner, int level = 1, int turn = 0)
    {
        var node = Upright(def, data, owner, level);
        node.Rotation = TurnedBy(turn);
        return node;
    }

    /// <summary>The rotation that shows a building, built facing south, at a number of quarter turns (Building.Turn).</summary>
    public static Vector3 TurnedBy(int turn) => new(0, -turn * Mathf.Pi / 2, 0);

    static Node3D Upright(BuildingDef def, GameData data, int owner, int level)
    {
        // A higher level is a gray box of its own: the generated model is drawn for the building as first built only.
        if (level > 1 || ModelLibrary.Building(def.Id, owner) is not { } asset) return new MeshInstance3D { Mesh = Building(def, data, owner, level) };

        const float cell = MapState.CellSize;
        float w = def.Size[0] * cell, d = def.Size[1] * cell;
        var node = new Node3D();
        // A plain pad reaching below ground, so the model never floats on a slope, and the bays on top of it.
        var pad = new MeshBuilder().Box(0, -2, 0, w - 0.6f, 2.1f, d - 0.6f, "#8E8A80");
        node.AddChild(new MeshInstance3D { Mesh = SideBays(pad, def, data, w, d).Build(OwnedMaterial(owner)) });
        float[] from = { 0, 260, 700 }, to = { 260, 700, 0 };
        foreach (var part in asset.Parts)
            for (int lod = 0; lod < AssetModel.Levels; lod++)
                node.AddChild(new MeshInstance3D
                {
                    Mesh = part.Lods[lod], Transform = part.Place.Translated(Vector3.Up * 0.1f),
                    VisibilityRangeBegin = from[lod], VisibilityRangeEnd = to[lod],
                });
        return node;
    }

    /// <summary>Loading bays in the colors of what goes in (front left) and comes out (front right).</summary>
    static MeshBuilder Bays(MeshBuilder b, BuildingDef def, GameData data, float w, float d, float y)
    {
        if (def.Recipe == null) return b;
        var recipe = data.Recipe(def.Recipe);
        float x = -w * 0.36f;
        foreach (string id in recipe.Inputs.Keys) { b.Box(x, y, d * 0.44f, 2.4f, 0.12f, 2.2f, data.Goods[data.Good(id)].Color); x += 2.8f; }
        x = w * 0.36f;
        foreach (string id in recipe.Outputs.Keys) { b.Box(x, y, d * 0.44f, 2.4f, 0.12f, 2.2f, data.Goods[data.Good(id)].Color); x -= 2.8f; }
        return b;
    }

    /// <summary>The same bays for a generated model, which covers the front of the pad: inputs left, outputs right.</summary>
    static MeshBuilder SideBays(MeshBuilder b, BuildingDef def, GameData data, float w, float d)
    {
        if (def.Recipe == null) return b;
        var recipe = data.Recipe(def.Recipe);
        void Column(IEnumerable<string> goods, float x)
        {
            float z = d * 0.36f;
            foreach (string id in goods) { b.Box(x, 0.1f, z, 2.6f, 0.2f, 3.2f, data.Goods[data.Good(id)].Color); z -= 3.8f; }
        }
        Column(recipe.Inputs.Keys, -w / 2 + 1.9f);
        Column(recipe.Outputs.Keys, w / 2 - 1.9f);
        return b;
    }

    /// <summary>The gray box, also used for the placement preview.</summary>
    public static ArrayMesh Building(BuildingDef def, GameData data, int owner, int level = 1)
    {
        if (Buildings.TryGetValue((def.Id, owner, level), out var cached)) return cached;
        const float cell = MapState.CellSize;
        var size = def.SizeAt(level);
        float w = size[0] * cell, d = size[1] * cell, h = def.Height;
        // The pad reaches below ground so it never floats on a slope.
        var b = new MeshBuilder().Box(0, -2, 0, w - 0.6f, 2.35f, d - 0.6f, "#8E8A80");
        switch (def.Id)
        {
            case "oil_well":
                b.Box(0, 0.3f, 0, 5, 1.5f, 5, Palette.Trim).Cylinder(0, 1.8f, 0, 2.2f, 0.4f, h, def.Color, 4)
                    .Box(0, h + 1.5f, 0, 1.6f, 0.8f, 1.6f, Palette.Hazard).Box(w * 0.28f, 0.3f, w * 0.28f, 4, 2.5f, 4, def.Color).Box(w * 0.28f, 2.8f, w * 0.28f, 3, 0.2f, 3, def.Color, 1);
                break;
            case "refinery":
                b.Box(-w * 0.22f, 0.3f, 0, w * 0.42f, h * 0.45f, d * 0.7f, def.Color).Box(-w * 0.22f, h * 0.45f + 0.3f, 0, w * 0.3f, 0.3f, d * 0.4f, def.Color, 1)
                    .Cylinder(w * 0.18f, 0.3f, -d * 0.2f, 3.8f, 3.8f, h * 0.5f, Palette.Metal, 14).Cylinder(w * 0.18f, 0.3f, d * 0.22f, 3.8f, 3.8f, h * 0.5f, Palette.Metal, 14)
                    .Cylinder(w * 0.38f, 0.3f, 0, 0.9f, 0.7f, h + 3, Palette.Trim, 8);
                break;
            case "depot" or "entry_point":
                b.Box(0, 0.3f, -d * 0.28f, w * 0.8f, h, d * 0.3f, def.Color).Box(0, h + 0.3f, -d * 0.28f, w * 0.7f, 0.25f, d * 0.2f, def.Color, 1);
                for (int i = 0; i < 4; i++) b.Box(w * (-0.3f + 0.2f * i), 0.3f, d * 0.2f, 3, 2.4f, 6, i % 2 == 0 ? Palette.Roof : Palette.Hazard);
                break;
            case "vehicle_repair_depot":
                // Two bays open to the front under one roof, with a workshop behind them.
                b.Box(0, 0.3f, -d * 0.3f, w * 0.86f, h, d * 0.24f, def.Color).Box(0, h + 0.3f, -d * 0.3f, w * 0.7f, 0.3f, d * 0.16f, def.Color, 1)
                    .Box(0, h * 0.8f, -d * 0.03f, w * 0.9f, 0.4f, d * 0.34f, Palette.Roof);
                for (int i = -1; i <= 1; i++) b.Box(w * 0.43f * i, 0.3f, d * 0.11f, 0.8f, h * 0.8f, 0.8f, Palette.Trim);
                for (int i = -1; i <= 1; i += 2) b.Box(w * 0.215f * i, 0.3f, d * 0.12f, w * 0.3f, 0.12f, d * 0.55f, Palette.Trim).Box(w * 0.215f * i, 0.45f, d * 0.36f, w * 0.3f, 0.12f, 0.9f, Palette.Hazard);
                break;
            case "solar_field":
                // Rows of tilted panels on low posts, and the battery box at one corner.
                for (int r = 0; r < 4; r++)
                    for (int c = 0; c < 5; c++)
                    {
                        float x = w * (-0.38f + 0.19f * c), z = d * (-0.34f + 0.21f * r);
                        if (r == 3 && c == 4) { b.Box(x, 0.3f, z, w * 0.14f, 2.4f, d * 0.12f, Palette.Metal).Box(x, 2.7f, z, w * 0.1f, 0.2f, d * 0.08f, def.Color, 1); continue; }
                        b.Box(x, 0.3f, z, 0.4f, 1.1f, 0.4f, Palette.Trim).Box(x, 1.4f, z, w * 0.17f, 0.25f, d * 0.15f, def.Color)
                            .Box(x, 1.66f, z, w * 0.005f, 0.05f, d * 0.15f, Palette.Metal).Box(x, 1.66f, z, w * 0.17f, 0.05f, 0.12f, Palette.Metal);
                    }
                break;
            case "headquarters":
                b.Box(0, 0.3f, 0, w * 0.75f, h * 0.55f, d * 0.75f, def.Color).Box(0, h * 0.55f, 0, w * 0.5f, h * 0.45f, d * 0.5f, def.Color)
                    .Box(0, h, 0, w * 0.4f, 0.3f, d * 0.4f, def.Color, 1).Box(w * 0.18f, h, d * 0.18f, 0.5f, 9, 0.5f, Palette.Trim).Box(-w * 0.3f, h * 0.55f + 0.3f, d * 0.3f, 3, 1.5f, 3, Palette.Roof);
                break;
            case "bunker":
                // Low and half buried: earth banked against thick walls, a slab on top, and slits on every side.
                b.Cylinder(0, -0.5f, 0, w * 0.62f, w * 0.42f, h * 0.55f, "#6F6B57", 8)
                    .Box(0, 0.3f, 0, w * 0.6f, h * 0.7f, d * 0.6f, def.Color)
                    .Box(0, h * 0.52f, 0, w * 0.61f, 0.5f, d * 0.4f, Palette.Trim).Box(0, h * 0.52f, 0, w * 0.4f, 0.5f, d * 0.61f, Palette.Trim)
                    .Box(0, h * 0.7f + 0.3f, 0, w * 0.7f, 0.8f, d * 0.7f, def.Color).Box(0, h * 0.7f + 1.1f, 0, w * 0.3f, 0.12f, d * 0.3f, def.Color, 1);
                break;
            default:
                b.Box(0, 0.3f, 0, w * 0.82f, h * 0.72f, d * 0.78f, def.Color).Box(0, h * 0.72f + 0.3f, 0, w * 0.78f, 0.35f, d * 0.74f, Palette.Roof)
                    .Box(-w * 0.2f, h * 0.72f + 0.6f, 0, w * 0.24f, 0.3f, d * 0.5f, def.Color, 1)
                    .Box(w * 0.18f, h * 0.72f + 0.6f, -d * 0.15f, 3.5f, h * 0.2f, 3.5f, Palette.Metal);
                if (def.Id is "steel_mill" or "chemical_plant" or "diesel_generator")
                    b.Cylinder(w * 0.28f, 0.3f, d * 0.22f, 1.1f, 0.8f, h + 4, Palette.Trim, 8);
                break;
        }
        return Buildings[(def.Id, owner, level)] = Bays(b, def, data, w, d, 0.36f).Build(OwnedMaterial(owner));
    }
}
