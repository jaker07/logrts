using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

public enum HudMode { Build, Fight }

/// <summary>
/// The interface, built in code: supplies along the top, the bar at the bottom with its build and fight modes, and the
/// minimap to its right. Reads the simulation a few times per second. This file has the frame around the bar.
/// </summary>
public partial class Hud : CanvasLayer
{
    const float Margin = 12;
    static readonly Color PowerColor = Color.FromHtml("#F5E050");

    Main _main = null!;
    BattleSim _sim = null!;
    PlayerInput _input = null!;

    Label _hubName = null!, _power = null!, _clock = null!, _outposts = null!, _hint = null!, _message = null!, _perf = null!;
    TextureRect _hubIcon = null!;
    Meter _powerMeter = null!;
    (Control Cell, Label Amount, Meter Share)[] _stock = null!;
    readonly List<Action> _supplyRows = new();
    Button _pause = null!, _alert = null!;
    readonly List<(Button Button, float Speed)> _speedButtons = new();
    readonly List<(Button Button, Func<bool> Active)> _toolButtons = new();
    readonly List<Warning> _warnings = new();
    PanelContainer _menu = null!;
    public PopupMenu GoodMenu { get; private set; } = null!;
    public Minimap Minimap { get; private set; } = null!;
    Action<int>? _onGood;
    Control _overlay = null!, _root = null!;
    int _alerted;
    double _nextUpdate, _messageUntil, _now;

    public Hud() { }

    public Hud(Main main, BattleSim sim, PlayerInput input)
    {
        _main = main; _sim = sim; _input = input;
    }

    public bool ShowPerformance { get => _perf.Visible; set => _perf.Visible = value; }
    /// <summary>What the warnings below the top bar say in words.</summary>
    public string FuelWarning => string.Join("\n", _warnings.Where(w => w.Button.Visible).Select(w => w.Button.TooltipText));
    public string AlertText => _alert.Text;

    static void Outline(Label l, int fontSize)
    {
        l.AddThemeColorOverride("font_outline_color", Colors.Black);
        l.AddThemeConstantOverride("outline_size", 6);
        l.AddThemeFontSizeOverride("font_size", fontSize);
    }

    static void Pin(Control c, Control parent, float x, float y, float marginX, float marginY) => Widgets.Pin(c, parent, x, y, marginX, marginY);

    TextureRect GoodPicture(int good, int size) => Widgets.GoodPicture(_sim.Data.Goods[good], size);

    // ---- Panels ----

