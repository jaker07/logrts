using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

// Build mode: the palette of buildings, one group at a time, and the panel for a selected building.
public partial class Hud
{
    internal static readonly (string Id, string Name)[] Categories =
        { ("base", "Base: storage and power"), ("extraction", "Mines and wells"), ("materials", "Materials"), ("arms", "Arms and vehicles") };

    string _category = Categories[0].Id;
    /// <summary>The building whose recipe is spelled out beside the palette: the last one pointed at.</summary>
    int _described = -1;

    void BuildCategories(Container into)
    {
        var groups = Ui.Spaced(new VBoxContainer(), 2);
        groups.Alignment = BoxContainer.AlignmentMode.Center;
        into.AddChild(groups);
        foreach (var (id, name) in Categories)
        {
            var b = Ui.Glyph($"Category_{id}", $"cat_{id}", 28, () =>
            {
                if (_category != id) _described = -1;
                _category = id;
                if (_input.BuildingId != 0 || _input.RouteId != 0 || _input.DepositCell >= 0 || _input.RoadId != 0 || _input.BridgeId != 0 || _input.BridgeWorkId != 0) _input.Select(0);
                _nextUpdate = 0;
            }, name, toggle: true);
            _toolButtons.Add((b, () => _category == id && _buildPane.Key.StartsWith("palette")));
            groups.AddChild(b);
        }
        into.AddChild(Ui.Rule());
    }

    /// <summary>The right end of the bar: the tools along the bottom, and above them whatever goes with the selection.</summary>
    void BuildTools(Container into)
    {
        into.AddChild(Ui.Rule());
        var column = Ui.Spaced(new VBoxContainer(), 6);
        column.CustomMinimumSize = new Vector2(172, 0);
        into.AddChild(column);
        _sidePane.Box = Ui.Spaced(new HBoxContainer(), 0);
        _sidePane.Box.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        column.AddChild(_sidePane.Box);
        // Five tools have to fit the column's width, or a long convoy no longer fits the bar.
        var tools = Ui.Spaced(new HBoxContainer(), 0);
        tools.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        column.AddChild(tools);
        void AddTool(string name, string icon, Tool tool, string tip, string key, Func<bool> active)
        {
            var b = Ui.Glyph(name, icon, 24, () => _input.SetTool(active() ? Tool.None : tool), tip, toggle: true, key);
            if (key != "") b.CustomMinimumSize = new Vector2(34, 0); // as wide as the others: the key sits in the corner
            _toolButtons.Add((b, active));
            tools.AddChild(b);
        }
        AddTool("ToolRoad", "road", Tool.Road, "Build a road (R)", "R", () => _input.Tool == Tool.Road);
        var rules = _sim.Data.Rules.Bridge;
        AddTool("ToolPontoon", "pontoon", Tool.Pontoon, $"Build a pontoon bridge: cheap and quick, over up to {rules.Pontoon.MaxMeters:0} m of water,\n"
            + $"{rules.Pontoon.Vehicles} vehicles at a time, easily sunk, gone after the battle", "", () => _input.Tool == Tool.Pontoon);
        AddTool("ToolBridge", "bridge", Tool.Bridge, $"Build a permanent bridge: over up to {rules.Built.MaxMeters:0} m of water,\n"
            + "slow and expensive, stays for later battles", "", () => _input.Tool == Tool.Bridge);
        AddTool("ToolRoute", "route", Tool.RouteFrom, "Set up a convoy route (C)", "C", () => _input.Tool is Tool.RouteFrom or Tool.RouteTo);
        AddTool("ToolDemolish", "bulldozer", Tool.Demolish, "Demolish. Or select a building and press Delete", "", () => _input.Tool == Tool.Demolish);
    }

    // ---- Shared pieces ----

    Action CostRow(Container into, float[] cost, Func<int, bool> lacking, int size = 13) => Widgets.CostRow(into, _sim.Data.Goods, cost, lacking, size);

    /// <summary>A price in a slot: more than three goods take a second row.</summary>
    Action CostRows(Container into, float[] cost, Func<int, bool> lacking, int size = 13)
    {
        var rows = Enumerable.Range(0, cost.Length).Where(g => cost[g] > 0).Chunk(3)
            .Select(part => CostRow(into, cost.Select((p, g) => part.Contains(g) ? p : 0).ToArray(), lacking, size)).ToList();
        return () => { foreach (var row in rows) row(); };
    }

    /// <summary>A building's picture, with what it makes in the corner.</summary>
    Control BuildingPicture(BuildingDef def, int height)
    {
        var picture = Ui.Picture(Ui.BuildingIcon(def, _sim.Data), height);
        picture.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        if (def.Recipe == null) return picture;
        var badge = GoodPicture(_sim.Data.Good(_sim.Data.Recipe(def.Recipe).Outputs.First().Key), height * 2 / 5);
        picture.AddChild(badge);
        badge.Position = new Vector2(height + 1, -2);
        return picture;
    }

