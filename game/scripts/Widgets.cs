using System;
using System.Collections.Generic;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>
/// The parts of the interface that battles and the campaign both build from (UI_GUIDE.md, section 7). Each takes what it
/// needs as arguments and knows nothing of either layer.
/// </summary>
public static class Widgets
{
    /// <summary>Anchors a panel to a point of the screen (0..1 each way) and lets it grow inward from there.</summary>
    public static void Pin(Control c, Control parent, float x, float y, float marginX, float marginY)
    {
        static Control.GrowDirection Grow(float a) => a == 0 ? Control.GrowDirection.End : a == 1 ? Control.GrowDirection.Begin : Control.GrowDirection.Both;
        static float Offset(float a, float m) => a == 0 ? m : a == 1 ? -m : 0;
        parent.AddChild(c);
        c.AnchorLeft = c.AnchorRight = x;
        c.AnchorTop = c.AnchorBottom = y;
        c.OffsetLeft = c.OffsetRight = Offset(x, marginX);
        c.OffsetTop = c.OffsetBottom = Offset(y, marginY);
        c.GrowHorizontal = Grow(x);
        c.GrowVertical = Grow(y);
        if (!_watchingTooltips && parent.IsInsideTree())
        {
            parent.GetTree().NodeAdded += TooltipAppears;
            _watchingTooltips = true;
        }
    }

    static bool _watchingTooltips;

    // The engine puts a tooltip beside the mouse, where in a bar it lies over the next things to choose.
    static void TooltipAppears(Node node)
    {
        if (node is PopupPanel tooltip && tooltip.ThemeTypeVariation == "TooltipPanel")
            Callable.From(() => LiftAbovePanel(tooltip)).CallDeferred(); // once the engine has placed it
    }

    /// <summary>A tooltip for something in a panel at the foot of the screen goes above that whole panel.</summary>
    static void LiftAbovePanel(PopupPanel tooltip)
    {
        if (!GodotObject.IsInstanceValid(tooltip) || !tooltip.IsInsideTree()) return;
        PanelContainer? panel = null;
        for (Node? at = tooltip.GetTree().Root.GuiGetHoveredControl(); at != null; at = at.GetParent())
            if (at is PanelContainer { AnchorTop: 1, AnchorBottom: 1 } foot) panel = foot;
        if (panel == null) return;
        float top = tooltip.IsEmbedded() ? panel.GetGlobalRect().Position.Y : panel.GetScreenPosition().Y;
        tooltip.Position = new Vector2I(tooltip.Position.X, (int)top - tooltip.Size.Y - 4);
    }

    /// <summary>Warning levels: white, yellow, red.</summary>
    public static Color LevelColor(int level) => level == 2 ? Ui.Alarm : level == 1 ? Ui.Warn : Colors.White;

    public static TextureRect GoodPicture(GoodDef good, int size) => Ui.Picture("good_" + good.Id, size, Ui.GoodColor(good));

    /// <summary>One icon, bar and figure; hidden while there is nothing to read. Level 1 is a warning, 2 an alarm.</summary>
    public static Action StatRow(Container into, string icon, Color color, Func<(float Share, string Text, int Level)?> read, float width = 140)
    {
        var row = Ui.Spaced(new HBoxContainer(), 8);
        into.AddChild(row);
        row.AddChild(Ui.Picture(icon, 16, color));
        var meter = new Meter(color, width, 7);
        row.AddChild(meter);
        var text = Ui.Text("", 15);
        row.AddChild(text);
        return () =>
        {
            var now = read();
            row.Visible = now != null;
            if (now is not { } value) return;
            meter.Set(value.Share);
            text.Text = value.Text;
            text.Modulate = LevelColor(value.Level);
        };
    }

    /// <summary>What something costs, as icons and amounts. Amounts that can't be paid turn red.</summary>
    public static Action CostRow(Container into, IReadOnlyList<GoodDef> goods, float[] cost, Func<int, bool> lacking, int size = 13)
    {
        var row = Ui.Spaced(new HBoxContainer(), 2);
        row.Alignment = BoxContainer.AlignmentMode.Center;
        into.AddChild(row);
        var amounts = new List<(int Good, Label Label)>();
        for (int g = 0; g < cost.Length; g++)
        {
            if (cost[g] <= 0) continue;
            row.AddChild(GoodPicture(goods[g], size));
            var l = Ui.Text($"{cost[g]:0.#} ", size);
            row.AddChild(l);
            amounts.Add((g, l));
        }
        return () => { foreach (var (g, l) in amounts) l.Modulate = lacking(g) ? Ui.Alarm : Colors.White; };
    }

