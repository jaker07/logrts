using System.Linq;
using Godot;
using LogRts.Sim;
using Vec2 = System.Numerics.Vector2;

namespace LogRts.Game;

/// <summary>The rally point of the selected building: a flag, and a line to it from the building. On a vehicle, the flag goes with it.</summary>
public partial class RallyView : Node3D
{
    static readonly Color Line = Colors.White with { A = 0.6f };

    BattleSim _sim = null!;
    PlayerInput _input = null!;
    readonly MeshInstance3D _line = new(), _ring = new();
    readonly Node3D _flag = new() { Scale = Vector3.One * 1.4f };
    readonly Label3D _label = new()
    {
        Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, RenderPriority = 12, OutlineRenderPriority = 11,
        FixedSize = true, Font = Ui.Font, FontSize = 26, OutlineSize = 8, PixelSize = 0.00042f, Position = new Vector3(0, 14, 0), Offset = new Vector2(0, 22),
    };
    (int Building, Vec2 At) _drawn;

    public RallyView() { }

    public RallyView(BattleSim sim, PlayerInput input)
    {
        _sim = sim;
        _input = input;
        static StandardMaterial3D Plain(Color color, bool through) => new()
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = color, CullMode = BaseMaterial3D.CullModeEnum.Disabled, NoDepthTest = through, RenderPriority = 9,
        };
        foreach (var n in new[] { _line, _ring })
        {
            n.MaterialOverride = Plain(Line, true);
            n.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            AddChild(n);
        }
        var cloth = new SurfaceTool();
        cloth.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var v in new[] { new Vector3(0, 12, 0), new Vector3(6.5f, 9.8f, 0), new Vector3(0, 7.6f, 0) }) cloth.AddVertex(v);
        _flag.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.3f, BottomRadius = 0.3f, Height = 12 }, Position = new Vector3(0, 6, 0),
            MaterialOverride = Plain(Colors.White, true), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        _flag.AddChild(new MeshInstance3D { Mesh = cloth.Commit(), MaterialOverride = Plain(Colors.White, true), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        _flag.AddChild(_label);
        AddChild(_flag);
        Visible = false;
    }

    /// <summary>The selected building of the player's that has a rally point, or null.</summary>
    public Building? Of => _input.SelectedBuilding is { Owner: Owners.Player, Rally: not null } b ? b : null;

    /// <summary>What the flag says: the company new vehicles join, or nothing.</summary>
    public string Text => _label.Text;

    public override void _Process(double delta)
    {
        var b = Of;
        Visible = b != null;
        if (b == null) { _drawn = default; return; }
        // The vehicle itself moves every frame, the noted place only a few times a second.
        var at = At(_sim, b);
        // The flag faces the camera, so that it is never seen edge on.
        _flag.Position = UnitsView.Ground(_sim.Map, at);
        _flag.Rotation = new Vector3(0, GetViewport().GetCamera3D()?.GlobalRotation.Y ?? 0, 0);
        _label.Text = b.Rally!.Company > 0 ? $"Company {b.Rally.Company}" : "";
        if (_drawn.Building == b.Id && Vec2.DistanceSquared(_drawn.At, at) < 1) return;
        _drawn = (b.Id, at);
        _ring.Mesh = LogisticsOverlay.Ring(_sim.Map, at, 9);
        float length = Vec2.Distance(b.Center, at), from = (b.W + b.H) * MapState.CellSize * 0.25f;
        // From the building's edge to the ring; none when it is right beside it.
        _line.Mesh = length - 9 - from < 2 ? null
            : LogisticsOverlay.Ribbon(_sim.Map, new[] { from, length - 9 }.Select(d => Vec2.Lerp(b.Center, at, d / length)).ToList(), 1.4f);
    }

    public static Vec2 At(BattleSim sim, Building b) => b.Rally!.Unit != 0 && sim.UnitIndex(b.Rally.Unit) is >= 0 and var i ? sim.State.Units[i].Pos : b.Rally.At;
}
