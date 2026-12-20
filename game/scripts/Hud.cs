using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>All interface panels, built in code. Reads the simulation a few times per second.</summary>
public partial class Hud : CanvasLayer
{
    static readonly Color Dim = new(0.72f, 0.74f, 0.76f), Warn = new(1, 0.83f, 0.4f);

    Main _main = null!;
    BattleSim _sim = null!;
    PlayerInput _input = null!;

    Label _hubName = null!, _power = null!, _clock = null!, _hint = null!, _message = null!, _perf = null!, _fuelWarning = null!, _alert = null!;
    Label[] _stock = null!;
    Button _pause = null!;
    readonly List<(Button Button, float Speed)> _speedButtons = new();
    readonly List<(Button Button, Func<bool> Active)> _toolButtons = new();
    VBoxContainer _selection = null!;
    PanelContainer _selectionPanel = null!, _menu = null!;
    public PopupMenu GoodMenu { get; private set; } = null!;
    Action<int>? _onGood;
    Control _overlay = null!, _root = null!;
    Action? _updateSelection;
    string _selectionKey = "";
    int _alerted;
    int _warned = -1, _warnedAmmo = -1;
    double _nextUpdate, _messageUntil, _now;

    public Hud() { }

    public Hud(Main main, BattleSim sim, PlayerInput input)
    {
        _main = main; _sim = sim; _input = input;
    }

    public bool ShowPerformance { get => _perf.Visible; set => _perf.Visible = value; }
    public string FuelWarning => _fuelWarning.Text;
    public string AlertText => _alert.Text;

    // ---- Look ----

    static StyleBoxFlat Flat(Color color, int margin, Color? border = null)
    {
        var s = new StyleBoxFlat { BgColor = color, BorderColor = border ?? Colors.Transparent };
        s.SetBorderWidthAll(border == null ? 0 : 1);
        s.SetCornerRadiusAll(4);
        s.ContentMarginLeft = s.ContentMarginRight = margin;
        s.ContentMarginTop = s.ContentMarginBottom = margin * 0.6f;
        return s;
    }

    static Theme MakeTheme()
    {
        var t = new Theme { DefaultFontSize = 16 };
        t.SetStylebox("panel", "PanelContainer", Flat(new Color(0.11f, 0.12f, 0.13f, 0.87f), 12, new Color(1, 1, 1, 0.12f)));
        t.SetStylebox("normal", "Button", Flat(new Color(1, 1, 1, 0.07f), 9));
        t.SetStylebox("hover", "Button", Flat(new Color(1, 1, 1, 0.15f), 9));
        t.SetStylebox("pressed", "Button", Flat(new Color(Palette.Player, 0.75f), 9));
        t.SetStylebox("hover_pressed", "Button", Flat(new Color(Palette.Player, 0.9f), 9));
        t.SetStylebox("focus", "Button", new StyleBoxEmpty());
        return t;
    }

    static Button MakeButton(string text, Action pressed, string tooltip = "", bool toggle = false)
    {
        // Never keep keyboard focus: the keys belong to the camera and shortcuts.
        var b = new Button { Text = text, TooltipText = tooltip, ToggleMode = toggle, FocusMode = Control.FocusModeEnum.None };
        b.Pressed += () => AudioDirector.Current?.Play("ui_click");
        b.Pressed += pressed;
        return b;
    }

    static Label MakeLabel(string text, Color? color = null) => new() { Text = text, Modulate = color ?? Colors.White };

    static void Outline(Label l, int fontSize)
    {
        l.AddThemeColorOverride("font_outline_color", Colors.Black);
        l.AddThemeConstantOverride("outline_size", 6);
        l.AddThemeFontSizeOverride("font_size", fontSize);
    }