    /// <summary>What a building makes, how fast and for how much power, at a level: a higher one is so many times as fast.</summary>
    void RecipeRow(Container into, BuildingDef def, int level = 1)
    {
        float scale = level > 1 ? def.Levels[level - 2].Scale : 1;
        var row = Ui.Spaced(new HBoxContainer(), 5);
        into.AddChild(row);
        void Goods(Dictionary<string, float> goods)
        {
            foreach (var (good, amount) in goods)
            {
                row.AddChild(GoodPicture(_sim.Data.Good(good), 20));
                row.AddChild(Ui.Text($"{amount:0.#}", 15));
            }
        }
        void Power(string text)
        {
            row.AddChild(Ui.Picture("power", 18, PowerColor));
            row.AddChild(Ui.Text(text, 15));
        }
        if (def.Recipe != null)
        {
            var r = _sim.Data.Recipe(def.Recipe);
            if (r.Deposit != null) row.AddChild(Ui.Picture("overlay_deposits", 20, Ui.Dim));
            Goods(r.Inputs);
            row.AddChild(Ui.Picture("arrow", 16, Ui.Dim));
            Goods(r.Outputs);
            row.AddChild(Ui.Picture("clock", 16, Ui.Dim));
            row.AddChild(Ui.Text($"{r.Seconds / scale:0.#}s", 15));
        }
        if (def.Power.Fuel != null)
        {
            row.AddChild(GoodPicture(_sim.Data.Good(def.Power.Fuel), 20));
            row.AddChild(Ui.Picture("arrow", 16, Ui.Dim));
        }
        if (def.Power.Output > 0) Power($"+{def.Power.Output:0.#}");
        if (def.Power.Use > 0) Power($"−{def.Power.Use * scale:0.#}");
        if (def.Power.Storage > 0)
        {
            row.AddChild(Ui.Picture("charge", 18, PowerColor));
            row.AddChild(Ui.Text($"{def.Power.Storage / 60:0}", 15));
        }
    }

    static Label Corner(Control slot, string text, int size = 14, bool left = false) => Widgets.Corner(slot, text, size, left);

    // ---- The palette ----

    Action ShowPalette(Container into)
    {
        var updates = new List<Action>();
        var tiles = Ui.Spaced(new HBoxContainer(), 8);
        into.AddChild(tiles);
        // More than five only fit the bar with narrower places, where long names take two lines.
        bool narrow = _sim.Data.Buildings.Count(d => d.Buildable && d.Category == _category) > 5;
        for (int t = 0; t < _sim.Data.Buildings.Count; t++)
        {
            var def = _sim.Data.Buildings[t];
            if (!def.Buildable || def.Category != _category) continue;
            int type = t;
            bool Placing() => _input.Tool == Tool.Build && _input.BuildType == type;
            var (b, column) = Ui.Slot($"Build_{def.Id}", new Vector2(narrow ? 105 : 116, 0), () => _input.SetTool(Placing() ? Tool.None : Tool.Build, type), toggle: true);
            b.MouseEntered += () => { _described = type; _nextUpdate = 0; };
            column.AddThemeConstantOverride("separation", 8);
            var picture = BuildingPicture(def, 48);
            column.AddChild(picture);
            var name = Ui.Text(def.Name, 14);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            if (narrow)
            {
                name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                name.CustomMinimumSize = new Vector2(94, 0);
                column.AddThemeConstantOverride("separation", 5);
            }
            column.AddChild(name);
            List<string> missing = new();
            var cost = CostRows(column, _sim.StatsFor(Owners.Player).Buildings[type].Cost, g => missing.Contains(_sim.Data.Goods[g].Name.ToLowerInvariant()));
            tiles.AddChild(b);
            string tip = BuildTooltip(def);
            var locked = _sim.BuildingLocked(type, Owners.Player);
            updates.Add(() =>
            {
                missing = _sim.MissingGoods(type);
                cost();
                b.Disabled = locked != null || missing.Count > 0;
                // The cost still has to be read, so only the picture fades.
                picture.Modulate = b.Disabled ? Ui.Faint : Colors.White;
                string wanted = locked != null ? locked + "\n\n" + tip : missing.Count == 0 ? tip : _sim.BuildingShortfall(type) + "\n\n" + tip;
                if (b.TooltipText != wanted) b.TooltipText = wanted;
                b.SetPressedNoSignal(Placing());
            });
            if (_described < 0) _described = type;
        }
        return () => { foreach (var u in updates) u(); };
    }

    /// <summary>What the building last pointed at in the palette does.</summary>
    Action ShowDescribed(Container into)
    {
        var about = Ui.Spaced(new VBoxContainer(), 6);
        about.CustomMinimumSize = new Vector2(300, 0);
        about.Alignment = BoxContainer.AlignmentMode.Center;
        into.AddChild(about);
        int shown = -1;
        return () =>
        {
            if (_input.Tool == Tool.Build) _described = _input.BuildType;
            if (shown == _described) return;
            shown = _described;
            Ui.Clear(about);
            var def = _sim.Data.Buildings[shown];
            about.AddChild(Ui.Text(def.Name, 19));
            RecipeRow(about, def);
            string note = def.Repair != null ? $"Repairs vehicles, {def.Repair.Bays} at once" : def.Charging != null ? "Charges electric vehicles in the base's reach" : def.Power.Storage > 0 ? "Keeps power that nobody uses for later" : def.Hub != null ? "Starts a new base, supplied by road" : def.ExtraStoragePerGood > 0 ? $"+{def.ExtraStoragePerGood:0} storage for each good"
                : def.Produces.Count > 0 ? "Builds vehicles" : def.Recipe != null && _sim.Data.Recipe(def.Recipe).Deposit != null ? "Place on a deposit" : "";
            if (note != "") about.AddChild(Ui.Text(note, 14, Ui.Dim));
            if (_sim.BuildingLocked(shown, Owners.Player) is { } locked) about.AddChild(Ui.Text(locked, 14, Ui.Warn));
        };
    }

