using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;
using Noise = LogRts.Sim.Noise;

namespace LogRts.Game;

/// <summary>
/// The theater as a command table map (style guide section 16). Wheel zooms, middle drag moves, a click selects a region.
/// Its shapes come from <see cref="Theater"/> in cells; this turns them into a picture.
/// </summary>
public partial class TheaterView : Control
{
    /// <summary>Pixels of the relief picture to a map cell.</summary>
    const int Detail = 16;
    const float MaxZoom = 4;

    static readonly Color OffMap = Color.FromHtml("#11130D"), Sea = Color.FromHtml("#22303B"), Shallows = Color.FromHtml("#3A5163"),
        Coast = new(0.82f, 0.86f, 0.84f, 0.75f), Border = new(0.05f, 0.05f, 0.04f, 0.6f), Road = new(0.86f, 0.8f, 0.63f, 0.75f),
        Rail = new(0.09f, 0.08f, 0.07f, 0.95f), Outline = new(0, 0, 0, 0.85f);

    /// <summary>The ground of each terrain, and how much relief it has, in the order of <see cref="Theater.Terrains"/>.</summary>
    static readonly (string Ground, float Relief)[] Ground =
    {
        ("#7E8160", 0.3f), ("#7B766A", 0.25f), ("#877B5E", 1f), ("#53623F", 0.55f), ("#A08F68", 0.4f), ("#807F7A", 0.15f), ("#8C8A66", 0.2f),
    };

    readonly CampaignSim _sim;
    readonly Theater _theater;
    readonly Vector2[][] _outlines;
    readonly (int A, int B, Vector2[] Points)[] _borders;
    readonly ImageTexture _relief;
    readonly Control _land = new(), _moving = new(), _marks = new();

    float _zoom = 1;
    /// <summary>The map point in the middle of the view, in cells.</summary>
    Vector2 _focus;
    double _time;

    public int Hovered { get; private set; } = -1;
    public int Selected { get; private set; } = -1;
    /// <summary>A click or <see cref="Select"/> chose a region, or none (-1).</summary>
    public event Action? SelectionChanged;
    /// <summary>The enemy regions the player can attack this turn, and the odds of it.</summary>
    public IReadOnlyDictionary<int, float> Attacks { get; set; } = new Dictionary<int, float>();
    /// <summary>A right click on a region while nothing is being picked.</summary>
    public event Action<int>? Commanded;
    public float Zoom => _zoom;
    /// <summary>The map point in the middle of the view, in cells.</summary>
    public Vector2 Looking => _focus;
    /// <summary>Regions whose shape couldn't be filled. There should be none.</summary>
    public IReadOnlyList<string> Unfilled { get; }

    public TheaterView(CampaignSim sim)
    {
        _sim = sim;
        _theater = sim.Data.Theater;
        _outlines = _theater.Regions.Select(r => Convert(r.Outline)).ToArray();
        _borders = _theater.Borders.Select(b => (b.A, b.B, Convert(b.Closed ? b.Points.Append(b.Points[0]) : b.Points))).ToArray();
        Unfilled = _theater.Regions.Where(r => Geometry2D.TriangulatePolygon(_outlines[r.Index]).Length == 0).Select(r => r.Def.Name).ToList();
        _relief = ImageTexture.CreateFromImage(Relief(_theater));
        _focus = new Vector2(_theater.Width, _theater.Height) / 2;
        ClipContents = true;
        foreach (var (layer, draw) in new (Control, Action<Control>)[] { (_land, DrawLand), (_moving, DrawMoving), (_marks, DrawMarks) })
        {
            layer.MouseFilter = MouseFilterEnum.Ignore;
            layer.Draw += () => draw(layer);
            AddChild(layer);
            layer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        }
        Resized += Redraw;
        MouseExited += () => Hover(-1);
    }

    static Vector2[] Convert(IEnumerable<System.Numerics.Vector2> points) => points.Select(p => new Vector2(p.X, p.Y)).ToArray();

    // ---- The view ----

    /// <summary>Pixels to a cell.</summary>
    float PerCell => Mathf.Max(1, Mathf.Min(Size.X / _theater.Width, (Size.Y - CampaignScreen.Top - CampaignScreen.Bottom) / _theater.Height) * 0.97f) * _zoom;
    Vector2 Middle => new(Size.X / 2, (Size.Y + CampaignScreen.Top - CampaignScreen.Bottom) / 2);

