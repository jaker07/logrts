using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

// The panel at the bottom left: what the selected building holds, needs and makes, and what stops it. A base shows every good
// and which of its factories stand still; a factory its inputs and outputs, with what the base has of each.
public partial class Hud
{
    const float StockWidth = 340;
    /// <summary>So many stopped factories have a row; the rest are a count.</summary>
    const int StoppedRows = 5;

    PanelContainer _stockPanel = null!;
    readonly Pane _stockPane = new();

    void BuildStockPanel(Control root)
    {
        _stockPanel = new PanelContainer { Name = "StockPanel", CustomMinimumSize = new Vector2(StockWidth, 0), Visible = false };
        _stockPanel.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Back, 12, 9, new Color(1, 1, 1, 0.85f), Side.Left));
        Pin(_stockPanel, root, 0, 1, Margin, Margin);
        _stockPane.Box = Ui.Spaced(new HBoxContainer(), 0);
        _stockPanel.AddChild(_stockPane.Box);
    }

    void UpdateStockPanel()
    {
        var b = _input.SelectedBuilding;
        bool shown = _mode == HudMode.Build && b is { Owner: Owners.Player, Complete: true } && (IsBase(b) || _sim.InputsOf(b).Count + _sim.OutputsOf(b).Count > 0 || _sim.Def(b).Produces.Count > 0);
        _stockPanel.Visible = shown;
        if (!shown) { _stockPane.Key = ""; return; }
        if (IsBase(b!))
        {
            var stopped = Stopped(b!);
            _stockPane.Show($"base {b!.Id} {string.Join(",", stopped.Select(s => s.Id))}", into => ShowBaseStock(into, b, stopped));
        }
        else _stockPane.Show($"factory {b!.Id} {b.Level} {b.Hub?.Id}", into => ShowFactoryStock(into, b));
        _stockPanel.Size = Vector2.Zero; // as small as its rows allow
    }

    bool IsBase(Building b) => _sim.Def(b).Hub != null;

    /// <summary>A base's buildings that stand still for want of something.</summary>
    List<Building> Stopped(Building hub) => _sim.State.Buildings.Where(b => b != hub && b.Hub == hub && b.Complete && !b.Paused
        && (_sim.LacksOf(b).Count > 0 || b.Status is BuildingStatus.NoPower or BuildingStatus.OutputFull or BuildingStatus.DepositEmpty)).OrderBy(b => b.Id).ToList();

    /// <summary>What stops a building, in a few words, or null: "no copper", "no power".</summary>
    string? StoppedBy(Building b) => BuildingsView.Trouble(_sim, b);

    VBoxContainer StockColumn(Container into)
    {
        var column = Ui.Spaced(new VBoxContainer(), 5);
        column.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        into.AddChild(column);
        return column;
    }

    static Label Cell(Container row, float width, int size = 14, Color? color = null)
    {
        var l = Ui.Text("", size, color);
        l.CustomMinimumSize = new Vector2(width, 0);
        l.HorizontalAlignment = HorizontalAlignment.Right;
        l.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(l);
        return l;
    }

    static void Heading(Container into, string left, string right = "")
    {
        var row = Ui.Spaced(new HBoxContainer(), 6);
        into.AddChild(row);
        var l = Ui.Text(left, 13, Ui.Dim);
        l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(l);
        if (right != "") row.AddChild(Ui.Text(right, 13, Ui.Dim));
    }

    Label GoodName(Container row, int good)
    {
        row.AddChild(GoodPicture(good, 20));
        var name = Ui.Text(_sim.Data.Goods[good].Name, 15);
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        name.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(name);
        return name;
    }

    // ---- A base ----

    Action ShowBaseStock(Container into, Building hub, List<Building> stopped)
    {
        var updates = new List<Action>();
        var column = StockColumn(into);
        // What stands still comes first, above the goods: the panel grows upward, so the goods keep their places.
        if (stopped.Count > 0)
        {
            Heading(column, stopped.Count == 1 ? "1 building has stopped" : $"{stopped.Count} buildings have stopped");
            foreach (var b in stopped.Take(StoppedRows))
            {
                int id = b.Id;
                var go = Ui.Button("", () => { _input.Select(id); _nextUpdate = 0; }, "Click to select it");
                go.Name = $"Stopped{id}";
                go.ThemeTypeVariation = "Glyph";
                go.CustomMinimumSize = new Vector2(0, 28);
                column.AddChild(go);
                var row = Ui.Spaced(new HBoxContainer(), 8);
                go.AddChild(row);
                row.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, Control.LayoutPresetMode.Minsize, 4);
                row.AddChild(Ui.Picture(Ui.BuildingIcon(_sim.Def(b), _sim.Data), 20));
                var name = Ui.Text(PlaceName(id), 15);
                name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                name.ClipText = true;
                row.AddChild(name);
                var why = Ui.Text("", 15, Ui.Alarm);
                why.Name = $"StoppedBy{id}";
                row.AddChild(why);
                updates.Add(() =>
                {
                    why.Text = StoppedBy(b) is { } trouble ? Capital(trouble) : "";
                    why.Modulate = b.Status == BuildingStatus.OutputFull ? Ui.Warn : Ui.Alarm;
                });
            }
            if (stopped.Count > StoppedRows) column.AddChild(Ui.Text($"and {stopped.Count - StoppedRows} more", 13, Ui.Dim));
        }
        var room = Ui.Text("", 13, Ui.Dim);
        var title = Ui.Spaced(new HBoxContainer(), 6);
        column.AddChild(title);
        var stock = Ui.Text("Stock", 19);
        stock.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        title.AddChild(stock);
        room.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        title.AddChild(room);
        bool works = hub.EntryPoint == null;
        updates.Add(() => room.Text = $"room for {hub.Capacity:0} of each{(works ? "    a minute" : "")}");
        for (int g = 0; g < _sim.Data.Goods.Count; g++)
        {
            int good = g;
            var row = Ui.Spaced(new HBoxContainer(), 8);
            row.MouseFilter = Control.MouseFilterEnum.Stop;
            column.AddChild(row);
            GoodName(row, good);
            var share = new Meter(Ui.GoodColor(_sim.Data.Goods[good]), 56, 5);
            row.AddChild(share);
            var held = Cell(row, 46, 18);
            held.Name = $"Stock_{_sim.Data.Goods[good].Id}";
            var flow = works ? Cell(row, 44) : null;
            updates.Add(() =>
            {
                float have = hub.Stock[good];
                var (made, used) = works ? _sim.FlowOf(hub, good) : (0, 0);
                var lacking = _sim.State.Buildings.Where(b => b.Hub == hub && b != hub && _sim.LacksOf(b).Contains(good)).ToList();
                bool full = have >= hub.Capacity - 0.5f;
                held.Text = $"{StockMath.Shown(have):0}";
                held.Modulate = lacking.Count > 0 ? Ui.Alarm : full ? Ui.Warn : Colors.White;
                share.Set(hub.Capacity > 0 ? have / hub.Capacity : 0);
                float net = MathF.Round(made - used);
                if (flow != null)
                {
                    flow.Text = made < 0.5f && used < 0.5f ? "" : net > 0 ? $"+{net:0}" : net < 0 ? $"−{-net:0}" : "0";
                    flow.Modulate = net < 0 ? Ui.Warn : Ui.Dim;
                }
                row.Modulate = have < 0.5f && lacking.Count == 0 ? new Color(1, 1, 1, 0.45f) : Colors.White;
                string tip = $"{_sim.Data.Goods[good].Name}: {StockMath.Shown(have):0} of {hub.Capacity:0}{(full ? " (full)" : "")}"
                    + (works ? $"\nIts factories make {made:0} and use {used:0} a minute now, without deliveries, vehicles and building" : "")
                    + (BattleSim.Minimum(hub, good) is > 0 and var min ? $"\nFactories leave {min:0} of it alone" : "")
                    + (lacking.Count > 0 ? "\nMissing at: " + string.Join(", ", lacking.Select(b => PlaceName(b.Id).ToLowerInvariant())) : "");
                if (row.TooltipText != tip) row.TooltipText = tip;
            });
        }
        return () => { foreach (var u in updates) u(); };
    }

    // ---- A factory, mine, generator or depot ----

    Action ShowFactoryStock(Container into, Building b)
    {
        var updates = new List<Action>();
        var column = StockColumn(into);
        var headline = Ui.Text("", 19);
        headline.Name = "StockHeadline";
        column.AddChild(headline);
        updates.Add(() => (headline.Text, headline.Modulate) = Headline(b));

        var def = _sim.Def(b);
        bool depot = def.Repair != null, generator = def.Power.Fuel != null;
        var inputs = _sim.InputsOf(b);
        if (inputs.Count > 0)
        {
            Heading(column, depot ? "Ready for repairs" : generator ? "Burns" : "For the next batch", depot ? "has / keeps" : generator ? "has" : "has / needs");
            foreach (var use in inputs) updates.Add(InputRow(column, b, use.Good, generator));
        }
        var outputs = _sim.OutputsOf(b);
        if (outputs.Count > 0)
        {
            Heading(column, "Makes", "a minute");
            foreach (var use in outputs) updates.Add(OutputRow(column, b, use.Good));
        }
        if (def.Produces.Count > 0 && b.Hub != null)
        {
            // Vehicles are paid for from the base when they are ordered.
            Heading(column, "For vehicles", "in the base");
            var costs = _sim.StatsFor(Owners.Player).UnitCosts;
            foreach (int good in Enumerable.Range(0, _sim.Data.Goods.Count).Where(g => def.Produces.Any(id => costs[_sim.Data.Unit(id)][g] > 0)))
            {
                var row = Ui.Spaced(new HBoxContainer(), 8);
                column.AddChild(row);
                GoodName(row, good);
                var held = Cell(row, 60, 18);
                held.Name = $"Base_{_sim.Data.Goods[good].Id}";
                updates.Add(() =>
                {
                    float have = b.Hub?.Stock[good] ?? 0;
                    held.Text = $"{StockMath.Shown(have):0}";
                    held.Modulate = have < 1 ? Ui.Alarm : Colors.White;
                });
            }
        }
        if (_sim.StatsOf(b).PowerUse > 0 && b.Hub != null)
        {
            var row = Ui.Spaced(new HBoxContainer(), 8);
            column.AddChild(row);
            row.AddChild(Ui.Picture("power", 18, PowerColor));
            var words = Ui.Text("", 14, Ui.Dim);
            words.Name = "StockPower";
            row.AddChild(words);
            updates.Add(() =>
            {
                float share = PowerShare(b);
                words.Text = $"Uses {_sim.StatsOf(b).PowerUse:0.#} power" + (share < 0.995f ? $". The base has only {share * 100:0}% of what it needs" : "");
                words.Modulate = share < 0.995f ? Ui.Warn : Ui.Dim;
            });
        }
        return () => { foreach (var u in updates) u(); };
    }

    static float PowerShare(Building b) => b.Hub is { } hub && hub.PowerDemand > hub.PowerSupply + 0.01f ? hub.PowerSupply / hub.PowerDemand : 1;

    (string Text, Color Color) Headline(Building b)
    {
        if (b.Paused) return ("Paused", Ui.Dim);
        if (StoppedBy(b) is { } trouble) return ($"{(_sim.Def(b).Repair != null ? "Can't repair" : "Stopped")}: {trouble}", b.Status == BuildingStatus.OutputFull ? Ui.Warn : Ui.Alarm);
        if (b.Status == BuildingStatus.Working && _sim.StatsOf(b).PowerUse > 0 && PowerShare(b) is < 0.995f and var share) return ($"Working at {share * 100:0}%: short of power", Ui.Warn);
        return (Capital(BuildingsView.StatusText(b.Status)), Colors.White);
    }

    static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>What a building has of a good against what it needs, and under it what the base has, or why none comes.</summary>
    Action InputRow(Container into, Building b, int good, bool generator)
    {
        var row = Ui.Spaced(new HBoxContainer(), 8);
        row.MouseFilter = Control.MouseFilterEnum.Stop;
        into.AddChild(row);
        GoodName(row, good);
        var share = new Meter(Ui.GoodColor(_sim.Data.Goods[good]), 56, 5);
        row.AddChild(share);
        var held = Cell(row, 76, 18);
        held.Name = $"Input_{_sim.Data.Goods[good].Id}";
        var note = Ui.Text("", 13, Ui.Dim);
        note.Name = $"Source_{_sim.Data.Goods[good].Id}";
        into.AddChild(note);
        return () =>
        {
            var use = _sim.InputsOf(b).First(u => u.Good == good);
            bool lacks = _sim.LacksOf(b).Contains(good);
            held.Text = generator ? $"{use.Held:0.0}" : $"{StockMath.Shown(use.Held):0} / {use.Batch:0.#}";
            held.Modulate = lacks ? Ui.Alarm : Colors.White;
            share.Set(use.Held / use.Batch);
            string name = _sim.Data.Goods[good].Name.ToLowerInvariant(), place = b.Hub == null ? "" : PlaceName(b.Hub.Id);
            float there = b.Hub == null ? 0 : StockMath.Shown(b.Hub.Stock[good]);
            note.Text = "      " + (!lacks ? b.Hub == null ? "No base in reach" : $"{place}: {there:0} in stock" : _sim.WhyLacking(b, good) switch
            {
                LackReason.NoBase => "No base in reach to supply it",
                LackReason.BaseKeepsIt => $"{place} keeps its {there:0}: minimum {BattleSim.Minimum(b.Hub!, good):0}",
                LackReason.OwnMinimum => $"Held back by its own minimum of {BattleSim.Minimum(b, good):0}",
                LackReason.OnItsWay => $"{there:0} in stock, on its way from the base",
                _ => $"{place} has no {name}",
            });
            note.Modulate = lacks ? Ui.Alarm : Ui.Dim;
            row.TooltipText = $"{_sim.Data.Goods[good].Name}: {use.Held:0.#} here" + (use.PerMinute > 0 ? $"\nUses {use.PerMinute:0.#} a minute at full work" : "") + (b.Hub == null ? "" : $"\n{place}: {there:0}");
        };
    }

    Action OutputRow(Container into, Building b, int good)
    {
        var row = Ui.Spaced(new HBoxContainer(), 8);
        row.MouseFilter = Control.MouseFilterEnum.Stop;
        into.AddChild(row);
        GoodName(row, good);
        var rate = Cell(row, 60, 18);
        rate.Name = $"Output_{_sim.Data.Goods[good].Id}";
        var note = Ui.Text("", 13, Ui.Dim);
        note.Name = $"Made_{_sim.Data.Goods[good].Id}";
        into.AddChild(note);
        return () =>
        {
            var use = _sim.OutputsOf(b).First(u => u.Good == good);
            bool on = b.Status == BuildingStatus.Working;
            rate.Text = on ? $"{use.PerMinute * PowerShare(b):0.#}" : "0";
            rate.Modulate = on ? Colors.White : Ui.Dim;
            note.Text = "      " + (b.Hub == null ? $"{StockMath.Shown(use.Held):0} here, waiting for trucks" : $"{PlaceName(b.Hub.Id)}: {StockMath.Shown(b.Hub.Stock[good]):0} in stock");
            row.TooltipText = $"{_sim.Data.Goods[good].Name}: {use.Batch:0.#} from each batch, {use.PerMinute:0.#} a minute at full work\n{use.Held:0.#} here now";
        };
    }
}
