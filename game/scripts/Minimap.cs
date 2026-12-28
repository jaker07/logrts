using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;
using Vec2 = System.Numerics.Vector2;

namespace LogRts.Game;

/// <summary>
/// The whole map in the corner, north up. Left click or drag moves the camera; right click sends the selection there.
/// What the overlays show on the ground, it shows too.
/// </summary>
public partial class Minimap : Control
{
    static readonly string[] GroundColors = { "#4A5136", "#5E5A3E", "#574B3C", "#2F3B25", "#5C5A54", "#56534E", "#24404F", "#7FA9AC" }; // order of Ground
    static readonly Color RoadColor = Color.FromHtml("#C9C6BC"), TownColor = Color.FromHtml("#8F8B80");

    Main _main = null!;
    BattleSim _sim = null!;
    ImageTexture _ground = null!;
    Color[] _land = null!;
    byte[] _pixels = null!;
    (int Fog, int Roads, int Decks, bool Deposits) _drawn = (-1, -1, -1, false);
    bool _held;
    readonly Control _view = new() { MouseFilter = MouseFilterEnum.Ignore };
    double _wait;
    /// <summary>The way across each ford, from bank to bank.</summary>
    readonly List<(Vec2 From, Vec2 To)> _fords = new();
    public int FordsMarked => _fords.Count;

    /// <summary>Whether ore and oil are marked.</summary>
    public bool Deposits { get; set; } = true;

    public Minimap() { }

    public Minimap(Main main, BattleSim sim, float size)
    {
        _main = main;
        _sim = sim;
        CustomMinimumSize = new Vector2(size, size);
        ClipContents = true;
        var map = sim.Map;
        _pixels = new byte[map.Size * map.Size * 3];
        _land = new Color[map.Size * map.Size];
        for (int i = 0; i < _land.Length; i++) _land[i] = Land(i);
        FindFords();
        _ground = ImageTexture.CreateFromImage(Picture());
        AddChild(_view);
        _view.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _view.Draw += DrawView;
    }

    /// <summary>A cell's color without roads and deposits, on the ground as the player sees it.</summary>
    Color Land(int i)
    {
        var map = _sim.Map;
        if (map.Blocked[i] != 0) return TownColor;
        int w = map.Size + 1, corner = i / map.Size * w + i % map.Size;
        var ground = _sim.SeenGround(i);
        // Lit from the northwest, so that hills show.
        float slope = map.Heights[corner + w + 1] - map.Heights[corner];
        return Color.FromHtml(GroundColors[(int)ground]) * (ground is Ground.Water or Ground.Ford ? 1 : Mathf.Clamp(1 - slope * 0.12f, 0.7f, 1.35f));
    }

    void FindFords()
    {
        var map = _sim.Map;
        var seen = new HashSet<int>();
        for (int start = 0; start < _land.Length; start++)
        {
            if (map.GroundAt(start) != Ground.Ford || !seen.Add(start)) continue;
            var cells = new List<int> { start };
            for (int k = 0; k < cells.Count; k++)
                for (int step = 0; step < 9; step++)
                {
                    int x = cells[k] % map.Size + step % 3 - 1, z = cells[k] / map.Size + step / 3 - 1;
                    if (map.InBounds(x, z) && map.GroundAt(map.Index(x, z)) == Ground.Ford && seen.Add(map.Index(x, z))) cells.Add(map.Index(x, z));
                }
            float west = cells.Min(c => map.Center(c).X), east = cells.Max(c => map.Center(c).X), north = cells.Min(c => map.Center(c).Y), south = cells.Max(c => map.Center(c).Y);
            var middle = new Vec2(west + east, north + south) / 2;
            // Rivers are wider than their fords are, so the way across is the longer one.
            var half = east - west > south - north ? new Vec2((east - west) / 2 + 12, 0) : new Vec2(0, (south - north) / 2 + 12);
            _fords.Add((middle - half, middle + half));
        }
    }

    float PerMeter => Size.X / _sim.Map.WorldSize;
    Vector2 At(Vec2 p) => new Vector2(p.X, p.Y) * PerMeter;
    Image Picture() => Image.CreateFromData(_sim.Map.Size, _sim.Map.Size, false, Image.Format.Rgb8, _pixels);