    public Vector2 ToScreen(Vector2 cell) => Middle + (cell - _focus) * PerCell;
    public Vector2 ToMap(Vector2 screen) => _focus + (screen - Middle) / PerCell;
    Vector2[] ToScreen(Vector2[] points) => points.Select(ToScreen).ToArray();

    /// <summary>Where a region's middle is on screen.</summary>
    public Vector2 OnScreen(int region) => ToScreen(new Vector2(_theater.Regions[region].Center.X, _theater.Regions[region].Center.Y));

    public void Redraw()
    {
        _land.QueueRedraw();
        _moving.QueueRedraw();
        _marks.QueueRedraw();
    }

    int RegionAt(Vector2 screen)
    {
        // A threat's chip belongs to its region even where it reaches past the border.
        foreach (var (region, box) in _threatBoxes)
            if (box.HasPoint(screen)) return region;
        var p = ToMap(screen);
        for (int r = 0; r < _outlines.Length; r++)
            if (Geometry2D.IsPointInPolygon(p, _outlines[r])) return r;
        return -1;
    }

    void Hover(int region)
    {
        if (region == Hovered) return;
        Hovered = region;
        _moving.QueueRedraw();
    }

    /// <summary>Zooms about a point of the screen, which stays where it is.</summary>
    void ZoomAt(Vector2 screen, float factor)
    {
        var under = ToMap(screen);
        _zoom = Mathf.Clamp(_zoom * factor, 1, MaxZoom);
        _focus = under - (screen - Middle) / PerCell;
        Hold();
    }

