using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;
using LogRts.Sim.Ai;
using Vec2 = System.Numerics.Vector2;

namespace LogRts.Game;

/// <summary>
/// A look into the opponent's head, for working on it (F4): what it wants and why, what it is doing, what it has and
/// what it has seen, drawn over the world even where the fog hides it. F4 again shows the next commander, then
/// switches it off. Off, it does nothing at all.
/// </summary>
public partial class CommanderView : Node3D
{
    const int Wants = 8, LogLines = 15;
    const float PanelWidth = 420, Refresh = 0.5f;

    BattleSim _sim = null!;
    CanvasLayer _layer = null!;
    VBoxContainer _lines = null!;
    Node3D _marks = null!;
    int _shown = -1;
    double _wait;

    /// <summary>What the panel says just now, for the in-game test.</summary>
    public string Text => _shown < 0 ? "" : string.Join("\n", _lines.GetChildren().OfType<Label>().Select(l => l.Text));

    public CommanderView() { }

    public CommanderView(BattleSim sim)
    {
        _sim = sim;
        Visible = false;
    }

    public override void _Ready()
    {
        _layer = new CanvasLayer { Visible = false };
        AddChild(_layer);
        var panel = new PanelContainer { Theme = Ui.MakeTheme(), MouseFilter = Control.MouseFilterEnum.Ignore, Position = new Vector2(12, 56) };
        _layer.AddChild(panel);
        _lines = Ui.Spaced(new VBoxContainer { CustomMinimumSize = new Vector2(PanelWidth, 0) }, 0);
        panel.AddChild(_lines);
        _marks = new Node3D();
        AddChild(_marks);
        SetProcess(false);
    }

    /// <summary>Off, the first commander, the next, and off again. False if the battle has none.</summary>
    public bool Toggle()
    {
        _shown = _shown + 1 < _sim.Commanders.Count ? _shown + 1 : -1;
        Visible = _layer.Visible = _shown >= 0;
        SetProcess(_shown >= 0);
        _wait = 0;
        Clear();
        if (_shown >= 0) Rebuild();
        return _sim.Commanders.Count > 0;
    }

    public override void _Process(double delta)
    {
        if ((_wait -= delta) > 0) return;
        _wait = Refresh;
        Rebuild();
    }

    void Clear()
    {
        Ui.Clear(_lines);
        foreach (var c in _marks.GetChildren()) c.QueueFree();
    }

    void Rebuild()
    {
        Clear();
        var commander = _sim.Commanders[_shown];
        WritePanel(commander);
        Draw(commander);
    }

    // ---- The panel ----

    void Line(string text, Color? color = null, int size = 13)
    {
        var label = Ui.Text(text, size, color);
        label.ClipText = true;
        label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        label.CustomMinimumSize = new Vector2(PanelWidth, 0);
        _lines.AddChild(label);
    }

    static string Clock(long tick) => $"{(int)(tick * BattleSim.TickSeconds) / 60}:{(int)(tick * BattleSim.TickSeconds) % 60:00}";

    string What(Want want) => want.Kind switch
    {
        WantKind.Building => $"{_sim.Data.Buildings[want.Type].Name} ×{want.Count}",
        WantKind.Unit => $"{_sim.Data.Units[want.Type].Name} ×{want.Count}",
        WantKind.Route => $"Route for {_sim.Data.Goods[want.Type].Name.ToLowerInvariant()}",
        _ => "Forward operating base",
    };

