using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

// Fight mode: the selected vehicles by type, the orders they can be given, and the companies.
public partial class Hud
{
    static readonly Color FuelColor = Color.FromHtml("#F2A93B"), AmmoColor = Color.FromHtml("#B9B45A"), DroneColor = Color.FromHtml("#9DB4C4"), LoadColor = Color.FromHtml("#7FC6DE"), ChargeColor = PowerColor;
    static readonly Vector2 CardSize = new(76, 76);

    /// <summary>The selection by type, as indices; with nothing selected, all the player's vehicles that could be.</summary>
    readonly SortedDictionary<int, List<int>> _groups = new();
    /// <summary>Whether anything is selected, so that the groups are the selection.</summary>
    bool _chosen;

    GridContainer _cards = null!;
    readonly List<Action> _cardUpdates = new();
    string _cardKey = "";

    void GroupUnits()
    {
        _groups.Clear();
        _chosen = _input.Units.Count > 0;
        for (int i = 0; i < _sim.State.UnitCount; i++)
        {
            ref var u = ref _sim.State.Units[i];
            if (_chosen ? !_input.Units.Contains(u.Id) : u.Owner != Owners.Player || _sim.OnHaul(u) || u.Mode == UnitMode.Docked) continue;
            if (!_groups.TryGetValue(u.Type, out var list)) _groups[u.Type] = list = new();
            list.Add(i);
        }
    }

    List<int> Group(int type) => _groups.TryGetValue(type, out var units) ? units : new();

    /// <summary>The company that is selected, whole and alone, or 0.</summary>
    int SelectedCompany()
    {
        if (_input.Units.Count == 0 || _sim.UnitIndex(_input.Units.First()) is not (>= 0 and var i)) return 0;
        int number = _sim.State.Units[i].Company;
        return number > 0 && _input.Units.SetEquals(_sim.CompanyMembers(number, Owners.Player)) ? number : 0;
    }

    /// <summary>Whether any of the selected vehicles is in a company.</summary>
    bool InCompany() => _input.Units.Any(id => _sim.UnitIndex(id) is >= 0 and var i && _sim.State.Units[i].Company > 0);

    // ---- The selection ----

