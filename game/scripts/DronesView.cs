using Godot;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>Strike drones in flight: scaled up to read at a distance, with a team-colored icon.</summary>
public partial class DronesView : Node3D
{
    const float Height = 18;

    BattleSim _sim = null!;
    InstanceBatch _bodies = null!, _marks = null!;

    public DronesView() { }

    public DronesView(BattleSim sim)
    {
        _sim = sim;
        var body = new MeshBuilder()
            .Box(0, 0, 0, 1.2f, 0.6f, 1.8f, "#4A5560")
            .Box(0, 0.3f, 0, 4.2f, 0.18f, 0.35f, "#3A424B")
            .Box(-1.9f, 0.45f, 0, 1.4f, 0.08f, 1.4f, "#22262B").Box(1.9f, 0.45f, 0, 1.4f, 0.08f, 1.4f, "#22262B")
            .Box(0, 0.3f, -1.5f, 1.4f, 0.08f, 1.4f, "#22262B").Box(0, 0.3f, 1.5f, 1.4f, 0.08f, 1.4f, "#22262B")
            .Build(Models.Instanced);
        _bodies = Batch(body);
        var icon = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/drone_mark.gdshader") };
        _marks = Batch(new QuadMesh { Size = Vector2.One, Material = icon });
    }

    InstanceBatch Batch(Mesh mesh)
    {
        var b = new InstanceBatch(mesh, _sim.Map.WorldSize, shadows: false);
        AddChild(b);
        return b;
    }

    public void Draw(float blend)
    {
        _bodies.Begin();
        _marks.Begin();
        foreach (var d in _sim.State.Drones)
        {
            if (d.Owner != Owners.Player && !_sim.InSight(d.Pos)) continue;
            var p = System.Numerics.Vector2.Lerp(d.PrevPos, d.Pos, blend);
            var at = UnitsView.Ground(_sim.Map, p) + Vector3.Up * Height;
            var along = d.Pos - d.PrevPos;
            var basis = along.LengthSquared() < 0.01f ? Basis.Identity : new Basis(Vector3.Up, Mathf.Atan2(-along.X, -along.Y));
            _bodies.Add(basis.Scaled(Vector3.One * 1.5f), at, default);
            _marks.Add(Basis.Identity, at + Vector3.Up, d.Owner == Owners.Player ? Palette.Player : Palette.Enemy);
        }
        _bodies.End();
        _marks.End();
    }
}
