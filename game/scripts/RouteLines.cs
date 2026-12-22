using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;
using Vec2 = System.Numerics.Vector2;

namespace LogRts.Game;

/// <summary>The supply lines on the ground, always shown so that they can be clicked. A line short of a convoy is red.</summary>
public partial class RouteLines : Node3D
{
    static readonly Color ShortRed = new(1, 0.3f, 0.25f);
    /// <summary>How close to a line, in meters, a click counts as on it.</summary>
    const float PickDistance = 7;

    BattleSim _sim = null!;
    PlayerInput _input = null!;
    double _wait;
    string _drawn = "";
    readonly List<(int Route, List<Vec2> Points)> _lines = new();

    static readonly Color Mixed = new(0.86f, 0.85f, 0.8f);
    readonly List<(int Route, Vec2 At, List<int> Goods)> _marks = new();

    public RouteLines() { }

    public RouteLines(BattleSim sim, PlayerInput input)
    {
        _sim = sim;
        _input = input;
    }

    public override void _Process(double delta)
    {
        if ((_wait -= delta) > 0 && !_drawn.StartsWith(_input.RouteId + " ")) _wait = 0;
        if (_wait > 0) return;
        _wait = 0.5;
        var routes = _sim.State.Routes.Where(r => r.Owner == Owners.Player).ToList();
        _lines.Clear();
        for (int i = 0; i < routes.Count; i++)
        {
            var r = routes[i];
            var cells = r.Company > 0 ? null : _sim.RouteCells(r);
            List<Vec2> points;
            // Lines sharing a road are drawn side by side.
            var aside = new Vec2(1, 1) * ((i % 4 - (Math.Min(routes.Count, 4) - 1) / 2f) * 3);
            if (cells != null) points = RoadGeometry.Smooth(Array.ConvertAll(cells, _sim.Map.Center)).Select(p => p + aside).ToList();
            else if (_sim.FindBuilding(r.From) is { } from && _sim.FindBuilding(r.To) is { } to)
                points = Enumerable.Range(0, 33).Select(k => Vec2.Lerp(from.Center, to.Center, k / 32f)).ToList();
            else if (r.Company > 0 && _sim.FindBuilding(r.From) is { } start && _sim.CompanyCentre(r.Company, r.Owner) is { } centre)
                points = Enumerable.Range(0, 33).Select(k => Vec2.Lerp(start.Center, centre, k / 32f)).ToList();
            else continue;
            if (points.Count > 1) _lines.Add((r.Id, points));
        }
        // A line with several goods has no color of its own: their icons go halfway along it.
        _marks.Clear();
        foreach (var (id, points) in _lines)
            if (routes.First(x => x.Id == id) is { Company: 0 } r && r.Goods.Count > 1) _marks.Add((id, points[points.Count / 2], r.Goods));
        // Rebuilding the meshes is only worth it when something they show has changed.
        string now = _input.RouteId + " " + string.Join(";", routes.Select(r => r.Company > 0
            // A company moves: its line is redrawn when its middle has shifted a few meters.
            ? $"{r.Id},{r.Short},{r.From},{Cell(r.Company)}"
            : $"{r.Id},{r.Short},{r.To},{_sim.RouteCells(r)?.Length ?? 0},{string.Join(".", r.Goods)}"));
        if (now == _drawn) return;
        _drawn = now;
        foreach (var c in GetChildren()) c.QueueFree();
        foreach (var (id, points) in _lines)
        {
            var r = routes.First(x => x.Id == id);
            bool selected = id == _input.RouteId;
            var color = r.Short ? ShortRed with { A = 0.85f }
                : selected ? Colors.White with { A = 0.85f }
                : r.Company > 0 ? new Color(0.55f, 0.95f, 0.85f, 0.35f)
                : r.Goods.Count > 1 ? Mixed with { A = 0.45f }
                : Color.FromHtml(_sim.Data.Goods[r.Goods[0]].Color).Lightened(0.25f) with { A = 0.4f };
            AddChild(new MeshInstance3D
            {
                Mesh = LogisticsOverlay.Ribbon(_sim.Map, points, selected ? 3.5f : r.Short ? 2.5f : 1.6f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    AlbedoColor = color, CullMode = BaseMaterial3D.CullModeEnum.Disabled, NoDepthTest = true,
                },
            });
        }
    }

    /// <summary>Where the goods of the lines that carry several are shown.</summary>
    public IReadOnlyList<(int Route, Vec2 At, List<int> Goods)> Marks => _marks;

    /// <summary>A line's color on the minimap: its good's, or neutral where there are several.</summary>
    public Color ColorOf(ConvoyRoute r) => r.Goods.Count > 1 ? Mixed : Ui.GoodColor(_sim.Data.Goods[r.Goods[0]]);

    (int, int) Cell(int company) => _sim.CompanyCentre(company) is { } c ? ((int)(c.X / 6), (int)(c.Y / 6)) : default;

    /// <summary>The line at a point of the ground; where several run together, each click takes the next.</summary>
    public int Pick(Vec2 at, int current)
    {
        var near = _lines.Where(l => Enumerable.Range(0, l.Points.Count - 1).Any(i => Distance(at, l.Points[i], l.Points[i + 1]) < PickDistance))
            .Select(l => l.Route).ToList();
        return near.Count == 0 ? 0 : near[(near.IndexOf(current) + 1) % near.Count];
    }

    static float Distance(Vec2 p, Vec2 a, Vec2 b)
    {
        var along = b - a;
        float t = along.LengthSquared() < 1e-4f ? 0 : Math.Clamp(Vec2.Dot(p - a, along) / along.LengthSquared(), 0, 1);
        return Vec2.Distance(p, a + along * t);
    }

    /// <summary>Every line with its points, for the minimap.</summary>
    public IReadOnlyList<(int Route, List<Vec2> Points)> All => _lines;

    /// <summary>A point halfway along a line, for tests and the camera.</summary>
    public Vec2? Middle(int route) => _lines.Where(l => l.Route == route).Select(l => (Vec2?)l.Points[l.Points.Count / 2]).FirstOrDefault();
}