    /// <summary>Anchors a panel to a point of the screen (0..1 each way) and lets it grow inward from there.</summary>
    static void Pin(Control c, Control parent, float x, float y, float margin)
    {
        static Control.GrowDirection Grow(float a) => a == 0 ? Control.GrowDirection.End : a == 1 ? Control.GrowDirection.Begin : Control.GrowDirection.Both;
        static float Offset(float a, float m) => a == 0 ? m : a == 1 ? -m : 0;
        parent.AddChild(c);
        c.AnchorLeft = c.AnchorRight = x;
        c.AnchorTop = c.AnchorBottom = y;
        c.OffsetLeft = c.OffsetRight = Offset(x, margin);
        c.OffsetTop = c.OffsetBottom = Offset(y, margin);
        c.GrowHorizontal = Grow(x);
        c.GrowVertical = Grow(y);
    }

    ColorRect Swatch(int good) => new()
    {
        Color = Color.FromHtml(_sim.Data.Goods[good].Color).Lightened(0.08f), CustomMinimumSize = new Vector2(14, 14),
        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    // ---- Panels ----

    public override void _Ready()
    {
        var root = new Control { Theme = MakeTheme(), MouseFilter = Control.MouseFilterEnum.Ignore };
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
        BuildToolPanel(root);

        _selectionPanel = new PanelContainer { Visible = false, CustomMinimumSize = new Vector2(400, 0) };
        Pin(_selectionPanel, root, 1, 1, 12);
        _selection = new VBoxContainer();
        _selectionPanel.AddChild(_selection);

        var bottom = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        Pin(bottom, root, 0.5f, 1, 20);
        _message = new Label { HorizontalAlignment = HorizontalAlignment.Center, Modulate = Warn };
        _hint = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var l in new[] { _message, _hint })
        {
            Outline(l, 19);
            bottom.AddChild(l);
        }
        _cards = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        bottom.AddChild(_cards);

        _fuelWarning = new Label { HorizontalAlignment = HorizontalAlignment.Center, Modulate = Warn, MouseFilter = Control.MouseFilterEnum.Ignore };
        Outline(_fuelWarning, 19);
        Pin(_fuelWarning, root, 0.5f, 0, 58);

        _alert = new Label { HorizontalAlignment = HorizontalAlignment.Center, Modulate = new Color(1, 0.5f, 0.4f), MouseFilter = Control.MouseFilterEnum.Ignore };
        Outline(_alert, 21);
        Pin(_alert, root, 0.5f, 0, 112);

        _perf = new Label { Visible = false, Position = new Vector2(14, 70) };
        Outline(_perf, 16);
        root.AddChild(_perf);

        GoodMenu = new PopupMenu();
        root.AddChild(GoodMenu);
        GoodMenu.IdPressed += id => _onGood?.Invoke((int)id);

        BuildCompanyPanel(root);
        BuildMenu(root);
    }