    void Repaint()
    {
        var map = _sim.Map;
        var now = (_sim.FogVersion, _sim.KnownVersion, map.DeckVersion, Deposits);
        if (now == _drawn) return;
        _drawn = now;
        var goods = _sim.Data.Goods.Select(Ui.GoodColor).ToArray();
        for (int i = 0; i < _land.Length; i++)
        {
            var c = map.DepositGood[i] != 0 ? Land(i) : _land[i];
            if (_sim.KnownRoad(i) && map.Deck[i] != MapState.FallenDeck) c = RoadColor;
            else if (Deposits && _sim.DepositKnown(i)) c = c.Lerp(goods[map.DepositGood[i] - 1], 0.75f);
            // The same three steps as the fog on the ground: in sight, seen before, never seen.
            if (!_sim.CellInSight(i)) c *= _sim.CellExplored(i) ? 0.6f : 0.3f;
            _pixels[i * 3] = (byte)c.R8;
            _pixels[i * 3 + 1] = (byte)c.G8;
            _pixels[i * 3 + 2] = (byte)c.B8;
        }
        _ground.Update(Picture());
    }

    public override void _Process(double delta)
    {
        _view.QueueRedraw();
        if ((_wait -= delta) > 0) return;
        _wait = 0.2;
        Repaint();
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawTextureRect(_ground, new Rect2(Vector2.Zero, Size), false);
        // A ford: a row of stepping stones from bank to bank.
        foreach (var (from, to) in _fords)
            for (int k = 0; k < 4; k++)
            {
                var at = At(Vec2.Lerp(from, to, k / 3f));
                DrawCircle(at, 2.1f, Colors.Black with { A = 0.7f });
                DrawCircle(at, 1.4f, Colors.White);
            }
        if (_main.Network.Visible)
        {
            void Jammed(Vec2 at, float radius, Color color)
            {
                DrawCircle(At(at), radius * PerMeter, color with { A = 0.3f });
                DrawArc(At(at), radius * PerMeter, 0, Mathf.Tau, 48, color, 1.5f, true);
            }
            foreach (var (at, radius) in _sim.Jamming(Owners.Player)) Jammed(at, radius, Palette.Player.Lightened(0.6f));
            foreach (var (at, radius) in _sim.KnownEnemyJamming(Owners.Player)) Jammed(at, radius, Palette.Enemy.Lightened(0.15f));
            foreach (var (at, radius) in _sim.Coverage)
            {
                DrawCircle(At(at), radius * PerMeter, Palette.Player.Lightened(0.3f) with { A = 0.13f });
                DrawArc(At(at), radius * PerMeter, 0, Mathf.Tau, 48, Palette.Player.Lightened(0.45f) with { A = 0.8f }, 1, true);
            }
        }
        if (_main.Overlay.Visible)
            foreach (var (id, points) in _main.Lines.All)
                if (_sim.State.Routes.Find(r => r.Id == id) is { } route)
                    DrawPolyline(points.Select(At).ToArray(), route.Short ? Ui.Alarm : route.Company > 0 ? new Color(0.55f, 0.95f, 0.85f) : _main.Lines.ColorOf(route), 2, true);

        Color mine = Palette.Player.Lightened(0.35f), theirs = Palette.Enemy.Lightened(0.15f);
        // As on the ground: the player's own as they are, the enemy's as last seen.
        foreach (var b in _sim.State.Buildings.Where(b => b.Owner == Owners.Player)) Block(b, mine);
        foreach (var b in _sim.State.Memories) Block(b, theirs);
        foreach (var ghost in _sim.State.Ghosts) Dot(ghost.Pos, theirs with { A = 0.5f });
        for (int i = 0; i < _sim.State.UnitCount; i++)
        {
            ref var u = ref _sim.State.Units[i];
            if (u.Mode == UnitMode.Docked || !_sim.IsVisible(u)) continue;
            Dot(u.Pos, u.Owner == Owners.Enemy ? theirs : _main.Input.Units.Contains(u.Id) ? Colors.White : mine);
        }
        // Located transmitters: a cross, in a ring where the place is only rough.
        foreach (var s in _main.Signals.Shown)
        {
            var (at, color) = (At(s.Pos), theirs with { A = SignalsView.Strength(s) });
            DrawLine(at - new Vector2(4, 0), at + new Vector2(4, 0), color, 1.5f);
            DrawLine(at - new Vector2(0, 4), at + new Vector2(0, 4), color, 1.5f);
            if (!s.Exact) DrawArc(at, s.Error * PerMeter, 0, Mathf.Tau, 32, color, 1, true);
        }
        if (_main.Rally.Of is { } maker)
        {
            // A small flag, with its foot at the place.
            var foot = At(RallyView.At(_sim, maker));
            DrawLine(At(maker.Center), foot, Colors.White with { A = 0.7f }, 1, true);
            DrawLine(foot, foot - new Vector2(0, 10), Colors.White, 1.5f);
            DrawColoredPolygon(new[] { foot - new Vector2(0, 10), foot + new Vector2(6, -7.5f), foot - new Vector2(0, 5) }, Colors.White);
        }
        void Block(Building b, Color color)
        {
            var size = Vector2.One * Mathf.Max(6, (b.Turn % 2 == 0 ? b.W : b.H) * MapState.CellSize * PerMeter);
            DrawRect(new Rect2(At(b.Center) - size / 2 - Vector2.One, size + Vector2.One * 2), Colors.Black with { A = 0.6f });
            DrawRect(new Rect2(At(b.Center) - size / 2, size), color);
        }
        void Dot(Vec2 p, Color color) => DrawRect(new Rect2(At(p) - Vector2.One * 1.5f, Vector2.One * 3), color);
    }

