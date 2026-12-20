using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

// The company cards along the bottom of the screen, and the panel that opens from a card's corner.
public partial class Hud
{
    static readonly Color Empty = new(1, 0.45f, 0.38f);

    HBoxContainer _cards = null!;
    readonly Dictionary<int, Action> _cardUpdates = new();
    string _cardKey = "";

    Control _companyShade = null!;
    Label _companyTitle = null!;
    HBoxContainer _slots = null!;
    VBoxContainer _roster = null!;
    readonly List<Action> _rosterUpdates = new();
    /// <summary>The types listed while the panel is open: one emptied by mistake keeps its header, so it can be refilled.</summary>
    readonly SortedSet<int> _rosterTypes = new();
    int _company;
    string _rosterKey = "";

    /// <summary>The number of the company whose panel is open, or 0.</summary>
    public int OpenCompany => _company;

    /// <summary>The key that selects a company: 1 to 9, then 0 for the tenth.</summary>
    static string KeyName(int number) => (number % 10).ToString();

    static Color LevelColor(int level) => level == 2 ? Empty : level == 1 ? Warn : Colors.White;

    void BuildCompanyPanel(Control root)
    {
        _companyShade = new ColorRect { Color = new Color(0, 0, 0, 0.45f), Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        root.AddChild(_companyShade);
        _companyShade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var panel = new PanelContainer();
        Pin(panel, _companyShade, 0.5f, 0.5f, 0);
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(900, 0) };
        panel.AddChild(column);

        var header = new HBoxContainer();
        column.AddChild(header);
        _companyTitle = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _companyTitle.AddThemeFontSizeOverride("font_size", 22);
        header.AddChild(_companyTitle);
        header.AddChild(MakeButton("✕", CloseCompany, "Esc"));

        // Support vehicles have places of their own: one card for each, filled or waiting to be.
        _slots = new HBoxContainer();
        column.AddChild(_slots);

        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 360), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        column.AddChild(scroll);
        _roster = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        scroll.AddChild(_roster);