    /// <summary>The bars for one type of vehicle: health, fuel, and what it carries to shoot or to hand out.</summary>
    (string Icon, Color Color, Func<(float Share, string Text, int Level)?> Read)[] Bars(int type)
    {
        (float, string, int)? Percent(Func<Unit, bool> applies, Func<Unit, float> share, Func<Unit, int> level)
        {
            var units = Group(type).Select(i => _sim.State.Units[i]).Where(applies).ToList();
            if (units.Count == 0) return null;
            float average = units.Average(share);
            return (average, $"{average * 100:0}%", units.Max(level));
        }
        (float, string, int)? Drones()
        {
            var units = Group(type);
            if (units.Count == 0) return null;
            int have = units.Sum(i => (int)_sim.State.Units[i].Drones), room = units.Count * (int)_sim.StatsFor(Owners.Player).Units[type].DroneCapacity;
            return (have / Mathf.Max(1f, room), $"{have}/{room}", units.Max(i => _sim.AmmoLevel(_sim.State.Units[i])));
        }
        (float, string, int)? Steel()
        {
            var units = Group(type);
            if (units.Count == 0) return null;
            float have = units.Sum(i => _sim.State.Units[i].Store), room = units.Count * _sim.Data.Rules.Construction.CarrySteel;
            return (have / Mathf.Max(1, room), $"{have:0}/{room:0}", 0);
        }
        // What a field maintenance vehicle has aboard to repair with, one bar for each good.
        (string, Color, Func<(float, string, int)?>) Aboard(string good, float capacity, Func<Unit, float> have)
        {
            return ("good_" + good, Ui.GoodColor(_sim.Data.Goods[_sim.Data.Good(good)]), () =>
            {
                var units = Group(type);
                if (units.Count == 0) return null;
                float sum = units.Sum(i => have(_sim.State.Units[i])), room = units.Count * capacity;
                return (sum / Mathf.Max(1, room), $"{Mathf.Floor(sum):0}/{room:0}", units.Any(i => have(_sim.State.Units[i]) < 1) ? 2 : 0);
            });
        }
        if (_sim.Data.Units[type].Tender is { RepairsTo: > 0 } kit)
            return new[]
            {
                ("health", Ui.Health, () => Percent(u => true, u => u.Health, u => u.Health < 0.5f ? 1 : 0)),
                ("good_fuel", FuelColor, () => Percent(u => _sim.BurnsFuel(u), u => _sim.FuelShare(u), u => _sim.FuelLevel(u))),
                Aboard(kit.Good, kit.Capacity, u => u.Store),
                Aboard(kit.Good2!, kit.Capacity2, u => u.Store2),
            };
        return new (string, Color, Func<(float, string, int)?>)[]
        {
            ("health", Ui.Health, () => Percent(u => true, u => u.Health, u => u.Health < 0.5f ? 1 : 0)),
            // An electric vehicle has its battery where the others have their tank.
            _sim.Data.Units[type].Drive.Supply == BattleSim.ChargeId ? ("charge", ChargeColor, () => Percent(u => _sim.RunsOnCharge(u), u => _sim.ChargeShare(u), u => _sim.ChargeLevel(u)))
                : ("good_fuel", FuelColor, () => Percent(u => _sim.BurnsFuel(u), u => _sim.FuelShare(u), u => _sim.FuelLevel(u))),
            _sim.Data.Units[type].Drones != null ? ("good_strike_drones", DroneColor, Drones)
                // An engineering vehicle shows the steel it has aboard for repairs.
                : _sim.Data.Units[type].Role == "engineer" ? ("good_steel", Ui.GoodColor(_sim.Data.Goods[_sim.Data.Good("steel")]), Steel)
                // What a tanker or supply truck hauls on a line is shown as its load, not what it carries for others.
                : _sim.IsTender(type) ? ("overlay_supply", LoadColor, () => Percent(u => !Hauling(u), u => _sim.LoadShare(u), u => u.Store < 1 ? 2 : 0))
                : ("good_ammunition", AmmoColor, () => Percent(u => _sim.UsesAmmo(u), u => _sim.AmmoShare(u), u => _sim.AmmoLevel(u))),
        };
    }

    /// <summary>What a field maintenance vehicle is busy with or held up by, or null if there is nothing to say.</summary>
    (string Text, Color Color)? MaintenanceNote(Unit u)
    {
        if (!_sim.IsRepairer(u.Type)) return null;
        if (u.Serving && _sim.UnitIndex(u.Patient) is >= 0 and var i)
            return ($"Repairing {_sim.Data.Units[_sim.State.Units[i].Type].Name.ToLowerInvariant()}", Ui.Health);
        var t = _sim.Data.Units[u.Type].Tender!;
        bool empty = _sim.TenderEmpty(u);
        if (u.Route != 0)
            return u.Resupplying ? (u.Job == TruckJob.ToHub ? "Off to refill" : "Going back to its convoy", Ui.Warn)
                : !empty ? null
                : (_sim.CanRefill(u) ? "Empty: refills from the line's next end" : $"Empty: no base has both {t.Good} and {t.Good2}", Ui.Warn);
        if ((empty || u.Resupplying) && !_sim.CanRefill(u))
            return ($"Waits: no base has both {t.Good} and {t.Good2}", Ui.Warn);
        if (u.Resupplying) return ("Off to refill", Ui.Warn);
        if (!empty && _sim.UnitIndex(u.RepairOrder) is >= 0 and var p)
        {
            var patient = _sim.State.Units[p];
            string name = _sim.Data.Units[patient.Type].Name.ToLowerInvariant();
            return u.Mode != UnitMode.Moving && _sim.InFight(patient) ? ($"Waits: {name} was just in a fight", Ui.Warn) : ($"Going to repair {name}", Ui.Accent);
        }
        return empty ? ($"Out of {(u.Store < 1 ? t.Good : t.Good2)}", Ui.Warn) : null;
    }

