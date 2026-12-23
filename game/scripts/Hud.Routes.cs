using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

// The panel for a supply line: what one convoy is made of, and how many convoys run.
public partial class Hud
{
    string PlaceName(int buildingId)
    {
        var b = _sim.FindBuilding(buildingId)!;
        if (b.EntryPoint == null) return _sim.Def(b).Name;
        var place = b.EntryPoint.Replace('_', ' ');
        return char.ToUpperInvariant(place[0]) + place[1..];
    }

    string GoodNames(ConvoyRoute r) => string.Join(" and ", r.Goods.Select((g, i) => i == 0 ? _sim.Data.Goods[g].Name : _sim.Data.Goods[g].Name.ToLowerInvariant()));

    string WaitText((int Good, float Have, float Want) w) => $"Waiting for {_sim.Data.Goods[w.Good].Name.ToLowerInvariant()}: {w.Have:0} of {w.Want:0}";

    static string CompanyRunText(ConvoyRoute r) => string.Join(", ", r.Convoys.Select(c => c.Phase switch
    {
        ConvoyPhase.Out => "on the way out",
        ConvoyPhase.Delivering => "supplying",
        ConvoyPhase.Back => "heading back",
        _ => "loading or waiting at base",
    }).GroupBy(s => s).Select(g => r.Convoys.Count == 1 ? g.Key : $"{g.Count()} {g.Key}")) is var text && text.Length > 0
        ? char.ToUpperInvariant(text[0]) + text[1..] : "";

    Action ShowRoute(Container into, ConvoyRoute r)
    {
        var updates = new List<Action>();
        bool company = r.Company > 0;
        var main = Ui.Spaced(new VBoxContainer(), 7);
        main.CustomMinimumSize = new Vector2(236, 0);
        main.Alignment = BoxContainer.AlignmentMode.Center;
        into.AddChild(main);
        var head = Ui.Spaced(new HBoxContainer(), 8);
        main.AddChild(head);
        var shown = company ? new List<int> { _sim.Data.Good("fuel"), _sim.Data.Good("ammunition") } : r.Goods;
        // With more, the rows of the convoy show them.
        if (shown.Count <= 2) foreach (int good in shown) head.AddChild(GoodPicture(good, 26));
        head.AddChild(Ui.Text(company ? $"Company {KeyName(r.Company)} supply" : shown.Count > 2 ? "Supply line" : $"{GoodNames(r)} line", 19));
        var ends = Ui.Spaced(new HBoxContainer(), 6);
        main.AddChild(ends);
        var from = Ui.Text("", 15);
        ends.AddChild(from);
        ends.AddChild(Ui.Picture("arrow", 16, Ui.Dim));
        ends.AddChild(Ui.Text(company ? $"Company {KeyName(r.Company)}" : PlaceName(r.To), 15));
        // A company's line may move to another base.
        updates.Add(() => from.Text = PlaceName(r.From));
        var status = Ui.Text("", 14, Ui.Dim);
        status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        main.AddChild(status);
        updates.Add(() =>
        {
            status.Text = r.Short ? $"SHORT: {_sim.FullConvoys(r)} of {r.Convoys.Count} convoys operating"
                : company && r.Design.Count == 0 ? "Vehicles refill on their own until a convoy is designed"
                : r.Design.Count > 0 && r.Convoys.Count == 0 ? "No convoys on this line yet"
                : company ? CompanyRunText(r)
                : _sim.WaitingFor(r) is { } w ? WaitText(w)
                : r.Status switch
                {
                    RouteStatus.NoTrucks => "No idle trucks",
                    RouteStatus.NoRoad => "No road",
                    RouteStatus.OriginEmpty => "Nothing to load",
                    RouteStatus.DestinationFull => "Destination full",
                    RouteStatus.AtMaximum => "Destination at its maximum: loads wait outside",
                    _ => $"{r.Delivered:0} delivered",
                };
            if (r.Convoys.Any(c => c.Threatened)) status.Text += ". Under attack!";
            status.Modulate = r.Short || r.Convoys.Any(c => c.Threatened) ? Ui.Alarm : Ui.Dim;
        });
        // A company's line is run from its company.
        if (!company)
        {
            var actions = Ui.Spaced(new HBoxContainer(), 6);
            main.AddChild(actions);
            var change = Ui.Button("Change destination", () => _input.ChangeDestination(r.Id), "Then click the base it is to deliver to");
            change.Name = "ChangeDestination";
            var remove = Ui.Button("Delete line", () => _input.DeleteLine(r.Id), "Delete this supply line (Delete)");
            remove.Name = "DeleteLine";
            remove.Modulate = Ui.Alarm;
            foreach (var b in new[] { change, remove })
            {
                b.AddThemeFontSizeOverride("font_size", 13);
                actions.AddChild(b);
            }
        }
        into.AddChild(Ui.Rule());
        ShowConvoy(into, r);
        return () => { foreach (var u in updates) u(); };
    }

