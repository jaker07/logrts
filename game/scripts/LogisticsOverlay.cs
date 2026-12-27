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
            float radius = _sim.StatsOf(hub).HubRadius;
            if (radius <= 0 || hub.EntryPoint != null) continue;
            var shortages = new[] { fuel, ammo }.Where(g => hub.Stock[g] < LowStock)
                .Select(g => $"{_sim.Data.Goods[g].Name.ToLowerInvariant()} {hub.Stock[g]:0}").ToList();
            var color = shortages.Count == 0 ? new Color(0.65f, 0.85f, 1) : Problem;
            AddMesh(Ring(_sim.Map, hub.Center, radius), color with { A = 0.6f });
            string stock = shortages.Count == 0 ? $"Fuel {hub.Stock[fuel]:0}, ammunition {hub.Stock[ammo]:0}" : "Short of " + string.Join(", ", shortages);
            // Above the building's own name.
            AddLabel(hub.Center, stock, color, _sim.Def(hub).Height + 8, 62);
        }

        // Company lines are drawn by the lines themselves.
        var routes = _sim.State.Routes.Where(r => r.Owner == Owners.Player && r.Company == 0).ToList();
        for (int i = 0; i < routes.Count; i++)
        {
            var r = routes[i];
            var good = _sim.Data.Goods[r.Good];
            bool stuck = r.Short || r.Status is RouteStatus.NoRoad or RouteStatus.NoTrucks or RouteStatus.OriginEmpty;
            var color = stuck ? Problem : Color.FromHtml(good.Color).Lightened(0.2f);
            var cells = _sim.RouteCells(r);
            // Routes sharing a road are drawn side by side.
            var points = cells == null ? null : RoadGeometry.Smooth(System.Array.ConvertAll(cells, _sim.Map.Center)).Select(p => p + new Vec2(1, 1) * ((i % 4 - 1.5f) * 3)).ToList();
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
                RouteStatus.NoTrucks => Hud.NeedsText(_sim, r) is { Length: > 0 } needs ? ", " + needs : ", no vehicles",
                RouteStatus.OriginEmpty => ", nothing to load",
                RouteStatus.DestinationFull => ", destination full",
                RouteStatus.AtMaximum => ", destination at its maximum",
                _ => "",
            };
            string count = !r.Escorted ? $"{working}/{r.Trucks} vehicles" : $"{_sim.FullConvoys(r)}/{r.Convoys.Count} convoys";
            AddLabel(points[points.Count * (i % 2 + 1) / 3], $"{string.Join(" + ", r.Goods.Select(g => _sim.Data.Goods[g].Name))}: {count}{state}", color, 4, -40);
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
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, RenderPriority = 6, OutlineRenderPriority = 5, FixedSize = true, Font = Ui.Font, FontSize = 30, OutlineSize = 10, PixelSize = 0.00042f,
        });
    }

    public static Vector3 Lifted(MapState map, Vec2 p)
    {
        var at = UnitsView.Ground(map, p);
        at.Y = Mathf.Max(at.Y, MapState.WaterLevel) + 0.8f;
        return at;
    }

    /// <summary>One continuous band along a line: neighboring pieces share their edge, so bends have no gaps.</summary>
    public static ArrayMesh Ribbon(MapState map, IReadOnlyList<Vec2> points, float width)
    {
        // Drop repeats, and cut long pieces up so that the band follows the ground.
        var line = new List<Vec2>();
        foreach (var p in points)
        {
            if (line.Count == 0) { line.Add(p); continue; }
            var from = line[^1];
            if (Vec2.DistanceSquared(from, p) < 0.01f) continue;
            int pieces = (int)MathF.Ceiling(Vec2.Distance(from, p) / MapState.CellSize);
            for (int i = 1; i <= pieces; i++) line.Add(Vec2.Lerp(from, p, i / (float)pieces));
        }
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var left = new Vector3[line.Count];
        var right = new Vector3[line.Count];
        for (int i = 0; i < line.Count && line.Count > 1; i++)
        {
            Vec2 into = Vec2.Normalize(line[i] - line[Math.Max(0, i - 1)]), on = Vec2.Normalize(line[Math.Min(line.Count - 1, i + 1)] - line[i]);
            if (i == 0) into = on;
            if (i == line.Count - 1) on = into;
            var normal = new Vec2(-into.Y, into.X);
            var mitre = new Vec2(-on.Y, on.X) + normal;
            mitre = mitre.LengthSquared() < 1e-4f ? normal : Vec2.Normalize(mitre);
            // Widen at a bend so the band keeps its width, within reason at a hairpin.
            var side = mitre * (width / 2 / MathF.Max(0.4f, Vec2.Dot(mitre, normal)));
            left[i] = Lifted(map, line[i] - side);
            right[i] = Lifted(map, line[i] + side);
        }
        for (int i = 0; i + 1 < line.Count; i++)
            foreach (var v in new[] { left[i], right[i], right[i + 1], left[i], right[i + 1], left[i + 1] }) st.AddVertex(v);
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