    /// <summary>What a vehicle isn't in its place in the company for, as an icon, its color and a text for the tooltip; null if it hasn't.</summary>
    (string Icon, Color Color, string Text)? FetchNote(Unit u) => u.Joining != JoinPhase.None && u.Company != 0 ? ("arrow", Ui.Accent, ": on its way to join")
        : u.Evading ? ("fort", Ui.Warn, ": keeping out of fire")
        : u.ComingBack ? ("overlay_network", Ui.Warn, ": out of network, going back to a base")
        : u.SupplyNeed == SupplyNeed.None ? null
        : _sim.ReturnsFromSupply(u) ? ("overlay_supply", Ui.Dim, ": going back to its place")
        : u.SupplyNeed == SupplyNeed.Fuel ? ("good_fuel", Ui.Accent, ": at a tanker for fuel")
        : u.SupplyNeed == SupplyNeed.Charge ? ("charge", Ui.Accent, ": at a battery carrier to charge")
        : u.SupplyNeed == SupplyNeed.Ammunition ? ("good_ammunition", Ui.Accent, ": at a supply truck for ammunition")
        : ("wrench", Ui.Accent, ": at a maintenance vehicle for repair");

    /// <summary>Carrying goods on a line, or with some still aboard.</summary>
    bool Hauling(Unit u) => _sim.StatsOf(u).IsTruck || u.Cargo > 0
        || u.Route != 0 && u.Place >= 0 && _sim.State.Routes.Find(r => r.Id == u.Route) is { Company: 0 } line && line.Places[u.Place].Hauls;

    bool CanHaul(int type) => _sim.IsTruck(type) || _sim.Data.Units[type].Haul > 0;

    /// <summary>What a type's selected haulers have aboard: the good, and how much of how much.</summary>
    Action LoadRow(Container into, int type)
    {
        var row = Ui.Spaced(new HBoxContainer(), 8);
        row.MouseFilter = Control.MouseFilterEnum.Stop;
        into.AddChild(row);
        var picture = Ui.Picture("overlay_supply", 16);
        var name = Ui.Text("", 15);
        name.Name = "LoadName";
        var amount = Ui.Text("", 15);
        amount.Name = "LoadAmount";
        foreach (var c in new Control[] { picture, name, amount }) row.AddChild(c);
        return () =>
        {
            var units = Group(type).Select(i => _sim.State.Units[i]).Where(Hauling).ToList();
            row.Visible = units.Count > 0;
            if (units.Count == 0) return;
            var loads = units.Where(u => u.Cargo >= 0.5f).GroupBy(u => u.CargoGood).ToList();
            var one = loads.Count == 1 ? _sim.Data.Goods[loads[0].Key] : null;
            picture.Texture = Ui.Icon(one != null ? "good_" + one.Id : "overlay_supply", 16);
            picture.Modulate = one != null ? Ui.GoodColor(one) : Ui.Dim;
            name.Text = one?.Name ?? (loads.Count == 0 ? "Empty" : "Mixed load");
            amount.Text = $"{units.Sum(u => u.Cargo):0}/{units.Sum(u => _sim.CarryCapacity(u)):0}";
            row.TooltipText = "Aboard" + string.Concat(loads.Select(g => $"\n{_sim.Data.Goods[g.Key].Name}: {g.Sum(u => u.Cargo):0}"));
        };
    }

