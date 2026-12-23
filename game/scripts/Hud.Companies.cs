using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

// The panel with a company's details: its support vehicles, its roster, and its supply line.
public partial class Hud
{
    static readonly Vector2 VehicleSlotSize = new(118, 92);

    Control _companyShade = null!;
    Label _companyTitle = null!, _companySize = null!;
    HFlowContainer _slots = null!;
    VBoxContainer _roster = null!;
    readonly List<Action> _rosterUpdates = new();
    /// <summary>The types listed while the panel is open: one emptied by mistake keeps its row, so it can be refilled.</summary>
    readonly SortedSet<int> _rosterTypes = new();
    int _company;
    string _rosterKey = "";

    /// <summary>The number of the company whose panel is open, or 0.</summary>
    public int OpenCompany => _company;

    /// <summary>The key that selects a company: 1 to 9, then 0 for the tenth.</summary>
    static string KeyName(int number) => (number % 10).ToString();

    static Color LevelColor(int level) => Widgets.LevelColor(level);

    void BuildCompanyPanel(Control root)
    {
        _companyShade = new ColorRect { Color = new Color(0, 0, 0, 0.35f), Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        root.AddChild(_companyShade);
        _companyShade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Back with { A = 0.86f }, 18, 14, new Color(1, 1, 1, 0.85f), Side.Left));
        Pin(panel, _companyShade, 0.5f, 0.5f, 0, 0);
        var column = Ui.Spaced(new VBoxContainer(), 12);
        column.CustomMinimumSize = new Vector2(900, 0);
        panel.AddChild(column);

        var header = Ui.Spaced(new HBoxContainer(), 12);
        column.AddChild(header);
        _companyTitle = Ui.Text("", 24);
        header.AddChild(_companyTitle);
        _companySize = Ui.Text("", 17, Ui.Dim);
        _companySize.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        header.AddChild(_companySize);
        void Act(string name, string text, string icon, Action action, string tip)
        {
            var b = Ui.Button(text, action, tip);
            b.Name = name;
            b.Icon = Ui.Icon(icon, 18);
            header.AddChild(b);
        }
        Act("CompanyLine", "Convoys", "route", () =>
        {
            if (_sim.CompanyLine(_company) is not { } route) return;
            CloseCompany();
            _input.SelectRoute(route.Id);
        }, "Design the convoys that bring this company fuel and ammunition.");
        Act("Disband", "Disband", "demolish", () => { _sim.Disband(_company, Owners.Player); CloseCompany(); }, "The vehicles stay where they are, in no company.");
        header.AddChild(Ui.Glyph("CloseCompany", "close", 18, CloseCompany, "Close (Esc)"));

