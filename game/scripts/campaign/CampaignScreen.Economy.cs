using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.Game;

// Economy mode: a place's stocks, facilities, production lines and works in the bar; the windows for sending goods,
// building, the world market, and what is short and why.
public partial class CampaignScreen
{
    Sheet _send = null!, _build = null!, _market = null!, _shortages = null!;
    /// <summary>Where the send window sends to.</summary>
    int _to = CampaignSim.Home;
    readonly Dictionary<int, float> _sendAmounts = new(), _tradeAmounts = new();
    readonly Dictionary<int, int> _vehicleAmounts = new();
    bool _repeat;

    bool Mine(int place) => place == CampaignSim.Home || V.Controller(place) == Me;

    static VBoxContainer Group(Container into, string heading, string tooltip = "")
    {
        var group = Ui.Spaced(new VBoxContainer(), 4);
        var label = Ui.Text(heading, 13, Ui.Dim);
        label.MouseFilter = Control.MouseFilterEnum.Stop;
        label.TooltipText = tooltip;
        group.AddChild(label);
        into.AddChild(group);
        return group;
    }

    void EconomyBar(Container into)
    {
        var buttons = Ui.Spaced(new VBoxContainer(), 3);
        into.AddChild(buttons);
        bool mine = Mine(Place);
        string? notYours = mine ? null : $"{NameOf(Place)} isn't yours";
        buttons.AddChild(Act("CampaignSend", "Send", "route", () => { _to = Place == CampaignSim.Home ? V.Regions.DefaultIfEmpty(CampaignSim.Home).First() : CampaignSim.Home; _send.Show(); },
            Data.Descriptions.Orders.GetValueOrDefault("send", ""), notYours));
        buttons.AddChild(Act("CampaignBuild", "Build", "wrench", () => _build.Show(), Data.Descriptions.Orders.GetValueOrDefault("build", ""), notYours));
        var dealings = Ui.Spaced(new HBoxContainer(), 3);
        buttons.AddChild(dealings);
        dealings.AddChild(Act("CampaignMarket", "Market", "money", () => _market.Show(), "The world market, offers, agreements and other nations"));
        dealings.AddChild(Act("CampaignDiplomacy", "Diplomacy", "flag", () => ShowDiplomacy(HolderOf(Place)), "Other countries: relations, gifts and treaties"));
        buttons.AddChild(Act("CampaignShortages", "Shortages", "alert", () => _shortages.Show(), "What is short, and why"));
        buttons.AddThemeConstantOverride("separation", 2);
        foreach (var button in buttons.GetChildren().OfType<Button>().Concat(dealings.GetChildren().OfType<Button>())) button.AddThemeFontSizeOverride("font_size", 14);
        if (!mine) { into.AddChild(Line("", V.IsFriendly(Place) ? "An ally's land: its economy is its own." : "What is made there is not yours to run.", Ui.Dim)); return; }

        var stock = V.StockOf(Place);
        var grid = Ui.Spaced(new GridContainer { Columns = 3 }, 4);
        Group(into, "Stock").AddChild(grid);
        for (int g = 0; g < stock.Length; g++)
        {
            var cell = Ui.Spaced(new HBoxContainer(), 4);
            cell.CustomMinimumSize = new Vector2(70, 0);
            cell.MouseFilter = Control.MouseFilterEnum.Stop;
            cell.TooltipText = $"{GoodName(g)}: {stock[g]:N0} of {V.Storage(Place):N0}" + (V.KeepOf(Place, g) > 0 ? $", {V.KeepOf(Place, g):N0} kept back" : "");
            cell.AddChild(Widgets.GoodPicture(Data.Game.Goods[g], 15));
            cell.AddChild(Ui.Text($"{stock[g]:N0}", 14, stock[g] < 0.5f ? Ui.Faint : Colors.White));
            grid.AddChild(cell);
        }

        IndustrySlots(into);
        LineSlots(into);
    }

    static readonly string[] PriorityNames = { "normal", "first", "last", "off" };
    static readonly Priority[] PriorityOrder = { Priority.Normal, Priority.High, Priority.Low, Priority.Off };