    /// <summary>What else needs saying about some units, as icons with a count.</summary>
    Action Notes(Container into, int type)
    {
        var row = Ui.Spaced(new HBoxContainer(), 10);
        into.AddChild(row);
        var updates = new List<Action>();
        void Note(string icon, Color color, string meaning, Func<Unit, bool> applies)
        {
            var cell = Ui.Spaced(new HBoxContainer(), 4);
            cell.MouseFilter = Control.MouseFilterEnum.Stop;
            cell.AddChild(Ui.Picture(icon, 16, color));
            var n = Ui.Text("", 14, color);
            cell.AddChild(n);
            row.AddChild(cell);
            updates.Add(() =>
            {
                int count = Group(type).Count(i => applies(_sim.State.Units[i]));
                cell.Visible = count > 0;
                n.Text = $"{count} {meaning}";
            });
        }
        Note("overlay_network", Ui.Alarm, "out of network", u => _sim.IsOutOfNetwork(u) && !_sim.IsJammed(u));
        Note("jammed", Ui.Alarm, "jammed", Cut);
        Note("silent", Ui.Dim, "silent", u => u.Silent && _sim.CanBeSilent(u));
        Note("wrench", Ui.Accent, "on a job", u => u.BuildJob != 0);
        // Gone to a depot or, in the field, to a support vehicle of its company, and there until it is done.
        Note("wrench", Ui.Accent, "for repair", u => u.RepairAt != 0 || u.SupplyNeed == SupplyNeed.Repair && !_sim.ReturnsFromSupply(u));
        Note("good_fuel", Ui.Accent, "for fuel", u => u.SupplyNeed == SupplyNeed.Fuel && !_sim.ReturnsFromSupply(u));
        Note("charge", Ui.Accent, "for charge", u => u.SupplyNeed == SupplyNeed.Charge && !_sim.ReturnsFromSupply(u));
        Note("good_ammunition", Ui.Accent, "for ammunition", u => u.SupplyNeed == SupplyNeed.Ammunition && !_sim.ReturnsFromSupply(u));
        Note("overlay_supply", Ui.Dim, "going back", u => _sim.ReturnsFromSupply(u));
        Note("fort", Ui.Warn, "keeping out of fire", u => u.Evading);
        Note("overlay_network", Ui.Warn, "going back to a base", u => u.ComingBack);
        Note("good_fuel", Ui.Alarm, "empty", u => _sim.IsOutOfFuel(u));
        Note("good_fuel", Ui.Health, "refueling", u => _sim.BurnsFuel(u) && _sim.FuelShare(u) < 0.98f && _sim.CanRefuel(u));
        Note("charge", Ui.Alarm, "empty", u => _sim.IsOutOfCharge(u));
        Note("charge", Ui.Health, "charging", u => _sim.RunsOnCharge(u) && _sim.ChargeShare(u) < 0.98f && _sim.CanCharge(u));
        return () => { foreach (var u in updates) u(); };
    }