    /// <summary>Keeps the map on screen: at full view it stays centered.</summary>
    void Hold()
    {
        var size = new Vector2(_theater.Width, _theater.Height);
        var slack = size / 2 * (1 - 1 / _zoom);
        _focus = _focus.Clamp(size / 2 - slack, size / 2 + slack);
        Redraw();
    }

    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp } wheel: ZoomAt(wheel.Position, 1.2f); break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown } wheel: ZoomAt(wheel.Position, 1 / 1.2f); break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click:
                if (Pick == null) Select(RegionAt(click.Position));
                else Pick(RegionAt(click.Position));
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } when Pick != null: Pick(-1); break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } right: Commanded?.Invoke(RegionAt(right.Position)); break;
            case InputEventMouseMotion motion when (motion.ButtonMask & MouseButtonMask.Middle) != 0:
                _focus -= motion.Relative / PerCell;
                Hold();
                break;
            case InputEventMouseMotion motion: Hover(RegionAt(motion.Position)); break;
            default: return;
        }
        AcceptEvent();
    }

    public override string _GetTooltip(Vector2 atPosition)
    {
        int r = RegionAt(atPosition);
        if (r < 0) return "";
        var region = _theater.Regions[r];
        var game = _sim.Data.Game;
        var lines = new List<string>
        {
            region.Def.Name,
            _sim.Data.Descriptions.Regions.GetValueOrDefault(region.Def.Id, ""),
            $"{_sim.Data.Nations[_sim.State.Regions[r].Controller].Def.Name}  ·  {region.Def.Terrain.Replace("industrial_mixed", "industrial")}",
        };
        var deposits = Enumerable.Range(0, game.Goods.Count).Where(g => region.Deposits[g] > 0).Select(g => $"{game.Goods[g].Name} {region.Deposits[g]}").ToList();
        if (deposits.Count > 0) lines.Add("Deposits: " + string.Join(", ", deposits));
        var facilities = _sim.State.Regions[r].Facilities;
        var built = Enumerable.Range(0, game.Buildings.Count).Where(b => facilities[b] > 0).Select(b => $"{game.Buildings[b].Name} {facilities[b]}").ToList();
        if (built.Count > 0 && _sim.View(_sim.State.PlayerNation).IsFriendly(r)) lines.Add(string.Join(", ", built));
        var view = View;
        if (view.ForcesIn(r).Any()) lines.Add($"Your forces: {view.ForcesIn(r).Sum(f => f.Units.Sum())} vehicles, strength {view.StrengthIn(r):0}");
        else if (!view.IsFriendly(r)) lines.Add((view.Seen(r).Turn < 0 ? "Strength unknown" : $"Strength about {view.Seen(r).Strength:0}")
            + (view.Map(r).Neighbors.Any(n => view.StrengthIn(n) > 0) ? ". Right-click to attack" : ""));
        lines.AddRange(ThreatLines(view, r));
        if (region.Def.Key) lines.Add("Key region: hold enough of them to win");
        if (region.Entry >= 0) lines.Add($"Entry region of {_sim.Data.Nations[region.Entry].Def.Name}");
        return string.Join('\n', lines);
    }

    public override void _Process(double delta)
    {
        _time += delta;
        _moving.QueueRedraw(); // the front lines move
    }

    // ---- Drawing ----

    bool Major(int nation) => _sim.Data.Nations[nation].Def.Major;

    /// <summary>The player's blue, the enemy's red, and the others muted so that the war reads first.</summary>
    Color Tint(int nation)
    {
        if (nation == _sim.State.PlayerNation) return Palette.Player with { A = 0.42f };
        if (Major(nation)) return Palette.Enemy with { A = 0.42f };
        var own = Color.FromHtml(_sim.Data.Nations[nation].Def.Color);
        return Color.FromHsv(own.H, own.S * 0.6f, own.V, 0.28f);
    }

    bool Front(int a, int b)
    {
        if (b < 0) return false;
        int x = _sim.State.Regions[a].Controller, y = _sim.State.Regions[b].Controller;
        return x != y && Major(x) && Major(y);
    }

    void DrawLand(Control on)
    {
        float scale = PerCell;
        var size = new Vector2(_theater.Width, _theater.Height);
        on.DrawRect(new Rect2(Vector2.Zero, Size), OffMap);
        on.DrawRect(new Rect2(ToScreen(Vector2.Zero), size * scale), Sea);
        foreach (var (_, b, points) in _borders)
            if (b == Theater.Sea) on.DrawPolyline(ToScreen(points), Shallows with { A = 0.6f }, scale * 0.9f, true);

        for (int r = 0; r < _outlines.Length; r++)
        {
            var screen = ToScreen(_outlines[r]);
            on.DrawPolygon(screen, new[] { Colors.White }, _outlines[r].Select(p => p / size).ToArray(), _relief);
            on.DrawColoredPolygon(screen, Tint(_sim.State.Regions[r].Controller));
        }

        foreach (var (a, b, points) in _borders)
        {
            if (b == Theater.Sea) on.DrawPolyline(ToScreen(points), Coast, 1.5f, true);
            else if (b == Theater.OffMap) on.DrawPolyline(ToScreen(points), Border, 1, true);
            else
            {
                bool nations = _sim.State.Regions[a].Controller != _sim.State.Regions[b].Controller;
                on.DrawPolyline(ToScreen(points), Border with { A = nations ? 0.9f : 0.55f }, nations ? 3 : 1.5f, true);
            }
        }
        DrawWays(on);
    }

    /// <summary>
    /// The way between neighbors that both have one, through the middle of their shared border: rail where both have
    /// rail, otherwise road. One line to a pair, so that the map stays readable.
    /// </summary>
    void DrawWays(Control on)
    {
        float grow = Mathf.Sqrt(_zoom);
        foreach (var region in _theater.Regions)
            foreach (int n in region.Neighbors)
            {
                if (n < region.Index) continue;
                var shared = _borders.Where(b => b.A == region.Index && b.B == n).Select(b => b.Points).MaxBy(p => p.Length);
                if (shared == null) continue;
                RegionState a = _sim.State.Regions[region.Index], b = _sim.State.Regions[n];
                int road = Math.Min(a.Road, b.Road), rail = Math.Min(a.Rail, b.Rail);
                if (road == 0 && rail == 0) continue;
                var other = _theater.Regions[n];
                var line = Way(new(region.Center.X, region.Center.Y), shared[shared.Length / 2], new(other.Center.X, other.Center.Y));
                if (rail == 0)
                {
                    on.DrawPolyline(line, Road with { A = road == 1 ? 0.35f : 0.7f }, (road == 1 ? 1.2f : 2) * grow, true);
                    continue;
                }
                on.DrawPolyline(line, Rail with { A = 0.75f }, 1.6f * grow, true);
                for (int i = 2; i < line.Length - 1; i += 2)
                {
                    var across = (line[i + 1] - line[i - 1]).Normalized().Orthogonal() * 3 * grow;
                    on.DrawLine(line[i] - across, line[i] + across, Rail with { A = 0.75f }, 1.2f * grow, true);
                }
            }
    }

    /// <summary>A gentle curve on screen from one center to the other, bent toward the border's middle.</summary>
    Vector2[] Way(Vector2 from, Vector2 over, Vector2 to)
    {
        Vector2 a = ToScreen(from), b = ToScreen(to), pull = ToScreen(over);
        int steps = Math.Max(8, (int)(a.DistanceTo(b) / 14));
        return Enumerable.Range(0, steps + 1).Select(i =>
        {
            float t = i / (float)steps;
            return a.Lerp(pull, t).Lerp(pull.Lerp(b, t), t);
        }).ToArray();
    }

    /// <summary>The front lines, with both sides' colors marching along them, and the outlines under the mouse and selected.</summary>
    void DrawMoving(Control on)
    {
        float width = 5 * Mathf.Sqrt(_zoom);
        foreach (var (a, b, points) in _borders)
        {
            if (!_fronts || !Front(a, b)) continue;
            var line = ToScreen(points);
            on.DrawPolyline(line, Outline, width + 4, true);
            const float Dash = 14;
            float at = -(float)(_time * 18 % (Dash * 2));
            for (int i = 0; i + 1 < line.Length; i++)
            {
                float length = line[i].DistanceTo(line[i + 1]);
                if (length < 0.01f) continue;
                // Cut this piece where the color changes.
                for (float done = 0; done < length;)
                {
                    float phase = Mathf.PosMod(at + done, Dash * 2), left = Mathf.Max(0.5f, Dash - phase % Dash), next = Mathf.Min(length, done + left);
                    on.DrawLine(line[i].Lerp(line[i + 1], done / length), line[i].Lerp(line[i + 1], next / length),
                        (phase < Dash ? Palette.Player : Palette.Enemy).Lightened(0.15f), width, true);
                    done = next;
                }
                at += length;
            }
        }
        if (Hovered >= 0 && Hovered != Selected) Ring(on, Hovered, new Color(1, 1, 1, 0.4f), 1.5f);
        if (Selected >= 0) Ring(on, Selected, Colors.White, 2.5f);
        DrawTargets(on);
    }

    void Ring(Control on, int region, Color color, float width) =>
        on.DrawPolyline(ToScreen(_outlines[region].Append(_outlines[region][0]).ToArray()), color, width, true);

    /// <summary>Cities, the marks of key, entry and port regions, and names.</summary>
    void DrawMarks(Control on)
    {
        var font = GetThemeDefaultFont();
        float scale = PerCell;
        if (_shown == Overlay.Supply) DrawSupply(on, View); // under the marks and names
        int size = (int)Mathf.Clamp(scale * 0.68f, 12, 22), icon = (int)Mathf.Clamp(scale * 0.8f, 14, 30);
        foreach (var region in _theater.Regions)
        {
            var center = OnScreen(region.Index);
            if (region.Def.Urbanization >= 0.4f) City(on, center, Mathf.Clamp(region.Def.Population / 100f, 2, 7), icon);

            var marks = new List<string>();
            if (region.Def.Key) marks.Add("map_key");
            if (region.Entry >= 0) marks.Add("map_entry");
            if (region.Def.Port > 0) marks.Add("map_port");
            var at = center + new Vector2(-marks.Count * (icon + 3) / 2f, -icon - 11);
            foreach (string mark in marks)
            {
                on.DrawCircle(at + new Vector2(icon, icon) / 2, icon * 0.66f, new Color(0, 0, 0, 0.6f), true, -1, true);
                on.DrawTexture(Ui.Icon(mark, icon), at);
                at.X += icon + 3;
            }

            var width = font.GetStringSize(region.Def.Name, HorizontalAlignment.Left, -1, size).X;
            var name = center + new Vector2(-width / 2, size + 3);
            on.DrawStringOutline(font, name, region.Def.Name, HorizontalAlignment.Left, -1, size, 5, Outline);
            on.DrawString(font, name, region.Def.Name, HorizontalAlignment.Left, -1, size, Colors.White);
        }
        DrawOverlays(on);
    }

    /// <summary>A cluster of blocks beside the middle of an urban region, larger for more people.</summary>
    static void City(Control on, Vector2 center, float blocks, int icon)
    {
        float block = icon * 0.24f;
        Vector2[] places = { new(0, 0), new(1.3f, 0), new(-1.3f, 0.2f), new(0.6f, -1.2f), new(-0.7f, -1.1f), new(2, -1), new(-2.1f, -0.8f) };
        foreach (var place in places.Take((int)blocks))
        {
            var rect = new Rect2(center + place * block * 1.1f - new Vector2(block, block) / 2, new Vector2(block, block));
            on.DrawRect(rect.Grow(1), Outline);
            on.DrawRect(rect, new Color(0.9f, 0.88f, 0.82f));
        }
    }

    // ---- Relief ----

    /// <summary>The ground of the whole theater: each terrain's color blended into its neighbors', shaded as if lit from the northwest.</summary>
    static Image Relief(Theater theater)
    {
        int width = theater.Width * Detail, height = theater.Height * Detail;
        var colors = Ground.Select(g => Color.FromHtml(g.Ground)).ToArray();
        var terrain = theater.Regions.Select(r => Array.IndexOf(Theater.Terrains, r.Def.Terrain)).ToArray();
        var heights = new float[width * height];
        var ground = new Color[width * height];
        Parallel.For(0, height, py =>
        {
            for (int px = 0; px < width; px++)
            {
                float x = px / (float)Detail, y = py / (float)Detail;
                // Pushed about by noise, so that one terrain doesn't end in a straight line.
                float wx = x + (Noise.Fbm(x * 0.7f, y * 0.7f, 11, 3) - 0.5f) * 2.2f - 0.5f, wy = y + (Noise.Fbm(x * 0.7f, y * 0.7f, 23, 3) - 0.5f) * 2.2f - 0.5f;
                int cx = (int)Mathf.Floor(wx), cy = (int)Mathf.Floor(wy);
                float fx = wx - cx, fy = wy - cy, relief = 0, total = 0, r = 0, g = 0, b = 0, forest = 0;
                for (int k = 0; k < 4; k++)
                {
                    int region = theater.At(cx + (k & 1), cy + (k >> 1));
                    if (region < 0) continue;
                    float w = ((k & 1) == 0 ? 1 - fx : fx) * ((k >> 1) == 0 ? 1 - fy : fy) + 0.001f;
                    var c = colors[terrain[region]];
                    r += c.R * w; g += c.G * w; b += c.B * w;
                    relief += Ground[terrain[region]].Relief * w;
                    if (theater.Regions[region].Def.Terrain == "forest") forest += w;
                    total += w;
                }
                int i = px + py * width;
                if (total == 0) { ground[i] = colors[0]; continue; }
                var color = new Color(r / total, g / total, b / total);
                if (forest > 0 && Noise.Fbm(x * 3.5f, y * 3.5f, 31, 2) > 0.55f) color = color.Darkened(0.22f * forest / total);
                ground[i] = color;
                heights[i] = Noise.Fbm(x * 0.45f, y * 0.45f, 5, 4) * relief / total;
            }
        });
        var image = Image.CreateEmpty(width, height, false, Image.Format.Rgb8);
        var bytes = new byte[width * height * 3];
        Parallel.For(0, height, py =>
        {
            for (int px = 0; px < width; px++)
            {
                int i = px + py * width;
                float slope = heights[px < width - 4 ? i + 4 : i] - heights[px >= 4 ? i - 4 : i]
                    + heights[py < height - 4 ? i + 4 * width : i] - heights[py >= 4 ? i - 4 * width : i];
                float shade = Mathf.Clamp(1 - slope * 1.8f, 0.75f, 1.25f) * (0.95f + Noise.Fbm(px * 0.11f, py * 0.11f, 47, 2) * 0.1f);
                bytes[i * 3] = (byte)Mathf.Clamp(ground[i].R * shade * 255, 0, 255);
                bytes[i * 3 + 1] = (byte)Mathf.Clamp(ground[i].G * shade * 255, 0, 255);
                bytes[i * 3 + 2] = (byte)Mathf.Clamp(ground[i].B * shade * 255, 0, 255);
            }
        });
        image.SetData(width, height, false, Image.Format.Rgb8, bytes);
        return image;
    }
}