    void IndustrySlots(Container into)
    {
        var levels = V.FacilitiesOf(Place);
        if (!levels.Any(l => l > 0)) { Group(into, "Industry").AddChild(Ui.Text("No facilities here", 15, Ui.Dim)); return; }
        // Two rows, so that everything a place has stays in the bar.
        var row = Ui.Spaced(new GridContainer { Columns = Math.Max(4, (levels.Count(l => l > 0) + 1) / 2) }, 4);
        Group(into, "Industry", "Press a facility to change who gets inputs first").AddChild(row);
        var short_ = V.Reports.Where(r => r.Kind == ReportKind.Short && r.Region == Place && r.Nation == Me).GroupBy(r => r.Item).ToDictionary(g => g.Key, g => g.OrderBy(r => r.Amount).First());
        for (int b = 0; b < levels.Length; b++)
        {
            if (levels[b] <= 0) continue;
            int building = b;
            var def = Data.Game.Buildings[b];
            var priority = V.PriorityOf(Place, b);
            var recipe = def.Recipe == null ? null : Data.Game.Recipe(def.Recipe);
            string what = recipe == null ? "Makes vehicles from its lines" : string.Join(" + ", recipe.Inputs.Keys.Select(k => Data.Game.Goods[Data.Game.Good(k)].Name))
                + (recipe.Inputs.Count > 0 ? " → " : "Extracts ") + string.Join(" + ", recipe.Outputs.Keys.Select(k => Data.Game.Goods[Data.Game.Good(k)].Name));
            string tip = $"{def.Name}, level {levels[b]}\n{Data.Descriptions.Facilities.GetValueOrDefault(def.Id, "")}\n{what}\n"
                + $"Served {PriorityNames[Array.IndexOf(PriorityOrder, priority)]} when inputs are short. Press to change.";
            if (short_.TryGetValue(b, out var lack)) tip += $"\nLast turn it ran at {lack.Amount:P0}, short of {GoodName(lack.Good).ToLowerInvariant()}.";
            var (slot, column) = Ui.Slot($"Facility_{def.Id}", new Vector2(58, 68), () =>
            {
                Withdraw<SetPriority>(o => o.Region == Place && o.Building == building);
                Give(new SetPriority { Region = Place, Building = building, Priority = PriorityOrder[(Array.IndexOf(PriorityOrder, priority) + 1) % 4] });
            }, tip);
            var icon = Ui.Picture(Ui.BuildingIcon(def, Data.Game), 28, priority == Priority.Off ? Ui.Faint : short_.ContainsKey(b) ? Ui.Warn : Colors.White);
            column.AddChild(icon);
            var state = Ui.Text(priority == Priority.Normal ? "" : PriorityNames[Array.IndexOf(PriorityOrder, priority)], 11, priority == Priority.High ? Ui.Accent : Ui.Dim);
            state.HorizontalAlignment = HorizontalAlignment.Center;
            column.AddChild(state);
            Widgets.Corner(slot, $"{levels[b]}", 12);
            if (Place != CampaignSim.Home && Sim.State.Regions[Place].Damage[b] > 0.01f)
            {
                var damage = new Meter(Ui.Alarm, 50, 4);
                damage.Set(Sim.State.Regions[Place].Damage[b]);
                column.AddChild(damage);
            }
            row.AddChild(slot);
        }
    }

    void LineSlots(Container into)
    {
        var units = Enumerable.Range(0, Data.Game.Units.Count)
            .Where(u => V.PlantFor(Place, u) >= 0 && V.Unlocked(Data.Game.Units[u].Id, false)).ToList();
        if (units.Count == 0) return;
        var row = Ui.Spaced(new HBoxContainer(), 4);
        Group(into, "Production", "How the plants' capacity is shared between vehicles").AddChild(row);
        float total = units.Sum(u => V.ShareOf(Place, u));
        foreach (int u in units)
        {
            int unit = u;
            var def = Data.Game.Units[u];
            float share = V.ShareOf(Place, u);
            var box = Ui.Spaced(new VBoxContainer(), 1);
            var (slot, column) = Ui.Slot($"Line_{def.Id}", new Vector2(64, 62), () => SetShare(unit, share > 0 ? 0 : 1),
                $"{def.Name}: {(share > 0 ? $"{share / total:P0} of the plant" : "not being made")}\nPress to {(share > 0 ? "stop it" : "start it")}."
                + $"\nIn reserve: {V.Own.Pool[u]}. Crew: {def.Crew}.\n{Data.Descriptions.Orders.GetValueOrDefault("line", "")}");
            column.AddChild(Ui.Picture(UnitIcon(u), 24, share > 0 ? Colors.White : Ui.Faint));
            var meter = new Meter(Ui.Accent, 48, 4);
            meter.Set(V.Lines.FirstOrDefault(l => l.Place == Place && l.Unit == unit)?.Progress ?? 0);
            column.AddChild(meter);
            Widgets.Corner(slot, share > 0 ? $"{share / total:P0}".Replace(" %", "%") : "", 13);
            box.AddChild(slot);
            var steps = Ui.Spaced(new HBoxContainer(), 0);
            steps.Alignment = BoxContainer.AlignmentMode.Center;
            steps.AddChild(Ui.Glyph($"LineDown_{def.Id}", "minus", 14, () => SetShare(unit, Math.Max(0, share - 1)), "A smaller share"));
            steps.AddChild(Ui.Glyph($"LineUp_{def.Id}", "plus", 14, () => SetShare(unit, share + 1), "A larger share"));
            box.AddChild(steps);
            row.AddChild(box);
        }
    }

