using System.Collections.Generic;
using Godot;
using LogRts.Sim;
using Vec2 = System.Numerics.Vector2;

namespace LogRts.Game;

/// <summary>
/// The places of a formation while it is being drawn: a ring with an arrow the way each vehicle will face, filled where trees hide it,
/// and a faint line from where the vehicle is now. White for those that fight, light blue for support.
/// </summary>
public partial class FormationView : Node3D
{
    static readonly Color Fighter = Colors.White with { A = 0.9f }, Support = new(0.65f, 0.85f, 1, 0.9f);
    const float Radius = 4.5f, Band = 0.9f;
    const int Sides = 20;

    readonly MeshInstance3D _marks = new() { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };

    public int Count { get; private set; }

    public FormationView()
    {
        _marks.MaterialOverride = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, NoDepthTest = true, RenderPriority = 9,
        };
        AddChild(_marks);
    }

    public void Clear()
    {
        if (Count == 0) return;
        Count = 0;
        _marks.Mesh = null;
    }

    public void Show(BattleSim sim, List<PlannedPlace> places)
    {
        Count = places.Count;
        if (Count == 0) { _marks.Mesh = null; return; }
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        void Triangle(Vec2 a, Vec2 b, Vec2 c)
        {
            foreach (var p in new[] { a, b, c }) st.AddVertex(UnitsView.Ground(sim.Map, p) + Vector3.Up * 0.5f);
        }
        void Quad(Vec2 a, Vec2 b, Vec2 c, Vec2 d) { Triangle(a, b, c); Triangle(a, c, d); }
        foreach (var place in places)
        {
            var color = place.Support ? Support : Fighter;
            var ahead = new Vec2(-Mathf.Sin(place.Face), -Mathf.Cos(place.Face));
            var right = new Vec2(-ahead.Y, ahead.X);
            if (sim.UnitIndex(place.Unit) is >= 0 and var i && sim.State.Units[i].Pos is var from && Vec2.Distance(from, place.At) is > Radius * 2 and var length)
            {
                st.SetColor(color with { A = 0.22f });
                var along = (place.At - from) / length;
                var side = new Vec2(-along.Y, along.X) * 0.4f;
                // In pieces, so that it follows the ground.
                int pieces = Mathf.CeilToInt((length - Radius) / 24);
                for (int k = 0; k < pieces; k++)
                {
                    Vec2 a = from + along * (length - Radius) * k / pieces, b = from + along * (length - Radius) * (k + 1) / pieces;
                    Quad(a - side, a + side, b + side, b - side);
                }
            }
            for (int k = 0; k < Sides; k++)
            {
                Vec2 Edge(int n, float r) => place.At + new Vec2(Mathf.Cos(Mathf.Tau * n / Sides), Mathf.Sin(Mathf.Tau * n / Sides)) * r;
                st.SetColor(color);
                Quad(Edge(k, Radius - Band), Edge(k, Radius), Edge(k + 1, Radius), Edge(k + 1, Radius - Band));
                if (!place.Hidden) continue;
                st.SetColor(Ui.Health with { A = 0.6f });
                Triangle(place.At, Edge(k, Radius - Band), Edge(k + 1, Radius - Band));
            }
            st.SetColor(color);
            Triangle(place.At + ahead * (Radius + 4.5f), place.At + ahead * (Radius + 0.8f) + right * 2.6f, place.At + ahead * (Radius + 0.8f) - right * 2.6f);
        }
        _marks.Mesh = st.Commit();
    }
}