    string BuildTooltip(BuildingDef def)
    {
        var lines = new List<string> { def.Name, "Cost: " + CostText(_sim.Data.Amounts(def.Cost)) };
        if (def.Recipe != null)
        {
            var r = _sim.Data.Recipe(def.Recipe);
            string Side(Dictionary<string, float> goods) =>
                string.Join(" + ", goods.Select(g => $"{g.Value:0.#} {_sim.Data.Goods[_sim.Data.Good(g.Key)].Name.ToLowerInvariant()}"));
            lines.Add(r.Deposit != null ? $"Extracts {Side(r.Outputs)} every {r.Seconds:0} s (needs a deposit).\nMay be built away from every base: trucks then carry the output in." : $"{Side(r.Inputs)} → {Side(r.Outputs)} every {r.Seconds:0} s");
        }
        if (def.Power.Use > 0) lines.Add($"Uses {def.Power.Use:0.#} power");
        if (def.Power.Output > 0) lines.Add($"Makes {def.Power.Output:0.#} power" + (def.Power.Fuel != null ? " from fuel" : ""));
        if (def.Power.Storage > 0) lines.Add($"Keeps up to {def.Power.Storage / 60:0} minutes' worth of 1 power that nobody uses, and gives back up to {def.Power.StorageOutput:0.#} at once.\nNeeds no fuel, but is large and easily destroyed");
        if (def.Charging is { } charging) lines.Add($"Charges electric vehicles in the base's reach, with the power that factories leave.\n{charging.PerVehicle * 60:0} charge a minute for each, {charging.PerSecond * 60:0} for all together");
        if (def.Hub != null) lines.Add($"Starts a new base network ({def.Hub.Radius:0} m). Supply it with convoys over roads.\nVehicles within that range refuel from its stock.");
        if (def.ExtraStoragePerGood > 0) lines.Add($"Adds {def.ExtraStoragePerGood:0} storage for each good");
        if (def.Produces.Count > 0) lines.Add("Builds vehicles");
        if (def.Repair != null)
            lines.Add($"Repairs vehicles, {def.Repair.Bays} at once, for {_sim.Data.Rules.VehicleRepair.CostShare:P0} of their steel and parts from 0 to 100%.\nKeeps {CostText(RepairKeeps(def))} from its base ready."
                + "\nIdle damaged vehicles in the base's reach come by themselves; right-click it to send others.");
        return string.Join("\n", lines);
    }

    /// <summary>A vehicle type's fighting figures, as tooltips show them.</summary>
    public string UnitStatsText(int type)
    {
        var s = _sim.StatsFor(Owners.Player).Units[type];
        var lines = new List<string> { $"Armor {s.Armor:0}   Health {s.MaxHealth:0}" };
        lines.Add(s.ChargeCapacity > 0 ? $"Electric: goes {s.ChargeCapacity / s.ChargePerKm:0} km on a charge, uses no fuel, seen from less far"
            : $"{(_sim.Data.Units[type].Drive.Type == "hybrid" ? "Hybrid" : "Diesel")}: goes {s.FuelCapacity / s.FuelPerKm:0} km on {s.FuelCapacity:0} fuel");
        if (s.Range > 0) lines.Add($"Damage {s.Damage:0} (pierces {s.Piercing:0} armor), {60 / s.Cooldown:0} shots a minute, range {s.Range:0} m");
        if (_sim.Data.Units[type].Drones is { } rack) lines.Add($"Drones: damage {rack.Damage:0} (pierces {rack.Piercing:0} armor), {rack.FireRate:0} launches a minute, range {rack.Range:0} m");
        if (_sim.Data.Units[type].Jammer is { } jammer)
            lines.Add($"Takes the enemy's network away within {jammer.Radius:0} m. Slower while it does, and can be located");
        if (_sim.Data.Units[type].Detector is { } detector)
            lines.Add($"Locates what transmits within {detector.Range:0} m, through woods. Two of them, or one that moves on, place it exactly");
        if (_sim.Data.Units[type].Tender is { RepairsTo: > 0 } t)
            lines.Add($"Repairs vehicles within {t.Range:0} m up to {t.RepairsTo * 100:0}%, while both stand still\nCarries {t.Capacity:0} steel and {t.Capacity2:0} parts");
        return string.Join("\n", lines);
    }

    public string CostText(float[] cost)
    {
        var parts = cost.Select((v, g) => (v, g)).Where(x => x.v > 0).Select(x => $"{x.v:0.#} {_sim.Data.Goods[x.g].Name.ToLowerInvariant()}").ToList();
        return parts.Count == 0 ? "nothing" : string.Join(", ", parts);
    }

    // ---- A selected deposit ----

    /// <summary>What it is, how much is left in it, and what it takes to dig it.</summary>
    Action ShowDeposit(Container into)
    {
        int cell = _input.DepositCell;
        var good = _sim.Data.Goods[_sim.Map.DepositGood[cell] - 1];
        int type = Array.FindIndex(_sim.Data.Buildings.ToArray(), b => b.Recipe != null && _sim.Data.Recipe(b.Recipe).Deposit == good.Id);
        var mine = _sim.Data.Buildings[type];
        var recipe = _sim.StatsFor(Owners.Player).Buildings[type].Recipe!;
        float perMinute = _sim.StatsFor(Owners.Player).Buildings[type].Outputs[_sim.Data.Good(good.Id)] * 60 / recipe.Seconds;
        var main = Ui.Spaced(new VBoxContainer(), 7);
        main.CustomMinimumSize = new Vector2(420, 0);
        main.Alignment = BoxContainer.AlignmentMode.Center;
        into.AddChild(main);
        var head = Ui.Spaced(new HBoxContainer(), 14);
        main.AddChild(head);
        head.AddChild(GoodPicture(_sim.Data.Good(good.Id), 44));
        var words = Ui.Spaced(new VBoxContainer(), 1);
        head.AddChild(words);
        words.AddChild(Ui.Text($"{good.Name} deposit", 19));
        var left = Ui.Text("", 17);
        left.Name = "DepositLeft";
        words.AddChild(left);
        var rate = Ui.Text("", 14, Ui.Dim);
        main.AddChild(rate);
        var reach = Ui.Text("", 14, Ui.Dim);
        main.AddChild(reach);
        return () =>
        {
            if (_sim.DepositAt(cell) is not { } deposit) return;
            left.Text = deposit.Left < 1 ? "Exhausted" : $"{deposit.Left:N0} left{(deposit.InSight ? "" : ", when last seen")}";
            left.Modulate = deposit.Left < 1 ? Ui.Alarm : Colors.White;
            rate.Visible = reach.Visible = deposit.Left >= 1;
            rate.Text = $"One {mine.Name.ToLowerInvariant()} digs up to {perMinute:0} a minute";
            reach.Text = deposit.Base is { } hub ? $"In reach of {PlaceName(hub.Id)}" : "Out of reach of your bases: trucks collect from a site here";
        };
    }

