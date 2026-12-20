using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;
using Vec2 = System.Numerics.Vector2;

namespace LogRts.Game;

/// <summary>The supply picture on the ground (L): depot ranges, convoy routes, and what is running short.</summary>
public partial class LogisticsOverlay : Node3D
{
    /// <summary>Fuel or ammunition below this counts as a shortage at a hub vehicles draw from.</summary>
    const float LowStock = 20;
    static readonly Color Problem = new(1, 0.45f, 0.35f);

    BattleSim _sim = null!;
    double _wait;

    /// <summary>What the labels currently say, one entry each.</summary>
    public readonly List<string> Texts = new();

    public LogisticsOverlay() { }

    public LogisticsOverlay(BattleSim sim)
    {
        _sim = sim;
        Visible = false;
    }

    public void Toggle()
    {
        Visible = !Visible;
        _wait = 0;
    }

    public override void _Process(double delta)
    {
        if (!Visible || (_wait -= delta) > 0) return;
        _wait = 0.5;
        Rebuild();
    }

    void Rebuild()
    {
        foreach (var c in GetChildren()) c.QueueFree();
        Texts.Clear();
        int fuel = _sim.Data.Good("fuel"), ammo = _sim.Data.Good("ammunition");
        foreach (var hub in _sim.Hubs.Where(h => h.Owner == Owners.Player))
        {
            float radius = _sim.Stats.Buildings[hub.Type].HubRadius;
            if (radius <= 0 || hub.EntryPoint != null) continue;
            var shortages = new[] { fuel, ammo }.Where(g => hub.Stock[g] < LowStock)
                .Select(g => $"{_sim.Data.Goods[g].Name.ToLowerInvariant()} {hub.Stock[g]:0}").ToList();
            var color = shortages.Count == 0 ? new Color(0.65f, 0.85f, 1) : Problem;
            AddMesh(Ring(_sim.Map, hub.Center, radius), color with { A = 0.6f });
            string stock = shortages.Count == 0 ? $"Fuel {hub.Stock[fuel]:0}, ammunition {hub.Stock[ammo]:0}" : "Short of " + string.Join(", ", shortages);
            // Above the building's own name.
            AddLabel(hub.Center, stock, color, _sim.Def(hub).Height + 8, 62);
        }

        var routes = _sim.State.Routes.Where(r => r.Owner == Owners.Player).ToList();
        for (int i = 0; i < routes.Count; i++)
        {
            var r = routes[i];
            var good = _sim.Data.Goods[r.Good];
            bool stuck = r.Status is RouteStatus.NoRoad or RouteStatus.NoTrucks or RouteStatus.OriginEmpty;
            var color = stuck ? Problem : Color.FromHtml(good.Color).Lightened(0.2f);
            var cells = _sim.RouteCells(r);
            // Routes sharing a road are drawn side by side.
            var points = cells?.Select(c => _sim.Map.Center(c) + new Vec2(1, 1) * ((i % 4 - 1.5f) * 3)).ToList();
            if (points == null)
            {
                if (_sim.FindBuilding(r.From) is not { } from || _sim.FindBuilding(r.To) is not { } to) continue;
                points = Enumerable.Range(0, 33).Select(k => Vec2.Lerp(from.Center, to.Center, k / 32f)).ToList();
            }
            if (points.Count < 2) continue;
            AddMesh(Ribbon(_sim.Map, points, 3), color with { A = 0.85f });
            int working = _sim.CountTrucks(Owners.Player, u => u.Route == r.Id);
            string state = r.Status switch
            {
                RouteStatus.NoRoad => ", no road",
                RouteStatus.NoTrucks => ", no idle trucks",
                RouteStatus.OriginEmpty => ", nothing to load",
                RouteStatus.DestinationFull => ", destination full",
                _ => "",
            };
            AddLabel(points[points.Count * (i % 2 + 1) / 3], $"{good.Name}: {working}/{r.Trucks} trucks{state}", color, 4, -40);
        }
    }

    void AddMesh(ArrayMesh mesh, Color color)
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = color, CullMode = BaseMaterial3D.CullModeEnum.Disabled, NoDepthTest = true,
        };
        AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    void AddLabel(Vec2 at, string text, Color color, float height, float pixels)
    {
        Texts.Add(text);
        AddChild(new Label3D
        {
            Text = text, Position = UnitsView.Ground(_sim.Map, at) + Vector3.Up * height, Offset = new Vector2(0, pixels), Modulate = color,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, RenderPriority = 6, OutlineRenderPriority = 5, FixedSize = true, FontSize = 30, OutlineSize = 10, PixelSize = 0.00042f,
        });
    }

    public static Vector3 Lifted(MapState map, Vec2 p)
    {
        var at = UnitsView.Ground(map, p);
        at.Y = Mathf.Max(at.Y, MapState.WaterLevel) + 0.8f;
        return at;
    }

    public static ArrayMesh Ribbon(MapState map, IReadOnlyList<Vec2> points, float width)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i + 1 < points.Count; i++)
        {
            var along = points[i + 1] - points[i];
            if (along == Vec2.Zero) continue;
            var side = Vec2.Normalize(new Vec2(-along.Y, along.X)) * width / 2;
            Vector3 a = Lifted(map, points[i] - side), b = Lifted(map, points[i] + side), c = Lifted(map, points[i + 1] + side), d = Lifted(map, points[i + 1] - side);
            foreach (var v in new[] { a, b, c, a, c, d }) st.AddVertex(v);
        }
        return st.Commit();
    }

    /// <summary>A thin band following the ground.</summary>
    public static ArrayMesh Ring(MapState map, Vec2 center, float radius)
    {
        const int sides = 160;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 At(int k, float r)
        {
            float a = Mathf.Tau * k / sides;
            return Lifted(map, center + new Vec2(Mathf.Cos(a), Mathf.Sin(a)) * r);
        }
        for (int i = 0; i < sides; i++)
            foreach (var v in new[] { At(i, radius - 1.5f), At(i, radius), At(i + 1, radius), At(i, radius - 1.5f), At(i + 1, radius), At(i + 1, radius - 1.5f) })
                st.AddVertex(v);
        return st.Commit();
    }
}
