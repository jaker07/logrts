using System;
using System.Collections.Generic;
using Godot;
using LogRts.Sim;
using FileAccess = Godot.FileAccess;

namespace LogRts.Game;

/// <summary>The look of the interface: colors, icons and the few controls it is built from (style guide section 13).</summary>
public static class Ui
{
    public static readonly Color Accent = Color.FromHtml("#FF9A1F"), Dim = new(1, 1, 1, 0.6f), Faint = new(1, 1, 1, 0.3f),
        Warn = new(1, 0.83f, 0.4f), Alarm = new(1, 0.42f, 0.35f), Health = Color.FromHtml("#86D65B"), Back = new(0.05f, 0.055f, 0.045f, 0.68f);

    // ---- Icons ----

    static readonly Dictionary<(string, int), Texture2D> Icons = new();

    /// <summary>A white icon from assets/ui, drawn at exactly the height asked for so that it stays sharp.</summary>
    public static Texture2D Icon(string id, int height)
    {
        if (Icons.TryGetValue((id, height), out var known)) return known;
        string svg = FileAccess.GetFileAsString($"res://assets/ui/{id}.svg");
        var image = new Image();
        // Vehicles are drawn on a wider, lower sheet than everything else.
        if (svg == "" || image.LoadSvgFromString(svg, height / (id.StartsWith("unit_") ? 48f : 64f)) != Error.Ok)
        {
            GD.PushError($"No interface icon '{id}'");
            image = Image.CreateEmpty(height, height, false, Image.Format.Rgba8);
        }
        return Icons[(id, height)] = ImageTexture.CreateFromImage(image);
    }

    public static string UnitIcon(UnitDef def) => Known($"unit_{def.Id}") ?? Known($"unit_{def.VariantOf}") ?? "unit_cargo_truck";
    public static string BuildingIcon(BuildingDef def, GameData data) => Known($"bld_{def.Id}") ?? (def.Recipe != null && data.Recipe(def.Recipe).Deposit != null ? "bld_mine" : "bld_factory");
    static string? Known(string id) => FileAccess.FileExists($"res://assets/ui/{id}.svg") ? id : null;

    /// <summary>A good's own color, light enough to read on a dark panel.</summary>
    public static Color GoodColor(GoodDef good)
    {
        var c = Color.FromHtml(good.Color);
        while (c.Luminance < 0.42f) c = c.Lightened(0.12f);
        return c;
    }