    /// <summary>What the camera sees, a ring at each attack and the latest news, and the frame.</summary>
    void DrawView()
    {
        var camera = _main.Rig.Camera;
        var screen = GetViewport().GetVisibleRect().Size;
        var corners = new List<Vector2>();
        foreach (var at in new[] { Vector2.Zero, new Vector2(screen.X, 0), screen, new Vector2(0, screen.Y) })
        {
            Vector3 from = camera.ProjectRayOrigin(at), dir = camera.ProjectRayNormal(at);
            // A corner that looks over the horizon sees a long way, not forever.
            float far = dir.Y < -0.02f ? Mathf.Min(6000, from.Y / -dir.Y) : 6000;
            corners.Add(new Vector2(from.X + dir.X * far, from.Z + dir.Z * far) * PerMeter);
        }
        corners.Add(corners[0]);
        _view.DrawPolyline(corners.ToArray(), Colors.White with { A = 0.9f }, 1.5f, true);
        float pulse = Time.GetTicksMsec() % 1000 / 1000f;
        void Ring(Vec2 at) => _view.DrawArc(At(at), 4 + pulse * 14, 0, Mathf.Tau, 24, Ui.Alarm with { A = 1 - pulse }, 2, true);
        foreach (var fight in _main.Alerts.Fights)
            if (fight.Hit) Ring(fight.At);
        if (_main.Alerts.Last is { } news && (_sim.State.Tick - _main.Alerts.Tick) * BattleSim.TickSeconds < 10) Ring(news);
        _view.DrawRect(new Rect2(Vector2.Zero, Size), new Color(1, 1, 1, 0.45f), false, 2);
    }

    public override void _GuiInput(InputEvent e)
    {
        // A selection box dragged over the minimap began on the ground: it must not move the camera.
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } press) _held = press.Pressed;
        var (at, left, right) = e switch
        {
            InputEventMouseButton { Pressed: true } b => (b.Position, b.ButtonIndex == MouseButton.Left, b.ButtonIndex == MouseButton.Right),
            InputEventMouseMotion m => (m.Position, _held && (m.ButtonMask & MouseButtonMask.Left) != 0, false),
            _ => (Vector2.Zero, false, false),
        };
        if (!left && !right) return;
        AcceptEvent();
        var p = (at / PerMeter).Clamp(Vector2.One, Vector2.One * (_sim.Map.WorldSize - 1));
        if (e is InputEventMouseButton && _main.Input.MapOrder(new Vec2(p.X, p.Y), right)) return;
        if (left) _main.Rig.LookAtPoint(p);
    }
}