    void WritePanel(Commander commander)
    {
        var state = commander.State;
        var data = _sim.Data;
        Line($"Opponent {_shown + 1} of {_sim.Commanders.Count}: {state.Difficulty}, opening {state.Opening}, stance {state.Stance}", size: 16);

        Line($"Wants ({state.Wants.Count})", Ui.Dim);
        foreach (var want in state.Wants.Take(Wants)) Line($"{What(want)}: {want.Reason}");

        Line($"Operations ({state.Operations.Count})", Ui.Dim);
        foreach (var op in state.Operations) Line($"{op.Kind} {op.Id}, {op.Phase.ToString().ToLowerInvariant()}: {op.Why}");

        Line("Stock and income a minute", Ui.Dim);
        var income = commander.Quartermaster.Income;
        var goods = Enumerable.Range(0, data.Goods.Count)
            .Select(g => (Good: g, Stock: commander.View.Stock(g), Net: income?.Net(g) ?? 0))
            .Where(x => x.Stock >= 1 || MathF.Abs(x.Net) >= 0.5f)
            .Select(x => $"{data.Goods[x.Good].Name.ToLowerInvariant()} {x.Stock:0} ({x.Net:+0;-0;0})").ToList();
        foreach (var row in goods.Chunk(3)) Line(string.Join("   ", row));

        Line($"Rescues: {state.Rescues.Count}" + (state.Rescues.Count == 0 ? "" : $", last {state.Rescues[^1].Good} at {Clock(state.Rescues[^1].Tick)}"),
            state.Rescues.Count == 0 ? Ui.Dim : Ui.Warn);

        Line("Log", Ui.Dim);
        foreach (var e in state.Log.TakeLast(LogLines))
            Line($"{Clock(e.Tick)} {e.Text}" + (e.Count > 1 ? $" (×{e.Count})" : ""), e.Refused ? Ui.Warn : null);
    }

    // ---- On the ground ----

    void Draw(Commander commander)
    {
        var view = commander.View;
        var own = Palette.Team(commander.State.Owner).Lightened(0.3f);
        var enemy = Palette.Team(Owners.Other(commander.State.Owner)).Lightened(0.3f);

        // The ways it knows between the two bases, and where it would gather on them.
        foreach (var route in commander.Map.Routes)
        {
            Add(LogisticsOverlay.Ribbon(_sim.Map, route.Points, 2), new Color(1, 1, 1, 0.25f));
            foreach (var at in route.Staging) Add(LogisticsOverlay.Ring(_sim.Map, at, 30), new Color(1, 1, 1, 0.35f));
        }

        foreach (var u in view.Own) Add(LogisticsOverlay.Ring(_sim.Map, u.Pos, 6), own with { A = 0.9f });
        foreach (var b in view.OwnBuildings) Label(b.Center, _sim.Data.Buildings[b.Type].Name, own);
        foreach (var c in view.Contacts)
        {
            Add(LogisticsOverlay.Ring(_sim.Map, c.Pos, 8), enemy with { A = c.Live ? 0.9f : 0.45f });
            Label(c.Pos, c.Live ? _sim.Data.Units[c.Type].Name : $"{_sim.Data.Units[c.Type].Name}, {view.SecondsSince(c.SeenAt):0} s ago", enemy);
        }
        foreach (var b in view.EnemyBuildings) Label(b.Center, $"Seen: {_sim.Data.Buildings[b.Type].Name.ToLowerInvariant()}", enemy);

        foreach (var op in commander.State.Operations)
        {
            if (op.Waypoints.Count > 1) Add(LogisticsOverlay.Ribbon(_sim.Map, op.Waypoints, 4), Ui.Accent with { A = 0.8f });
            if (op.Staging != default) Add(LogisticsOverlay.Ring(_sim.Map, op.Staging, 40), Ui.Accent with { A = 0.6f });
            if (op.Target == default) continue;
            Add(LogisticsOverlay.Ring(_sim.Map, op.Target, 20), Ui.Alarm);
            Label(op.Target, $"{op.Kind} {op.Id}, {op.Phase.ToString().ToLowerInvariant()}", Ui.Accent);
        }
    }

    void Add(ArrayMesh mesh, Color color)
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = color, CullMode = BaseMaterial3D.CullModeEnum.Disabled, NoDepthTest = true, RenderPriority = 10,
        };
        _marks.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    void Label(Vec2 at, string text, Color color) => _marks.AddChild(new Label3D
    {
        Text = text, Position = UnitsView.Ground(_sim.Map, at) + Vector3.Up * 6, Modulate = color,
        Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, RenderPriority = 12, OutlineRenderPriority = 11,
        FixedSize = true, Font = Ui.Font, FontSize = 24, OutlineSize = 8, PixelSize = 0.00042f,
    });
}