    // ---- A selected planned road ----

    /// <summary>How long it still is, what it will cost, who is on it, and a way to call it off.</summary>
    Action ShowRoad(Container into, int id)
    {
        var main = Ui.Spaced(new VBoxContainer(), 7);
        main.CustomMinimumSize = new Vector2(420, 0);
        main.Alignment = BoxContainer.AlignmentMode.Center;
        into.AddChild(main);
        var head = Ui.Spaced(new HBoxContainer(), 14);
        main.AddChild(head);
        head.AddChild(Ui.Picture("road", 44));
        var words = Ui.Spaced(new VBoxContainer(), 1);
        words.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(words);
        words.AddChild(Ui.Text("Planned road", 19));
        var length = Ui.Text("", 17);
        length.Name = "RoadLength";
        words.AddChild(length);
        var cancel = Ui.Glyph("CancelRoad", "close", 24, () => { _sim.CancelRoad(id, Owners.Player); _nextUpdate = 0; }, "Cancel this road (Delete). What is laid already stays");
        cancel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        head.AddChild(cancel);
        var cost = Ui.Text("", 14, Ui.Dim);
        cost.Name = "RoadCost";
        main.AddChild(cost);
        var crew = Ui.Text("", 14, Ui.Dim);
        crew.Name = "RoadCrew";
        main.AddChild(crew);
        return () =>
        {
            if (_sim.FindRoad(id) is not { } road) return;
            var cells = road.Queue.ToArray();
            float left = _sim.RoadLength(cells);
            length.Text = road.Length > left ? $"{left:0} m of {road.Length:0} m left to lay" : $"{left:0} m left to lay";
            cost.Text = $"Still to pay: {CostText(_sim.RoadCost(cells).Select(MathF.Ceiling).ToArray())}{(road.Stalled ? ", waiting for it" : "")}";
            cost.Modulate = road.Stalled ? Ui.Warn : Colors.White;
            int on = Enumerable.Range(0, _sim.State.UnitCount).Count(i => _sim.State.Units[i].Owner == Owners.Player && _sim.RoadOf(_sim.State.Units[i]) == road);
            int at = _sim.Builders(id, Owners.Player);
            crew.Text = on == 0 ? "No engineering vehicle on it. Right-click it with one selected"
                : $"{on} engineering vehicle{(on == 1 ? "" : "s")} on it, {at} at work";
            crew.Modulate = on == 0 ? Ui.Warn : Colors.White;
        };
    }

    // ---- A selected building ----