    Action ShowUnits(Container into)
    {
        var updates = new List<Action>();
        Action all = () => { foreach (var u in updates) u(); };
        if (_chosen && _groups.Count == 1)
        {
            // One kind of vehicle: large, with its figures.
            int type = _groups.Keys.First();
            var def = _sim.Data.Units[type];
            var left = Ui.Spaced(new VBoxContainer(), 8);
            left.Alignment = BoxContainer.AlignmentMode.Center;
            left.CustomMinimumSize = new Vector2(160, 0);
            left.TooltipText = UnitStatsText(type);
            left.MouseFilter = Control.MouseFilterEnum.Stop;
            into.AddChild(left);
            var portrait = Ui.Picture(Ui.UnitIcon(def), 70);
            portrait.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
            left.AddChild(portrait);
            var right = Ui.Spaced(new VBoxContainer(), 7);
            right.Alignment = BoxContainer.AlignmentMode.Center;
            into.AddChild(right);
            var name = Ui.Text("", 21);
            right.AddChild(name);
            updates.Add(() => name.Text = (Group(type).Count > 1 ? $"{Group(type).Count} × " : "") + def.Name);
            foreach (var (icon, color, read) in Bars(type)) updates.Add(StatRow(right, icon, color, read));
            if (CanHaul(type)) updates.Add(LoadRow(right, type));
            updates.Add(Notes(right, type));
            if (_sim.IsRepairer(type))
            {
                var note = Ui.Text("", 14);
                note.Name = "RepairingNote";
                right.AddChild(note);
                updates.Add(() =>
                {
                    // Of several, the first that has something to say.
                    var said = Group(type).Select(i => MaintenanceNote(_sim.State.Units[i])).FirstOrDefault(n => n != null);
                    note.Visible = said != null;
                    if (said is { } s) (note.Text, note.Modulate) = s;
                });
            }
            return all;
        }

        // Several kinds: a place for each. Pressing one narrows the selection to it.
        var grid = Ui.Spaced(new GridContainer { Columns = 5 }, 6);
        grid.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        into.AddChild(grid);
        foreach (int t in _groups.Keys)
        {
            int type = t;
            var (b, column) = Ui.Slot($"Group_{_sim.Data.Units[type].Id}", new Vector2(86, 76), () =>
            {
                var ids = Group(type).Select(i => _sim.State.Units[i].Id).ToList();
                _input.Select(0);
                _input.Units.UnionWith(ids);
                _nextUpdate = 0;
            }, (_chosen ? "Keep only these: " : "Select all: ") + _sim.Data.Units[type].Name.ToLowerInvariant() + "\n" + UnitStatsText(type));
            grid.AddChild(b);
            column.Alignment = BoxContainer.AlignmentMode.End;
            column.AddThemeConstantOverride("separation", 3);
            column.AddChild(Ui.Picture(Ui.UnitIcon(_sim.Data.Units[type]), 28, _chosen ? Colors.White : Ui.Dim));
            var count = Corner(b, "");
            updates.Add(() => count.Text = $"{Group(type).Count}");
            foreach (var (_, color, read) in Bars(type))
            {
                var meter = new Meter(color, 0, 4);
                column.AddChild(meter);
                updates.Add(() =>
                {
                    var now = read();
                    meter.Visible = now != null;
                    if (now is { } value) meter.Set(value.Share, value.Level == 2 ? Ui.Alarm : color);
                });
            }
            if (!CanHaul(type)) continue;
            var load = new Meter(LoadColor, 0, 4);
            column.AddChild(load);
            updates.Add(() =>
            {
                var units = Group(type).Select(i => _sim.State.Units[i]).Where(Hauling).ToList();
                load.Visible = units.Count > 0;
                if (units.Count > 0) load.Set(units.Sum(u => u.Cargo) / Mathf.Max(1, units.Sum(u => _sim.CarryCapacity(u))));
            });
        }
        return all;
    }

    // ---- Orders ----

    /// <summary>Only what the selection can do is offered.</summary>
    Action ShowCommands(Container into)
    {
        if (!_chosen) return () => { };
        into.AddChild(Ui.Rule());
        var column = Ui.Spaced(new VBoxContainer(), 6);
        column.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        into.AddChild(column);
        // Orders in two rows, the formations in a third. A company that can be given five orders gets them smaller.
        bool strike = _groups.Keys.Any(t => _sim.Data.Units[t].Drones != null);
        bool many = strike && _input.Quietable().Count > 0 && (SelectedCompany() > 0 || InCompany());
        int size = many ? 28 : 42;
        var grid = Ui.Spaced(new GridContainer { Columns = many ? 3 : 2 }, 6);
        column.AddChild(grid);
        var aims = new List<(Button Button, Tool Tool)>();
        void Aim(string name, string icon, Tool tool, string tip, string key)
        {
            var b = Ui.Glyph(name, icon, size, () => _input.SetTool(_input.Tool == tool ? Tool.None : tool), tip, toggle: true, key);
            aims.Add((b, tool));
            grid.AddChild(b);
        }
        Aim("AttackMove", "attack_move", Tool.AttackMove, "Attack (F): click a place to drive there, fighting whatever is in the way, or click an enemy or a bridge to destroy it", "F");
        grid.AddChild(Ui.Glyph("Stop", "stop", size, _input.StopSelected, "Stop (X)", key: "X"));
        if (strike) Aim("Strike", "strike", Tool.Strike, "Drone strike (G): send a salvo to hunt an area", "G");
        var silent = SilentSwitch(grid, size);
        if (SelectedCompany() is > 0 and var number)
            grid.AddChild(Ui.Glyph("Open", "roster", size, () => ShowCompany(number), "Company details: add and remove vehicles, design its convoys"));
        else if (InCompany())
            grid.AddChild(Ui.Glyph("LeaveCompany", "company_leave", size, () => { _input.LeaveCompany(); _nextUpdate = 0; }, "Take the selected vehicles out of their company"));
        // The one without a key goes last in the first row, where there is least room.
        if (many) grid.MoveChild(grid.GetChild(-1), 2);
        var shapes = FormationButtons(column);
        return () =>
        {
            foreach (var (b, tool) in aims) b.SetPressedNoSignal(_input.Tool == tool);
            silent?.Invoke();
            shapes();
        };
    }