    void SetShare(int unit, float share)
    {
        Withdraw<SetLine>(o => o.Region == Place && o.Unit == unit);
        Give(new SetLine { Region = Place, Unit = unit, Share = share });
    }

    // ---- The windows ----

    void BuildEconomyWindows()
    {
        _send = new Sheet(this, "SendWindow", 760, SendContent);
        _build = new Sheet(this, "BuildWindow", 700, BuildContent);
        _market = new Sheet(this, "MarketWindow", 1180, MarketContent);
        _diplomacy = new Sheet(this, "DiplomacyWindow", 1120, DiplomacyContent);
        _shortages = new Sheet(this, "ShortageWindow", 900, ShortageContent);
    }

    /// <summary>A button that opens a list of places to choose from.</summary>
    static OptionButton Places(string name, IReadOnlyList<int> places, Func<int, string> named, int chosen, Action<int> choose)
    {
        var options = new OptionButton { Name = name, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(180, 0) };
        for (int i = 0; i < places.Count; i++) options.AddItem(named(places[i]), i);
        options.Selected = Math.Max(0, places.ToList().IndexOf(chosen));
        options.ItemSelected += i => choose(places[(int)i]);
        return options;
    }

    /// <summary>A typed amount counts as soon as it is typed: the buttons take no focus, so it may never be entered.</summary>
    static void Typed(LineEdit edit, Action<float> take) => edit.TextChanged += text => take(float.TryParse(text, out float n) ? Math.Max(0, n) : 0);

    void SendContent(VBoxContainer into)
    {
        Title(into, "route", $"Send from {NameOf(Place)}", _send);
        var places = V.Places.Where(p => p != Place).ToList();
        if (places.Count == 0 || !Mine(Place)) { into.AddChild(Ui.Text("There is nowhere to send to", 16, Ui.Dim)); return; }
        if (!places.Contains(_to)) _to = places[0];

        var head = Ui.Spaced(new HBoxContainer(), 10);
        into.AddChild(head);
        head.AddChild(Ui.Text("To", 16, Ui.Dim));
        head.AddChild(Places("SendTo", places, NameOf, _to, p => { _to = p; Changed(); }));
        var repeat = Ui.Button("Every turn", () => { }, "Send the same amount each turn until you stop it", toggle: true);
        repeat.Name = "SendRepeat";
        repeat.ButtonPressed = _repeat;
        repeat.Toggled += on => _repeat = on;
        head.AddChild(repeat);

        var table = Ui.Spaced(new VBoxContainer(), 2);
        into.AddChild(table);
        var heading = Ui.Spaced(new HBoxContainer(), 10);
        table.AddChild(heading);
        Cell(heading, "", 160);
        Cell(heading, "here", 80, Ui.Dim, 13, true);
        Cell(heading, "keep here", 140, Ui.Dim, 13).HorizontalAlignment = HorizontalAlignment.Center;
        Cell(heading, "send", 140, Ui.Dim, 13).HorizontalAlignment = HorizontalAlignment.Center;
        var stock = V.StockOf(Place);
        for (int g = 0; g < stock.Length; g++)
        {
            int good = g;
            var def = Data.Game.Goods[g];
            var row = Ui.Spaced(new HBoxContainer(), 10);
            table.AddChild(row);
            var name = Ui.Spaced(new HBoxContainer(), 6);
            name.CustomMinimumSize = new Vector2(160, 0);
            name.AddChild(Widgets.GoodPicture(def, 16));
            name.AddChild(Ui.Text(def.Name, 15));
            row.AddChild(name);
            Cell(row, $"{StockMath.Shown(stock[g]):N0}", 80, null, 15, true);
            var keep = Ui.Spaced(new HBoxContainer(), 2);
            keep.CustomMinimumSize = new Vector2(140, 0);
            row.AddChild(keep);
            Widgets.AmountControls(keep, "Keep{0}_" + def.Id, "Kept back here: not sent away or used by vehicle plants", () => V.KeepOf(Place, good), amount =>
            {
                amount = Math.Max(0, amount);
                if (amount == V.KeepOf(Place, good)) return;
                Withdraw<Keep>(o => o.Region == Place && o.Good == good);
                Give(new Keep { Region = Place, Good = good, Amount = amount });
                V = Sim.View(Me);
            }, 100);
            var send = Ui.Spaced(new HBoxContainer(), 2);
            send.CustomMinimumSize = new Vector2(140, 0);
            row.AddChild(send);
            var edit = Widgets.AmountControls(send, "Send{0}_" + def.Id, "How much to send", () => _sendAmounts.GetValueOrDefault(good), amount =>
            {
                _sendAmounts[good] = Math.Max(0, amount);
                Changed();
            }, 100);
            Typed(edit, n => _sendAmounts[good] = n);
            row.AddChild(Act($"Send_{def.Id}", "Send", "arrow", () =>
            {
                if (Give(new Send { From = Place, To = _to, Good = good, Amount = _sendAmounts.GetValueOrDefault(good), Repeat = _repeat })) _sendAmounts.Remove(good);
            }, $"Send to {NameOf(_to)}"));
        }

        VehiclesToSend(into);
        Standing(into);
    }

