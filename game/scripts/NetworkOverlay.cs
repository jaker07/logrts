using System.Linq;
using Godot;
using LogRts.Sim;
using Vec2 = System.Numerics.Vector2;

namespace LogRts.Game;

/// <summary>Control network coverage on the ground: on with N, and while a robot or command post is selected.</summary>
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

    bool Relevant(int id) => _sim.UnitIndex(id) is >= 0 and var i && _sim.Stats.Units[_sim.State.Units[i].Type] is var s && (s.Autonomous || s.Network > 0);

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
            Add(Disc(_sim.Map, at, radius), tint with { A = 0.13f });
            Add(LogisticsOverlay.Ring(_sim.Map, at, radius), tint.Lightened(0.35f) with { A = 0.8f });
        }
        // Links between providers that reach each other's coverage.
        for (int a = 0; a < nodes.Count; a++)
            for (int b = a + 1; b < nodes.Count; b++)
                if (Vec2.Distance(nodes[a].At, nodes[b].At) < nodes[a].Radius + nodes[b].Radius)
                    Add(LogisticsOverlay.Ribbon(_sim.Map, Enumerable.Range(0, 33).Select(k => Vec2.Lerp(nodes[a].At, nodes[b].At, k / 32f)).ToList(), 1.5f),
                        tint.Lightened(0.5f) with { A = 0.7f });
    }

    void Add(ArrayMesh mesh, Color color)
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = color, CullMode = BaseMaterial3D.CullModeEnum.Disabled, NoDepthTest = true,
        };
        AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    static ArrayMesh Disc(MapState map, Vec2 center, float radius)
    {
        const int sides = 72, rings = 10;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 At(int k, int r)
        {
            float a = Mathf.Tau * k / sides;
            var p = center + new Vec2(Mathf.Cos(a), Mathf.Sin(a)) * radius * r / rings;
            p = Vec2.Clamp(p, Vec2.Zero, new Vec2(map.WorldSize - 1));
            return LogisticsOverlay.Lifted(map, p);
        }
        for (int r = 0; r < rings; r++)
            for (int k = 0; k < sides; k++)
                foreach (var v in new[] { At(k, r), At(k, r + 1), At(k + 1, r + 1), At(k, r), At(k + 1, r + 1), At(k + 1, r) })
                    st.AddVertex(v);
        return st.Commit();
    }
}
