using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

// What opens over the battle for a moment: where a good is stored, and the question before a demolition.
public partial class Hud
{
    // ---- Where a good is ----

    PanelContainer _stores = null!;
    Label _storesTotal = null!, _storesMinHead = null!;
    TextureRect _storesIcon = null!;
    ScrollContainer _storesScroll = null!;
    VBoxContainer _storesList = null!;
    readonly List<(int Building, Label Amount, Meter Share, LineEdit Min)> _storeRows = new();
    string _storesKey = "";

    /// <summary>The good whose stores are listed below the top bar, or -1.</summary>
    public int OpenGood { get; private set; } = -1;

    void BuildStores(Control root)
    {
        _stores = new PanelContainer { Name = "Stores", Visible = false };
        _stores.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Back with { A = 0.9f }, 10, 8));
        root.AddChild(_stores);
        var column = Ui.Spaced(new VBoxContainer(), 6);
        column.CustomMinimumSize = new Vector2(360, 0);
        _stores.AddChild(column);
        var head = Ui.Spaced(new HBoxContainer(), 8);
        column.AddChild(head);
        _storesIcon = Ui.Picture("good_steel", 20);
        head.AddChild(_storesIcon);
        _storesTotal = Ui.Text("", 17);
        _storesTotal.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(_storesTotal);
        _storesMinHead = Ui.Text("Keep", 14, Ui.Dim);
        _storesMinHead.TooltipText = "The least each place keeps of this good. Factories and processors leave it alone, so it stays for building and vehicles.";
        _storesMinHead.MouseFilter = Control.MouseFilterEnum.Stop;
        head.AddChild(_storesMinHead);
        _storesScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        column.AddChild(_storesScroll);
        _storesList = Ui.Spaced(new VBoxContainer(), 0);
        _storesList.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _storesScroll.AddChild(_storesList);
    }

    void ToggleStores(int good)
    {
        if (OpenGood == good) { CloseStores(); return; }
        OpenGood = good;
        _storesKey = "";
        _storeRows.Clear();
        _stores.Visible = true;
        UpdateStores();
    }

    public void CloseStores()
    {
        OpenGood = -1;
        _stores.Visible = false;
    }

    /// <summary>A press anywhere else puts the list away, and still does what it would have done.</summary>
    public override void _Input(InputEvent e)
    {
        if (OpenGood < 0 || e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right } press) return;
        if (!_stores.GetGlobalRect().HasPoint(press.Position) && !_stock.Any(s => s.Cell.GetGlobalRect().HasPoint(press.Position))) CloseStores();
        // A press outside the number being typed ends the typing.
        else if (GetViewport().GuiGetFocusOwner() is LineEdit typing && !typing.GetGlobalRect().HasPoint(press.Position)) typing.ReleaseFocus();
    }

    void UpdateStores()
    {
        if (OpenGood < 0) return;
        int good = OpenGood;
        var color = Ui.GoodColor(_sim.Data.Goods[good]);
        // Most first when it opens; after that the rows keep their places, so that none moves from under the mouse.
        var known = _storeRows.Select(r => r.Building).ToList();
        var rows = _sim.State.Buildings.Where(b => b.Owner == Owners.Player && (b.Stock[good] >= 0.5f || BattleSim.Minimum(b, good) > 0))
            .OrderBy(b => known.IndexOf(b.Id) is >= 0 and var at ? at : int.MaxValue).ThenByDescending(b => b.Stock[good]).ToList();
        string key = $"{good}: {string.Join(",", rows.Select(b => b.Id))}";
        if (key != _storesKey)
        {
            _storesKey = key;
            _storeRows.Clear();
            Ui.Clear(_storesList);
            _storesIcon.Texture = Ui.Icon("good_" + _sim.Data.Goods[good].Id, 20);
            _storesIcon.Modulate = color;
            foreach (var b in rows) StoreRow(b, color);
            _storesScroll.Visible = rows.Count > 0;
            _storesScroll.CustomMinimumSize = new Vector2(0, Math.Min(rows.Count, 12) * 30);
        }
        foreach (var (id, amount, share, min) in _storeRows)
        {
            var b = _sim.FindBuilding(id)!;
            amount.Text = $"{b.Stock[good]:0}";
            if (b.Capacity > 0) share.Set(b.Stock[good] / b.Capacity);
            if (!min.HasFocus()) min.Text = $"{BattleSim.Minimum(b, good):0}";
        }
        _storesTotal.Text = _sim.Data.Goods[good].Name + (rows.Count == 0 ? ": none in any building" : $"   {rows.Sum(b => b.Stock[good]):0}");
        _stores.ResetSize();
        var cell = _stock[good].Cell.GetGlobalRect();
        _stores.Position = new Vector2(Mathf.Min(cell.Position.X - 8, _root.Size.X - _stores.Size.X), cell.End.Y + 10);
    }

    void StoreRow(Building b, Color color)
    {
        var center = b.Center;
        var line = Ui.Spaced(new HBoxContainer(), 4);
        _storesList.AddChild(line);
        var go = Ui.Button("", () =>
        {
            _main.Rig.LookAtPoint(new Vector2(center.X, center.Y));
            CloseStores();
        }, "Go there");
        go.Name = $"Store{b.Id}";
        go.ThemeTypeVariation = "Glyph";
        go.CustomMinimumSize = new Vector2(0, 30);
        go.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        line.AddChild(go);
        var row = Ui.Spaced(new HBoxContainer(), 8);
        go.AddChild(row);
        row.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, Control.LayoutPresetMode.Minsize, 5);
        row.AddChild(Ui.Picture(Ui.BuildingIcon(_sim.Def(b), _sim.Data), 20));
        var name = Ui.Text(PlaceName(b.Id), 15);
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        name.ClipText = true;
        row.AddChild(name);
        var share = new Meter(color, 40, 4);
        // Only a base has a capacity to measure against.
        if (_sim.Def(b).Hub == null) share.Modulate = Colors.Transparent;
        row.AddChild(share);
        var amount = Ui.Text("", 15);
        amount.HorizontalAlignment = HorizontalAlignment.Right;
        amount.CustomMinimumSize = new Vector2(36, 0);
        row.AddChild(amount);
        _storeRows.Add((b.Id, amount, share, MinimumControls(line, b)));
    }

    const int AmountStep = 10;

    /// <summary>The "keep at least" figure of one place: minus, a number to type, plus. Nothing is set by default.</summary>
    LineEdit MinimumControls(HBoxContainer line, Building b)
    {
        int good = OpenGood, id = b.Id;
        string what = $"Least {_sim.Data.Goods[good].Name.ToLowerInvariant()} kept here, for building and vehicles; production leaves it alone, and starts again once there is more";
        return AmountControls(line, $"Min{{0}}{id}", what, () => BattleSim.Minimum(b, good), v => _sim.SetMinimum(id, good, v, Owners.Player));
    }

    /// <summary>Minus, a number to type, and plus, named MinDown5, MinEdit5, MinUp5 and so on (the format's {0} is Down, Edit or Up).
    /// Typing takes the keys until Enter or a click elsewhere gives them back to the camera and orders.</summary>
    LineEdit AmountControls(Container line, string names, string tooltip, Func<float> get, Action<float> set)
    {
        var down = Ui.Glyph(string.Format(names, "Down"), "minus", 16, () => set(get() - AmountStep), $"{AmountStep} less");
        var edit = new LineEdit
        {
            Name = string.Format(names, "Edit"), Text = "0", Alignment = HorizontalAlignment.Center, CustomMinimumSize = new Vector2(52, 28), MaxLength = 5,
            SelectAllOnFocus = true, TooltipText = tooltip, FocusMode = Control.FocusModeEnum.Click, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        };
        edit.AddThemeFontSizeOverride("font_size", 15);
        edit.AddThemeStyleboxOverride("normal", Ui.Box(new Color(1, 1, 1, 0.06f), 4, 3));
        edit.AddThemeStyleboxOverride("focus", Ui.Box(Ui.Accent with { A = 0.28f }, 4, 3, Ui.Accent));
        void Commit()
        {
            set(float.TryParse(edit.Text, out float typed) ? typed : 0);
            edit.Text = $"{get():0}";
        }
        edit.FocusExited += Commit;
        edit.GuiInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Enter or Key.KpEnter }) { Commit(); edit.ReleaseFocus(); edit.AcceptEvent(); }
            else if (e is InputEventKey { Pressed: true, Keycode: Key.Escape }) { edit.Text = $"{get():0}"; edit.ReleaseFocus(); edit.AcceptEvent(); }
        };
        var up = Ui.Glyph(string.Format(names, "Up"), "plus", 16, () => set(get() + AmountStep), $"{AmountStep} more");
        line.AddChild(down);
        line.AddChild(edit);
        line.AddChild(up);
        return edit;
    }

    // ---- Demolition ----

    ColorRect _demolishShade = null!;
    VBoxContainer _demolishBody = null!;
    string _demolishKey = "";

    /// <summary>The building the player is being asked about, or 0.</summary>
    public int DemolishAsked { get; private set; }

    void BuildDemolishDialog(Control root)
    {
        _demolishShade = new ColorRect { Color = new Color(0, 0, 0, 0.35f), Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        root.AddChild(_demolishShade);
        _demolishShade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Back with { A = 0.9f }, 20, 16, new Color(1, 1, 1, 0.85f), Side.Left));
        Pin(panel, _demolishShade, 0.5f, 0.5f, 0, 0);
        var column = Ui.Spaced(new VBoxContainer(), 16);
        column.CustomMinimumSize = new Vector2(380, 0);
        panel.AddChild(column);
        _demolishBody = Ui.Spaced(new VBoxContainer(), 12);
        column.AddChild(_demolishBody);
        var buttons = Ui.Spaced(new HBoxContainer(), 10);
        buttons.Alignment = BoxContainer.AlignmentMode.End;
        column.AddChild(buttons);
        var no = Ui.Button("Cancel", CloseDemolish, "Keep it (Esc)");
        no.Name = "DemolishCancel";
        no.CustomMinimumSize = new Vector2(110, 36);
        buttons.AddChild(no);
        var yes = Ui.Button("Demolish", ConfirmDemolish, "Demolish it (Enter)");
        yes.Name = "DemolishConfirm";
        yes.Icon = Ui.Icon("bulldozer", 20);
        yes.CustomMinimumSize = new Vector2(130, 36);
        yes.AddThemeStyleboxOverride("normal", Ui.Box(Ui.Alarm with { A = 0.3f }, 10, 5, Ui.Alarm));
        yes.AddThemeStyleboxOverride("hover", Ui.Box(Ui.Alarm with { A = 0.5f }, 10, 5, Ui.Alarm));
        buttons.AddChild(yes);
    }

    public void AskDemolish(int building)
    {
        DemolishAsked = building;
        _demolishKey = "";
        _demolishShade.Visible = true;
        UpdateDemolish();
    }

    public void CloseDemolish()
    {
        DemolishAsked = 0;
        _demolishShade.Visible = false;
    }

    public void ConfirmDemolish()
    {
        int id = DemolishAsked;
        CloseDemolish();
        _input.Demolish(id);
    }

    /// <summary>The battle goes on behind the question, so what it says comes back is kept current.</summary>
    void UpdateDemolish()
    {
        if (DemolishAsked == 0) return;
        if (_sim.FindBuilding(DemolishAsked) is not { } b) { CloseDemolish(); return; }
        var back = _sim.DemolitionReturns(b);
        int lines = _sim.State.Routes.Count(r => r.From == b.Id || r.To == b.Id);
        string key = $"{b.Complete} {lines} {Amounts(back)} {Amounts(b.Stock)}";
        if (key == _demolishKey) return;
        _demolishKey = key;
        Ui.Clear(_demolishBody);

        var head = Ui.Spaced(new HBoxContainer(), _sim.Def(b).Recipe == null ? 12 : 30);
        _demolishBody.AddChild(head);
        head.AddChild(BuildingPicture(_sim.Def(b), 40));
        head.AddChild(Ui.Text($"Demolish the {PlaceName(b.Id).ToLowerInvariant()}?", 21));

        GoodsList("You get back: " + (b.Complete ? $"{_sim.Data.Rules.DemolishReturn * 100:0}% of its cost" : "its full cost") + (b.Queue.Count > 0 ? ", and everything on order" : ""),
            back, "Nothing: no other base could take it");
        if (b.Stock.Any(v => v >= 0.5f)) GoodsList("Lost with it", b.Stock, "");
        if (lines > 0) _demolishBody.AddChild(Ui.Text(lines == 1 ? "Its supply line is removed too" : $"Its {lines} supply lines are removed too", 15, Ui.Warn));

        static string Amounts(float[] goods) => string.Join(",", goods.Select(v => $"{v:0}"));
    }

    void GoodsList(string title, float[] goods, string none)
    {
        var part = Ui.Spaced(new VBoxContainer(), 4);
        _demolishBody.AddChild(part);
        part.AddChild(Ui.Text(title, 14, Ui.Dim));
        if (!goods.Any(v => v >= 0.5f)) { part.AddChild(Ui.Text(none, 16)); return; }
        var grid = Ui.Spaced(new GridContainer { Columns = 4 }, 10);
        part.AddChild(grid);
        for (int g = 0; g < goods.Length; g++)
        {
            if (goods[g] < 0.5f) continue;
            var one = Ui.Spaced(new HBoxContainer(), 6);
            one.CustomMinimumSize = new Vector2(84, 0);
            one.TooltipText = _sim.Data.Goods[g].Name;
            one.MouseFilter = Control.MouseFilterEnum.Stop;
            one.AddChild(GoodPicture(g, 22));
            one.AddChild(Ui.Text($"{goods[g]:0}", 19));
            grid.AddChild(one);
        }
    }
}