    void VehiclesToSend(VBoxContainer into)
    {
        if (_to == CampaignSim.Home || Enumerable.Range(0, Data.Game.Units.Count).All(u => V.PoolFree(u) == 0)) return;
        into.AddChild(Ui.Text($"Vehicles from the reserves to {NameOf(_to)}", 16, Ui.Dim));
        var row = Ui.Spaced(new HFlowContainer(), 10);
        into.AddChild(row);
        for (int u = 0; u < Data.Game.Units.Count; u++)
        {
            int free = V.PoolFree(u), unit = u;
            if (free == 0) continue;
            var def = Data.Game.Units[u];
            var box = Ui.Spaced(new HBoxContainer(), 4);
            box.MouseFilter = Control.MouseFilterEnum.Stop;
            box.TooltipText = $"{def.Name}: {free} in reserve";
            box.AddChild(Ui.Picture(UnitIcon(u), 18));
            box.AddChild(Ui.Text($"of {free}", 14, Ui.Dim));
            var count = Widgets.AmountControls(box, "Vehicles{0}_" + def.Id, "How many to send", () => Math.Min(free, _vehicleAmounts.GetValueOrDefault(unit)), n =>
            {
                _vehicleAmounts[unit] = (int)Math.Clamp(n, 0, free);
                Changed();
            }, 1, 3);
            Typed(count, n => _vehicleAmounts[unit] = (int)Math.Min(free, n));
            box.AddChild(Act($"SendVehicles_{def.Id}", "", "arrow", () =>
            {
                if (Give(new SendVehicles { Region = _to, Unit = unit, Count = Math.Min(free, _vehicleAmounts.GetValueOrDefault(unit)) })) _vehicleAmounts.Remove(unit);
            }, $"Send them to {NameOf(_to)}"));
            row.AddChild(box);
        }
    }

    /// <summary>What has been ordered sent and hasn't gone, and what goes every turn.</summary>
    void Standing(VBoxContainer into)
    {
        var list = Ui.Spaced(new VBoxContainer(), 0);
        foreach (var order in V.WaitingFor<Send>().Where(o => o.Amount > 0).ToList())
            list.AddChild(Row($"Waiting{list.GetChildCount()}", "close", Ui.Accent,
                $"{order.Amount:N0} {GoodName(order.Good)}: {NameOf(order.From)} → {NameOf(order.To)}{(order.Repeat ? ", every turn" : "")}  (at the end of the turn)",
                () => { Sim.Withdraw(Me, order); Changed(); }, "Take this order back"));
        foreach (var order in V.WaitingFor<SendVehicles>().ToList())
            list.AddChild(Row($"Waiting{list.GetChildCount()}", "close", Ui.Accent, $"{order.Count} {Data.Game.Units[order.Unit].Name} → {NameOf(order.Region)}  (at the end of the turn)",
                () => { Sim.Withdraw(Me, order); Changed(); }, "Take this order back"));
        foreach (var s in V.Shipments.Where(s => s.Repeat).ToList())
            list.AddChild(Row($"Standing{list.GetChildCount()}", "close", Colors.White, $"{s.Amount:N0} {GoodName(s.Good)}: {NameOf(s.From)} → {NameOf(s.To)}, every turn",
                () => Give(new Send { From = s.From, To = s.To, Good = s.Good, Amount = 0, Repeat = true }), "Stop this at the end of the turn"));
        if (list.GetChildCount() == 0) return;
        into.AddChild(Ui.Text("Orders (press to take back)", 14, Ui.Dim));
        into.AddChild(Scroll(list, Math.Min(5, list.GetChildCount()) * 30));
    }