    // ---- What one convoy is made of ----

    const float VehicleWidth = 48, LoadHeight = 30;
    const int VehicleHeight = 22;

    /// <summary>A column for each vehicle of a convoy, with what it takes there and what it brings back.</summary>
    void ShowConvoy(Container into, ConvoyRoute r)
    {
        bool company = r.Company > 0;
        var table = Ui.Spaced(new HBoxContainer(), 4);
        table.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        into.AddChild(table);

        VBoxContainer Column(float width)
        {
            var column = Ui.Spaced(new VBoxContainer(), 2);
            column.CustomMinimumSize = new Vector2(width, 0);
            table.AddChild(column);
            return column;
        }

        // The head of the two rows: which way, and the goods that go that way. Pressing one sets their rules.
        if (!company)
        {
            var heads = Column(108);
            var count = Ui.Text($"{r.Places.Count} of {BattleSim.ConvoyLimit}", 13, Ui.Dim);
            count.CustomMinimumSize = new Vector2(0, VehicleHeight);
            count.TooltipText = "Vehicles in each convoy";
            count.MouseFilter = Control.MouseFilterEnum.Stop;
            heads.AddChild(count);
            heads.AddChild(RulesHead(r, false));
            heads.AddChild(RulesHead(r, true));
        }

        for (int i = 0; i < r.Places.Count; i++) VehicleColumn(Column(VehicleWidth), r, i);

        var add = Column(VehicleWidth - 8);
        var gap = new Control { CustomMinimumSize = new Vector2(0, VehicleHeight), MouseFilter = Control.MouseFilterEnum.Ignore };
        add.AddChild(gap);
        Button? button = null;
        var (slot, column) = Ui.Slot("AddVehicle", new Vector2(VehicleWidth - 8, company ? LoadHeight : LoadHeight * 2 + 2),
            () => ToggleVehicleList(r.Id, button!), "Add a vehicle to each convoy");
        button = slot;
        column.AddChild(Ui.Picture("plus", 18, Ui.Dim));
        if (r.Places.Count >= BattleSim.ConvoyLimit)
        {
            slot.Disabled = true;
            slot.TooltipText = "The convoy is full";
        }
        add.AddChild(slot);
    }

    void VehicleColumn(VBoxContainer column, ConvoyRoute r, int at)
    {
        var place = r.Places[at];
        var def = _sim.Data.Units[place.Type];
        bool company = r.Company > 0, support = !place.Hauls && def.Tender != null, escort = !place.Hauls && def.Tender == null;
        bool repairer = _sim.IsRepairer(place.Type);
        string role = escort ? "escort"
            : repairer ? "support: repairs vehicles where the convoy stands"
            : company ? $"brings {GoodName(_sim.Data.Good(def.Tender!.Good))}"
            : support ? $"support: tops up {GoodName(_sim.Data.Good(def.Tender!.Good))} on the way"
            : string.Join(", ", new[] { place.Out >= 0 ? $"takes {GoodName(place.Out)} there" : "", place.Back >= 0 ? $"brings {GoodName(place.Back)} back" : "" }.Where(t => t != ""));
        var icon = Ui.Picture(Ui.UnitIcon(def), VehicleHeight);
        icon.CustomMinimumSize = new Vector2(0, VehicleHeight);
        icon.MouseFilter = Control.MouseFilterEnum.Stop;
        icon.TooltipText = $"{def.Name}\n{char.ToUpperInvariant(role[0])}{role[1..]}";
        column.AddChild(icon);

        if (company || !place.Hauls)
        {
            // Nothing to choose: a gun to guard the loads, or what it has for the others.
            Control mark = escort ? Ui.Picture("mode_fight", 18, Ui.Dim) : GoodPicture(_sim.Data.Good(def.Tender!.Good), 18);
            if (repairer)
            {
                // Two goods aboard, side by side.
                var both = Ui.Spaced(new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center }, 6);
                both.AddChild(mark);
                both.AddChild(GoodPicture(_sim.Data.Good(def.Tender!.Good2!), 18));
                mark = both;
            }
            mark.CustomMinimumSize = new Vector2(0, company ? LoadHeight : LoadHeight * 2 + 2);
            mark.MouseFilter = Control.MouseFilterEnum.Stop;
            mark.TooltipText = icon.TooltipText;
            column.AddChild(mark);
        }
        else
        {
            column.AddChild(LoadSlot(r, at, false));
            column.AddChild(LoadSlot(r, at, true));
        }