    /// <summary>The formations, one switched on; only for two vehicles or more.</summary>
    Action FormationButtons(Container into)
    {
        var row = Ui.Spaced(new HBoxContainer(), 2);
        into.AddChild(row);
        var all = new List<(Button Button, Formation Shape)>();
        foreach (var (shape, what) in new[]
        {
            (Formation.Block, "close ranks, the heaviest armor in front"),
            (Formation.Column, "two abreast for roads and bridges, scouts leading and support guarded"),
            (Formation.Line, "wide, using woods close by to hide in"),
            (Formation.Wedge, "the heaviest armor at the tip, support well behind"),
        })
        {
            var b = Ui.Glyph($"Formation{shape}", $"form_{shape.ToString().ToLowerInvariant()}", 20, () => _input.SetFormation(shape),
                $"{PlayerInput.FormationName(shape)}: {what}\nV: next formation. Right-drag on the ground places it: the way you drag is the way they face, and farther is wider", toggle: true);
            all.Add((b, shape));
            row.AddChild(b);
        }
        return () =>
        {
            row.Visible = _input.Units.Count > 1;
            var now = _input.Shape;
            foreach (var (b, shape) in all) b.SetPressedNoSignal(shape == now);
        };
    }

    // ---- Companies ----

    void UpdateCards()
    {
        var numbers = new SortedSet<int>();
        for (int i = 0; i < _sim.State.UnitCount; i++)
            if (_sim.State.Units[i] is { Owner: Owners.Player, Company: > 0 and var n }) numbers.Add(n);
        int free = Enumerable.Range(1, BattleSim.MaxCompanies).FirstOrDefault(n => !numbers.Contains(n));
        // A place for a new company, once there is something to put in it: the selection, or with none, free vehicles to suggest.
        bool suggest = !_chosen && _sim.CanSuggestCompany(Owners.Player);
        bool room = free > 0 && (numbers.Count == 0 || suggest || _chosen && SelectedCompany() == 0);
        string key = $"{string.Join(" ", numbers)} + {(room ? free : 0)}";
        if (key != _cardKey)
        {
            _cardKey = key;
            Ui.Clear(_cards);
            _cardUpdates.Clear();
            foreach (int number in numbers) _cardUpdates.Add(CompanyCard(number));
            if (room) _cardUpdates.Add(NewCompanyCard(free));
        }
        foreach (var update in _cardUpdates) update();
    }

    Action NewCompanyCard(int number)
    {
        var (card, column) = Ui.Slot("NewCompany", CardSize, () =>
        {
            if (_input.Units.Count > 0) _input.FormCompany(number);
            else ShowSuggest();
            _nextUpdate = 0;
        });
        _cards.AddChild(card);
        var plus = Ui.Picture("plus", 26);
        column.AddChild(plus);
        Corner(card, KeyName(number), 17, left: true).Modulate = Ui.Dim;
        return () =>
        {
            bool suggest = !_chosen && _sim.CanSuggestCompany(Owners.Player);
            card.Disabled = !_chosen && !suggest;
            plus.Modulate = card.Disabled ? Ui.Faint : Colors.White;
            card.TooltipText = suggest ? "Suggest a company from your free vehicles\nWith vehicles selected: make them a company (Ctrl+" + KeyName(number) + ")"
                : (card.Disabled ? "Select vehicles to make them a company" : "Make the selected vehicles a company") + $" (Ctrl+{KeyName(number)})";
        };
    }

