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
        bool mine = Mine(Place);
        string? notYours = mine ? null : $"{NameOf(Place)} isn't yours";
        var here = Group(into, "This place");
        here.AddChild(Act("CampaignSend", "Send", "route", () =>
            {
                // Somewhere with a stock of its own: on the rail grid there is nothing to send.
                _to = V.Stocks.Where(p => !V.SameStock(p, Place)).DefaultIfEmpty(Place == CampaignSim.Home ? V.Regions.DefaultIfEmpty(CampaignSim.Home).First() : CampaignSim.Home).First();
                _send.Show();
            },
            Data.Descriptions.Orders.GetValueOrDefault("send", ""), notYours));
        here.AddChild(Act("CampaignBuild", "Build", "wrench", () => _build.Show(), Data.Descriptions.Orders.GetValueOrDefault("build", ""), notYours));
        here.AddChild(Act("CampaignProduction", "Production", "bld_factory", () => ShowProduction(Place), "What the vehicle plants make, and what holds it up",
            notYours ?? (V.Production(Place).Count == 0 ? "No vehicle plant here" : null)));
        var side = Ui.Spaced(new VBoxContainer(), 4);
        into.AddChild(side);
        var nations = Group(side, "Trade and nations");
        nations.AddChild(Act("CampaignMarket", "Market", "money", () => _market.Show(), "The world market, offers and agreements"));
        nations.AddChild(Act("CampaignDiplomacy", "Diplomacy", "flag", () => ShowDiplomacy(HolderOf(Place)), "Other countries: relations, embargoes, gifts and treaties"));
        var wrong = Group(side, "What is wrong");
        wrong.AddChild(Act("CampaignShortages", "Shortages", "alert", () => _shortages.Show(), "What is short, and why"));
        foreach (var group in new[] { here, nations, wrong })
        {
            group.AddThemeConstantOverride("separation", 2);
            foreach (var button in group.GetChildren().OfType<Button>())
            {
                button.AddThemeFontSizeOverride("font_size", 14);
                button.Alignment = HorizontalAlignment.Left;
                button.SizeFlagsHorizontal = Control.SizeFlags.Fill;
            }
        }
        if (!mine) { into.AddChild(Line("", V.IsFriendly(Place) ? "An ally's land: its economy is its own." : "What is made there is not yours to run.", Ui.Dim)); return; }

        float[] stock = V.StockOf(Place), free = V.StockFree(Place);
        var grid = Ui.Spaced(new GridContainer { Columns = 3 }, 4);
        Group(into, "Stock").AddChild(grid);
        for (int g = 0; g < stock.Length; g++)
        {
            var cell = Ui.Spaced(new HBoxContainer(), 4);
            cell.CustomMinimumSize = new Vector2(70, 0);
            cell.MouseFilter = Control.MouseFilterEnum.Stop;
            float taken = stock[g] - free[g], bought = Place == CampaignSim.Home ? V.Incoming(g) : 0;
            cell.TooltipText = $"{GoodName(g)}: {stock[g]:N0} of {V.Storage(Place):N0}" + (taken >= 0.5f ? $", {taken:N0} of it ordered away this turn" : "")
                + (bought >= 0.5f ? $", {bought:N0} bought and on the way" : "") + (V.KeepOf(Place, g) > 0 ? $", {V.KeepOf(Place, g):N0} kept back" : "");
            cell.AddChild(Widgets.GoodPicture(Data.Game.Goods[g], 15));
            cell.AddChild(Ui.Text(Left(free[g], taken, bought), 14, taken >= 0.5f || bought >= 0.5f ? Ui.Accent : stock[g] < 0.5f ? Ui.Faint : Colors.White));
            grid.AddChild(cell);
        }

        IndustrySlots(into);
        ProductionSummary(into);
    }

    /// <summary>A facility's name under its icon, short enough for the slot; the tooltip has it in full.</summary>
    static readonly Dictionary<string, string> ShortNames = new()
    {
        ["rare_earth_mine"] = "Rare earths", ["munitions_factory"] = "Munitions", ["drone_factory"] = "Drones",
        ["electronics_plant"] = "Electronics", ["chemical_plant"] = "Chemicals",
    };

    static readonly string[] PriorityNames = { "normal", "first", "last", "off" };
    static readonly Priority[] PriorityOrder = { Priority.Normal, Priority.High, Priority.Low, Priority.Off };

    void IndustrySlots(Container into)
    {
        var levels = V.FacilitiesOf(Place);
        if (!levels.Any(l => l > 0)) { Group(into, "Industry").AddChild(Ui.Text("No facilities here", 15, Ui.Dim)); return; }
        // Two rows, so that everything a place has stays in the bar.
        int columns = Math.Max(Math.Min(levels.Count(l => l > 0), 4), (levels.Count(l => l > 0) + 1) / 2);
        float width = Math.Min(92, 560f / columns);
        var row = Ui.Spaced(new GridContainer { Columns = columns }, 4);
        Group(into, "Industry: press to set who gets inputs first",
            "When inputs are short, \"first\" facilities get theirs before the others, \"last\" after them; \"off\" doesn't work.\nPressing goes round: normal, first, last, off.").AddChild(row);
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
            bool changed = V.WaitingFor<SetPriority>().Any(o => o.Region == Place && o.Building == building);
            string tip = $"{def.Name}, level {levels[b]}\n{Data.Descriptions.Facilities.GetValueOrDefault(def.Id, "")}\n{what}\n"
                + $"Served {PriorityNames[Array.IndexOf(PriorityOrder, priority)]} when inputs are short. Press to change: "
                + "first gets its inputs before the others, last after them, off doesn't work." + (changed ? "\nChanged this turn: counts when the turn ends." : "");
            if (short_.TryGetValue(b, out var lack)) tip += $"\nLast turn it ran at {lack.Amount:P0}, short of {GoodName(lack.Good).ToLowerInvariant()}.";
            var (slot, column) = Ui.Slot($"Facility_{def.Id}", new Vector2(width, 56), () =>
            {
                Withdraw<SetPriority>(o => o.Region == Place && o.Building == building);
                Give(new SetPriority { Region = Place, Building = building, Priority = PriorityOrder[(Array.IndexOf(PriorityOrder, priority) + 1) % 4] });
            }, tip);
            var icon = Ui.Picture(Ui.BuildingIcon(def, Data.Game), 24, priority == Priority.Off ? Ui.Faint : short_.ContainsKey(b) ? Ui.Warn : Colors.White);
            column.AddChild(icon);
            var name = Ui.Text(ShortNames.GetValueOrDefault(def.Id, def.Name), 12, priority == Priority.Off ? Ui.Faint : short_.ContainsKey(b) ? Ui.Warn : Colors.White);
            name.Name = "FacilityName";
            name.HorizontalAlignment = HorizontalAlignment.Center;
            name.ClipText = true;
            name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            column.AddChild(name);
            if (priority != Priority.Normal || changed)
                Widgets.Corner(slot, PriorityNames[Array.IndexOf(PriorityOrder, priority)], 11, left: true).Modulate = changed ? Ui.Accent : priority == Priority.High ? Colors.White : Ui.Dim;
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

    // ---- The windows ----

    void BuildEconomyWindows()
    {
        _send = new Sheet(this, "SendWindow", 760, SendContent);
        _build = new Sheet(this, "BuildWindow", 700, BuildContent);
        _market = new Sheet(this, "MarketWindow", 1180, MarketContent);
        _diplomacy = new Sheet(this, "DiplomacyWindow", 1120, DiplomacyContent);
        _shortages = new Sheet(this, "ShortageWindow", 900, ShortageContent);
        _production = new Sheet(this, "ProductionWindow", 1150, ProductionContent);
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
        Intro(into, "Moves goods and vehicles to another of your places when the turn ends, as far as road, rail or sea can carry them. "
            + "Goods that don't fit stay here. \"Keep here\" holds an amount back: it isn't sent away or used by vehicle plants.", 760);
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
        Cell(heading, "here", 120, Ui.Dim, 13, true);
        Cell(heading, "keep here", 140, Ui.Dim, 13).HorizontalAlignment = HorizontalAlignment.Center;
        Cell(heading, "send", 140, Ui.Dim, 13).HorizontalAlignment = HorizontalAlignment.Center;
        float[] stock = V.StockOf(Place), left = V.StockFree(Place);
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
            var here = Cell(row, Left(StockMath.Shown(left[g]), stock[g] - left[g]), 120, stock[g] - left[g] >= 0.5f ? Ui.Accent : null, 15, true);
            here.Name = $"SendHere_{def.Id}";
            here.MouseFilter = Control.MouseFilterEnum.Stop;
            here.TooltipText = $"{stock[g]:N0} here, {left[g]:N0} left after this turn's orders";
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
                int from = Place, to = _to;
                if (Replace(o => o.From == from && o.To == to && o.Good == good && o.Repeat == _repeat,
                    new Send { From = from, To = to, Good = good, Amount = _sendAmounts.GetValueOrDefault(good), Repeat = _repeat })) _sendAmounts.Remove(good);
            }, $"Send to {NameOf(_to)}", V.SameStock(Place, _to) ? "Both are on the rail grid and share one stock" : null));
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
        {
            // One that is being changed is in the list already.
            var change = V.WaitingFor<Send>().LastOrDefault(o => o.Repeat && o.From == s.From && o.To == s.To && o.Good == s.Good);
            if (change is { Amount: > 0 }) continue;
            if (change != null)
                list.AddChild(Row($"Stopping{list.GetChildCount()}", "close", Ui.Accent, $"{GoodName(s.Good)}: {NameOf(s.From)} → {NameOf(s.To)} stops at the end of the turn",
                    () => { Sim.Withdraw(Me, change); Changed(); }, "Let it go on"));
            else list.AddChild(Row($"Standing{list.GetChildCount()}", "close", Colors.White, $"{s.Amount:N0} {GoodName(s.Good)}: {NameOf(s.From)} → {NameOf(s.To)}, every turn",
                () => Give(new Send { From = s.From, To = s.To, Good = s.Good, Amount = 0, Repeat = true }), "Stop this at the end of the turn"));
        }
        if (list.GetChildCount() == 0) return;
        into.AddChild(Ui.Text("Orders (press to take back)", 14, Ui.Dim));
        into.AddChild(Scroll(list, Math.Min(5, list.GetChildCount()) * 30));
    }

    void BuildContent(VBoxContainer into)
    {
        Title(into, "wrench", $"Build in {NameOf(Place)}", _build);
        Intro(into, "Raises one level. The goods shown are the whole cost, taken from this place's stock a part each turn, from the end of this turn. "
            + "A work waits when they are missing. Cancelling loses what has gone in.", 700);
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
        var have = V.TotalFree();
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
            int coming = V.LevelsComing(Place, kind, b);
            var at = Cell(row, coming > 0 ? $"level {level} → {level + coming}" : $"level {level}", 90, coming > 0 ? Ui.Accent : Ui.Dim, 14);
            at.Name = $"Level_{id}";
            var order = new Build { Region = Place, Kind = kind, Building = b };
            var planned = V.AsProject(order);
            var cost = V.Instalment(planned).Select(a => a * planned.TurnsLeft).ToArray();
            var goods = Goods(cost, g => have[g] < cost[g], 14);
            goods.CustomMinimumSize = new Vector2(170, 0);
            row.AddChild(goods);
            Cell(row, $"{planned.TurnsLeft} turns", 60, Ui.Dim, 14);
            row.AddChild(Act($"Build_{id}", "Build", "plus", () => Give(order), $"Raise the {name.ToLowerInvariant()} to the next level", V.Refusal(order)));
        }
        int groups = options.Select(o => GroupOf(o.Kind, o.Building)).Distinct().Count();
        into.AddChild(Scroll(list, Math.Min(380, options.Count * 34 + groups * 24)));

        var queued = Ui.Spaced(new VBoxContainer(), 0);
        foreach (var order in V.WaitingFor<Build>().Where(o => o.Region == Place).ToList())
            queued.AddChild(Row($"Queued{queued.GetChildCount()}", "close", Ui.Accent, $"{WorkName(order.Kind, order.Building)}: starts at the end of the turn",
                () => { Sim.Withdraw(Me, order); Changed(); }, "Take this order back"));
        foreach (var project in V.Projects.Where(p => p.Place == Place).ToList())
            if (V.GivenUp(project.Id))
                queued.AddChild(Row($"GivenUp{queued.GetChildCount()}", "close", Ui.Accent, $"{WorkName(project.Kind, project.Building)}: given up at the end of the turn",
                    () => Withdraw<CancelProject>(o => o.Project == project.Id), "Go on with it"));
            else queued.AddChild(Row($"Project{queued.GetChildCount()}", "close", Colors.White, $"{WorkName(project.Kind, project.Building)}: {project.TurnsLeft} turns of goods to go",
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
        Title(into, "money", $"Market  ·  {MoneyLeft}", _market);
        Intro(into, "Buying and selling at home with money, when the turn ends; large trades move the price. Offers run for the turns shown, "
            + "delivering each turn, and breaking one off harms relations. Relations and embargoes are in Diplomacy.", 1150);
        var columns = Ui.Spaced(new HBoxContainer(), 24);
        into.AddChild(columns);
        var goods = Ui.Spaced(new VBoxContainer(), 2);
        columns.AddChild(goods);
        goods.AddChild(Ui.Text("World market: bought and sold at home, at the end of the turn", 14, Ui.Dim));
        float[] home = V.StockOf(CampaignSim.Home), left = V.StockFree(CampaignSim.Home);
        for (int g = 0; g < Data.Game.Goods.Count; g++)
        {
            int good = g;
            var def = Data.Game.Goods[g];
            var row = Ui.Spaced(new HBoxContainer(), 8);
            goods.AddChild(row);
            row.AddChild(Widgets.GoodPicture(def, 16));
            Cell(row, def.Name, 110);
            Cell(row, $"{V.PriceOf(g):0.##}", 46, Ui.Dim, 14, true).TooltipText = "Price of one";
            float taken = home[g] - left[g], coming = V.Incoming(g);
            var here = Cell(row, Left(StockMath.Shown(left[g]), taken, coming), 124, taken >= 0.5f || coming >= 0.5f ? Ui.Accent : null, 14, true);
            here.Name = $"MarketHere_{def.Id}";
            here.MouseFilter = Control.MouseFilterEnum.Stop;
            here.TooltipText = "At home" + (taken >= 0.5f ? $", after {taken:N0} ordered away this turn" : "") + (coming >= 0.5f ? $"; {coming:N0} bought arrive when the turn ends" : "");
            float amount = _tradeAmounts.GetValueOrDefault(g, 500);
            var trade = Widgets.AmountControls(row, "Trade{0}_" + def.Id, "How much to buy or sell", () => _tradeAmounts.GetValueOrDefault(good, 500),
                a => { _tradeAmounts[good] = Math.Max(0, a); Changed(); }, 100);
            Typed(trade, n => _tradeAmounts[good] = n);
            row.AddChild(Act($"Buy_{def.Id}", "Buy", "", () => Replace(o => o.Good == good, new BuyGoods { Good = good, Amount = _tradeAmounts.GetValueOrDefault(good, 500) }),
                $"Buy at the end of the turn; {amount:N0} costs about {V.Cost(g, amount):N0} money"));
            row.AddChild(Act($"Sell_{def.Id}", "Sell", "", () => Replace(o => o.Good == good, new SellGoods { Good = good, Amount = _tradeAmounts.GetValueOrDefault(good, 500) }),
                $"Sell at the end of the turn; {amount:N0} brings about {V.Proceeds(g, amount):N0} money"));
        }

        var others = Ui.Spaced(new VBoxContainer(), 2);
        others.CustomMinimumSize = new Vector2(540, 0);
        columns.AddChild(others);
        Deals(others, false);
        Deals(others, true);
        var diplomacy = Act("MarketDiplomacy", "Relations and embargoes: Diplomacy", "flag", () => ShowDiplomacy(), "Other countries: relations, embargoes, gifts and treaties");
        diplomacy.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        others.AddChild(diplomacy);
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
                BuyGoods b when !selling => $"{OrderText(b)} for about {V.Cost(b.Good, b.Amount):N0}",
                SellGoods s when selling => $"{OrderText(s)} for about {V.Proceeds(s.Good, s.Amount):N0}",
                AcceptOffer a when V.Offers.FirstOrDefault(o => o.Id == a.Offer) is { } taken && Sale(taken) == selling => $"{OrderText(a)} for {taken.Amount * taken.Price:N0}",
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
            row.AddChild(Act($"Accept{offer.Id}", "Accept", "plus", () => Give(order), tip, No(order)));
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
            row.AddChild(waiting ? Act($"CancelAgreement{a.Id}", "Take back", "close", () => Withdraw<CancelAgreement>(o => o.Agreement == a.Id), "Let the agreement go on")
                : Act($"CancelAgreement{a.Id}", "Cancel", "close", () => Give(order), Data.Descriptions.Orders.GetValueOrDefault("cancel", ""), V.Refusal(order)));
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
        Intro(into, "What went short in the last turn. Press a place to go there. Facilities set to \"first\" in the bar get scarce inputs before the others, "
            + "\"last\" after them.", 900);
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
            string why = WhyShort(s);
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