    Action ShowBuilding(Container into, Building b, List<ConvoyRoute> routes)
    {
        var def = _sim.Def(b);
        var updates = new List<Action>();
        Action all = () => { foreach (var u in updates) u(); };
        var main = Ui.Spaced(new VBoxContainer(), 7);
        // A plant with everything on offer and a queue has to fit the bar as well.
        main.CustomMinimumSize = new Vector2(def.Produces.Count > 4 ? 186 : 232, 0);
        main.Alignment = BoxContainer.AlignmentMode.Center;
        into.AddChild(main);
        var head = Ui.Spaced(new HBoxContainer(), def.Recipe == null ? 12 : 30);
        main.AddChild(head);
        head.AddChild(BuildingPicture(def, 44));
        var words = Ui.Spaced(new VBoxContainer(), 1);
        head.AddChild(words);
        words.AddChild(Ui.Text(b.Owner == Owners.Player ? PlaceName(b.Id) : "Enemy " + def.Name.ToLowerInvariant(), 19));
        var status = Ui.Text("", 13, Ui.Dim);
        words.AddChild(status);
        Label? level = null;
        if (def.Levels.Count > 0) { level = Ui.Text("", 13, Ui.Dim); words.AddChild(level); }
        if (_sim.RaidTarget(b) is { } counts)
            words.AddChild(Ui.Text(counts ? "Raid target" : _sim.Restored(b.Id) ? "From an earlier battle, not a raid target"
                : b.Id >= _sim.State.FirstBuiltId ? "Built in this battle, not a raid target" : "Serves the industry, not a raid target", 13, Ui.Dim));
        bool own = b.Owner == Owners.Player;
        var health = Ui.Spaced(new HBoxContainer(), 8);
        health.MouseFilter = Control.MouseFilterEnum.Stop;
        main.AddChild(health);
        updates.Add(StatRow(health, "health", Ui.Health, () => b.Health < 1 || !own ? (b.Health, $"{b.Health * 100:0}%", b.Health < 0.5f ? 1 : 0) : null, own ? 90 : 140));
        if (!own) return all;
        updates.Add(RepairNote(health, b));

        var work = new Meter(Ui.Accent, 0, 4);
        main.AddChild(work);
        updates.Add(() =>
        {
            // While engineers are on it, how the repair stands matters more than what it makes.
            if (b.Complete && b.Health < 1 && _sim.Repairers(b.Id) > 0) (status.Text, status.Modulate) = RepairLine(b);
            else if (b.Complete && def.Repair != null) (status.Text, status.Modulate) = DepotLine(b);
            else
            {
                status.Text = StatusLine(b);
                status.Modulate = b.Status is BuildingStatus.Working or BuildingStatus.Idle or BuildingStatus.Constructing or BuildingStatus.Paused ? Ui.Dim : Ui.Warn;
            }
            work.Visible = !b.Complete || b.Working && def.Repair == null; // a depot has its bays instead
            work.Set(b.Complete ? b.RecipeProgress : b.Progress);
        });
        if (def.Recipe != null || def.Power.Use > 0 || def.Power.Output > 0 && def.Hub == null) RecipeRow(main, def, b.Level);
        if (def.Repair != null) updates.Add(RepairStock(main, b));

        var tools = Ui.Spaced(new HBoxContainer(), 6);
        main.AddChild(tools);
        if (b.Complete && def.Hub != null)
        {
            tools.MouseFilter = Control.MouseFilterEnum.Stop;
            tools.AddChild(Ui.Picture("unit_cargo_truck", 16));
            var trucks = Ui.Text("", 15);
            tools.AddChild(trucks);
            updates.Add(() =>
            {
                int here = _sim.CountTrucks(Owners.Player, u => u.Dock == b.Id), idle = _sim.CountTrucks(Owners.Player, u => u.Job == TruckJob.None);
                trucks.Text = $"{here}";
                tools.TooltipText = $"Trucks here: {here}. Idle in all bases: {idle}"
                    + (def.Hub.Radius > 0 ? $"\nVehicles within {_sim.StatsOf(b).HubRadius:0} m refuel from this stock" : "");
            });
            tools.AddChild(Ui.Glyph("NewRoute", "route", 24, () => _input.SetTool(Tool.RouteFrom), "New convoy route from here (C)"));
        }
        if (b.Complete && (def.Recipe != null || def.Produces.Count > 0))
        {
            Button pause = null!;
            pause = Ui.Glyph("PauseProduction", "pause", 24, () => { _sim.SetPaused(b.Id, pause.ButtonPressed, Owners.Player); _nextUpdate = 0; }, "Pause production", toggle: true);
            updates.Add(() =>
            {
                pause.SetPressedNoSignal(b.Paused);
                pause.TooltipText = b.Paused ? "Production is paused. Press to resume" : "Pause production";
            });
            tools.AddChild(pause);
        }
        if (def.Produces.Count > 0)
        {
            var rally = Ui.Glyph("RallyPoint", "flag", 24, () => _input.SetTool(Tool.Rally), "");
            updates.Add(() => rally.TooltipText = "Rally point: where new vehicles go. Right-click the map, or press this and click"
                + "\nOn one of your vehicles: they follow it, and join its company"
                + "\nOn this building: no rally point. Cargo trucks always stay in the base"
                + (b.Rally is not { } set ? "\n\nNone set" : set.Company > 0 ? $"\n\nNow: company {set.Company}" : set.Unit != 0 ? "\n\nNow: with a vehicle in no company" : "\n\nNow: a place on the map"));
            tools.AddChild(rally);
        }
        if (own && def.Levels.Count > 0)
        {
            // A factory grows one level at a time; the button says what it costs, or why it can't be done now.
            var upgrade = Ui.Glyph("Upgrade", "plus", 24, () => Order(_sim.StartUpgrade(b.Id, Owners.Player)), "");
            updates.Add(() =>
            {
                string? refusal = _sim.UpgradeRefusal(b.Id, Owners.Player);
                upgrade.Disabled = refusal != null;
                upgrade.TooltipText = b.UpgradeTo > 0 ? $"Upgrading to level {b.UpgradeTo} of {def.MaxLevel}: {b.UpgradeProgress * 100:0}%"
                    : refusal != null ? $"Can't upgrade: {refusal}"
                    : $"Upgrade to level {b.Level + 1} of {def.MaxLevel}: {CostText(_sim.UpgradeCost(b))} and engineers' time\nThe {def.Name.ToLowerInvariant()} keeps working until it is done";
                if (level != null) level.Text = b.UpgradeTo > 0 ? $"Level {b.Level}, upgrading to {b.UpgradeTo}" : $"Level {b.Level} of {def.MaxLevel}";
            });
            tools.AddChild(upgrade);
        }
        if (def.Buildable)
            tools.AddChild(Ui.Glyph("Demolish", "bulldozer", 24, () => _input.AskDemolish(b.Id), "Demolish (Delete)"));

        if (b.Complete && def.Produces.Count > 0) Production(into, b, updates);
        if (b.Complete && def.Repair != null) Bays(into, b, updates);

        bool collected = _sim.IsExtractor(b.Type) && _sim.IsRemote(b);
        if (!collected && (!b.Complete || def.Hub == null || routes.Count == 0)) return all;
        into.AddChild(Ui.Rule());
        var scroll = new ScrollContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        into.AddChild(scroll);
        var list = Ui.Spaced(new VBoxContainer(), 4);
        list.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll.AddChild(list);
        if (collected)
        {
            int good = Array.FindIndex(_sim.StatsOf(b).Outputs, o => o > 0);
            var note = Ui.Text("", 14, Ui.Dim);
            list.AddChild(note);
            string carrier = _sim.Data.Goods[good].Carrier == null ? "cargo trucks" : "fuel tankers";
            bool none = b.Complete && b.NoLine && routes.Count == 0;
            updates.Add(() => note.Text = none ? $"No supply line: {StockMath.Shown(b.Stock[good]):0} waiting" : $"Away from every base: {StockMath.Shown(b.Stock[good]):0} waiting for {carrier}");
            if (none)
            {
                var make = Ui.Button("Make supply line", () => _input.SetTool(Tool.RouteFrom), "Then click the base it is to deliver to (C)");
                make.Name = "MakeLine";
                make.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
                make.AddThemeFontSizeOverride("font_size", 14);
                list.AddChild(make);
            }
        }
        if (b.Complete) foreach (var r in routes) updates.Add(RouteRow(list, r, b));
        return all;
    }