    public override void _Ready()
    {
        var root = new Control { Theme = Ui.MakeTheme(), MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(root);
        _root = root;
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        _overlay = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.AddChild(_overlay);
        _overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _overlay.Draw += () =>
        {
            if (_input.DragBox is not { } box) return;
            _overlay.DrawRect(box, new Color(0.8f, 0.9f, 1, 0.12f));
            _overlay.DrawRect(box, new Color(0.8f, 0.9f, 1, 0.9f), false, 1.5f);
        };

        BuildTopBar(root);
        BuildWarnings(root);
        BuildSupplyPanel(root);
        BuildBar(root);
        BuildMinimap(root);

        var lines = Ui.Spaced(new VBoxContainer(), 2);
        Pin(lines, root, 0.5f, 1, 0, Margin + BarHeight + 8);
        _message = Ui.Text("", 19, Ui.Warn);
        _hint = Ui.Text("", 19);
        foreach (var l in new[] { _message, _hint })
        {
            l.HorizontalAlignment = HorizontalAlignment.Center;
            Outline(l, 19);
            lines.AddChild(l);
        }

        _perf = new Label { Visible = false, Position = new Vector2(14, 70) };
        Outline(_perf, 16);
        root.AddChild(_perf);

        GoodMenu = new PopupMenu();
        root.AddChild(GoodMenu);
        GoodMenu.IdPressed += id => _onGood?.Invoke((int)id);

        BuildStores(root);
        BuildCompanyPanel(root);
        BuildGoal(root);
        BuildDemolishDialog(root);
        BuildMenu(root);
        BuildSoundWindow(root);
        BuildLevelWindow(root);
        BuildCampaignWindow(root);
    }

    void BuildTopBar(Control root)
    {
        var bar = new PanelContainer();
        Pin(bar, root, 0.5f, 0, 0, 0);
        var row = Ui.Spaced(new HBoxContainer(), 12);
        bar.AddChild(row);
        _hubIcon = Ui.Picture("bld_headquarters", 22);
        _hubName = Ui.Text("", 15, Ui.Dim);
        row.AddChild(_hubIcon);
        row.AddChild(_hubName);

        // An icon and an amount, over a bar for how full the store is.
        (Control, Label, Meter) Cell(TextureRect icon, string tooltip, float width, Color color, Action? pressed = null)
        {
            var cell = Ui.Spaced(new VBoxContainer(), 3);
            Control outer = cell;
            if (pressed == null) cell.MouseFilter = Control.MouseFilterEnum.Stop;
            else
            {
                var b = Ui.Button("", pressed, toggle: true);
                foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed" })
                {
                    var box = Ui.Box(state == "normal" ? Colors.Transparent : state == "hover" ? new Color(1, 1, 1, 0.14f) : Ui.Accent with { A = 0.3f }, 0, 0);
                    box.ExpandMarginLeft = box.ExpandMarginRight = 5;
                    box.ExpandMarginTop = box.ExpandMarginBottom = 4;
                    b.AddThemeStyleboxOverride(state, box);
                }
                // A button doesn't grow around what is put in it.
                cell.MinimumSizeChanged += () => b.CustomMinimumSize = cell.GetCombinedMinimumSize();
                b.AddChild(cell);
                cell.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                outer = b;
            }
            outer.TooltipText = tooltip;
            outer.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            var top = Ui.Spaced(new HBoxContainer(), 5);
            cell.AddChild(top);
            top.AddChild(icon);
            var amount = Ui.Text("0", 18);
            amount.CustomMinimumSize = new Vector2(width, 0);
            top.AddChild(amount);
            var meter = new Meter(color, 0, 2);
            cell.AddChild(meter);
            row.AddChild(outer);
            return (outer, amount, meter);
        }
        _stock = new (Control, Label, Meter)[_sim.Data.Goods.Count];
        for (int g = 0; g < _stock.Length; g++)
        {
            int good = g;
            _stock[g] = Cell(GoodPicture(g, 22), "", 32, Ui.GoodColor(_sim.Data.Goods[g]), () => ToggleStores(good));
            _stock[g].Cell.Name = $"Good_{_sim.Data.Goods[g].Id}";
            _toolButtons.Add(((Button)_stock[g].Cell, () => OpenGood == good));
        }
        row.AddChild(Ui.Rule());
        (_, _power, _powerMeter) = Cell(Ui.Picture("power", 22, PowerColor), "Power used, of what the base makes", 42, PowerColor);
        row.AddChild(Ui.Rule());

        row.AddChild(Ui.Picture("clock", 20, Ui.Dim));
        _clock = Ui.Text("", 18);
        row.AddChild(_clock);
        bool operation = _sim.State.Outposts > 0;
        if (operation) row.AddChild(Ui.Picture("flag", 20, Palette.Enemy.Lightened(0.2f)));
        _outposts = Ui.Text("", 18);
        _outposts.TooltipText = "Enemy outposts left";
        _outposts.MouseFilter = Control.MouseFilterEnum.Stop;
        _outposts.Visible = operation;
        row.AddChild(_outposts);

        var time = Ui.Spaced(new HBoxContainer(), 2);
        row.AddChild(time);
        _pause = Ui.Glyph("Pause", "pause", 18, () => _main.Paused = !_main.Paused, "Pause (Space). Orders still work while paused.", toggle: true);
        time.AddChild(_pause);
        foreach (float s in Main.Speeds)
        {
            var b = Ui.Button(s == 0.5f ? "½" : $"{s:0}×", () => { _main.Speed = s; _main.Paused = false; }, $"{s:0.#} times speed. [ slower, ] faster", toggle: true);
            b.ThemeTypeVariation = "Glyph";
            b.CustomMinimumSize = new Vector2(32, 0);
            _speedButtons.Add((b, s));
            time.AddChild(b);
        }
        row.AddChild(Ui.Glyph("Menu", "menu", 18, ToggleMenu, "Menu (Esc)"));
    }

    void BuildMinimap(Control root)
    {
        var row = Ui.Spaced(new HBoxContainer(), 0);
        Pin(row, root, 1, 1, Margin, Margin);
        var back = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkEnd };
        back.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Back, 3, 6));
        row.AddChild(back);
        var layers = Ui.Spaced(new VBoxContainer(), 8);
        back.AddChild(layers);
        void Layer(string name, string icon, Action toggle, Func<bool> on, string tooltip, string key = "")
        {
            var b = Ui.Glyph(name, icon, 24, toggle, tooltip, toggle: true, key);
            _toolButtons.Add((b, on));
            layers.AddChild(b);
        }
        Layer("LayerSupply", "overlay_supply", () => _main.Overlay.Toggle(), () => _main.Overlay.Visible, "Supply (L): depot ranges, convoy routes and shortages", "L");
        Layer("LayerNetwork", "overlay_network", () => _main.Network.Toggle(), () => _main.Network.Pinned, "Control network (N): where robots take orders", "N");
        Layer("LayerDeposits", "overlay_deposits", () => Minimap.Deposits = !Minimap.Deposits, () => Minimap.Deposits, "Ore and oil deposits, on the minimap");

        // A ruler along the map's edge.
        var ruler = new Control { CustomMinimumSize = new Vector2(14, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        ruler.Draw += () =>
        {
            for (int i = 0; i <= 20; i++)
                ruler.DrawRect(new Rect2(i % 5 == 0 ? 2 : 8, Mathf.Round(i / 20f * (ruler.Size.Y - 1)), i % 5 == 0 ? 12 : 6, 1), Ui.Dim);
        };
        row.AddChild(ruler);
        Minimap = new Minimap(_main, _sim, 264) { Name = "Minimap" };
        row.AddChild(Minimap);
    }

    /// <summary>What home is sending, where it arrives, and what is waiting there to be trucked in.</summary>
    void BuildSupplyPanel(Control root)
    {
        var lines = _sim.State.Setup.StrategicSupply;
        if (lines.Count == 0) return;
        var panel = new PanelContainer();
        Pin(panel, root, 1, 0, Margin, 0);
        var column = Ui.Spaced(new VBoxContainer(), 3);
        panel.AddChild(column);
        var strength = _sim.State.Setup.Economy?.Strength;
        foreach (var entry in lines.GroupBy(l => l.EntryPoint))
        {
            var hub = _sim.Hubs.FirstOrDefault(h => h.EntryPoint == entry.Key);
            if (hub is not { Owner: Owners.Player }) continue;
            var place = PlaceName(hub.Id);
            var title = Ui.Button(place, () =>
            {
                _input.Select(hub.Id);
                Mode = HudMode.Build;
                _main.Rig.LookAtPoint(new Vector2(hub.Center.X, hub.Center.Y));
            }, $"Supplies from home arrive at the {place.ToLowerInvariant()}" + (strength is > 0 ? $" (economy {strength * 100:0}%)" : "") + "\nClick to go there");
            title.ThemeTypeVariation = "Glyph";
            title.Icon = Ui.Icon("bld_entry_point", 15);
            title.Alignment = HorizontalAlignment.Left;
            title.AddThemeFontSizeOverride("font_size", 14);
            column.AddChild(title);
            foreach (var line in entry)
            {
                int good = _sim.Data.Good(line.Good);
                var row = Ui.Spaced(new HBoxContainer(), 7);
                row.MouseFilter = Control.MouseFilterEnum.Stop;
                column.AddChild(row);
                row.AddChild(GoodPicture(good, 17));
                float rate = line.PerMinute;
                var coming = Ui.Text($"+{rate:0}", 14);
                coming.CustomMinimumSize = new Vector2(28, 0);
                row.AddChild(coming);
                var meter = new Meter(Ui.GoodColor(_sim.Data.Goods[good]), 52, 4);
                row.AddChild(meter);
                var waiting = Ui.Text("", 14);
                waiting.CustomMinimumSize = new Vector2(26, 0);
                waiting.HorizontalAlignment = HorizontalAlignment.Right;
                row.AddChild(waiting);
                var truck = Ui.Picture("overlay_supply", 16);
                row.AddChild(truck);
                _supplyRows.Add(() =>
                {
                    bool hauled = _sim.State.Routes.Any(r => r.From == hub.Id && r.Good == good);
                    waiting.Text = $"{hub.Stock[good]:0}";
                    waiting.Modulate = hub.Stock[good] >= hub.Capacity - 0.5f ? Ui.Warn : Colors.White;
                    meter.Set(hub.Stock[good] / hub.Capacity);
                    truck.Modulate = hauled ? Ui.Health : Ui.Faint;
                    row.TooltipText = $"{_sim.Data.Goods[good].Name}: {rate:0} a minute from home, {hub.Stock[good]:0} of {hub.Capacity:0} waiting\n"
                        + (hauled ? "A convoy route collects it" : "No convoy route collects it yet");
                });
            }
        }
    }

    void BuildMenu(Control root)
    {
        _menu = new PanelContainer { Visible = false };
        Pin(_menu, root, 0.5f, 0.5f, 0, 0);
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(280, 0) };
        _menu.AddChild(column);
        void Item(string text, Action action) => column.AddChild(Ui.Button(text, () => { _menu.Visible = false; action(); }));
        Item("Resume", () => { });
        Item("Save (F5)", () => _main.Save());
        Item("Load (F9)", () => _main.Load());
        if (_main.War != null)
        {
            var retreat = Ui.Button("Retreat", () => { _menu.Visible = false; AskRetreat(); }, "End the battle: it is lost, and what is left of your forces goes back to the campaign");
            retreat.Name = "MenuRetreat";
            column.AddChild(retreat);
            var quiet = Ui.Button("Sound", () => { _menu.Visible = false; OpenSound(); }, "Volume of music, voices and effects");
            quiet.Name = "MenuSound";
            column.AddChild(quiet);
            Item("Quit", () => GetTree().Quit());
            return;
        }
        Item("New sandbox, same map", () => _main.StartSetup("sandbox"));
        Item("New sandbox, random map", () => _main.StartSetup("sandbox", (int)(Time.GetUnixTimeFromSystem() % 100000)));
        var level = Ui.Button("Base against base", () => { _menu.Visible = false; OpenLevels(); }, "Fight an enemy base. You choose how strong the enemy is.");
        level.Name = "MenuBaseAgainstBase";
        column.AddChild(level);
        Item("Skirmish (combat test)", () => _main.StartSetup("skirmish"));
        Item("Stress test (1,000 units)", () => _main.StartSetup("stress_1000"));
        Item("End battle and see the result", () => _sim.Withdraw());
        var campaign = Ui.Button("Campaign", () => { _menu.Visible = false; OpenCampaignWindow(); }, "Lead a nation through the whole war, turn by turn");
        campaign.Name = "MenuCampaign";
        column.AddChild(campaign);
        var sound = Ui.Button("Sound", () => { _menu.Visible = false; OpenSound(); }, "Volume of music, voices and effects");
        sound.Name = "MenuSound";
        column.AddChild(sound);
        Item("Quit", () => GetTree().Quit());
    }

    public void ToggleMenu() => _menu.Visible = !_menu.Visible;

    public void Message(string text)
    {
        _message.Text = text;
        _messageUntil = _now + 4;
    }

    /// <summary>
    /// Pops up a list of goods at the mouse; what the origin has most of comes first. An entry point offers only
    /// what home sends there, and what is waiting there. Returns false, with a message, when it has nothing to offer.
    /// </summary>
    public bool AskForGood(Building origin, Action<int> chosen)
    {
        var arriving = origin.EntryPoint == null ? null
            : _sim.Arrivals(origin).GroupBy(a => a.Good).ToDictionary(a => a.Key, a => a.Sum(x => x.PerMinute));
        var goods = Enumerable.Range(0, _sim.Data.Goods.Count).Where(g => arriving == null || arriving.ContainsKey(g) || origin.Stock[g] >= 1)
            .OrderByDescending(g => origin.Stock[g]).ToList();
        if (goods.Count == 0)
        {
            Message($"Nothing arrives at the {PlaceName(origin.Id).ToLowerInvariant()}");
            return false;
        }
        _onGood = chosen;
        GoodMenu.Clear();
        foreach (int g in goods)
        {
            string rate = arriving != null && arriving.TryGetValue(g, out float perMinute) ? $"   +{perMinute:0} a minute" : "";
            GoodMenu.AddIconItem(Ui.Icon("good_" + _sim.Data.Goods[g].Id, 20), $"{_sim.Data.Goods[g].Name}   {origin.Stock[g]:0}{rate}", g);
            GoodMenu.SetItemIconModulate(GoodMenu.ItemCount - 1, Ui.GoodColor(_sim.Data.Goods[g]));
        }
        GoodMenu.ResetSize();
        GoodMenu.Position = (Vector2I)GetViewport().GetMousePosition();
        GoodMenu.Popup();
        return true;
    }

    // ---- Warnings and alerts ----

    /// <summary>An icon and a count below the top bar. Pressing it selects the vehicles concerned, or goes to the place.</summary>
    sealed class Warning
    {
        public Button Button = null!;
        public readonly List<int> Units = new();
        public System.Numerics.Vector2 At;
        public int Last = -1;
        /// <summary>The announcer line for it (see data/voices.json).</summary>
        public string Voice = "";
        public Func<Warning, (int Count, bool Severe, string Text)> Look = null!;
    }

    void BuildWarnings(Control root)
    {
        var column = Ui.Spaced(new VBoxContainer(), 6);
        Pin(column, root, 0.5f, 0, 0, 62);
        var row = Ui.Spaced(new HBoxContainer(), 6);
        row.Alignment = BoxContainer.AlignmentMode.Center;
        column.AddChild(row);
        void Add(string name, string icon, Func<Warning, (int, bool, string)> look)
        {
            var w = new Warning
            {
                Look = look,
                Voice = name switch { "WarnFuel" => "low_fuel", "WarnAmmo" => "low_ammo", "WarnNetwork" => "out_of_network", "WarnBridge" => "bridge_needs_steel", _ => "" },
            };
            w.Button = Ui.Glyph(name, icon, 22, () =>
            {
                _main.Rig.LookAtPoint(new Vector2(w.At.X, w.At.Y));
                if (w.Units.Count == 0) return;
                _input.Select(0);
                _input.Units.UnionWith(w.Units);
                Mode = HudMode.Fight;
            }, "");
            w.Button.AddThemeStyleboxOverride("normal", Ui.Box(Ui.Back, 10, 4));
            w.Button.IconAlignment = HorizontalAlignment.Left;
            w.Button.AddThemeFontSizeOverride("font_size", 18);
            w.Button.Visible = false;
            _warnings.Add(w);
            row.AddChild(w.Button);
        }
        static string S(int n) => n == 1 ? "" : "s";
        Add("WarnFuel", "good_fuel", w =>
        {
            // Low, with nowhere to fill up where they are.
            int empty = Gather(w, (in Unit u) => u.Owner == Owners.Player && _sim.IsLowOnFuel(u) && !_sim.CanRefuel(u), (in Unit u) => _sim.IsOutOfFuel(u));
            return (w.Units.Count, empty > 0, $"Low fuel: {w.Units.Count} vehicle{S(w.Units.Count)}" + (empty == 0 ? "" : $", {empty} out and crawling"));
        });
        Add("WarnAmmo", "good_ammunition", w =>
        {
            int silent = Gather(w, (in Unit u) => u.Owner == Owners.Player && _sim.IsLowOnAmmo(u) && !_sim.CanRearm(u), (in Unit u) => !_sim.CanFire(u));
            return (w.Units.Count, silent > 0, $"Low ammunition: {w.Units.Count} vehicle{S(w.Units.Count)}" + (silent == 0 ? "" : $", {silent} can't fire"));
        });
        Add("WarnNetwork", "overlay_network", w =>
        {
            Gather(w, (in Unit u) => u.Owner == Owners.Player && _sim.IsOutOfNetwork(u), (in Unit u) => false);
            return (w.Units.Count, true, $"Out of network: {w.Units.Count} robot{(w.Units.Count == 1 ? " takes" : "s take")} no orders");
        });
        Add("WarnBridge", "bridge", w =>
        {
            var waiting = _sim.State.Bridges.Where(b => _sim.BridgeNeedsSteel(b)).ToList();
            if (waiting.Count > 0) w.At = _sim.BridgeCenter(waiting[0]);
            return (waiting.Count, false, string.Join("\n", waiting.Select(b => $"Bridge repair needs {_sim.RepairCost(b):0} steel at a base")));
        });
        Add("WarnRoute", "route", w =>
        {
            // Lines whose trucks gave up waiting for something to load. Collection from a mine has its own alert.
            var idle = _sim.State.Routes.Where(r => r.Owner == Owners.Player && !r.Auto && r.Company == 0 && r.Status == RouteStatus.OriginEmpty
                && _sim.CountTrucks(Owners.Player, u => u.Route == r.Id) == 0).ToList();
            if (idle.Count > 0 && _sim.FindBuilding(idle[0].From) is { } from) w.At = from.Center;
            return (idle.Count, false, string.Join("\n", idle.Select(r =>
                $"Nothing to load: the {_sim.Data.Goods[r.Good].Name.ToLowerInvariant()} line from the {PlaceName(r.From).ToLowerInvariant()} waits, and its trucks went back")));
        });

        _alert = Ui.Button("", () => { if (_main.Alerts.Last is { } at) _main.Rig.LookAtPoint(new Vector2(at.X, at.Y)); }, "Go there (J)");
        _alert.Icon = Ui.Icon("alert", 20);
        _alert.Modulate = Ui.Alarm;
        _alert.Visible = false;
        _alert.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        _alert.AddThemeStyleboxOverride("normal", Ui.Box(Ui.Back, 12, 5, Colors.White));
        column.AddChild(_alert);
    }

    delegate bool UnitTest(in Unit u);

    /// <summary>Fills in the vehicles a warning is about; returns how many of them are in the worse state.</summary>
    int Gather(Warning w, UnitTest counts, UnitTest worse)
    {
        w.Units.Clear();
        int bad = 0;
        for (int i = 0; i < _sim.State.UnitCount; i++)
        {
            ref var u = ref _sim.State.Units[i];
            if (!counts(u)) continue;
            if (w.Units.Count == 0) w.At = u.Pos;
            w.Units.Add(u.Id);
            if (worse(u)) bad++;
        }
        return bad;
    }

    void UpdateWarnings()
    {
        foreach (var w in _warnings)
        {
            var (count, severe, text) = w.Look(w);
            w.Button.Visible = count > 0;
            w.Button.Text = $"{count}";
            if (w.Button.TooltipText != text) w.Button.TooltipText = text;
            w.Button.Modulate = severe ? Ui.Alarm : Ui.Warn;
            // Sound when it gets worse, not for what a loaded battle already had.
            if (w.Last >= 0 && count > w.Last && w.Units.Count > 0) AudioDirector.Current?.Alert(w.Voice);
            w.Last = count;
        }
    }

    void UpdateAlert()
    {
        var alerts = _main.Alerts;
        if (alerts.Count > _alerted) AudioDirector.Current?.Alert(alerts.Voice);
        _alerted = alerts.Count;
        bool fresh = alerts.Count > 0 && (_sim.State.Tick - alerts.Tick) * BattleSim.TickSeconds < 10;
        _alert.Text = fresh ? alerts.Text : "";
        _alert.Visible = fresh;
    }

    // ---- Updates ----

    public override void _Process(double delta)
    {
        _now += delta;
        _overlay.QueueRedraw();
        _hint.Text = _input.Hint;
        if (_now > _messageUntil) _message.Text = "";
        if (_now < _nextUpdate) return;
        _nextUpdate = _now + 0.15;

        UpdateTopBar();
        if (_sim.Roads(Owners.Player).Stalled && _message.Text == "") Message("Road building is waiting for steel");
        else if (_sim.Roads(Owners.Player).Queue.Count > 0 && _message.Text == "" && !Enumerable.Range(0, _sim.State.UnitCount).Any(i => _sim.State.Units[i] is { Owner: Owners.Player, BuildJob: BattleSim.RoadJob }))
            Message("The planned road is waiting for an engineering vehicle");
        if (_perf.Visible) _perf.Text = _main.PerformanceText();
        UpdateWarnings();
        UpdateAlert();
        foreach (var row in _supplyRows) row();
        UpdateBar();
        UpdateStores();
        UpdateDemolish();
        foreach (var (b, active) in _toolButtons) b.SetPressedNoSignal(active());
        if (_company != 0) UpdateRoster();
    }

    void UpdateTopBar()
    {
        var hub = _input.SelectedBuilding is { Owner: Owners.Player, Hub: { } own } ? own : _sim.Hubs.First(h => h.Owner == Owners.Player);
        _hubIcon.Texture = Ui.Icon(Ui.BuildingIcon(_sim.Def(hub), _sim.Data), 22);
        _hubName.Text = PlaceName(hub.Id);
        for (int g = 0; g < _stock.Length; g++)
        {
            var (cell, amount, share) = _stock[g];
            bool full = hub.Stock[g] >= hub.Capacity - 0.5f;
            amount.Text = $"{hub.Stock[g]:0}";
            amount.Modulate = full ? Ui.Warn : Colors.White;
            share.Set(hub.Stock[g] / hub.Capacity);
            cell.Modulate = hub.Stock[g] < 0.5f ? new Color(1, 1, 1, 0.4f) : Colors.White;
            cell.TooltipText = $"{_sim.Data.Goods[g].Name}: {hub.Stock[g]:0} of {hub.Capacity:0}" + (full ? " (full)" : "") + "\nClick to see where it is stored";
        }
        bool overdrawn = hub.PowerDemand > hub.PowerSupply + 0.01f;
        _power.Text = $"{hub.PowerDemand:0}/{hub.PowerSupply:0}";
        _power.Modulate = overdrawn ? Ui.Alarm : Colors.White;
        _powerMeter.Set(hub.PowerSupply > 0 ? hub.PowerDemand / hub.PowerSupply : 0, overdrawn ? Ui.Alarm : PowerColor);
        int seconds = (int)(_sim.State.Tick * BattleSim.TickSeconds);
        _clock.Text = $"{seconds / 60:00}:{seconds % 60:00}";
        _outposts.Text = $"{_sim.OutpostsLeft}";
        UpdateGoal();
        _pause.SetPressedNoSignal(_main.Paused);
        foreach (var (b, speed) in _speedButtons) b.SetPressedNoSignal(!_main.Paused && _main.Speed == speed);
    }
}