    void BuildContent(VBoxContainer into)
    {
        Title(into, "wrench", $"Build in {NameOf(Place)}", _build);
        if (!Mine(Place)) return;
        var list = Ui.Spaced(new VBoxContainer(), 4);
        var options = Enumerable.Range(0, Data.Game.Buildings.Count)
            .Where(b => Data.Game.Buildings[b] is { Buildable: true } && Data.IsFacility(b) && V.MaxFacilityLevel(Place, b) > 0)
            .Select(b => (Kind: ProjectKind.Facility, Building: b)).ToList();
        if (Place != CampaignSim.Home)
        {
            options.Add((ProjectKind.Road, -1));
            options.Add((ProjectKind.Rail, -1));
            if (V.Map(Place).Coastal) options.Add((ProjectKind.Port, -1));
            options.Add((ProjectKind.Fortification, -1));
            options.Add((ProjectKind.Lab, -1));
        }
        var have = V.Total();
        string group = null;
        foreach (var (kind, b) in Grouped(options))
        {
            bool facility = kind == ProjectKind.Facility;
            if (GroupOf(kind, b) != group)
            {
                group = GroupOf(kind, b);
                list.AddChild(GroupHeading(group));
            }
            var def = facility ? Data.Game.Buildings[b] : null;
            string id = def?.Id ?? kind.ToString().ToLowerInvariant();
            string name = def?.Name ?? WorkName(kind, b);
            string icon = def != null ? Ui.BuildingIcon(def, Data.Game) : kind switch { ProjectKind.Road => "road", ProjectKind.Rail => "rail", ProjectKind.Port => "map_port", ProjectKind.Lab => "lab", _ => "fort" };
            int level = V.LevelOf(Place, kind, b);
            var row = Ui.Spaced(new HBoxContainer(), 10);
            row.MouseFilter = Control.MouseFilterEnum.Stop;
            row.TooltipText = def != null ? Data.Descriptions.Facilities.GetValueOrDefault(def.Id, "") : Data.Descriptions.Infrastructure.GetValueOrDefault(id, "");
            list.AddChild(row);
            row.AddChild(Ui.Picture(icon, 22));
            Cell(row, name, 170);
            Cell(row, $"level {level}", 60, Ui.Dim, 14);
            var cost = V.Instalment(new Project { Nation = Me, Place = Place, Kind = kind, Building = b }).Select(a => a * V.TurnsFor(kind)).ToArray();
            var goods = Goods(cost, g => have[g] < cost[g], 14);
            goods.CustomMinimumSize = new Vector2(200, 0);
            row.AddChild(goods);
            Cell(row, $"{V.TurnsFor(kind)} turns", 60, Ui.Dim, 14);
            var order = new Build { Region = Place, Kind = kind, Building = b };
            row.AddChild(Act($"Build_{id}", "Build", "plus", () => Give(order), $"Raise the {name.ToLowerInvariant()} to the next level", V.Refusal(order)));
        }
        int groups = options.Select(o => GroupOf(o.Kind, o.Building)).Distinct().Count();
        into.AddChild(Scroll(list, Math.Min(380, options.Count * 34 + groups * 24)));

        var queued = Ui.Spaced(new VBoxContainer(), 0);
        foreach (var order in V.WaitingFor<Build>().Where(o => o.Region == Place).ToList())
            queued.AddChild(Row($"Queued{queued.GetChildCount()}", "close", Ui.Accent, $"{WorkName(order.Kind, order.Building)}: starts at the end of the turn",
                () => { Sim.Withdraw(Me, order); Changed(); }, "Take this order back"));
        foreach (var project in V.Projects.Where(p => p.Place == Place).ToList())
            queued.AddChild(Row($"Project{queued.GetChildCount()}", "close", Colors.White, $"{WorkName(project.Kind, project.Building)}: {project.TurnsLeft} turns of goods to go",
                () => Give(new CancelProject { Project = project.Id }), "Give it up; what has gone into it is lost"));
        if (queued.GetChildCount() == 0) return;
        into.AddChild(Ui.Text("Under way (press to cancel)", 14, Ui.Dim));
        into.AddChild(Scroll(queued, Math.Min(4, queued.GetChildCount()) * 30));
    }