    /// <summary>Beside a damaged building's health: the steel a repair takes, or why it can't be done.</summary>
    Action RepairNote(Container into, Building b)
    {
        var row = Ui.Spaced(new HBoxContainer(), 4);
        into.AddChild(row);
        row.AddChild(Ui.Picture("wrench", 14, Ui.Dim));
        var steel = GoodPicture(_sim.Data.Good("steel"), 13);
        row.AddChild(steel);
        var amount = Ui.Text("", 15);
        amount.Name = "RepairSteel";
        row.AddChild(amount);
        return () =>
        {
            row.Visible = b.Complete && b.Health < 1;
            if (!row.Visible) { ((Control)into).TooltipText = ""; return; }
            bool possible = _sim.RepairSteel(b) > 0;
            steel.Visible = possible;
            amount.Text = possible ? $"{MathF.Ceiling(_sim.RepairCost(b)):0}" : "None";
            amount.Modulate = possible ? Colors.White : Ui.Faint;
            var tip = !possible ? $"A {_sim.Def(b).Name.ToLowerInvariant()} can't be repaired"
                : $"Repair: {MathF.Ceiling(_sim.RepairCost(b)):0} steel" + (_sim.UnderFire(b) ? "\nUnder fire: it has to wait" : "")
                    + "\nRight-click it with an engineering vehicle selected";
            var whole = (Control)into;
            if (whole.TooltipText != tip) whole.TooltipText = tip; // setting it again would close an open tooltip
        };
    }

    /// <summary>How a repair that engineers have been sent to is getting on.</summary>
    (string Text, Color Color) RepairLine(Building b)
    {
        int on = _sim.Repairers(b.Id), steel = _sim.Data.Good("steel");
        bool carried = false, fetching = false;
        for (int i = 0; i < _sim.State.UnitCount; i++)
        {
            ref var u = ref _sim.State.Units[i];
            if (!u.Repairing || u.BuildJob != b.Id) continue;
            carried |= u.Store >= 0.01f;
            fetching |= u.Fetching;
        }
        return _sim.UnderFire(b) ? ("Repair waits: under fire", Ui.Warn)
            : !carried && !fetching && !_sim.Hubs.Any(h => h.Owner == b.Owner && h.Complete && _sim.Def(h).Hub!.Radius > 0 && h.Stock[steel] > 0.5f)
                ? ("Repair waits: no steel", Ui.Warn)
            : ($"Being repaired, {on} on it", Ui.Accent);
    }

    // ---- A Vehicle Repair Depot ----

    float[] RepairKeeps(BuildingDef def) => _sim.Data.Amounts(def.Repair!.Keeps);

    /// <summary>What a depot is doing, and if it is held up, by what.</summary>
    (string Text, Color Color) DepotLine(Building b)
    {
        if (b.Hub == null) return ("Not connected to a base", Ui.Warn);
        int here = 0, coming = _sim.Coming(b.Id), turns = _sim.AtDepot(b).Count;
        for (int i = 0; i < _sim.State.UnitCount; i++)
            if (_sim.State.Units[i].RepairAt == b.Id && _sim.State.Units[i].ArrivedAt > 0) here++;
        var missing = _sim.Data.Buildings[b.Type].Repair!.Keeps.Keys.Where(id => b.Stock[_sim.Data.Good(id)] < 0.1f)
            .Select(id => _sim.Data.Goods[_sim.Data.Good(id)].Name.ToLowerInvariant()).ToList();
        if (b.Status == BuildingStatus.MissingInputs || missing.Count > 0 && coming > 0)
            return (missing.Count == 0 ? "Waiting for steel and parts" : "Waiting for " + string.Join(" and ", missing), Ui.Warn);
        if (b.Working) { int n = Math.Min(turns, _sim.Data.Buildings[b.Type].Repair!.Bays); return ($"Repairing {n} vehicle{(n == 1 ? "" : "s")}", Ui.Accent); }
        if (here > turns) return ("Repair waits: under fire", Ui.Warn);
        if (coming > 0) return ($"{coming} on the way", Ui.Dim);
        return missing.Count > 0 ? ("No " + string.Join(" or ", missing) + " to draw", Ui.Warn) : ("Nothing to repair", Ui.Dim);
    }

    /// <summary>The steel and parts a depot has ready.</summary>
    Action RepairStock(Container into, Building b)
    {
        var row = Ui.Spaced(new HBoxContainer(), 8);
        row.MouseFilter = Control.MouseFilterEnum.Stop;
        row.TooltipText = "Ready for repairs, drawn from the base";
        into.AddChild(row);
        var updates = new List<Action>();
        foreach (var (id, keep) in _sim.Data.Buildings[b.Type].Repair!.Keeps)
        {
            int good = _sim.Data.Good(id);
            row.AddChild(GoodPicture(good, 20));
            var amount = Ui.Text("", 15);
            amount.Name = $"Depot_{id}";
            row.AddChild(amount);
            updates.Add(() =>
            {
                amount.Text = $"{StockMath.Shown(b.Stock[good]):0}/{keep:0}";
                amount.Modulate = b.Stock[good] < 0.1f ? Ui.Warn : Colors.White;
            });
        }
        return () => { foreach (var u in updates) u(); };
    }