    Action CompanyCard(int number)
    {
        var (card, column) = Ui.Slot($"Company{number}", CardSize, () => _input.SelectCompany(number), toggle: true);
        _cards.AddChild(card);
        column.Alignment = BoxContainer.AlignmentMode.End;
        column.AddThemeConstantOverride("separation", 3);
        Corner(card, KeyName(number), 17, left: true);
        var size = Corner(card, "", 13);
        var picture = Ui.Picture("unit_main_battle_tank", 22);
        column.AddChild(picture);
        Meter health = new(Ui.Health, 0, 3), fuel = new(FuelColor, 0, 3), ammo = new(AmmoColor, 0, 3);
        foreach (var m in new[] { health, fuel, ammo }) column.AddChild(m);
        // Only there while something is selected that could join. Not for a whole company: a slip would merge the two.
        var add = Ui.Glyph($"AddTo{number}", "plus", 14, () => { _input.AddToCompany(number); _nextUpdate = 0; }, $"Add the selected vehicles to company {KeyName(number)} (Shift+{KeyName(number)})");
        card.AddChild(add);
        add.AnchorLeft = add.AnchorRight = 1;
        add.GrowHorizontal = Control.GrowDirection.Begin;
        add.OffsetLeft = add.OffsetRight = -2;
        add.OffsetTop = 22;

        return () =>
        {
            add.Visible = SelectedCompany() == 0 && _input.Units.Any(id => _sim.CanAddToCompany(id, number, Owners.Player));
            var units = _sim.CompanyMembers(number, Owners.Player).Select(id => _sim.State.Units[_sim.UnitIndex(id)]).ToList();
            if (units.Count == 0) return;
            float Share(Func<Unit, bool> applies, Func<Unit, float> share) => units.Where(applies).Select(share).DefaultIfEmpty(1).Average();
            float healthy = units.Average(u => u.Health), fueled = Share(u => _sim.BurnsFuel(u), u => _sim.FuelShare(u)), charged = Share(u => _sim.RunsOnCharge(u), u => _sim.ChargeShare(u)), armed = Share(u => _sim.UsesAmmo(u), u => _sim.AmmoShare(u));
            bool burns = units.Any(u => _sim.BurnsFuel(u)), electric = units.Any(u => _sim.RunsOnCharge(u));
            int lowFuel = units.Max(u => Mathf.Max(_sim.FuelLevel(u), _sim.ChargeLevel(u))), lowAmmo = units.Max(u => _sim.AmmoLevel(u)), low = Mathf.Max(lowFuel, lowAmmo);
            picture.Texture = Ui.Icon(Ui.UnitIcon(_sim.Data.Units[units.GroupBy(u => u.Type).MaxBy(g => g.Count())!.Key]), 22);
            size.Text = $"{units.Count}";
            size.Modulate = low > 0 ? LevelColor(low) : Ui.Dim;
            health.Set(healthy);
            // A bar turns red as soon as one vehicle has run out.
            // One bar for what drives them: the emptier of tanks and batteries.
            bool battery = electric && (!burns || charged < fueled);
            fuel.Set(battery ? charged : fueled, lowFuel == 2 ? Ui.Alarm : battery ? ChargeColor : FuelColor);
            ammo.Set(armed, lowAmmo == 2 ? Ui.Alarm : AmmoColor);
            // Red while its supply line is missing vehicles.
            bool shortLine = _sim.CompanyLine(number) is { Short: true };
            picture.Modulate = shortLine ? Ui.Alarm : Colors.White;
            static string Level(int level) => level == 2 ? " (some out)" : level == 1 ? " (some low)" : "";
            card.TooltipText = $"Company {KeyName(number)}: {units.Count} vehicle{(units.Count == 1 ? "" : "s")}\nHealth {healthy * 100:0}%{(burns ? $"\nFuel {fueled * 100:0}%{Level(units.Max(u => _sim.FuelLevel(u)))}" : "")}{(electric ? $"\nCharge {charged * 100:0}%{Level(units.Max(u => _sim.ChargeLevel(u)))}" : "")}\nAmmunition {armed * 100:0}%{Level(lowAmmo)}"
                + (shortLine ? "\nIts supply line is short of vehicles" : "") + $"\nPress {KeyName(number)} to select it";
            card.SetPressedNoSignal(_input.Units.SetEquals(units.Select(u => u.Id)));
        };
    }
}