    /// <summary>A small label in a top corner of a slot.</summary>
    public static Label Corner(Control slot, string text, int size = 14, bool left = false)
    {
        var l = Ui.Text(text, size);
        slot.AddChild(l);
        l.AnchorLeft = l.AnchorRight = left ? 0 : 1;
        l.GrowHorizontal = left ? Control.GrowDirection.End : Control.GrowDirection.Begin;
        l.OffsetLeft = l.OffsetRight = left ? 8 : -8;
        l.OffsetTop = 4;
        return l;
    }

    /// <summary>
    /// Minus, a number to type, and plus, named MinDown5, MinEdit5, MinUp5 and so on (the format's {0} is Down, Edit or Up).
    /// Typing takes the keys until Enter or a click elsewhere gives them back.
    /// </summary>
    public static LineEdit AmountControls(Container line, string names, string tooltip, Func<float> get, Action<float> set, float step = 10, int digits = 5)
    {
        var down = Ui.Glyph(string.Format(names, "Down"), "minus", 16, () => set(get() - step), $"{step:0} less");
        var edit = new LineEdit
        {
            Name = string.Format(names, "Edit"), Text = $"{get():0}", Alignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(digits > 5 ? 62 : 52, 28), MaxLength = digits,
            SelectAllOnFocus = true, TooltipText = tooltip, FocusMode = Control.FocusModeEnum.Click, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        };
        edit.AddThemeFontSizeOverride("font_size", 15);
        edit.AddThemeStyleboxOverride("normal", Ui.Box(new Color(1, 1, 1, 0.06f), 4, 3));
        edit.AddThemeStyleboxOverride("focus", Ui.Box(Ui.Accent with { A = 0.28f }, 4, 3, Ui.Accent));
        void Commit()
        {
            set(float.TryParse(edit.Text, out float typed) ? typed : 0);
            if (GodotObject.IsInstanceValid(edit)) edit.Text = $"{get():0}";
        }
        edit.FocusExited += () => { if (edit.IsInsideTree()) Commit(); }; // not while the panel is being rebuilt
        edit.GuiInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Enter or Key.KpEnter }) { edit.AcceptEvent(); edit.ReleaseFocus(); }
            else if (e is InputEventKey { Pressed: true, Keycode: Key.Escape }) { edit.Text = $"{get():0}"; edit.ReleaseFocus(); edit.AcceptEvent(); }
        };
        var up = Ui.Glyph(string.Format(names, "Up"), "plus", 16, () => set(get() + step), $"{step:0} more");
        line.AddChild(down);
        line.AddChild(edit);
        line.AddChild(up);
        return edit;
    }

    /// <summary>A dimmed world with a panel in the middle, marked by the white line along its left edge.</summary>
    public static (ColorRect Shade, VBoxContainer Column) Window(Control root, string name, float width)
    {
        var shade = new ColorRect { Name = name, Color = new Color(0, 0, 0, 0.35f), Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        root.AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Back with { A = 0.93f }, 20, 16, new Color(1, 1, 1, 0.85f), Side.Left));
        Pin(panel, shade, 0.5f, 0.5f, 0, 0);
        var column = Ui.Spaced(new VBoxContainer(), 14);
        column.CustomMinimumSize = new Vector2(width, 0);
        panel.AddChild(column);
        return (shade, column);
    }
}

/// <summary>Content that is rebuilt only when what it shows changes shape; numbers update in place.</summary>
public sealed class Pane
{
    public HBoxContainer Box = null!;
    public string Key = "";
    Action? _update;

    public void Show(string key, Func<Container, Action> build)
    {
        if (key != Key)
        {
            Key = key;
            Ui.Clear(Box);
            _update = build(Box);
        }
        _update?.Invoke();
    }
}

/// <summary>
/// A question before something that can't be taken back (UI_GUIDE.md, section 9): a body that the asker fills, then Cancel
/// and the action by its name, in red with its icon. Enter accepts, Esc cancels; the owner of the keys calls for that.
/// </summary>
public sealed class Question
{
    readonly ColorRect _shade;
    readonly Button _yes;
    Action? _accept;
    /// <summary>What the question says, filled by the asker.</summary>
    public VBoxContainer Body { get; }
    public bool Open => _shade.Visible;

    /// <param name="closed">Called when the question goes away, answered or not.</param>
    public Question(Control root, string name, Action? closed = null)
    {
        var (shade, column) = Widgets.Window(root, name + "Question", 380);
        _shade = shade;
        Body = Ui.Spaced(new VBoxContainer(), 12);
        column.AddChild(Body);
        var buttons = Ui.Spaced(new HBoxContainer(), 10);
        buttons.Alignment = BoxContainer.AlignmentMode.End;
        column.AddChild(buttons);
        var no = Ui.Button("Cancel", () => { Close(); closed?.Invoke(); }, "Don't (Esc)");
        no.Name = name + "Cancel";
        no.CustomMinimumSize = new Vector2(110, 36);
        buttons.AddChild(no);
        _yes = Ui.Button("", Accept, "");
        _yes.Name = name + "Confirm";
        _yes.CustomMinimumSize = new Vector2(130, 36);
        _yes.AddThemeStyleboxOverride("normal", Ui.Box(Ui.Alarm with { A = 0.3f }, 10, 5, Ui.Alarm));
        _yes.AddThemeStyleboxOverride("hover", Ui.Box(Ui.Alarm with { A = 0.5f }, 10, 5, Ui.Alarm));
        buttons.AddChild(_yes);
    }