    /// <summary>A place for each vehicle being worked on, and how many are waiting.</summary>
    void Bays(Container into, Building b, List<Action> updates)
    {
        into.AddChild(Ui.Rule());
        int bays = _sim.Data.Buildings[b.Type].Repair!.Bays;
        for (int k = 0; k < bays; k++)
        {
            int bay = k, unit = 0;
            var (slot, column) = Ui.Slot($"Bay{k}", new Vector2(96, 76), () =>
            {
                if (_sim.UnitIndex(unit) < 0) return;
                _input.SelectUnit(unit);
                _nextUpdate = 0;
            });
            slot.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            column.AddThemeConstantOverride("separation", 7);
            var picture = Ui.Picture("wrench", 28);
            column.AddChild(picture);
            var health = new Meter(Ui.Health, 0, 4);
            column.AddChild(health);
            var share = Ui.Text("", 14);
            share.Name = $"BayHealth{k}";
            share.HorizontalAlignment = HorizontalAlignment.Center;
            column.AddChild(share);
            into.AddChild(slot);
            updates.Add(() =>
            {
                var there = _sim.AtDepot(b);
                unit = bay < there.Count ? there[bay] : 0;
                health.Visible = unit != 0;
                if (unit == 0)
                {
                    picture.Texture = Ui.Icon("wrench", 28);
                    picture.Modulate = Ui.Faint;
                    share.Text = "Free";
                    share.Modulate = Ui.Faint;
                    slot.TooltipText = "A free bay. Right-click the depot with damaged vehicles selected";
                    return;
                }
                var u = _sim.State.Units[_sim.UnitIndex(unit)];
                var def = _sim.Data.Units[u.Type];
                picture.Texture = Ui.Icon(Ui.UnitIcon(def), 28);
                picture.Modulate = Colors.White;
                health.Set(u.Health);
                share.Text = $"{u.Health * 100:0}%";
                share.Modulate = Colors.White;
                var (steel, parts) = _sim.VehicleRepairCost(u, 1 - u.Health);
                var tip = $"{def.Name}\nStill to use: {MathF.Ceiling(steel):0} steel, {MathF.Ceiling(parts):0} parts\nClick to select it";
                if (slot.TooltipText != tip) slot.TooltipText = tip;
            });
        }
        var queue = Ui.Text("", 14, Ui.Dim);
        queue.Name = "RepairQueue";
        queue.CustomMinimumSize = new Vector2(96, 0);
        queue.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        queue.MouseFilter = Control.MouseFilterEnum.Stop;
        into.AddChild(queue);
        updates.Add(() =>
        {
            int here = _sim.AtDepot(b).Count, waiting = Math.Max(0, here - bays), coming = 0;
            for (int i = 0; i < _sim.State.UnitCount; i++)
                if (_sim.State.Units[i].RepairAt == b.Id && _sim.State.Units[i].ArrivedAt == 0) coming++;
            queue.Text = string.Join("\n", new[] { waiting > 0 ? $"{waiting} waiting" : "", coming > 0 ? $"{coming} on the way" : "" }.Where(t => t != ""));
        });
    }

    /// <summary>The version of a vehicle that the plants' panel offers, by the diesel one's type.</summary>
    readonly Dictionary<int, int> _drives = new();

    /// <summary>A vehicle and its versions with other drives, as far as a building makes them.</summary>
    List<int> Drives(BuildingDef plant, int origin)
    {
        string id = _sim.Data.Units[origin].Id;
        return Enumerable.Range(0, _sim.Data.Units.Count).Where(u => u == origin || plant.Produces.Contains(_sim.Data.Units[u].Id)
            && (_sim.Data.Units[u].VariantOf == id || id == "fuel_tanker" && _sim.Data.Units[u].Role == "battery")).ToList();
    }

    string DriveIcon(int type) => _sim.Data.Units[type] is var u && u.Role == "battery" ? "charge" : u.Drive.Type switch { "hybrid" => "drive_hybrid", "electric" => "power", _ => "good_fuel" };

    string DriveName(int type) => _sim.Data.Units[type] is var u && (u.Role == "battery" || u.Drive.Type == "diesel" && u.Tender?.Good == "fuel") ? u.Name
        : u.Drive.Type switch { "hybrid" => "Hybrid drive", "electric" => "Electric drive", _ => "Diesel drive" };

    /// <summary>Vehicles to order.</summary>
    void Production(Container into, Building b, List<Action> updates)
    {
        var def = _sim.Def(b);
        into.AddChild(Ui.Rule());
        // Two rows, as many across as that takes.
        // Versions with another drive share the place of the diesel one, and the battery carrier that of the tanker: its corner switches.
        var makes = def.Produces.Where(id => _sim.Data.Units[_sim.Data.Unit(id)] is { VariantOf: null, Role: not "battery" }).ToList();
        var grid = Ui.Spaced(new GridContainer { Columns = (makes.Count + 1) / 2 }, 6);
        into.AddChild(grid);
        // More than five across only fit the bar with narrower places.
        var slotSize = new Vector2(makes.Count > 10 ? 92 : 96, 76);
        foreach (string id in makes)
        {
            int origin = _sim.Data.Unit(id);
            var drives = Drives(def, origin);
            int type = _drives.TryGetValue(origin, out int picked) && drives.Contains(picked) ? picked : origin;
            var price = _sim.StatsFor(Owners.Player).UnitCosts[type];
            var (order, column) = Ui.Slot($"Order_{id}", slotSize, () =>
            {
                if (_sim.QueueUnit(b.Id, type, Owners.Player) is { } error) Message(error);
                _nextUpdate = 0;
            });
            var picture = Ui.Picture(Ui.UnitIcon(_sim.Data.Units[type]), 28);
            column.AddThemeConstantOverride("separation", 7);
            column.AddChild(picture);
            if (price.Count(p => p > 0) > 3) column.AddThemeConstantOverride("separation", 2);
            var cost = CostRows(column, price, g => b.Hub == null || b.Hub.Stock[g] < price[g], 12);
            grid.AddChild(order);
            if (drives.Count > 1)
            {
                int next = drives[(drives.IndexOf(type) + 1) % drives.Count];
                var drive = Ui.Glyph($"Drive_{id}", DriveIcon(type), 16, () => { _drives[origin] = next; _buildPane.Key = ""; _nextUpdate = 0; },
                    $"{DriveName(type)}. Press for {DriveName(next).ToLowerInvariant()}");
                if (type != origin) drive.Modulate = PowerColor;
                order.AddChild(drive);
                drive.Position = new Vector2(1, 1);
            }
            string tip = _sim.Data.Units[type].Name + "\nCost: " + CostText(price) + "\n" + UnitStatsText(type);
            var locked = _sim.UnitLocked(type, Owners.Player);
            updates.Add(() =>
            {
                cost();
                var lack = locked ?? _sim.UnitShortfall(b, type);
                order.Disabled = lack != null;
                picture.Modulate = order.Disabled ? Ui.Faint : Colors.White;
                var wanted = lack == null ? tip : lack + "\n\n" + tip;
                if (order.TooltipText != wanted) order.TooltipText = wanted;
            });
        }
    }