    void BuildTopBar(Control root)
    {
        var bar = new PanelContainer();
        Pin(bar, root, 0.5f, 0, 8);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 13);
        bar.AddChild(row);
        _hubName = MakeLabel("", Dim);
        row.AddChild(_hubName);
        _stock = new Label[_sim.Data.Goods.Count];
        for (int g = 0; g < _stock.Length; g++)
        {
            var cell = new HBoxContainer { TooltipText = _sim.Data.Goods[g].Name, MouseFilter = Control.MouseFilterEnum.Stop };
            cell.AddThemeConstantOverride("separation", 5);
            cell.AddChild(Swatch(g));
            _stock[g] = MakeLabel("0");
            _stock[g].CustomMinimumSize = new Vector2(34, 0);
            cell.AddChild(_stock[g]);
            row.AddChild(cell);
        }
        _power = MakeLabel("");
        row.AddChild(_power);
        _clock = MakeLabel("", Dim);
        row.AddChild(_clock);
        _pause = MakeButton("Pause", () => _main.Paused = !_main.Paused, "Space. Orders still work while paused.", toggle: true);
        row.AddChild(_pause);
        foreach (float s in Main.Speeds)
        {
            var b = MakeButton($"{s:0.#}x", () => { _main.Speed = s; _main.Paused = false; }, "[ slower, ] faster", toggle: true);
            _speedButtons.Add((b, s));
            row.AddChild(b);
        }
        row.AddChild(MakeButton("Menu", ToggleMenu, "Esc"));
    }

    void BuildToolPanel(Control root)
    {
        var panel = new PanelContainer();
        Pin(panel, root, 0, 1, 12);
        var column = new VBoxContainer();
        panel.AddChild(column);
        column.AddChild(MakeLabel("Build", Dim));
        var grid = new GridContainer { Columns = 2 };
        column.AddChild(grid);
        for (int t = 0; t < _sim.Data.Buildings.Count; t++)
        {
            var def = _sim.Data.Buildings[t];
            if (!def.Buildable) continue;
            int type = t;
            var b = MakeButton(def.Name, () => _input.SetTool(Tool.Build, type), BuildTooltip(def), toggle: true);
            if (ModelLibrary.Icon(def.Id) is { } icon)
            {
                b.Icon = icon;
                b.ExpandIcon = true;
                b.CustomMinimumSize = new Vector2(0, 34);
            }
            b.CustomMinimumSize = new Vector2(158, 0);
            _toolButtons.Add((b, () => _input.Tool == Tool.Build && _input.BuildType == type));
            grid.AddChild(b);
        }
        column.AddChild(MakeLabel("Logistics", Dim));
        var tools = new HBoxContainer();
        column.AddChild(tools);
        void AddTool(string text, Tool tool, string tip, Func<bool> active)
        {
            var b = MakeButton(text, () => _input.SetTool(tool), tip, toggle: true);
            _toolButtons.Add((b, active));
            tools.AddChild(b);
        }
        AddTool("Road", Tool.Road, "R", () => _input.Tool == Tool.Road);
        AddTool("Convoy route", Tool.RouteFrom, "C", () => _input.Tool is Tool.RouteFrom or Tool.RouteTo);
        AddTool("Demolish", Tool.Demolish, "Or select a building and press Delete", () => _input.Tool == Tool.Demolish);
        var overlay = MakeButton("Supply view", () => _main.Overlay.Toggle(), "L. Depot ranges, convoy routes and shortages.", toggle: true);
        _toolButtons.Add((overlay, () => _main.Overlay.Visible));
        var network = MakeButton("Network view", () => _main.Network.Toggle(), "N. Control network coverage.", toggle: true);
        _toolButtons.Add((network, () => _main.Network.Pinned));
        var views = new HBoxContainer();
        column.AddChild(views);
        views.AddChild(overlay);
        views.AddChild(network);
    }

    string BuildTooltip(BuildingDef def)
    {
        var lines = new List<string> { def.Name, "Cost: " + CostText(_sim.Data.Amounts(def.Cost)) };
        if (def.Recipe != null)
        {
            var r = _sim.Data.Recipe(def.Recipe);
            string Side(Dictionary<string, float> goods) =>
                string.Join(" + ", goods.Select(g => $"{g.Value:0.#} {_sim.Data.Goods[_sim.Data.Good(g.Key)].Name.ToLowerInvariant()}"));
            lines.Add(r.Deposit != null ? $"Extracts {Side(r.Outputs)} every {r.Seconds:0} s (needs a deposit)" : $"{Side(r.Inputs)} → {Side(r.Outputs)} every {r.Seconds:0} s");
        }
        if (def.Power.Use > 0) lines.Add($"Uses {def.Power.Use:0.#} power");
        if (def.Power.Output > 0) lines.Add($"Makes {def.Power.Output:0.#} power" + (def.Power.Fuel != null ? " from fuel" : ""));
        if (def.Hub != null) lines.Add($"Starts a new base network ({def.Hub.Radius:0} m). Supply it with convoys over roads.\nVehicles within that range refuel from its stock.");
        if (def.ExtraStoragePerGood > 0) lines.Add($"Adds {def.ExtraStoragePerGood:0} storage for each good");
        if (def.Produces.Count > 0) lines.Add("Builds vehicles");
        return string.Join("\n", lines);
    }

    /// <summary>A vehicle type's fighting figures, as tooltips show them.</summary>
    public string UnitStatsText(int type)
    {
        var s = _sim.Stats.Units[type];
        var lines = new List<string> { $"Armor {s.Armor:0}   Health {s.MaxHealth:0}" };
        if (s.Range > 0) lines.Add($"Damage {s.Damage:0} (pierces {s.Piercing:0} armor), {60 / s.Cooldown:0} shots a minute, range {s.Range:0} m");
        if (_sim.Data.Units[type].Drones is { } rack) lines.Add($"Drones: damage {rack.Damage:0} (pierces {rack.Piercing:0} armor), {rack.FireRate:0} launches a minute, range {rack.Range:0} m");
        return string.Join("\n", lines);
    }

    public string CostText(float[] cost)
    {
        var parts = cost.Select((v, g) => (v, g)).Where(x => x.v > 0).Select(x => $"{x.v:0.#} {_sim.Data.Goods[x.g].Name.ToLowerInvariant()}").ToList();
        return parts.Count == 0 ? "nothing" : string.Join(", ", parts);
    }

    void BuildMenu(Control root)
    {
        _menu = new PanelContainer { Visible = false };
        Pin(_menu, root, 0.5f, 0.5f, 0);
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(280, 0) };
        _menu.AddChild(column);
        void Item(string text, Action action) => column.AddChild(MakeButton(text, () => { _menu.Visible = false; action(); }));
        Item("Resume", () => { });
        Item("Save (F5)", () => _main.Save());
        Item("Load (F9)", () => _main.Load());
        Item("New sandbox, same map", () => _main.StartSetup("sandbox"));
        Item("New sandbox, random map", () => _main.StartSetup("sandbox", (int)(Time.GetUnixTimeFromSystem() % 100000)));
        Item("Buildup operation (outposts and raids)", () => _main.StartSetup("operation"));
        Item("Skirmish (combat test)", () => _main.StartSetup("skirmish"));
        Item("Stress test (1,000 units)", () => _main.StartSetup("stress_1000"));
        Item("End battle and see the result", () => _sim.Withdraw());
        Item("Quit", () => GetTree().Quit());
    }

    public void ToggleMenu() => _menu.Visible = !_menu.Visible;

    public void Message(string text)
    {
        _message.Text = text;
        _messageUntil = _now + 4;
    }

    /// <summary>Pops up a list of goods at the mouse; what the origin has most of comes first.</summary>
    public void AskForGood(Building origin, Action<int> chosen)
    {
        _onGood = chosen;
        GoodMenu.Clear();
        foreach (int g in Enumerable.Range(0, _sim.Data.Goods.Count).OrderByDescending(g => origin.Stock[g]))
            GoodMenu.AddItem($"{_sim.Data.Goods[g].Name} ({origin.Stock[g]:0} in stock)", g);
        GoodMenu.ResetSize();
        GoodMenu.Position = (Vector2I)GetViewport().GetMousePosition();
        GoodMenu.Popup();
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

        var selected = _input.SelectedBuilding;
        var hub = selected is { Owner: Owners.Player, Hub: { } own } ? own : _sim.Hubs.First(h => h.Owner == Owners.Player);
        _hubName.Text = _sim.Def(hub).Name;
        for (int g = 0; g < _stock.Length; g++)
        {
            _stock[g].Text = $"{hub.Stock[g]:0}";
            _stock[g].Modulate = hub.Stock[g] >= hub.Capacity - 0.5f ? Warn : hub.Stock[g] < 0.5f ? Dim : Colors.White;
        }
        _power.Text = $"Power {hub.PowerDemand:0}/{hub.PowerSupply:0}";
        _power.Modulate = hub.PowerDemand > hub.PowerSupply + 0.01f ? Warn : Colors.White;
        int seconds = (int)(_sim.State.Tick * BattleSim.TickSeconds);
        _clock.Text = $"{seconds / 60:00}:{seconds % 60:00}" + (_sim.State.Outposts > 0 ? $"   Outposts {_sim.OutpostsLeft}" : "");
        _pause.SetPressedNoSignal(_main.Paused);
        foreach (var (b, speed) in _speedButtons) b.SetPressedNoSignal(!_main.Paused && _main.Speed == speed);
        foreach (var (b, active) in _toolButtons) b.SetPressedNoSignal(active());
        if (_sim.State.RoadStalled && _message.Text == "") Message("Road building is waiting for steel");
        else if (_sim.State.RoadQueue.Count > 0 && _message.Text == "" && !Enumerable.Range(0, _sim.State.UnitCount).Any(i => _sim.State.Units[i].BuildJob == BattleSim.RoadJob))
            Message("The planned road is waiting for an engineering vehicle");
        if (_perf.Visible) _perf.Text = _main.PerformanceText();
        UpdateFuelWarning();
        UpdateAlert();
        UpdateSelection(selected);
        UpdateCompanies();
    }

    void UpdateAlert()
    {
        var alerts = _main.Alerts;
        if (alerts.Count > _alerted) AudioDirector.Current?.Play("ui_alert");
        _alerted = alerts.Count;
        bool fresh = alerts.Count > 0 && (_sim.State.Tick - alerts.Tick) * BattleSim.TickSeconds < 10;
        _alert.Text = fresh ? $"{alerts.Text} (J to look)" : "";
    }

    /// <summary>Warns about vehicles that are low and have nowhere to fill up where they are.</summary>
    void UpdateFuelWarning()
    {
        int low = 0, empty = 0;
        for (int i = 0; i < _sim.State.UnitCount; i++)
        {
            ref var u = ref _sim.State.Units[i];
            if (!_sim.IsLowOnFuel(u) || _sim.CanRefuel(u)) continue;
            low++;
            if (_sim.IsOutOfFuel(u)) empty++;
        }
        _fuelWarning.Text = low == 0 ? "" : $"Low fuel: {low} vehicle{(low == 1 ? "" : "s")}" + (empty == 0 ? "" : $", {empty} out and crawling");

        int dry = 0, silent = 0;
        for (int i = 0; i < _sim.State.UnitCount; i++)
        {
            ref var u = ref _sim.State.Units[i];
            if (!_sim.IsLowOnAmmo(u) || _sim.CanRearm(u)) continue;
            dry++;
            if (!_sim.CanFire(u)) silent++;
        }
        if (dry > 0) _fuelWarning.Text += (_fuelWarning.Text == "" ? "" : "\n") + $"Low ammunition: {dry} vehicle{(dry == 1 ? "" : "s")}" + (silent == 0 ? "" : $", {silent} can't fire");
        if (_warnedAmmo >= 0 && dry > _warnedAmmo) AudioDirector.Current?.Play("ui_alert");
        _warnedAmmo = dry;
        // Sound when it gets worse, not for what a loaded battle already had.
        if (_warned >= 0 && low > _warned) AudioDirector.Current?.Play("ui_alert");
        _warned = low;

        int cut = 0;
        for (int i = 0; i < _sim.State.UnitCount; i++)
        {
            ref var u = ref _sim.State.Units[i];
            if (u.Owner == Owners.Player && _sim.IsOutOfNetwork(u)) cut++;
        }
        if (cut > 0) _fuelWarning.Text += (_fuelWarning.Text == "" ? "" : "\n") + $"Out of network: {cut} robot{(cut == 1 ? " takes" : "s take")} no orders";
    }

    /// <summary>The panel's rows are rebuilt only when what they show changes shape; numbers update in place.</summary>
    void UpdateSelection(Building? b)
    {
        var routes = b == null ? new List<ConvoyRoute>() : _sim.State.Routes.Where(r => r.From == b.Id || r.To == b.Id).ToList();
        bool launching = _input.Units.Any(id => _sim.UnitIndex(id) is >= 0 and var i && _sim.IsLauncher(_sim.State.Units[i]));
        string key = b != null ? $"b{b.Id} {b.Complete} {string.Join(",", routes.Select(r => r.Id))}" : _input.Units.Count > 0 ? (launching ? "units with launchers" : "units") : "";
        if (key != _selectionKey)
        {
            _selectionKey = key;
            foreach (var c in _selection.GetChildren()) { _selection.RemoveChild(c); c.QueueFree(); }
            _selectionPanel.Visible = key != "";
            _updateSelection = b != null ? ShowBuilding(b, routes) : key != "" ? ShowUnits() : null;
            _selectionPanel.ResetSize();
        }
        _updateSelection?.Invoke();
    }

    Action ShowUnits()
    {
        var text = MakeLabel("");
        _selection.AddChild(text);
        _selection.AddChild(MakeLabel("Right-click to move or attack, F to attack-move, X to stop", Dim));
        if (_input.Units.Any(id => _sim.UnitIndex(id) is >= 0 and var i && _sim.IsEngineer(_sim.State.Units[i])))
            _selection.AddChild(MakeLabel("Right-click a construction site or planned road to work on it", Dim));
        if (_input.Units.Any(id => _sim.UnitIndex(id) is >= 0 and var i && _sim.IsLauncher(_sim.State.Units[i])))
            _selection.AddChild(MakeButton("Drone strike (G)", () => _input.SetTool(Tool.Strike), "Send a salvo to hunt an area."));
        return () => text.Text = string.Join("\n", _input.Units.Select(_sim.UnitIndex).Where(i => i >= 0)
            .GroupBy(i => _sim.State.Units[i].Type).OrderBy(g => g.Key).Select(g => $"{g.Count()} × {_sim.Data.Units[g.Key].Name}{ConditionText(g.ToList())}{FuelText(g.ToList())}"));
    }

    string ConditionText(List<int> units)
    {
        var text = $"   health {units.Average(i => _sim.State.Units[i].Health) * 100:0}%";
        var armed = units.Where(i => _sim.UsesAmmo(_sim.State.Units[i])).ToList();
        int cut = units.Count(i => _sim.IsOutOfNetwork(_sim.State.Units[i]));
        if (cut > 0) text = $"   {cut} out of network" + text;
        var racks = units.Where(i => _sim.IsLauncher(_sim.State.Units[i])).ToList();
        if (racks.Count > 0) text += $"   drones {racks.Sum(i => (int)_sim.State.Units[i].Drones)}/{racks.Sum(i => (int)_sim.Stats.Units[_sim.State.Units[i].Type].DroneCapacity)}";
        var builders = units.Where(i => _sim.IsEngineer(_sim.State.Units[i])).ToList();
        if (builders.Count > 0) text += $"   {builders.Count(i => _sim.State.Units[i].BuildJob != 0)} of {builders.Count} on a job";
        var tenders = units.Where(i => _sim.IsTender(_sim.State.Units[i].Type)).ToList();
        if (tenders.Count > 0) text += $"   load {tenders.Average(i => _sim.LoadShare(_sim.State.Units[i])) * 100:0}%";
        return armed.Count == 0 ? text : text + $"   ammo {armed.Average(i => _sim.AmmoShare(_sim.State.Units[i])) * 100:0}%";
    }

    string FuelText(List<int> units)
    {
        var burning = units.Where(i => _sim.BurnsFuel(_sim.State.Units[i])).ToList();
        if (burning.Count == 0) return "";
        float average = burning.Average(i => _sim.FuelShare(_sim.State.Units[i]));
        int empty = burning.Count(i => _sim.IsOutOfFuel(_sim.State.Units[i]));
        int filling = burning.Count(i => _sim.FuelShare(_sim.State.Units[i]) < 0.98f && _sim.CanRefuel(_sim.State.Units[i]));
        return $"   fuel {average * 100:0}%" + (empty > 0 ? $", {empty} out" : "") + (filling > 0 ? $", {filling} refueling" : "");
    }

    Action ShowBuilding(Building b, List<ConvoyRoute> routes)
    {
        var def = _sim.Def(b);
        var updates = new List<Action>();
        var title = MakeLabel(def.Name);
        title.AddThemeFontSizeOverride("font_size", 20);
        _selection.AddChild(title);
        var status = MakeLabel("", Dim);
        _selection.AddChild(status);
        if (b.Owner != Owners.Player)
        {
            title.Text = "Enemy " + def.Name.ToLowerInvariant();
            return () => status.Text = $"Health {b.Health * 100:0}%";
        }
        updates.Add(() => status.Text = StatusLine(b) + (b.Health < 1 ? $"\nDamaged: health {b.Health * 100:0}%" : ""));

        if (b.Complete && def.Produces.Count > 0)
        {
            var row = new HFlowContainer();
            _selection.AddChild(row);
            foreach (string id in def.Produces)
            {
                int type = _sim.Data.Unit(id);
                row.AddChild(MakeButton("+ " + _sim.Data.Units[type].Name, () =>
                {
                    if (_sim.QueueUnit(b.Id, type, Owners.Player) is { } error) Message(error);
                }, "Cost: " + CostText(_sim.Stats.UnitCosts[type]) + "\n" + UnitStatsText(type)));
            }
            var queue = MakeLabel("", Dim);
            _selection.AddChild(queue);
            updates.Add(() => queue.Text = b.Queue.Count == 0 ? "Nothing in the build queue"
                : $"Building {_sim.Data.Units[b.Queue[0]].Name} ({(b.QueuePaid ? $"{b.QueueProgress * 100:0}%" : "waiting for materials")}), {b.Queue.Count - 1} more queued");
        }

        if (b.Complete && def.Hub != null)
        {
            var trucks = MakeLabel("", Dim);
            _selection.AddChild(trucks);
            updates.Add(() => trucks.Text = $"Trucks here: {_sim.CountTrucks(Owners.Player, u => u.Dock == b.Id)}   Idle in all bases: {_sim.CountTrucks(Owners.Player, u => u.Job == TruckJob.None)}");
            if (def.Hub.Radius > 0) _selection.AddChild(MakeLabel($"Vehicles within {_sim.Stats.Buildings[b.Type].HubRadius:0} m refuel from this stock", Dim));
            foreach (var r in routes) updates.Add(RouteRow(r, b));
            _selection.AddChild(MakeButton("New convoy route from here (C)", () => _input.SetTool(Tool.RouteFrom)));
        }
        if (def.Buildable) _selection.AddChild(MakeButton("Demolish", () => { _sim.Demolish(b.Id, Owners.Player); _input.Select(0); }, "Delete"));
        return () => { foreach (var u in updates) u(); };
    }

    string StatusLine(Building b)
    {
        string status = BuildingsView.StatusText(b.Status);
        status = char.ToUpperInvariant(status[0]) + status[1..];
        if (!b.Complete) return b.Paid ? $"{status}, {b.Progress * 100:0}%" : $"{status}: needs {CostText(_sim.Stats.Buildings[b.Type].Cost)}";
        if (_sim.Def(b).Hub != null) return $"Holds up to {b.Capacity:0} of each good";
        if (_sim.Stats.Buildings[b.Type].Recipe is { } recipe)
        {
            if (b.Working) status += $", {b.RecipeProgress * 100:0}%";
            if (recipe.Deposit != null) status += $" ({_sim.DepositShare(b) * 100:0}% of the site is on the deposit)";
        }
        return status;
    }

    Action RouteRow(ConvoyRoute r, Building shownFor)
    {
        var row = new HBoxContainer();
        _selection.AddChild(row);
        row.AddChild(Swatch(r.Good));
        bool outgoing = r.From == shownFor.Id;
        var other = _sim.FindBuilding(outgoing ? r.To : r.From)!;
        string place = other.EntryPoint?.Replace('_', ' ') ?? _sim.Def(other).Name;
        var text = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        row.AddChild(text);
        row.AddChild(MakeButton("−", () => _sim.SetRouteTrucks(r.Id, r.Trucks - 1, Owners.Player), "Fewer trucks"));
        row.AddChild(MakeButton("+", () => _sim.SetRouteTrucks(r.Id, r.Trucks + 1, Owners.Player), "More trucks"));
        row.AddChild(MakeButton("✕", () => _sim.DeleteRoute(r.Id, Owners.Player), "Remove route"));
        return () =>
        {
            int working = _sim.CountTrucks(Owners.Player, u => u.Route == r.Id);
            string state = r.Status switch
            {
                RouteStatus.NoTrucks => "no idle trucks",
                RouteStatus.NoRoad => "no road",
                RouteStatus.OriginEmpty => "nothing to load",
                RouteStatus.DestinationFull => "destination full",
                _ => $"{r.Delivered:0} delivered",
            };
            text.Text = $"{_sim.Data.Goods[r.Good].Name} {(outgoing ? "to" : "from")} {place}\n{working}/{r.Trucks} trucks, {state}";
            text.Modulate = r.Status == RouteStatus.Ok ? Colors.White : Warn;
        };
    }
}
