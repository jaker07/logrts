using System.Linq;
using Godot;
using LogRts.Sim;
using Vec2 = System.Numerics.Vector2;

namespace LogRts.Game;

/// <summary>
/// Control network coverage on the ground, and where it is jammed: on with N, and while something is selected that lives by it.
/// </summary>
public partial class NetworkOverlay : Node3D
{
    BattleSim _sim = null!;
    PlayerInput _input = null!;
    double _wait;

    /// <summary>Switched on by the player, whatever is selected.</summary>
    public bool Pinned { get; private set; }

    public NetworkOverlay() { }

    public NetworkOverlay(BattleSim sim, PlayerInput input)
    {
        _sim = sim;
        _input = input;
        Visible = false;
    }

    public void Toggle()
    {
        Pinned = !Pinned;
        _wait = 0;
    }

    bool Relevant(int id) => _sim.UnitIndex(id) is >= 0 and var i && _sim.StatsOf(_sim.State.Units[i]) is var s && (s.Autonomous || s.Network > 0)
        || _sim.UnitIndex(id) is >= 0 and var k && _sim.Data.Units[_sim.State.Units[k].Type] is { } def && (def.Jammer != null || def.Detector != null);

    public override void _Process(double delta)
    {
        bool show = Pinned || _input.Units.Any(Relevant);
        if (show != Visible) _wait = 0;
        Visible = show;
        if (!show || (_wait -= delta) > 0) return;
        _wait = 0.2; // command posts move
        Rebuild();
    }

    void Rebuild()
    {
        foreach (var c in GetChildren()) c.QueueFree();
        var tint = Palette.Player;
        var nodes = _sim.Coverage;
        foreach (var (at, radius) in nodes)
        {
            // Clear in the middle, so only the rim says where coverage ends.
            Add(Glow(_sim.Map, at, radius), tint.Lightened(0.25f));
            Add(LogisticsOverlay.Ring(_sim.Map, at, radius), tint.Lightened(0.35f) with { A = 0.35f });
        }
        // Links between providers that reach each other's coverage.
        for (int a = 0; a < nodes.Count; a++)
            for (int b = a + 1; b < nodes.Count; b++)
                if (Vec2.Distance(nodes[a].At, nodes[b].At) < nodes[a].Radius + nodes[b].Radius)
                    Add(LogisticsOverlay.Ribbon(_sim.Map, Enumerable.Range(0, 33).Select(k => Vec2.Lerp(nodes[a].At, nodes[b].At, k / 32f)).ToList(), 1.5f),
                        tint.Lightened(0.5f) with { A = 0.45f });
        // Hatched where a jammer is at work, in its side's color: of the enemy's, only those that are known.
        foreach (var (at, radius) in _sim.Jamming(Owners.Player)) Jammed(at, radius, Palette.Player.Lightened(0.45f));
        foreach (var (at, radius) in _sim.KnownEnemyJamming(Owners.Player)) Jammed(at, radius, Palette.Enemy.Lightened(0.15f));
        // How far the selected detectors hear.
        foreach (int id in _input.Units)
            if (_sim.UnitIndex(id) is >= 0 and var i && _sim.Data.Units[_sim.State.Units[i].Type].Detector is { } ears)
                Add(LogisticsOverlay.Ring(_sim.Map, _sim.State.Units[i].Pos, ears.Range), Colors.White with { A = 0.35f });
    }

    const float HatchStep = 40;

    void Jammed(Vec2 at, float radius, Color color)
    {
        Add(LogisticsOverlay.Ring(_sim.Map, at, radius), color with { A = 0.9f });
        Vec2 along = Vec2.Normalize(new Vec2(1, 1)), across = new(-along.Y, along.X);
        for (float off = -radius + HatchStep / 2; off < radius; off += HatchStep)
        {
            float half = Mathf.Sqrt(radius * radius - off * off);
            Add(LogisticsOverlay.Ribbon(_sim.Map, new[] { at + across * off - along * half, at + across * off + along * half }, 2), color with { A = 0.4f });
        }
    }

    void Add(ArrayMesh mesh, Color color) => AddChild(Flat(mesh, color));

    /// <summary>A mesh in one color that nothing hides.</summary>
    public static MeshInstance3D Flat(ArrayMesh mesh, Color color)
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = color, VertexColorUseAsAlbedo = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled, NoDepthTest = true,
        };
        return new MeshInstance3D { Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    /// <summary>How far in from the edge the color fades out, as a share of the radius, and how strong it is at the edge.</summary>
    const float FadeDepth = 0.18f, EdgeAlpha = 0.13f;

    public static ArrayMesh Glow(MapState map, Vec2 center, float radius)
    {
        const int sides = 96, rings = 8;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 At(int k, int r)
        {
            float a = Mathf.Tau * k / sides;
            var p = center + new Vec2(Mathf.Cos(a), Mathf.Sin(a)) * radius * (1 - FadeDepth + FadeDepth * r / rings);
            p = Vec2.Clamp(p, Vec2.Zero, new Vec2(map.WorldSize - 1));
            return LogisticsOverlay.Lifted(map, p);
        }
        for (int r = 0; r < rings; r++)
            for (int k = 0; k < sides; k++)
                foreach (var (i, j) in new[] { (k, r), (k, r + 1), (k + 1, r + 1), (k, r), (k + 1, r + 1), (k + 1, r) })
                {
                    float out_ = j / (float)rings;
                    st.SetColor(new Color(1, 1, 1, EdgeAlpha * out_ * out_));
                    st.AddVertex(At(i, j));
                }
        return st.Commit();
    }
}