        // Support vehicles have places of their own: one for each, filled or waiting to be.
        _slots = Ui.Spaced(new HFlowContainer(), 8);
        column.AddChild(_slots);

        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 460), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        column.AddChild(scroll);
        _roster = Ui.Spaced(new VBoxContainer(), 10);
        _roster.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll.AddChild(_roster);
    }

    public void ShowCompany(int number)
    {
        _company = number;
        _rosterTypes.Clear();
        _rosterKey = "";
        _companyShade.Visible = true;
        UpdateRoster();
    }

    public void CloseCompany()
    {
        _company = 0;
        _companyShade.Visible = false;
    }

    void UpdateRoster()
    {
        var members = _sim.CompanyMembers(_company, Owners.Player);
        if (members.Count == 0) { CloseCompany(); return; }
        foreach (int id in members)
            if (_sim.State.Units[_sim.UnitIndex(id)].Type is var t && !HasSlots(t)) _rosterTypes.Add(t);
        _companyTitle.Text = $"Company {KeyName(_company)}";
        _companySize.Text = $"{members.Count} vehicle{(members.Count == 1 ? "" : "s")}";

        // Types it has none of yet, as long as the player owns some.
        var others = Enumerable.Range(0, _sim.State.UnitCount).Select(i => _sim.State.Units[i]).Where(u => u.Owner == Owners.Player).Select(u => u.Type).Distinct()
            .Where(t => !HasSlots(t) && !_sim.IsTruck(t) && !_rosterTypes.Contains(t)).Order().ToList();
        // The electronic warfare vehicles get their places as soon as the player has one.
        var warfare = Enumerable.Range(0, _sim.Data.Units.Count).Where(t => _sim.Data.Units[t].Role is "jammer" or "signals" && Owned(t));
        string key = $"{string.Join(",", members)} + {string.Join(",", others)} + {string.Join(",", warfare)}";
        if (key != _rosterKey)
        {
            _rosterKey = key;
            Ui.Clear(_roster);
            Ui.Clear(_slots);
            _rosterUpdates.Clear();
            foreach (string role in new[] { "command", "tanker", "ammo", "maintenance", "jammer", "signals" }) SupportSlots(role, members);
            foreach (int type in _rosterTypes) RosterGroup(type, members.Where(id => _sim.State.Units[_sim.UnitIndex(id)].Type == type).ToList());
            if (others.Count > 0)
            {
                _roster.AddChild(Ui.Text("Other vehicles", 17, Ui.Dim));
                var row = Ui.Spaced(new HFlowContainer(), 8);
                _roster.AddChild(row);
                foreach (int type in others) AddSlot(row, $"Add{type}", type, picture: true);
            }
        }
        foreach (var update in _rosterUpdates) update();
    }

    bool HasSlots(int type) => _sim.CompanyLimit(type) < int.MaxValue;

    void SupportSlots(string role, List<int> members)
    {
        for (int type = 0; type < _sim.Data.Units.Count; type++)
        {
            if (_sim.Data.Units[type].Role != role) continue;
            // The electronic warfare vehicles only take up room once the player has one.
            if (role is "jammer" or "signals" && !Owned(type)) continue;
            var filled = members.Where(id => _sim.State.Units[_sim.UnitIndex(id)].Type == type).ToList();
            for (int n = 0; n < _sim.CompanyLimit(type); n++)
            {
                if (n < filled.Count) VehicleSlot(_slots, filled[n]);
                else AddSlot(_slots, $"Slot{type}_{n}", type, picture: true);
            }
        }
    }

    /// <summary>Whether a type is worth a line in a list: a variant, or what only variants need, once the player has one.</summary>
    bool Offered(int type) => _sim.Data.Units[type] is { VariantOf: null, Role: not "battery" } || Owned(type);

    bool Owned(int type) => _sim.State.Units.Take(_sim.State.UnitCount).Any(u => u.Owner == Owners.Player && u.Type == type);

    void RosterGroup(int type, List<int> ids)
    {
        var title = Ui.Text($"{ids.Count} × {_sim.Data.Units[type].Name}", 17);
        title.TooltipText = UnitStatsText(type);
        title.MouseFilter = Control.MouseFilterEnum.Stop;
        _roster.AddChild(title);
        var row = Ui.Spaced(new HFlowContainer(), 8);
        _roster.AddChild(row);
        foreach (int id in ids) VehicleSlot(row, id);
        AddSlot(row, $"Add{type}", type, picture: false);
    }

    /// <summary>An open place: takes in the nearest unassigned vehicle of the type.</summary>
    void AddSlot(Container into, string name, int type, bool picture)
    {
        int company = _company;
        var (button, column) = Ui.Slot(name, VehicleSlotSize, () =>
        {
            if (_sim.Reinforce(company, type, Owners.Player) is { } error) Message(error);
            _nextUpdate = 0;
        });
        into.AddChild(button);
        column.AddThemeConstantOverride("separation", 8);
        if (picture) column.AddChild(Ui.Picture(Ui.UnitIcon(_sim.Data.Units[type]), 28, Ui.Dim));
        column.AddChild(Ui.Picture("plus", picture ? 18 : 28));
        string what = _sim.Data.Units[type].Name.ToLowerInvariant();
        _rosterUpdates.Add(() =>
        {
            button.Disabled = _sim.NearestUnassigned(company, type, Owners.Player) == 0;
            column.Modulate = button.Disabled ? Ui.Faint : Colors.White;
            button.TooltipText = button.Disabled ? $"No unassigned {what} is available" : $"Add the nearest unassigned {what}";
        });
    }

    /// <summary>A vehicle in the company: its condition as bars, and a cross to take it out.</summary>
    void VehicleSlot(Container into, int id)
    {
        int type = _sim.State.Units[_sim.UnitIndex(id)].Type;
        bool tender = _sim.IsTender(type);
        var slot = new Control { CustomMinimumSize = VehicleSlotSize, MouseFilter = Control.MouseFilterEnum.Stop };
        slot.Draw += () =>
        {
            slot.DrawRect(new Rect2(Vector2.Zero, slot.Size), new Color(0, 0, 0, 0.25f));
            Ui.Corners(slot, Ui.Dim);
        };
        into.AddChild(slot);
        var column = Ui.Spaced(new VBoxContainer(), 4);
        column.Alignment = BoxContainer.AlignmentMode.End;
        slot.AddChild(column);
        column.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, Control.LayoutPresetMode.Minsize, 7);
        var picture = Ui.Picture(Ui.UnitIcon(_sim.Data.Units[type]), 32);
        column.AddChild(picture);
        Meter Bar(Color color)
        {
            var m = new Meter(color, 0, 4);
            column.AddChild(m);
            return m;
        }
        // A field maintenance vehicle has a bar for each of its two goods.
        var kit = _sim.IsRepairer(type) ? _sim.Data.Units[type].Tender : null;
        Color Of(string good) => Ui.GoodColor(_sim.Data.Goods[_sim.Data.Good(good)]);
        var loadColor = kit != null ? Of(kit.Good) : tender ? LoadColor : _sim.Data.Units[type].Drones != null ? DroneColor : AmmoColor;
        Meter health = Bar(Ui.Health), fuel = Bar(FuelColor), load = Bar(loadColor);
        var second = kit != null ? Bar(Of(kit.Good2!)) : null;

        var remove = Ui.Glyph($"Remove{id}", "close", 10, () => { _sim.RemoveFromCompany(id, Owners.Player); _input.Units.Remove(id); _nextUpdate = 0; }, "Take it out of the company");
        slot.AddChild(remove);
        remove.AnchorLeft = remove.AnchorRight = 1;
        remove.GrowHorizontal = Control.GrowDirection.Begin;
        var state = Ui.Picture("overlay_network", 14);
        slot.AddChild(state);
        state.Position = new Vector2(6, 6);

        _rosterUpdates.Add(() =>
        {
            if (_sim.UnitIndex(id) is not (>= 0 and var i)) return;
            var u = _sim.State.Units[i];
            bool launcher = _sim.IsLauncher(u), loaded = launcher || tender || _sim.UsesAmmo(u);
            float share = kit != null ? u.Store / kit.Capacity : tender ? _sim.LoadShare(u) : launcher ? u.Drones / _sim.StatsFor(Owners.Player).Units[type].DroneCapacity : _sim.AmmoShare(u);
            int level = tender ? (_sim.TenderEmpty(u) ? 2 : _sim.LoadShare(u) < 0.25f ? 1 : 0) : _sim.AmmoLevel(u);
            health.Set(u.Health);
            bool electric = _sim.RunsOnCharge(u);
            int driven = Mathf.Max(_sim.FuelLevel(u), _sim.ChargeLevel(u));
            fuel.Visible = electric || _sim.BurnsFuel(u);
            fuel.Set(electric ? _sim.ChargeShare(u) : _sim.FuelShare(u), driven == 2 ? Ui.Alarm : electric ? ChargeColor : FuelColor);
            load.Visible = loaded;
            load.Set(share, level == 2 && kit == null ? Ui.Alarm : loadColor);
            second?.Set(u.Store2 / kit!.Capacity2);
            picture.Modulate = LevelColor(Mathf.Max(u.Health < 0.5f ? 1 : 0, Mathf.Max(driven, level)));

            // The one thing most worth knowing about it, as an icon.
            var (icon, color, text) = NetworkNote(u) is { } network ? network
                : u.Route != 0 ? ("route", LoadColor, ": in the supply convoy")
                : FetchNote(u) is { } fetch ? fetch
                : MaintenanceNote(u) is { } busy ? ("wrench", busy.Color, ": " + char.ToLowerInvariant(busy.Text[0]) + busy.Text[1..])
                : u.Resupplying ? ("overlay_supply", Ui.Warn, ": off to refill")
                : u.Serving ? ("overlay_supply", Ui.Health, ": supplying") : ("", Colors.White, "");
            state.Visible = icon != "";
            if (icon != "") { state.Texture = Ui.Icon(icon, 14); state.Modulate = color; }
            slot.TooltipText = _sim.Data.Units[type].Name + text + $"\nHealth {u.Health * 100:0}%" + (electric ? $"\nCharge {_sim.ChargeShare(u) * 100:0}%" : _sim.BurnsFuel(u) ? $"\nFuel {_sim.FuelShare(u) * 100:0}%" : "")
                + (kit != null ? $"\nSteel {Mathf.Floor(u.Store):0}/{kit.Capacity:0}\nParts {Mathf.Floor(u.Store2):0}/{kit.Capacity2:0}"
                    : launcher ? $"\nDrones {(int)u.Drones}" : loaded ? $"\n{(tender ? "Load" : "Ammunition")} {share * 100:0}%" : "");
        });
    }
}