    /// <summary>What a building has on order. Runs of the same vehicle share a place; pressing one takes the last of the run back off.</summary>
    Action ShowQueue(Container into, Building b)
    {
        var updates = new List<Action>();
        if (b.Queue.Count == 0) return () => { };
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(172, 0), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        into.AddChild(scroll);
        var queue = Ui.Spaced(new GridContainer { Columns = 2 }, 6);
        scroll.AddChild(queue);
        for (int from = 0, to = 0; from < b.Queue.Count; from = to)
        {
            int type = b.Queue[from];
            for (to = from; to < b.Queue.Count && b.Queue[to] == type;) to++;
            int first = from, last = to - 1;
            var (line, column) = Ui.Slot($"Queued{first}", new Vector2(78, 48), () => { _sim.CancelQueued(b.Id, last, Owners.Player); _nextUpdate = 0; },
                $"{last - first + 1} × {_sim.Data.Units[type].Name}\nClick to cancel one and get its supplies back");
            column.AddChild(Ui.Picture(Ui.UnitIcon(_sim.Data.Units[type]), 22));
            queue.AddChild(line);
            if (last > first) Corner(line, $"{last - first + 1}");
            if (first > 0) continue;
            var progress = new Meter(Ui.Accent, 0, 4);
            column.AddChild(progress);
            updates.Add(() => progress.Set(b.QueueProgress));
        }
        return () => { foreach (var u in updates) u(); };
    }

    string StatusLine(Building b)
    {
        string status = BuildingsView.Trouble(_sim, b) is { } trouble ? $"stopped: {trouble}" : BuildingsView.StatusText(b.Status);
        status = char.ToUpperInvariant(status[0]) + status[1..];
        if (!b.Complete) return $"{status}, {b.Progress * 100:0}%";
        if (_sim.Def(b).Hub != null) return $"Holds up to {b.Capacity:0} of each good";
        if (_sim.Def(b).Shelter is { } shelter) return $"Your vehicles within {shelter.Radius:0} m take {(1 - shelter.Damage) * 100:0}% less damage";
        if (_sim.Def(b).Charging != null && b.Hub is { } home)
            return b.Status == BuildingStatus.NoPower ? "Needs power" : b.Status == BuildingStatus.Working ? $"Charging, {home.ChargeRate * 60:0} a minute at most" : "Ready to charge";
        if (_sim.StatsOf(b).PowerStorage is > 0 and var room) return $"Stored power: {b.PowerStored / 60:0} of {room / 60:0}";
        if (_sim.StatsOf(b).Recipe is { } recipe)
        {
            if (b.Working) status += $", {b.RecipeProgress * 100:0}%";
            if (recipe.Deposit != null) status += $", {_sim.ReservesUnder(b):N0} left ({_sim.DepositShare(b) * 100:0}% of the site is on the deposit)";
        }
        return status;
    }

    Action RouteRow(Container into, ConvoyRoute r, Building shownFor)
    {
        var row = Ui.Spaced(new HBoxContainer(), 4);
        row.MouseFilter = Control.MouseFilterEnum.Stop;
        into.AddChild(row);
        bool outgoing = r.From == shownFor.Id;
        foreach (int good in r.Goods.Take(3)) row.AddChild(GoodPicture(good, 20));
        var way = Ui.Picture("arrow", 14, Ui.Dim);
        way.FlipH = !outgoing;
        row.AddChild(way);
        string place = PlaceName(outgoing ? r.To : r.From);
        var name = Ui.Text(place, 15);
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        name.ClipText = true;
        name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; // the tooltip has it whole
        row.AddChild(name);
        row.AddChild(Ui.Picture("unit_cargo_truck", 14, Ui.Dim));
        var count = Ui.Text("", 15);
        row.AddChild(count);
        if (!r.Escorted)
        {
            row.AddChild(Ui.Glyph($"FewerTrucks{r.Id}", "minus", 14, () => { _sim.SetRouteTrucks(r.Id, r.Trucks - 1, Owners.Player); _nextUpdate = 0; }, "Fewer trucks"));
            row.AddChild(Ui.Glyph($"MoreTrucks{r.Id}", "plus", 14, () => { _sim.SetRouteTrucks(r.Id, r.Trucks + 1, Owners.Player); _nextUpdate = 0; }, "More trucks"));
        }
        row.AddChild(Ui.Glyph($"Convoy{r.Id}", "roster", 16, () => _input.SelectRoute(r.Id), "Design the convoys and escorts for this line"));
        row.AddChild(Ui.Glyph($"RemoveRoute{r.Id}", "close", 14, () => { _sim.DeleteRoute(r.Id, Owners.Player); _nextUpdate = 0; }, "Delete line"));
        return () =>
        {
            int working = _sim.CountTrucks(Owners.Player, u => u.Route == r.Id);
            string state = r.Status switch
            {
                RouteStatus.NoTrucks => "no vehicles",
                RouteStatus.NoRoad => "no road",
                RouteStatus.OriginEmpty => "nothing to load",
                RouteStatus.DestinationFull => "destination full",
                RouteStatus.AtMaximum => "destination at its maximum",
                _ => $"{r.Delivered:0} delivered",
            };
            count.Text = !r.Escorted ? $"{working}/{r.Places.Count * Math.Max(1, r.Convoys.Count)}" : $"{_sim.FullConvoys(r)}/{r.Convoys.Count}";
            name.Modulate = count.Modulate = r.Short ? Ui.Alarm : r.Status == RouteStatus.Ok ? Colors.White : Ui.Warn;
            row.TooltipText = $"{GoodNames(r)} {(outgoing ? "to" : "from")} {place}: {count.Text} {(r.Escorted ? "convoys" : "trucks")}, {(_sim.WaitingFor(r) is { } w ? WaitText(w) : state)}{(NeedsText(_sim, r) is { Length: > 0 } needs ? ", " + needs : "")}";
        };
    }
}
