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

    Dropdown _stores = null!;
    readonly List<(int Building, Label Amount, Meter Share, LineEdit Min)> _storeRows = new();
    string _storesKey = "";

    /// <summary>The good whose stores are listed below the top bar, or -1.</summary>
    public int OpenGood { get; private set; } = -1;

    void BuildStores(Control root)
    {
        _stores = new Dropdown(root, "Stores");
        _stores.Head.Text = "Keep";
        _stores.Head.TooltipText = "The least each place keeps of this good. Factories and processors leave it alone, so it stays for building and vehicles.";
    }

    void ToggleStores(int good)
    {
        if (OpenGood == good) { CloseStores(); return; }
        CloseList();
        OpenGood = good;
        _storesKey = "";
        _storeRows.Clear();
        _stores.Show();
        UpdateStores();
    }

    public void CloseStores()
    {
        OpenGood = -1;
        _stores.Close();
    }

    /// <summary>A press anywhere else puts the list away, and still does what it would have done.</summary>
    public override void _Input(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right } press) return;
        ListPressed(press.Position);
        if (OpenGood < 0) return;
        if (!_stores.Contains(press.Position) && !_stock.Any(s => s.Cell.GetGlobalRect().HasPoint(press.Position))) CloseStores();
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
            Ui.Clear(_stores.Rows);
            _stores.Icon.Texture = Ui.Icon("good_" + _sim.Data.Goods[good].Id, 20);
            _stores.Icon.Modulate = color;
            foreach (var b in rows) StoreRow(b, color);
            _stores.SetCount(rows.Count);
        }
        foreach (var (id, amount, share, min) in _storeRows)
        {
            var b = _sim.FindBuilding(id)!;
            amount.Text = $"{StockMath.Shown(b.Stock[good]):0}";
            if (b.Capacity > 0) share.Set(b.Stock[good] / b.Capacity);
            if (!min.HasFocus()) min.Text = $"{BattleSim.Minimum(b, good):0}";
        }
        _stores.Title.Text = _sim.Data.Goods[good].Name + (rows.Count == 0 ? ": none in any building" : $"   {StockMath.Shown(rows.Sum(b => b.Stock[good])):0}");
        _stores.PlaceUnder(_stock[good].Cell);
    }

    void StoreRow(Building b, Color color)
    {
        var center = b.Center;
        var line = Ui.Spaced(new HBoxContainer(), 4);
        _stores.Rows.AddChild(line);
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

    LineEdit AmountControls(Container line, string names, string tooltip, Func<float> get, Action<float> set) =>
        Widgets.AmountControls(line, names, tooltip, get, set, AmountStep);

    // ---- Demolition ----

    Question _demolish = null!;
    string _demolishKey = "";

    /// <summary>The building the player is being asked about, or 0.</summary>
    public int DemolishAsked { get; private set; }

    void BuildDemolishDialog(Control root) => _demolish = new Question(root, "Demolish", () => DemolishAsked = 0);

    public void AskDemolish(int building)
    {
        DemolishAsked = building;
        _demolishKey = "";
        _demolish.Ask("Demolish", "bulldozer", () =>
        {
            DemolishAsked = 0;
            _input.Demolish(building);
        });
        UpdateDemolish();
    }

    public void CloseDemolish()
    {
        DemolishAsked = 0;
        _demolish.Close();
    }

    public void ConfirmDemolish() => _demolish.Accept();

    /// <summary>The battle goes on behind the question, so what it says comes back is kept current.</summary>
    void UpdateDemolish()
    {
        if (DemolishAsked == 0) return;
        if (_sim.FindBuilding(DemolishAsked) is not { } b) { CloseDemolish(); return; }
        var back = _sim.DemolitionReturns(b);
        // A mine's line that was sent here goes elsewhere instead, if there is another base.
        bool another = _sim.Hubs.Any(h => h != b && h.Owner == Owners.Player && h.Complete && h.EntryPoint == null);
        int lines = _sim.State.Routes.Count(r => r.From == b.Id || r.To == b.Id && !(r.Chosen && another && _sim.FindBuilding(r.From) is { } from && _sim.IsRemote(from)));
        string key = $"{b.Complete} {lines} {Amounts(back)} {Amounts(b.Stock)}";
        if (key == _demolishKey) return;
        _demolishKey = key;
        Ui.Clear(_demolish.Body);

        var head = Ui.Spaced(new HBoxContainer(), _sim.Def(b).Recipe == null ? 12 : 30);
        _demolish.Body.AddChild(head);
        head.AddChild(BuildingPicture(_sim.Def(b), 40));
        head.AddChild(Ui.Text($"Demolish the {PlaceName(b.Id).ToLowerInvariant()}?", 21));

        GoodsList("You get back: " + (b.Complete ? $"{_sim.Data.Rules.DemolishReturn * 100:0}% of its cost" : "its full cost") + (b.Queue.Count > 0 ? ", and everything on order" : ""),
            back, "Nothing: no other base could take it");
        if (b.Stock.Any(v => v >= 0.5f)) GoodsList("Lost with it", b.Stock, "");
        if (lines > 0) _demolish.Body.AddChild(Ui.Text(lines == 1 ? "Its supply line is removed too" : $"Its {lines} supply lines are removed too", 15, Ui.Warn));

        static string Amounts(float[] goods) => string.Join(",", goods.Select(v => $"{v:0}"));
    }

    void GoodsList(string title, float[] goods, string none)
    {
        var part = Ui.Spaced(new VBoxContainer(), 4);
        _demolish.Body.AddChild(part);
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