    /// <summary>The build window's group of an option: a facility's category, as in the battle palette; roads, rail, ports, fortifications and laboratories share Infrastructure.</summary>
    string GroupOf(ProjectKind kind, int building) => kind == ProjectKind.Facility ? Data.Game.Buildings[building].Category : Infrastructure;

    /// <summary>The options in the palette's group order, a new category from the data after them, and Infrastructure last.</summary>
    IEnumerable<(ProjectKind Kind, int Building)> Grouped(List<(ProjectKind Kind, int Building)> options)
    {
        var order = Hud.Categories.Select(c => c.Id).Concat(options.Select(o => GroupOf(o.Kind, o.Building))).Distinct()
            .Where(g => g != Infrastructure).Append(Infrastructure).ToList();
        return options.OrderBy(o => order.IndexOf(GroupOf(o.Kind, o.Building)));
    }

    /// <summary>A heading over one group of rows, with the palette's picture for it when there is one.</summary>
    static Control GroupHeading(string group)
    {
        var heading = Ui.Spaced(new HBoxContainer(), 6);
        string icon = group == Infrastructure ? "road" : $"cat_{group}";
        if (Godot.FileAccess.FileExists($"res://assets/ui/{icon}.svg")) heading.AddChild(Ui.Picture(icon, 18, Ui.Dim));
        string name = group == Infrastructure ? "Infrastructure" : Hud.Categories.FirstOrDefault(c => c.Id == group).Name ?? group;
        heading.AddChild(Ui.Text(name, 14, Ui.Dim));
        return heading;
    }

    const string Infrastructure = "infrastructure";

    string WorkName(ProjectKind kind, int building) => kind == ProjectKind.Facility ? Data.Game.Buildings[building].Name : kind == ProjectKind.Lab ? "Research lab" : kind.ToString();

    void MarketContent(VBoxContainer into)
    {
        Title(into, "money", $"Market  ·  money {V.Own.Money:N0}", _market);
        var columns = Ui.Spaced(new HBoxContainer(), 24);
        into.AddChild(columns);
        var goods = Ui.Spaced(new VBoxContainer(), 2);
        columns.AddChild(goods);
        goods.AddChild(Ui.Text("World market: bought and sold at home, at the end of the turn", 14, Ui.Dim));
        var home = V.StockOf(CampaignSim.Home);
        for (int g = 0; g < Data.Game.Goods.Count; g++)
        {
            int good = g;
            var def = Data.Game.Goods[g];
            var row = Ui.Spaced(new HBoxContainer(), 8);
            goods.AddChild(row);
            row.AddChild(Widgets.GoodPicture(def, 16));
            Cell(row, def.Name, 110);
            Cell(row, $"{V.PriceOf(g):0.##}", 46, Ui.Dim, 14, true).TooltipText = "Price of one";
            Cell(row, $"{StockMath.Shown(home[g]):N0}", 64, null, 14, true).TooltipText = "At home";
            float amount = _tradeAmounts.GetValueOrDefault(g, 500);
            var trade = Widgets.AmountControls(row, "Trade{0}_" + def.Id, "How much to buy or sell", () => _tradeAmounts.GetValueOrDefault(good, 500),
                a => { _tradeAmounts[good] = Math.Max(0, a); Changed(); }, 100);
            Typed(trade, n => _tradeAmounts[good] = n);
            row.AddChild(Act($"Buy_{def.Id}", "Buy", "", () => { Withdraw<BuyGoods>(o => o.Good == good); Give(new BuyGoods { Good = good, Amount = _tradeAmounts.GetValueOrDefault(good, 500) }); },
                $"Buy at the end of the turn; {amount:N0} costs about {V.Cost(g, amount):N0} money"));
            row.AddChild(Act($"Sell_{def.Id}", "Sell", "", () => { Withdraw<SellGoods>(o => o.Good == good); Give(new SellGoods { Good = good, Amount = _tradeAmounts.GetValueOrDefault(good, 500) }); },
                $"Sell at the end of the turn; {amount:N0} brings about {V.Proceeds(g, amount):N0} money"));
        }

        var others = Ui.Spaced(new VBoxContainer(), 2);
        others.CustomMinimumSize = new Vector2(540, 0);
        columns.AddChild(others);
        Deals(others, false);
        Deals(others, true);
        others.AddChild(Ui.Text("Other nations", 14, Ui.Dim));
        for (int n = 0; n < Data.Nations.Count; n++)
        {
            if (n == Me) continue;
            int other = n;
            var row = Ui.Spaced(new HBoxContainer(), 8);
            others.AddChild(row);
            Cell(row, NationName(n), 210);
            Cell(row, $"relations {V.Own.Relations[n]:+0;-0;0}", 100, Ui.Dim, 14);
            bool embargo = V.Embargoes(n);
            Cell(row, n == V.Enemy ? "at war" : V.Friendly(n) ? "ally" : V.CanTrade(n) ? "trades" : "no trade", 80, Ui.Dim, 14);
            row.AddChild(Act($"Embargo{Data.Nations[n].Def.Id}", embargo ? "Lift embargo" : "Embargo", "stop", () =>
            {
                if (V.WaitingFor<Embargo>().Any(o => o.Nation == other)) Withdraw<Embargo>(o => o.Nation == other);
                else Give(new Embargo { Nation = other, Lift = embargo });
            }, Data.Descriptions.Orders.GetValueOrDefault("embargo", "")));
        }
    }