    public void Ask(string action, string icon, Action accept)
    {
        _accept = accept;
        _yes.Text = action;
        _yes.Icon = Ui.Icon(icon, 20);
        _yes.TooltipText = action + " (Enter)";
        _shade.Visible = true;
        _shade.MoveToFront();
    }

    public void Accept()
    {
        if (!Open) return;
        var accept = _accept;
        Close();
        accept?.Invoke();
    }

    public void Close()
    {
        _shade.Visible = false;
        _accept = null;
    }
}

/// <summary>
/// A list that opens under what was clicked (UI_GUIDE.md, section 7): a heading, and rows that keep their places while it
/// is open. A press anywhere else puts it away.
/// </summary>
public sealed class Dropdown
{
    const float RowHeight = 30;
    readonly Control _root;
    readonly PanelContainer _panel;
    readonly ScrollContainer _scroll;
    readonly VBoxContainer _column;

    public TextureRect Icon { get; }
    public Label Title { get; }
    /// <summary>The heading over a column of figures on the right, if there is one.</summary>
    public Label Head { get; }
    public VBoxContainer Rows { get; }
    public bool Open => _panel.Visible;

    public Dropdown(Control root, string name, float width = 360)
    {
        _root = root;
        _panel = new PanelContainer { Name = name, Visible = false };
        _panel.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Back with { A = 0.9f }, 10, 8));
        root.AddChild(_panel);
        var column = _column = Ui.Spaced(new VBoxContainer(), 6);
        column.CustomMinimumSize = new Vector2(width, 0);
        _panel.AddChild(column);
        var head = Ui.Spaced(new HBoxContainer(), 8);
        column.AddChild(head);
        Icon = Ui.Picture("good_steel", 20);
        head.AddChild(Icon);
        Title = Ui.Text("", 17);
        Title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(Title);
        Head = Ui.Text("", 14, Ui.Dim);
        Head.MouseFilter = Control.MouseFilterEnum.Stop;
        head.AddChild(Head);
        _scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        column.AddChild(_scroll);
        Rows = Ui.Spaced(new VBoxContainer(), 0);
        Rows.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _scroll.AddChild(Rows);
    }

    public void Show()
    {
        _panel.Visible = true;
        _panel.MoveToFront();
    }

    public void Close() => _panel.Visible = false;

    /// <summary>Sizes the list to its rows, at most twelve before it scrolls.</summary>
    public void SetCount(int count)
    {
        _scroll.Visible = count > 0;
        _scroll.CustomMinimumSize = new Vector2(0, Math.Min(count, 12) * RowHeight);
    }

    /// <summary>How solid the back is: more of it where the list lies over other text.</summary>
    public void SetShade(float alpha) => _panel.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Back with { A = alpha }, 10, 8));

    public void SetWidth(float width) => _column.CustomMinimumSize = new Vector2(width, 0);

    /// <summary>Sizes the list to what is in it, whatever that is, up to a height before it scrolls.</summary>
    public void Fit(float most)
    {
        _scroll.Visible = true;
        _scroll.CustomMinimumSize = new Vector2(0, Math.Min(Rows.GetCombinedMinimumSize().Y, most));
    }

    /// <summary>Puts the list under a control, kept inside the screen.</summary>
    public void PlaceUnder(Control anchor)
    {
        _panel.ResetSize();
        var at = anchor.GetGlobalRect();
        _panel.Position = new Vector2(Mathf.Clamp(at.Position.X - 8, 0, Mathf.Max(0, _root.Size.X - _panel.Size.X)), at.End.Y + 10);
    }

    /// <summary>Puts the list above a control at the bottom of the screen, or below the point if there is no room above.</summary>
    public void PlaceOver(Rect2 anchor)
    {
        _panel.ResetSize();
        float above = anchor.Position.Y - 10 - _panel.Size.Y;
        _panel.Position = new Vector2(Mathf.Clamp(anchor.Position.X - 8, 0, _root.Size.X - _panel.Size.X), above >= 0 ? above : anchor.End.Y + 10);
    }

    public bool Contains(Vector2 point) => _panel.GetGlobalRect().HasPoint(point);
}