        column.AddChild(MakeButton("Disband company", () => { _sim.Disband(_company, Owners.Player); CloseCompany(); },
            "The vehicles stay where they are, in no company."));
    }

    public void ShowCompany(int number)
    {
        _company = number;
        _rosterTypes.Clear();
        _rosterKey = "";
        _companyShade.Visible = true;
        _nextUpdate = 0;
        UpdateCompanies();
    }

    public void CloseCompany()
    {
        _company = 0;
        _companyShade.Visible = false;
    }

    void UpdateCompanies()
    {
        var companies = Enumerable.Range(1, BattleSim.MaxCompanies)
            .Select(n => (Number: n, Members: _sim.CompanyMembers(n, Owners.Player))).Where(c => c.Members.Count > 0).ToList();

        string key = string.Join(" ", companies.Select(c => c.Number));
        if (key != _cardKey)
        {
            _cardKey = key;
            foreach (var c in _cards.GetChildren()) { _cards.RemoveChild(c); c.QueueFree(); }
            _cardUpdates.Clear();
            foreach (var (number, _) in companies) _cardUpdates[number] = CompanyCard(number);
        }
        foreach (var update in _cardUpdates.Values) update();

        if (_company != 0) UpdateRoster();
    }

    Action CompanyCard(int number)
    {
        var card = MakeButton("", () => _input.SelectCompany(number), $"Company {KeyName(number)}: press {KeyName(number)} to select it", toggle: true);
        card.Name = $"Company{number}";
        card.CustomMinimumSize = new Vector2(116, 74);
        _cards.AddChild(card);

        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 0);
        card.AddChild(column);
        column.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        column.OffsetLeft = 8;
        column.OffsetTop = 3;
        var title = MakeLabel(KeyName(number));
        title.AddThemeFontSizeOverride("font_size", 20);
        var size = MakeLabel("");
        size.AddThemeFontSizeOverride("font_size", 14);
        var warnings = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var fuel = MakeLabel("Fuel");
        var ammo = MakeLabel("Ammo");
        foreach (var l in new[] { fuel, ammo }) { l.AddThemeFontSizeOverride("font_size", 14); warnings.AddChild(l); }
        column.AddChild(title);
        column.AddChild(size);
        column.AddChild(warnings);

        // The maximize corner: two brackets, drawn rather than a glyph the font may lack.
        var open = MakeButton("", () => ShowCompany(number), "Details");
        open.Name = "Open";
        card.AddChild(open);
        open.AnchorLeft = open.AnchorRight = 1;
        open.OffsetLeft = -26;
        open.OffsetTop = 3;
        open.OffsetRight = -3;
        open.OffsetBottom = 26;
        open.Draw += () =>
        {
            var c = new Color(1, 1, 1, 0.85f);
            open.DrawPolyline(new[] { new Vector2(12, 6), new Vector2(17, 6), new Vector2(17, 11) }, c, 2);
            open.DrawPolyline(new[] { new Vector2(6, 12), new Vector2(6, 17), new Vector2(11, 17) }, c, 2);
        };

        return () =>
        {
            var units = _sim.CompanyMembers(number, Owners.Player).Select(_sim.UnitIndex).Where(i => i >= 0).ToList();
            if (units.Count == 0) return;
            float health = units.Average(i => _sim.State.Units[i].Health);
            size.Text = $"{units.Count} · {health * 100:0}%";
            size.Modulate = health < 0.5f ? Warn : Colors.White;
            int lowFuel = units.Max(i => _sim.FuelLevel(_sim.State.Units[i])), lowAmmo = units.Max(i => _sim.AmmoLevel(_sim.State.Units[i]));
            fuel.Visible = lowFuel > 0;
            fuel.Modulate = LevelColor(lowFuel);
            ammo.Visible = lowAmmo > 0;
            ammo.Modulate = LevelColor(lowAmmo);
            card.SetPressedNoSignal(_input.Units.SetEquals(units.Select(i => _sim.State.Units[i].Id)));
        };
    }

    void UpdateRoster()
    {
        var members = _sim.CompanyMembers(_company, Owners.Player);
        if (members.Count == 0) { CloseCompany(); return; }
        foreach (int id in members)
            if (_sim.State.Units[_sim.UnitIndex(id)].Type is var t && !HasSlots(t)) _rosterTypes.Add(t);
        _companyTitle.Text = $"Company {KeyName(_company)}: {members.Count} vehicle{(members.Count == 1 ? "" : "s")}";

        string key = string.Join(",", members);
        if (key != _rosterKey)
        {
            _rosterKey = key;
            foreach (var c in _roster.GetChildren()) { _roster.RemoveChild(c); c.QueueFree(); }
            _rosterUpdates.Clear();
            foreach (var c in _slots.GetChildren()) { _slots.RemoveChild(c); c.QueueFree(); }
            foreach (string role in new[] { "command", "tanker", "ammo" }) SupportSlots(role, members);
            foreach (int type in _rosterTypes) RosterGroup(type, members.Where(id => _sim.State.Units[_sim.UnitIndex(id)].Type == type).ToList());
        }
        foreach (var update in _rosterUpdates) update();
    }

    bool HasSlots(int type) => _sim.CompanyLimit(type) < int.MaxValue;

    static string SlotTitle(string role) => role == "command" ? "Command" : role == "tanker" ? "Fuel tanker" : "Supply truck";

    void SupportSlots(string role, List<int> members)
    {
        for (int type = 0; type < _sim.Data.Units.Count; type++)
        {
            if (_sim.Data.Units[type].Role != role) continue;
            var filled = members.Where(id => _sim.State.Units[_sim.UnitIndex(id)].Type == type).ToList();
            for (int n = 0; n < _sim.CompanyLimit(type); n++)
            {
                if (n < filled.Count) FilledSlot(SlotTitle(role), filled[n]);
                else EmptySlot(SlotTitle(role), type, n);
            }
        }
    }

    void EmptySlot(string title, int type, int n)
    {
        int company = _company;
        var button = MakeButton("", () =>
        {
            if (_sim.Reinforce(company, type, Owners.Player) is { } error) Message(error);
            _nextUpdate = 0;
        });
        button.Name = $"Slot{type}_{n}";
        button.CustomMinimumSize = new Vector2(124, 108);
        _slots.AddChild(button);
        _rosterUpdates.Add(() =>
        {
            button.Disabled = _sim.NearestUnassigned(company, type, Owners.Player) == 0;
            button.Text = $"{title}\n\n" + (button.Disabled ? "None free" : "+ Add");
            button.TooltipText = button.Disabled ? $"No unassigned {title.ToLowerInvariant()} is available" : $"Add the nearest unassigned {title.ToLowerInvariant()}";
        });
    }

    void FilledSlot(string title, int id)
    {
        var card = new PanelContainer { CustomMinimumSize = new Vector2(124, 108) };
        _slots.AddChild(card);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 0);
        card.AddChild(column);
        var header = new HBoxContainer();
        column.AddChild(header);
        var name = new Label { Text = title, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        name.AddThemeFontSizeOverride("font_size", 14);
        header.AddChild(name);
        var remove = MakeButton("✕", () => { _sim.RemoveFromCompany(id, Owners.Player); _input.Units.Remove(id); _nextUpdate = 0; }, "Take it out of the company");
        remove.Name = $"Remove{id}";
        remove.AddThemeFontSizeOverride("font_size", 11);
        header.AddChild(remove);
        Label Line()
        {
            var l = new Label();
            l.AddThemeFontSizeOverride("font_size", 13);
            column.AddChild(l);
            return l;
        }
        Label health = Line(), fuel = Line(), load = Line(), state = Line();
        _rosterUpdates.Add(() =>
        {
            if (_sim.UnitIndex(id) is not (>= 0 and var i)) return;
            ref var u = ref _sim.State.Units[i];
            health.Text = $"Health {u.Health * 100:0}%";
            health.Modulate = u.Health < 0.5f ? Warn : Colors.White;
            fuel.Text = $"Own fuel {_sim.FuelShare(u) * 100:0}%";
            fuel.Modulate = LevelColor(_sim.FuelLevel(u));
            bool tender = _sim.IsTender(u.Type);
            load.Visible = tender;
            load.Text = $"Load {_sim.LoadShare(u) * 100:0}%";
            load.Modulate = LevelColor(u.Store < 1 ? 2 : _sim.LoadShare(u) < 0.25f ? 1 : 0);
            state.Text = u.Resupplying ? "Off to refill" : u.Serving ? "Supplying" : u.Mode == UnitMode.Moving ? "Driving" : tender && u.Store < 1 ? "Empty" : "Ready";
            state.Modulate = u.Resupplying || (tender && u.Store < 1) ? Warn : Dim;
        });
    }

    void RosterGroup(int type, List<int> ids)
    {
        string name = _sim.Data.Units[type].Name;
        var header = new HBoxContainer();
        _roster.AddChild(header);
        var title = MakeLabel($"{name} ({ids.Count})");
        title.TooltipText = UnitStatsText(type);
        title.MouseFilter = Control.MouseFilterEnum.Stop;
        title.AddThemeFontSizeOverride("font_size", 18);
        header.AddChild(title);
        int company = _company;
        var add = MakeButton("+", () =>
        {
            if (_sim.Reinforce(company, type, Owners.Player) is { } error) Message(error);
            _nextUpdate = 0;
        });
        add.Name = $"Add{type}";
        add.CustomMinimumSize = new Vector2(30, 0);
        header.AddChild(add);
        _rosterUpdates.Add(() =>
        {
            add.Disabled = _sim.NearestUnassigned(company, type, Owners.Player) == 0;
            add.TooltipText = add.Disabled ? $"No unassigned {name.ToLowerInvariant()} is available" : $"Add the nearest unassigned {name.ToLowerInvariant()}";
        });

        var rows = new GridContainer { Columns = 5 };
        rows.AddThemeConstantOverride("h_separation", 18);
        _roster.AddChild(rows);
        for (int n = 0; n < ids.Count; n++)
        {
            int id = ids[n], number = n + 1;
            Label Cell(float width)
            {
                var l = new Label { CustomMinimumSize = new Vector2(width, 0) };
                rows.AddChild(l);
                return l;
            }
            Label who = Cell(220), health = Cell(90), fuel = Cell(80), ammo = Cell(100);
            var remove = MakeButton("Remove", () => { _sim.RemoveFromCompany(id, Owners.Player); _input.Units.Remove(id); _nextUpdate = 0; }, "Take it out of the company");
            remove.Name = $"Remove{id}";
            rows.AddChild(remove);
            _rosterUpdates.Add(() =>
            {
                if (_sim.UnitIndex(id) is not (>= 0 and var i)) return;
                ref var u = ref _sim.State.Units[i];
                who.Text = $"{name} {number}" + (_sim.IsOutOfNetwork(u) ? " (out of network)" : "");
                health.Text = $"Health {u.Health * 100:0}%";
                health.Modulate = u.Health < 0.5f ? Warn : Colors.White;
                fuel.Text = _sim.BurnsFuel(u) ? $"Fuel {_sim.FuelShare(u) * 100:0}%" : "Fuel –";
                fuel.Modulate = LevelColor(_sim.FuelLevel(u));
                ammo.Text = _sim.IsLauncher(u) ? $"Drones {(int)u.Drones}" : _sim.UsesAmmo(u) ? $"Ammo {_sim.AmmoShare(u) * 100:0}%" : "Ammo –";
                ammo.Modulate = LevelColor(_sim.AmmoLevel(u));
            });
        }
    }
}