    /// <summary>One side of the market: what is being bought, or sold, with what is waiting, offered and agreed.</summary>
    void Deals(VBoxContainer into, bool selling)
    {
        var list = Ui.Spaced(new VBoxContainer(), 0);
        bool Sale(Offer offer) => CampaignSim.IsSale(offer, Me);
        foreach (var order in V.Waiting.ToList())
        {
            string? text = order switch
            {
                BuyGoods b when !selling => $"Buying {b.Amount:N0} {GoodName(b.Good)} on the world market",
                SellGoods s when selling => $"Selling {s.Amount:N0} {GoodName(s.Good)} on the world market",
                AcceptOffer a when V.Offers.FirstOrDefault(o => o.Id == a.Offer) is { } taken && Sale(taken) == selling =>
                    selling ? $"Agreeing to sell {NationName(taken.Buyer)} {taken.Amount:N0} {GoodName(taken.Good)} a turn" : $"Taking up {NationName(taken.Seller)}'s offer",
                _ => null,
            };
            if (text == null) continue;
            list.AddChild(Row($"Waiting{(selling ? "Sell" : "")}{list.GetChildCount()}", "close", Ui.Accent, text + " (press to take back)", () => { Sim.Withdraw(Me, order); Changed(); }));
        }
        foreach (var offer in V.Offers.Where(o => Sale(o) == selling).ToList())
        {
            var order = new AcceptOffer { Offer = offer.Id };
            if (V.WaitingFor<AcceptOffer>().Any(o => o.Offer == offer.Id)) continue;
            string text = selling ? $"{NationName(offer.Buyer)} wants {offer.Amount:N0} {GoodName(offer.Good)} a turn for {offer.Turns} turns at {offer.Price:0.##}"
                : offer.Unit < 0 ? $"{NationName(offer.Seller)}: {offer.Amount:N0} {GoodName(offer.Good)} a turn for {offer.Turns} turns at {offer.Price:0.##}"
                : $"{NationName(offer.Seller)}: {offer.Amount:N0} {Data.Game.Units[offer.Unit].Name} for {offer.Amount * offer.Price:N0}";
            var row = Ui.Spaced(new HBoxContainer(), 8);
            row.AddChild(Ui.Picture(offer.Unit < 0 ? GoodIcon(offer.Good) : UnitIcon(offer.Unit), 18, offer.Unit < 0 ? GoodColor(offer.Good) : Colors.White));
            var label = Cell(row, text, 410, null, 14);
            label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            string tip = selling ? $"Agrees to send {NationName(offer.Buyer)} {GoodName(offer.Good).ToLowerInvariant()} each turn from what you have to spare, "
                    + $"paid as it arrives: about {offer.Amount * offer.Price:N0} money a turn"
                : Data.Descriptions.Orders.GetValueOrDefault("accept", "");
            row.AddChild(Act($"Accept{offer.Id}", "Accept", "plus", () => Give(order), tip, V.Refusal(order)));
            list.AddChild(row);
        }
        foreach (var a in V.Agreements.Where(a => (a.Seller == Me) == selling).ToList())
        {
            var order = new CancelAgreement { Agreement = a.Id };
            bool waiting = V.WaitingFor<CancelAgreement>().Any(o => o.Agreement == a.Id);
            var row = Ui.Spaced(new HBoxContainer(), 8);
            row.AddChild(Ui.Picture(GoodIcon(a.Good), 18, GoodColor(a.Good)));
            var label = Cell(row, $"Agreed: {a.Amount:N0} a turn {(selling ? "to " + NationName(a.Buyer) : "from " + NationName(a.Seller))}, {a.TurnsLeft} turns left{(waiting ? " (ending)" : "")}", 410, null, 14);
            label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(Act($"CancelAgreement{a.Id}", "Cancel", "close", () => Give(order), Data.Descriptions.Orders.GetValueOrDefault("cancel", ""), waiting ? "It is ending" : V.Refusal(order)));
            list.AddChild(row);
        }
        var heading = Ui.Text(selling ? "Selling" : "Buying", 14, Ui.Dim);
        heading.Name = selling ? "MarketSelling" : "MarketBuying";
        into.AddChild(heading);
        if (list.GetChildCount() == 0) into.AddChild(Ui.Text(selling ? "Nobody wants to buy now" : "Nothing is offered", 14, Ui.Faint));
        else into.AddChild(Scroll(list, Math.Min(6, list.GetChildCount()) * 28));
    }