        var drop = Ui.Glyph($"Drop{at}", "close", 11, () => Order(_sim.RemovePlace(r.Id, at, Owners.Player)), $"Take the {def.Name.ToLowerInvariant()} out of each convoy");
        drop.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        column.AddChild(drop);
    }

    /// <summary>What one vehicle carries one way. Pressing it lists what it could.</summary>
    Button LoadSlot(ConvoyRoute r, int at, bool back)
    {
        var place = r.Places[at];
        int good = back ? place.Back : place.Out;
        string name = $"{(back ? "Back" : "Out")}{at}";
        Button? button = null;
        var (slot, column) = Ui.Slot(name, new Vector2(VehicleWidth, LoadHeight), () => ToggleLoadList(r.Id, at, back, button!));
        button = slot;
        column.AddChild(good >= 0 ? GoodPicture(good, 18) : Ui.Picture("plus", 12, Ui.Faint));
        string way = back ? $"Back to the {PlaceName(r.From).ToLowerInvariant()}" : $"There, to the {PlaceName(r.To).ToLowerInvariant()}";
        slot.TooltipText = $"{way}: {(good >= 0 ? GoodName(good) : "nothing")}";
        var from = _sim.FindBuilding(r.From)!;
        if (back && good < 0 && (from.EntryPoint != null || _sim.Def(from).Hub == null))
        {
            slot.Disabled = true;
            slot.TooltipText = from.EntryPoint != null ? "Goods can't be sent back out of the region yet" : "Nothing can be brought to a mine";
        }
        return slot;
    }

    Button RulesHead(ConvoyRoute r, bool back)
    {
        var goods = r.Goods.Where(g => r.Places.Exists(p => (back ? p.Back : p.Out) == g)).ToList();
        Button? button = null;
        var (slot, column) = Ui.Slot(back ? "RulesBack" : "RulesOut", new Vector2(108, LoadHeight), () => ToggleRulesList(r.Id, back, button!));
        button = slot;
        var row = Ui.Spaced(new HBoxContainer(), 4);
        row.Alignment = BoxContainer.AlignmentMode.Center;
        column.AddChild(row);
        var arrow = Ui.Picture("arrow", 16);
        arrow.FlipH = back;
        row.AddChild(arrow);
        foreach (int good in goods)
        {
            var chip = Ui.Spaced(new HBoxContainer(), 1);
            row.AddChild(chip);
            chip.AddChild(GoodPicture(good, goods.Count > 3 ? 11 : 16));
            // The rules that are set, where there is room for them.
            if (goods.Count > 2) continue;
            if (r.WaitsUntilFull(good)) chip.AddChild(Ui.Picture("clock", 11, Ui.Warn));
            if (r.MaxOf(good) > 0) chip.AddChild(Ui.Text($"{r.MaxOf(good):0}", 11, Ui.Dim));
        }
        if (goods.Count == 0) row.AddChild(Ui.Text(back ? "nothing" : "no load", 13, Ui.Faint));
        slot.Disabled = goods.Count == 0;
        string way = back ? $"Brought back to the {PlaceName(r.From).ToLowerInvariant()}" : $"Taken to the {PlaceName(r.To).ToLowerInvariant()}";
        slot.TooltipText = goods.Count == 0 ? $"{way}: nothing. Choose a load for a vehicle first"
            : $"{way}. Press for \"wait until full\" and the maximum\n" + string.Join("\n", goods.Select(g =>
                $"{_sim.Data.Goods[g].Name}{(r.WaitsUntilFull(g) ? ", waits until full" : "")}{(r.MaxOf(g) > 0 ? $", at most {r.MaxOf(g):0}" : "")}"));
        return slot;
    }

    string GoodName(int good) => _sim.Data.Goods[good].Name.ToLowerInvariant();

    void Order(string? error)
    {
        if (error != null) Message(error);
        _nextUpdate = 0; // show the change at once
    }

    /// <summary>How many convoys run on a line.</summary>
    Action ShowRouteCount(Container into, ConvoyRoute r)
    {
        var updates = new List<Action>();
        bool company = r.Company > 0;
        var side = Ui.Spaced(new VBoxContainer(), 2);
        side.Alignment = BoxContainer.AlignmentMode.Center;
        side.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        into.AddChild(side);
        var note = Ui.Text("", 14, Ui.Dim);
        note.HorizontalAlignment = HorizontalAlignment.Center;
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        // The whole reason is in the button's tooltip.
        note.MaxLinesVisible = 3;
        note.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        if (r.Design.Count == 0) note.Text = company ? "Add a tanker or a supply truck to start a convoy" : "Add a vehicle that carries the load";
        else
        {
            var amount = Ui.Spaced(new HBoxContainer(), 8);
            amount.Alignment = BoxContainer.AlignmentMode.Center;
            side.AddChild(amount);
            var fewer = Ui.Glyph("FewerConvoys", "minus", 18, () =>
            {
                _sim.RemoveConvoy(r.Id, Owners.Player);
                _nextUpdate = 0;
            }, "Stand a convoy down");
            var number = Ui.Text("", 24);
            var another = Ui.Glyph("MoreConvoys", "plus", 18, () =>
            {
                if (_sim.AddConvoy(r.Id, Owners.Player) is { } error) Message(error);
                _nextUpdate = 0;
            }, "Another convoy");
            foreach (var c in new Control[] { fewer, number, another }) amount.AddChild(c);
            updates.Add(() =>
            {
                number.Text = $"{r.Convoys.Count}";
                fewer.Disabled = r.Convoys.Count == 0;
                var reason = _sim.ConvoyShortfall(r);
                another.Disabled = reason != null;
                another.TooltipText = reason ?? "Put another convoy of this design on the line";
                note.Text = (r.Convoys.Count == 1 ? "convoy" : "convoys") + $" of {r.Design.Count}" + (reason == null ? "" : "\nAnother " + char.ToLowerInvariant(reason[0]) + reason[1..]);
                note.Modulate = reason == null ? Ui.Dim : Ui.Warn;
            });
        }
        side.AddChild(note);
        return () => { foreach (var u in updates) u(); };
    }

    // ---- The lists that open from a line's panel, and from the route tool ----

    const float ListRowHeight = 30;
    Dropdown _list = null!;
    Rect2 _listAnchor;
    string _listId = "", _listShown = "";
    Func<bool> _listStands = () => false;
    Func<string> _listKey = () => "";
    Func<VBoxContainer, Action> _listBuild = _ => () => { };
    Action _listUpdate = () => { };

    public bool ListOpen => _list.Open;

    void BuildList(Control root) => _list = new Dropdown(root, "Choices", 300);

    public void CloseList()
    {
        _list.Close();
        _listId = "";
    }

    /// <summary>
    /// Opens a list over what was pressed, or closes it if that one is open. It stays while `stands` holds, and its rows
    /// are built again when `key` changes.
    /// </summary>
    void OpenList(string id, Rect2 anchor, Func<bool> stands, Func<string> key, Func<VBoxContainer, Action> build)
    {
        if (_listId == id) { CloseList(); return; }
        CloseStores();
        (_listId, _listAnchor, _listStands, _listKey, _listBuild, _listShown) = (id, anchor, stands, key, build, "?");
        _list.Show();
        UpdateList();
    }

    void UpdateList()
    {
        if (!_list.Open) return;
        if (!_listStands()) { CloseList(); return; }
        string key = _listKey();
        if (key != _listShown)
        {
            _listShown = key;
            Ui.Clear(_list.Rows);
            _list.Head.Text = "";
            _listUpdate = _listBuild(_list.Rows);
            _list.SetCount(_list.Rows.GetChildCount());
            _list.PlaceOver(_listAnchor);
        }
        _listUpdate();
    }

    /// <summary>A press anywhere else puts the list away, and still does what it would have done.</summary>
    void ListPressed(Vector2 at)
    {
        if (!_list.Open) return;
        // On what opened it, the press closes it by opening it again.
        if (!_list.Contains(at)) { if (!_listAnchor.HasPoint(at)) CloseList(); }
        else if (GetViewport().GuiGetFocusOwner() is LineEdit typing && !typing.GetGlobalRect().HasPoint(at)) typing.ReleaseFocus();
    }

    void ListHeader(string icon, Color color, string title)
    {
        _list.Icon.Texture = Ui.Icon(icon, 20);
        _list.Icon.Modulate = color;
        _list.Title.Text = title;
    }

    /// <summary>A row of a list to press, with what it shows laid out from the left.</summary>
    static HBoxContainer ListRow(VBoxContainer into, string name, Action pressed, string tooltip)
    {
        var go = Ui.Button("", pressed, tooltip);
        go.Name = name;
        go.ThemeTypeVariation = "Glyph";
        go.CustomMinimumSize = new Vector2(0, ListRowHeight);
        into.AddChild(go);
        var row = Ui.Spaced(new HBoxContainer(), 8);
        go.AddChild(row);
        row.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, Control.LayoutPresetMode.Minsize, 5);
        return row;
    }

    static Label Wide(string text)
    {
        var label = Ui.Text(text, 15);
        label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return label;
    }

    static Label Figure(float width = 40)
    {
        var label = Ui.Text("", 15);
        label.HorizontalAlignment = HorizontalAlignment.Right;
        label.CustomMinimumSize = new Vector2(width, 0);
        return label;
    }

    /// <summary>A row for a good held at a place: icon, name, how full the place is of it, amount.</summary>
    Action GoodRow(VBoxContainer into, int good, Building at, string name, string note, string? refusal, bool chosen, Action pressed)
    {
        var row = ListRow(into, name, pressed, refusal ?? "");
        var go = (Button)row.GetParent();
        go.Disabled = refusal != null;
        row.Modulate = refusal != null ? Ui.Faint : Colors.White;
        row.AddChild(GoodPicture(good, 20));
        var label = Wide(_sim.Data.Goods[good].Name + note);
        if (chosen) label.Modulate = Ui.Accent;
        row.AddChild(label);
        var share = new Meter(Ui.GoodColor(_sim.Data.Goods[good]), 40, 4);
        if (at.Capacity <= 0) share.Modulate = Colors.Transparent;
        row.AddChild(share);
        var amount = Figure();
        row.AddChild(amount);
        return () =>
        {
            amount.Text = $"{at.Stock[good]:0}";
            if (at.Capacity > 0) share.Set(at.Stock[good] / at.Capacity);
        };
    }

    /// <summary>What a vehicle of a line can take there, or bring back.</summary>
    void ToggleLoadList(int route, int at, bool back, Button anchor)
    {
        if (_sim.State.Routes.Find(x => x.Id == route) is not { } r || at >= r.Places.Count) return;
        var place = r.Places[at];
        OpenList($"load {route} {at} {back}", anchor.GetGlobalRect(),
            () => _mode == HudMode.Build && _input.RouteId == route && _sim.State.Routes.Contains(r) && at < r.Places.Count && r.Places[at] == place,
            () => string.Join(",", r.Places.Select(p => $"{p.Out}:{p.Back}")),
            into =>
            {
                Building from = _sim.FindBuilding(r.From)!, to = _sim.FindBuilding(r.To)!, loading = back ? to : from;
                int now = back ? place.Back : place.Out;
                ListHeader("unit_" + _sim.Data.Units[place.Type].Id, Colors.White, back ? $"Brings back from the {PlaceName(r.To).ToLowerInvariant()}" : $"Takes to the {PlaceName(r.To).ToLowerInvariant()}");
                var updates = new List<Action>();
                void Choose(int good)
                {
                    Order(_sim.SetLoad(route, at, back ? place.Out : good, back ? good : place.Back, Owners.Player));
                    CloseList();
                }
                string? Refusal(int good) => _sim.CantLoad(r, at, back ? place.Out : good, back ? good : place.Back);
                var none = ListRow(into, "GoodNone", () => Choose(-1), Refusal(-1) ?? "");
                ((Button)none.GetParent()).Disabled = Refusal(-1) != null;
                none.Modulate = Refusal(-1) != null ? Ui.Faint : Colors.White;
                none.AddChild(Ui.Picture("close", 14, Ui.Dim));
                var nothing = Wide("Nothing");
                if (now < 0) nothing.Modulate = Ui.Accent;
                none.AddChild(nothing);
                foreach (int good in Enumerable.Range(0, _sim.Data.Goods.Count)
                    .Where(g => _sim.CanHaul(place.Type, g) && _sim.Sends(loading, g))
                    .OrderByDescending(g => loading.Stock[g]))
                    updates.Add(GoodRow(into, good, loading, $"Good{good}", "", Refusal(good), good == now, () => Choose(good)));
                return () => { foreach (var u in updates) u(); };
            });
    }

    /// <summary>"Wait until full" and the maximum of each good that goes one way.</summary>
    void ToggleRulesList(int route, bool back, Button anchor)
    {
        if (_sim.State.Routes.Find(x => x.Id == route) is not { } r) return;
        List<int> Goods() => r.Goods.Where(g => r.Places.Exists(p => (back ? p.Back : p.Out) == g)).ToList();
        OpenList($"rules {route} {back}", anchor.GetGlobalRect(),
            () => _mode == HudMode.Build && _input.RouteId == route && _sim.State.Routes.Contains(r) && Goods().Count > 0,
            () => $"{r.To} {string.Join(",", Goods().Select(g => $"{g}:{r.WaitsUntilFull(g)}"))}",
            into =>
            {
                string end = PlaceName(back ? r.From : r.To).ToLowerInvariant();
                ListHeader("arrow", Colors.White, back ? $"Back to the {end}" : $"There, to the {end}");
                _list.Head.Text = "Maximum";
                _list.Head.TooltipText = $"Deliveries stop while the {end} holds this much. Loaded vehicles wait outside and deliver as soon as it falls below. 0 means no limit";
                var updates = new List<Action>();
                foreach (int g in Goods())
                {
                    int good = g;
                    var row = Ui.Spaced(new HBoxContainer(), 8);
                    row.CustomMinimumSize = new Vector2(0, ListRowHeight);
                    into.AddChild(row);
                    row.AddChild(GoodPicture(good, 20));
                    row.AddChild(Wide(_sim.Data.Goods[good].Name));
                    var wait = Ui.Button("Wait until full", () =>
                    {
                        _sim.SetWaitUntilFull(route, good, !r.WaitsUntilFull(good), Owners.Player);
                        _nextUpdate = 0;
                    }, "The convoy doesn't leave until every vehicle carrying this is full. Off, it leaves once the stock runs out", toggle: true);
                    wait.Name = $"Wait{good}";
                    wait.ButtonPressed = r.WaitsUntilFull(good);
                    wait.AddThemeFontSizeOverride("font_size", 13);
                    row.AddChild(wait);
                    var edit = AmountControls(row, $"Max{{0}}{good}", _list.Head.TooltipText, () => r.MaxOf(good), v => _sim.SetRouteMax(route, v, Owners.Player, good));
                    updates.Add(() => { if (!edit.HasFocus()) edit.Text = $"{r.MaxOf(good):0}"; });
                }
                return () => { foreach (var u in updates) u(); };
            });
    }

    /// <summary>The vehicles that can join a line's convoys.</summary>
    void ToggleVehicleList(int route, Button anchor)
    {
        if (_sim.State.Routes.Find(x => x.Id == route) is not { } r) return;
        OpenList($"vehicles {route}", anchor.GetGlobalRect(),
            () => _mode == HudMode.Build && _input.RouteId == route && _sim.State.Routes.Contains(r) && r.Places.Count < BattleSim.ConvoyLimit,
            () => string.Join(",", r.Places.Select(p => $"{p.Type}:{p.Out}:{p.Back}")),
            into =>
            {
                ListHeader("route", Colors.White, "Add to each convoy");
                _list.Head.Text = r.Company > 0 ? "to spare" : "free";
                var updates = new List<Action>();
                bool company = r.Company > 0, haulers = r.Places.Exists(p => company ? _sim.IsTender(p.Type) : p.Hauls);
                void Row(string name, int type, string role, bool carries, Func<string?> add)
                {
                    var def = _sim.Data.Units[type];
                    var row = ListRow(into, name, () =>
                    {
                        Order(add());
                        CloseList();
                    }, "");
                    var go = (Button)row.GetParent();
                    go.Disabled = !carries && !haulers;
                    row.Modulate = go.Disabled ? Ui.Faint : Colors.White;
                    if (go.Disabled) go.TooltipText = "Add a vehicle that carries the load first";
                    var icon = Ui.Picture(Ui.UnitIcon(def), 20);
                    icon.CustomMinimumSize = new Vector2(44, 0);
                    row.AddChild(icon);
                    row.AddChild(Wide(def.Name));
                    var about = Ui.Text(role, 13, Ui.Dim);
                    row.AddChild(about);
                    var free = Figure(28);
                    row.AddChild(free);
                    updates.Add(() => free.Text = $"{_sim.FreeCount(r, type)}");
                }
                foreach (int t in _sim.ConvoyTypes(r).Where(Offered))
                {
                    int type = t;
                    bool carries = _sim.Carries(r, type);
                    Row($"More{_sim.Data.Units[type].Id}", type, carries ? "carries" : "escort", carries,
                        // A support vehicle of the same type has its own place, which the design leaves out.
                        () => _sim.SetDesign(route, type, r.Places.Count(p => p.Type == type && (company || p.Hauls || !_sim.IsTender(type))) + 1, Owners.Player));
                }
                // A tanker that hauls a liquid can join any line, whatever the line carries: one row for each liquid.
                if (!company)
                    foreach (int good in _sim.Liquids())
                    {
                        int liquid = good;
                        if (r.Places.Exists(p => p.Out == liquid || p.Back == liquid)) continue;
                        Row($"Haul{_sim.Data.Goods[liquid].Id}", _sim.HaulerFor(liquid), $"hauls {_sim.Data.Goods[liquid].Name.ToLowerInvariant()}", true,
                            () => _sim.AddGood(route, liquid, false, 1, Owners.Player));
                    }
                if (!company)
                    for (int t = 0; t < _sim.Data.Units.Count; t++)
                    {
                        int type = t;
                        if (_sim.IsTender(type) && Offered(type)) Row($"Support{_sim.Data.Units[type].Id}", type, "support, one a convoy", false, () => _sim.SetSupport(route, type, Owners.Player));
                    }
                return () => { foreach (var u in updates) u(); };
            });
    }

    /// <summary>
    /// Lists the goods a new supply line can carry, at the mouse; what the origin has most of comes first. An entry point
    /// offers only what home sends there, and what is waiting there. Returns false, with a message, when it has nothing to offer.
    /// </summary>
    public bool AskForGood(Building origin, Action<int> chosen)
    {
        var arriving = origin.EntryPoint == null ? null
            : _sim.Arrivals(origin).GroupBy(a => a.Good).ToDictionary(a => a.Key, a => a.Sum(x => x.PerMinute));
        var goods = Enumerable.Range(0, _sim.Data.Goods.Count).Where(g => _sim.Sends(origin, g))
            .OrderByDescending(g => origin.Stock[g]).ToList();
        if (goods.Count == 0)
        {
            Message($"Nothing arrives at the {PlaceName(origin.Id).ToLowerInvariant()}");
            return false;
        }
        CloseList();
        var at = GetViewport().GetMousePosition();
        OpenList("new line", new Rect2(at, Vector2.Zero), () => _input.Tool == Tool.RouteTo, () => "goods", into =>
        {
            ListHeader("route", Colors.White, $"Load at the {PlaceName(origin.Id).ToLowerInvariant()}");
            var updates = new List<Action>();
            foreach (int g in goods)
            {
                int good = g;
                string rate = arriving != null && arriving.TryGetValue(good, out float perMinute) ? $"   +{perMinute:0} a minute" : "";
                updates.Add(GoodRow(into, good, origin, $"Good{good}", rate, null, false, () =>
                {
                    CloseList();
                    chosen(good);
                }));
            }
            return () => { foreach (var u in updates) u(); };
        });
        return true;
    }
}
