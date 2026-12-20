using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using FileAccess = Godot.FileAccess;

namespace LogRts.Game;

/// <summary>A generated model, ready to draw: its parts at each level of detail, and its attachment points.</summary>
public sealed class AssetModel
{
    public const int Levels = 3;

    public sealed class Part
    {
        public string Name = "";
        /// <summary>Full detail first.</summary>
        public readonly Mesh[] Lods = new Mesh[Levels];
        /// <summary>Where the part sits relative to the model's ground point.</summary>
        public Transform3D Place;
    }

    public readonly List<Part> Parts = new();
    public readonly Dictionary<string, Vector3> Sockets = new();
}

/// <summary>Loads the models made by tools/assets and gives them the shared shader.</summary>
public static class ModelLibrary
{
    sealed class Art
    {
        public Dictionary<string, string> Units { get; set; } = new();
        public Dictionary<string, string> Buildings { get; set; } = new();
    }

    sealed class Info { public float MeanLuminance { get; set; } = 0.2f; }

    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip };
    static readonly Dictionary<(string, int), AssetModel?> Cache = new();
    static Art? _art;

    static Art Mapping => _art ??= JsonSerializer.Deserialize<Art>(FileAccess.GetFileAsString("res://data/art.json"), Json) ?? new Art();

    public static IEnumerable<(string Def, string Asset, bool Building)> Entries =>
        Mapping.Units.Select(p => (p.Key, p.Value, false)).Concat(Mapping.Buildings.Select(p => (p.Key, p.Value, true)));

    /// <summary>The model for a unit type, or null to draw the gray box. Team colors come from each instance.</summary>
    public static AssetModel? Unit(string defId) => Mapping.Units.TryGetValue(defId, out var asset) ? Load(asset, false, 0) : null;

    public static AssetModel? Building(string defId, int owner) => Mapping.Buildings.TryGetValue(defId, out var asset) ? Load(asset, true, owner) : null;

    /// <summary>The build button picture rendered from the model, if there is one.</summary>
    public static Texture2D? Icon(string defId)
    {
        if (!Mapping.Buildings.TryGetValue(defId, out var asset) && !Mapping.Units.TryGetValue(defId, out asset)) return null;
        string path = $"res://assets/icons/{asset}.png";
        return ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
    }

    static string Path(string asset, int lod) => $"res://assets/models/{asset}_lod{lod}.glb";

    /// <param name="owner">For buildings, whose team color to use.</param>
    static AssetModel? Load(string asset, bool building, int owner)
    {
        if (Cache.TryGetValue((asset, owner), out var cached)) return cached;
        if (!ResourceLoader.Exists(Path(asset, 0))) return Cache[(asset, owner)] = null;

        string infoPath = $"res://assets/models/{asset}.json";
        var info = FileAccess.FileExists(infoPath) ? JsonSerializer.Deserialize<Info>(FileAccess.GetFileAsString(infoPath), Json)! : new Info();
        var model = new AssetModel();
        var materials = new Dictionary<string, ShaderMaterial>();

        foreach (var (name, mesh, place) in Read(Path(asset, 0), model.Sockets))
        {
            var material = Material(mesh, info, building, owner, place.Origin.Y);
            var part = new AssetModel.Part { Name = name, Place = place };
            part.Lods[0] = WithMaterial(mesh, material);
            materials[name] = material;
            model.Parts.Add(part);
        }
        for (int lod = 1; lod < AssetModel.Levels; lod++)
        {
            var meshes = ResourceLoader.Exists(Path(asset, lod)) ? Read(Path(asset, lod), null).ToDictionary(m => m.Name, m => m.Mesh) : new();
            foreach (var part in model.Parts)
                part.Lods[lod] = meshes.TryGetValue(part.Name, out var mesh) ? WithMaterial(mesh, materials[part.Name]) : part.Lods[lod - 1];
        }
        return Cache[(asset, owner)] = model;
    }

    static List<(string Name, ArrayMesh Mesh, Transform3D Place)> Read(string path, Dictionary<string, Vector3>? sockets)
    {
        var root = GD.Load<PackedScene>(path).Instantiate<Node3D>();
        var found = new List<(string, ArrayMesh, Transform3D)>();
        void Walk(Node node, Transform3D parent)
        {
            var here = node is Node3D spatial ? parent * spatial.Transform : parent;
            if (node is MeshInstance3D { Mesh: ArrayMesh mesh }) found.Add((node.Name, mesh, here));
            else if (sockets != null && node is Node3D && node != root) sockets[node.Name] = here.Origin;
            foreach (var child in node.GetChildren()) Walk(child, here);
        }
        Walk(root, Transform3D.Identity);
        root.Free();
        return found;
    }

    static Mesh WithMaterial(ArrayMesh source, Material material)
    {
        var mesh = (ArrayMesh)source.Duplicate();
        for (int i = 0; i < mesh.GetSurfaceCount(); i++) mesh.SurfaceSetMaterial(i, material);
        return mesh;
    }

    static ShaderMaterial Material(ArrayMesh mesh, Info info, bool building, int owner, float height)
    {
        var source = mesh.SurfaceGetMaterial(0) as BaseMaterial3D;
        var m = new ShaderMaterial { Shader = Models.Shader };
        m.SetShaderParameter("instanced", !building);
        if (building) m.SetShaderParameter("team_color", Palette.Team(owner));
        m.SetShaderParameter("textured", source?.AlbedoTexture != null);
        m.SetShaderParameter("has_mask", (mesh.SurfaceGetFormat(0) & Mesh.ArrayFormat.FormatColor) != 0);
        m.SetShaderParameter("paint_color", Color.FromHtml(building ? Palette.Concrete : Palette.Paint));
        m.SetShaderParameter("tint", building ? 0.2f : 0.6f);
        m.SetShaderParameter("value_target", building ? 0.18f : 0.13f);
        m.SetShaderParameter("mean_luminance", info.MeanLuminance);
        m.SetShaderParameter("part_height", height);
        if (source?.AlbedoTexture != null) m.SetShaderParameter("albedo_texture", source.AlbedoTexture);
        if (source?.NormalTexture != null) m.SetShaderParameter("normal_texture", source.NormalTexture);
        if (source?.RoughnessTexture != null)
        {
            m.SetShaderParameter("roughness_texture", source.RoughnessTexture);
            var channel = source.RoughnessTextureChannel switch
            {
                BaseMaterial3D.TextureChannel.Red => new Vector4(1, 0, 0, 0),
                BaseMaterial3D.TextureChannel.Blue => new Vector4(0, 0, 1, 0),
                BaseMaterial3D.TextureChannel.Alpha => new Vector4(0, 0, 0, 1),
                _ => new Vector4(0, 1, 0, 0),
            };
            m.SetShaderParameter("roughness_channel", channel);
        }
        return m;
    }
}