    void ShortageContent(VBoxContainer into)
    {
        Title(into, "alert", "What is short, and why", _shortages);
        var shortages = V.Shortages();
        var total = V.Total();
        var home = V.StockOf(CampaignSim.Home);
        var (makes, takes) = V.Industry();
        var list = Ui.Spaced(new VBoxContainer(), 0);
        if (shortages.Count == 0) into.AddChild(Ui.Text("Nothing went short last turn.", 16, Ui.Health));
        foreach (var s in shortages)
        {
            var row = Ui.Spaced(new HBoxContainer(), 10);
            list.AddChild(row);
            row.AddChild(Widgets.GoodPicture(Data.Game.Goods[s.Good], 18));
            Cell(row, GoodName(s.Good), 120);
            int place = s.Place;
            var go = Act($"Short{list.GetChildCount()}", NameOf(s.Place), "", () => GoTo(place), "Show it");
            go.CustomMinimumSize = new Vector2(150, 0);
            row.AddChild(go);
            Cell(row, $"{s.Got:P0}".Replace(" %", "%") + " met", 80, Ui.Alarm, 14);
            string why = s.Why switch
            {
                ShortWhy.Kept => "Kept back: what is left is reserved. Lower \"keep here\" in Send",
                ShortWhy.NoFacility => "No facility of yours makes it: build one, or buy it",
                ShortWhy.NoInput => $"No input: what makes it lacked {GoodName(s.Input).ToLowerInvariant()}",
                ShortWhy.NoWay => "No capacity on the way: you have it elsewhere. Send it, or raise road, rail or port",
                _ => "Too little is made: raise the facilities, or buy more",
            };
            var reason = Cell(row, why, 500, null, 14);
            reason.MouseFilter = Control.MouseFilterEnum.Stop;
            reason.TooltipText = why;
        }
        if (shortages.Count > 0) into.AddChild(Scroll(list, Math.Min(9, shortages.Count) * 32));

        into.AddChild(Ui.Text("Each turn", 14, Ui.Dim));
        var grid = Ui.Spaced(new GridContainer { Columns = 3 }, 12);
        into.AddChild(grid);
        for (int g = 0; g < total.Length; g++)
        {
            var row = Ui.Spaced(new HBoxContainer(), 6);
            row.CustomMinimumSize = new Vector2(280, 0);
            row.MouseFilter = Control.MouseFilterEnum.Stop;
            row.TooltipText = $"{GoodName(g)}: {home[g]:N0} at home, {total[g] - home[g]:N0} in the theater, {makes[g]:0} made and {takes[g]:0} used a turn";
            row.AddChild(Widgets.GoodPicture(Data.Game.Goods[g], 15));
            Cell(row, $"{total[g]:N0}", 66, null, 14, true);
            Cell(row, $"+{makes[g]:0}", 60, Ui.Health, 14, true);
            Cell(row, $"−{takes[g]:0}", 60, takes[g] > makes[g] ? Ui.Warn : Ui.Dim, 14, true);
            grid.AddChild(row);
        }
    }
}