    public static TextureRect Picture(string id, int height, Color? color = null) => new()
    {
        Texture = Icon(id, height), Modulate = color ?? Colors.White, StretchMode = TextureRect.StretchModeEnum.KeepCentered,
        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    // ---- Theme ----

    public static StyleBoxFlat Box(Color color, float x, float y, Color? line = null, Side side = Side.Bottom, int width = 2)
    {
        var s = new StyleBoxFlat { BgColor = color, BorderColor = line ?? Colors.Transparent, ContentMarginLeft = x, ContentMarginRight = x, ContentMarginTop = y, ContentMarginBottom = y };
        if (line != null) s.SetBorderWidth(side, width);
        return s;
    }

    /// <summary>The one font. Ships with Windows, the only system the game runs on. Text in the world (Label3D) takes no theme, so it asks for this.</summary>
    public static readonly Font Font = new SystemFont { FontNames = new[] { "Bahnschrift", "Segoe UI" }, FontStretch = 87 };

    public static Theme MakeTheme()
    {
        var t = new Theme { DefaultFontSize = 16, DefaultFont = Font };
        t.SetStylebox("panel", "PanelContainer", Box(Back, 14, 8));
        t.SetStylebox("normal", "Button", Box(new Color(1, 1, 1, 0.06f), 8, 5));
        t.SetStylebox("hover", "Button", Box(new Color(1, 1, 1, 0.16f), 8, 5));
        t.SetStylebox("pressed", "Button", Box(Accent with { A = 0.28f }, 8, 5, Accent));
        t.SetStylebox("hover_pressed", "Button", Box(Accent with { A = 0.4f }, 8, 5, Accent));
        t.SetStylebox("disabled", "Button", Box(new Color(1, 1, 1, 0.03f), 8, 5));
        t.SetStylebox("focus", "Button", new StyleBoxEmpty());
        t.SetColor("icon_disabled_color", "Button", Faint);
        t.SetColor("font_disabled_color", "Button", Faint);
        // Icons stand on the panel by themselves until the mouse is over them.
        t.SetTypeVariation("Glyph", "Button");
        t.SetStylebox("normal", "Glyph", Box(Colors.Transparent, 5, 4));
        t.SetStylebox("disabled", "Glyph", Box(Colors.Transparent, 5, 4));
        t.SetStylebox("hover", "Glyph", Box(new Color(1, 1, 1, 0.14f), 5, 4));
        t.SetStylebox("pressed", "Glyph", Box(Accent with { A = 0.28f }, 5, 4, Accent));
        t.SetStylebox("hover_pressed", "Glyph", Box(Accent with { A = 0.4f }, 5, 4, Accent));
        t.SetStylebox("panel", "TooltipPanel", Box(Back with { A = 0.94f }, 10, 7, Accent, Side.Left));
        t.SetFontSize("font_size", "TooltipLabel", 15);
        t.SetStylebox("panel", "PopupMenu", Box(Back with { A = 0.94f }, 8, 6));
        t.SetStylebox("hover", "PopupMenu", Box(Accent with { A = 0.35f }, 4, 2));
        return t;
    }

    // ---- Controls ----

    public static Button Button(string text, Action pressed, string tooltip = "", bool toggle = false)
    {
        // Never keep keyboard focus: the keys belong to the camera and shortcuts.
        var b = new Button { Text = text, TooltipText = tooltip, ToggleMode = toggle, FocusMode = Control.FocusModeEnum.None };
        b.Pressed += () => AudioDirector.Current?.Play("ui_click");
        b.Pressed += pressed;
        return b;
    }

    /// <summary>A bare icon to press. The key that does the same is shown small in its corner.</summary>
    public static Button Glyph(string name, string icon, int size, Action pressed, string tooltip, bool toggle = false, string key = "")
    {
        var b = Button("", pressed, tooltip, toggle);
        b.Name = name;
        b.ThemeTypeVariation = "Glyph";
        b.Icon = Icon(icon, size);
        b.IconAlignment = HorizontalAlignment.Center;
        b.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        if (key == "") return b;
        b.CustomMinimumSize = new Vector2(size + 24, 0); // room for the key beside the icon
        var hint = Text(key, 11, Dim);
        b.AddChild(hint);
        hint.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        hint.GrowHorizontal = Control.GrowDirection.Begin;
        hint.OffsetRight = -2;
        return b;
    }

    /// <summary>A place marked by four corners, for one vehicle, company or building to choose. Its content goes in the column.</summary>
    public static (Button Button, VBoxContainer Column) Slot(string name, Vector2 size, Action pressed, string tooltip = "", bool toggle = false)
    {
        var b = Button("", pressed, tooltip, toggle);
        b.Name = name;
        b.CustomMinimumSize = size;
        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" }) b.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
        b.Draw += () =>
        {
            bool over = b.IsHovered() && !b.Disabled;
            b.DrawRect(new Rect2(Vector2.Zero, b.Size), b.ButtonPressed ? Accent with { A = 0.26f } : over ? new Color(1, 1, 1, 0.14f) : new Color(0, 0, 0, 0.22f));
            Corners(b, b.ButtonPressed ? Accent : b.Disabled ? new Color(1, 1, 1, 0.22f) : over ? Colors.White : Dim);
        };
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        column.AddThemeConstantOverride("separation", 2);
        b.AddChild(column);
        column.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, Control.LayoutPresetMode.Minsize, 5);
        return (b, column);
    }

    public static void Corners(Control on, Color color, float length = 9)
    {
        var s = on.Size - Vector2.One;
        foreach (var (at, x, y) in new[] { (new Vector2(1, 1), 1, 1), (new Vector2(s.X, 1), -1, 1), (new Vector2(1, s.Y), 1, -1), (s, -1, -1) })
            on.DrawPolyline(new[] { at + new Vector2(x * length, 0), at, at + new Vector2(0, y * length) }, color, 2);
    }

    public static Label Text(string text, int size = 16, Color? color = null)
    {
        var l = new Label { Text = text, Modulate = color ?? Colors.White, MouseFilter = Control.MouseFilterEnum.Ignore };
        l.AddThemeFontSizeOverride("font_size", size);
        return l;
    }

    public static T Spaced<T>(T box, int separation) where T : Container
    {
        if (box is GridContainer or FlowContainer)
            foreach (string axis in new[] { "h_separation", "v_separation" }) box.AddThemeConstantOverride(axis, separation);
        else box.AddThemeConstantOverride("separation", separation);
        box.MouseFilter = Control.MouseFilterEnum.Ignore;
        return box;
    }

    /// <summary>The thin upright rule between the parts of a panel.</summary>
    public static ColorRect Rule() => new() { Color = new Color(1, 1, 1, 0.22f), CustomMinimumSize = new Vector2(1, 0), MouseFilter = Control.MouseFilterEnum.Ignore };

    public static void Clear(Node box)
    {
        foreach (var c in box.GetChildren()) { box.RemoveChild(c); c.QueueFree(); }
    }
}

/// <summary>A thin bar showing a share from 0 to 1.</summary>
public partial class Meter : Control
{
    float _share;
    Color _color;

    public Meter() { }

    public Meter(Color color, float width = 0, float height = 4)
    {
        _color = color;
        CustomMinimumSize = new Vector2(width, height);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void Set(float share, Color? color = null)
    {
        share = Mathf.Clamp(share, 0, 1);
        if (Mathf.Abs(share - _share) < 0.002f && (color == null || color == _color)) return;
        _share = share;
        _color = color ?? _color;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), _color with { A = 0.25f });
        DrawRect(new Rect2(0, 0, Size.X * _share, Size.Y), _color);
    }
}
