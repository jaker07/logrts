using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>The base section and its steps. How the test works is in InputTest.cs.</summary>
public sealed partial class InputTest
{
    /// <summary>The top bar: all bases together, or the base that is selected.</summary>
    async Task TopBarTotals(Building hq, Building depot)
    {
        int steel = Sim.Data.Good("steel");
        var rail = Sim.Hubs.First(h => h.EntryPoint == "south_rail");
        _main.Paused = true;
        bool built = depot.Complete;
        float home = hq.Stock[steel];
        depot.Complete = true;
        depot.Stock[steel] = 30;
        rail.Stock[steel] = 17;
        _main.Input.Select(0);
        await Frames(20);
        string total = $"{StockMath.Shown(home + 30):0}";
        Check(_main.Hud.TopBarPlace == "All bases" && _main.Hud.TopBarAmount(steel) == total, $"with nothing selected the top bar totals the bases ({_main.Hud.TopBarPlace}, {_main.Hud.TopBarAmount(steel)} of {total})");
        string tip = _main.Hud.TopBarTooltip(steel);
        Check(tip.Contains("Headquarters:") && tip.Contains("Forward Operating Base: 30") && tip.IndexOf("entry points") > 0 && tip.IndexOf("South rail: 17") > tip.IndexOf("entry points"),
            $"its tooltip lists each, and the entry points apart ('{tip.Replace("\n", " | ")}')");
        await Snap("topbar_total");
        _main.Input.Select(depot.Id);
        await Frames(20);
        Check(_main.Hud.TopBarPlace == "Forward Operating Base" && _main.Hud.TopBarAmount(steel) == "30", $"a selected base shows its own stock ({_main.Hud.TopBarPlace}, {_main.Hud.TopBarAmount(steel)})");
        await Snap("topbar_base");
        _main.Input.Select(0);
        depot.Complete = built;
        depot.Stock[steel] = rail.Stock[steel] = 0;
        _main.Paused = false;
    }

    /// <summary>A mine's supply line: sending it elsewhere, deleting it and making a new one.</summary>
    async Task MineLine(Building hq, Building depot)
    {
        var map = Sim.Map;
        int mine = Sim.Data.Building("iron_mine");
        _main.Paused = true;
        ExploreAll();
        hq.Stock[Sim.Data.Good("steel")] = 400;
        hq.Stock[Sim.Data.Good("parts")] = 200;
        int spot = map.Nearest(map.Index(map.StartX, map.StartZ), map.Size, i => Sim.CheckPlacement(mine, i % map.Size, i / map.Size, Owners.Player) == null
            && map.DepositGood[i + 1 + map.Size] != 0 && System.Numerics.Vector2.Distance(map.Center(i), hq.Center) > 300);
        Check(spot >= 0 && Sim.PlaceBuilding(mine, spot % map.Size, spot / map.Size, Owners.Player) == null, "a remote mine can be put up");
        var site = Sim.State.Buildings[^1];
        site.Complete = true;
        depot.Complete = true;
        for (int t = 0; t < 10; t++) Sim.Tick();
        var line = Sim.CollectionRoute(site);
        Check(line != null, "it gets a line of its own");
        if (line == null) return;
        var other = line.To == hq.Id ? depot : hq;
        async Task ClickBuilding(Building b)
        {
            _main.Rig.LookAtPoint(new Vector2(b.Center.X, b.Center.Y));
            _main.Rig.Set(420, 0);
            await Frames(10);
            await Click(OnScreen(b.Center));
            await Frames(10);
        }
        _main.Input.SelectRoute(line.Id);
        await Frames(20);
        Check(Named("ChangeDestination") != null && Named("DeleteLine") != null, "a mine's line can be sent elsewhere or deleted");
        BarFits("a mine's line");
        await Snap("line_buttons");
        await ClickNamed("ChangeDestination");
        Check(_main.Input.Tool == Tool.LineTo, "Change destination asks for a base");
        await ClickBuilding(other);
        Check(line.To == other.Id && line.Chosen && _main.Input.Tool == Tool.None, "clicking one sends the line there");
        Check(_main.Input.RouteId == line.Id, "and the line stays selected");
        await Press(Key.Delete);
        Check(!Sim.State.Routes.Contains(line) && site.NoLine && _main.Input.RouteId == 0, "Delete deletes the line");
        await ClickBuilding(site);
        Check(_main.Input.BuildingId == site.Id && Named("MakeLine") != null, "its mine then says it has none, and offers to make one");
        await Snap("mine_no_line");
        await ClickNamed("MakeLine");
        Check(_main.Input.Tool == Tool.RouteTo, "the button asks where to");
        await ClickBuilding(hq);
        line = Sim.CollectionRoute(site);
        Check(line != null && line.To == hq.Id && line.Chosen, "and a click makes the line");
        // The convoy tool, starting at the mine.
        _main.Input.Select(0);
        await Press(Key.C);
        await ClickBuilding(site);
        await ClickBuilding(depot);
        Check(line != null && line.To == depot.Id && !_main.Hud.ListOpen && Sim.State.Routes.Count(r => r.From == site.Id) == 1,
            "the convoy tool from a mine moves its line, with no good to choose");
        _main.Input.Select(0);
        Sim.Demolish(site.Id, Owners.Player);
        _main.Paused = false;
    }

    /// <summary>Where a good is stored, and the question before a demolition. The site is gone afterwards.</summary>
    async Task StoresAndDemolition(Building hq, Building site)
    {
        await ClickNamed("Good_steel");
        await Frames(15);
        Check(_main.Hud.OpenGood == Sim.Data.Good("steel") && Named($"Store{hq.Id}") != null, "clicking a material lists the buildings that hold it");
        await Snap("stores");
        int steel = Sim.Data.Good("steel");
        Check(BattleSim.Minimum(hq, steel) == 0, "a minimum starts at zero");
        await ClickNamed($"MinUp{hq.Id}");
        Check(BattleSim.Minimum(hq, steel) == 10 && Named($"Store{hq.Id}") != null, "plus raises the minimum and keeps the list open");
        await ClickNamed($"MinDown{hq.Id}");
        await ClickNamed($"MinDown{hq.Id}");
        Check(BattleSim.Minimum(hq, steel) == 0, "minus doesn't go below zero");
        await Frames(15);
        var edit = _main.Hud.FindChild($"MinEdit{hq.Id}", true, false) as LineEdit;
        Check(edit != null && edit.IsVisibleInTree(), "there is a number to type the minimum in");
        if (edit != null) await Click(edit.GetGlobalRect().GetCenter());
        // The test's key events carry no characters, so the digits are put in directly; Enter is a real press.
        if (edit != null) { Check(edit.HasFocus(), "clicking the number gives it the keys"); edit.Text = "42"; }
        int seen = 0;
        if (edit != null) edit.GuiInput += _ => seen++;
        foreach (bool down in new[] { true, false })
        {
            Godot.Input.ParseInputEvent(new InputEventKey { Device = Device, Keycode = Key.Enter, PhysicalKeycode = Key.Enter, KeyLabel = Key.Enter, Unicode = 13, Pressed = down });
            await Frames(2);
        }
        Check(BattleSim.Minimum(hq, steel) == 42 && _main.Hud.OpenGood == steel, $"a typed minimum is kept, and the list stays open (seen {seen}, min {BattleSim.Minimum(hq, steel)}, open {_main.Hud.OpenGood}, text {edit?.Text})");
        Sim.SetMinimum(hq.Id, steel, 0, Owners.Player);
        _main.Rig.LookAtPoint(new Vector2(300, 300));
        await ClickNamed($"Store{hq.Id}");
        Check(new Vector2(_main.Rig.Focus.X, _main.Rig.Focus.Z).DistanceTo(new Vector2(hq.Center.X, hq.Center.Y)) < 5 && _main.Hud.OpenGood < 0, "choosing one goes there and closes the list");
        await ClickNamed("Good_fuel");
        Check(_main.Hud.OpenGood >= 0, "another material opens its own list");
        await Press(Key.Escape);
        Check(_main.Hud.OpenGood < 0, "Esc closes the list");

        _main.Input.Select(site.Id);
        await Press(Key.Delete);
        await Frames(15);
        Check(_main.Hud.DemolishAsked == site.Id && Sim.FindBuilding(site.Id) != null, "Delete asks before demolishing");
        await Snap("demolish_site");
        await ClickNamed("DemolishCancel");
        Check(_main.Hud.DemolishAsked == 0 && Sim.FindBuilding(site.Id) != null, "Cancel keeps the building");
        await ClickNamed("Demolish");
        await ClickNamed("DemolishConfirm");
        Check(Sim.FindBuilding(site.Id) == null && _main.Input.BuildingId == 0, "confirming demolishes it");
    }

    /// <summary>Building, roads and convoy routes by mouse, then saving, loading and the menu.</summary>
    /// <summary>The player has explored the whole map: for checks that need deposits far from the base to be known.</summary>
    void ExploreAll() => Array.Fill(Sim.State.Memory(Owners.Player).Explored, (byte)1);

    /// <summary>Clicking a deposit says what it is and what is left in it.</summary>
    async Task Deposits(Building hq)
    {
        int iron = Sim.Data.Good("iron_ore");
        ExploreAll();
        // The nearest iron out of the headquarters' reach, where nothing else is in the way of the click.
        var deposit = Enumerable.Range(0, Sim.Map.DepositGood.Length).Where(c => Sim.Map.DepositGood[c] == iron + 1).Select(c => Sim.DepositAt(c)!)
            .Where(d => d.Base == null).MinBy(d => System.Numerics.Vector2.Distance(d.Center, hq.Center))!;
        _main.Rig.LookAtPoint(new Vector2(deposit.Center.X, deposit.Center.Y));
        float height = _main.Rig.Distance;
        _main.Rig.Set(300, 0);
        await Frames(10);
        await Click(OnScreen(deposit.Center));
        await Frames(15);
        string Left() => (_main.Hud.FindChild("DepositLeft", true, false) as Label)?.Text ?? "";
        Check(_main.Input.DepositCell >= 0 && Left().StartsWith($"{9000:N0} left"), $"clicking a deposit says what is left in it ('{Left()}')");
        await Snap("deposit");
        await Press(Key.Escape);
        await Frames(15);
        Check(_main.Input.DepositCell < 0 && Left() == "", "Esc clears it");
        _main.Rig.Set(height, 0);
        _main.Rig.LookAtPoint(new Vector2(hq.Center.X, hq.Center.Y));
        await Frames(10);
    }

    async Task Base()
    {
        await Start("sandbox");
        var map = Sim.Map;
        var hq = Sim.Hubs[0];

        await Deposits(hq);

        // Building from the panel
        int shop = Sim.Data.Building("machine_shop");
        int spot = map.Nearest(map.Index(map.StartX - 6, map.StartZ - 4), 14, i => Sim.CheckPlacement(shop, i % map.Size, i / map.Size, Owners.Player) == null);
        int before = Sim.State.Buildings.Count;
        await ClickNamed("Category_materials");
        await ClickNamed("Build_machine_shop");
        Check(_main.Input.Tool == Tool.Build, "the build button starts placement");
        await Click(OnScreen(hq.Center));
        Check(Sim.State.Buildings.Count == before && _main.Input.Tool == Tool.Build, "placing on top of the headquarters is refused");
        await Click(OnScreen(new System.Numerics.Vector2(spot % map.Size + 1.5f, spot / map.Size + 1.5f) * MapState.CellSize));
        Check(Sim.State.Buildings.Count == before + 1, "clicking a free spot places the building");
        Check(_main.Input.Tool == Tool.None, "placement ends after one building");
        await LockedEntries(hq);
        await StoresAndDemolition(hq, Sim.State.Buildings[^1]);
        await FactoryUpgrade(hq);
        await RallyPoints(hq);

        // A depot, a road to it, and a convoy route, all by mouse
        int depotType = Sim.Data.Building("depot");
        int depotSpot = map.Nearest(map.Index(map.StartX + 26, map.StartZ), 40, i => Sim.CheckPlacement(depotType, i % map.Size, i / map.Size, Owners.Player) == null);
        _main.Rig.LookAtPoint(new Vector2((map.StartX + depotSpot % map.Size) / 2f, (map.StartZ + depotSpot / map.Size) / 2f) * MapState.CellSize);
        _main.Rig.Set(700, 0);
        await Frames(5);
        await ClickNamed("Category_base");
        await ClickNamed("Build_depot");
        await Click(OnScreen(new System.Numerics.Vector2(depotSpot % map.Size + 1.5f, depotSpot / map.Size + 1.5f) * MapState.CellSize));
        var depot = Sim.State.Buildings[^1];
        await ClickNamed("Build_warehouse");
        await Move(OnScreen(hq.Center + new System.Numerics.Vector2(70, 50)));
        await Snap("placement");
        await Press(Key.R);
        Check(_main.Input.BuildTurn == 1 && _main.Input.Tool == Tool.Build, "R turns the building being placed");
        await Frames(3);
        await Snap("placement_turned");
        for (int k = 0; k < 3; k++) await Press(Key.R);
        Check(_main.Input.BuildTurn == 0, "four presses of R bring it back");
        await Press(Key.Escape);
        Check(depot.Type == depotType, "the depot is placed");
        await Press(Key.R);
        await Click(OnScreen(map.Center(map.Index(map.StartX, map.StartZ + 2))));
        await Click(OnScreen(map.Center(map.Index(depot.X + 1, depot.Z + depot.H))));
        Check(Sim.PlannedRoad(Owners.Player).Count > 0, $"the road tool queues a road ({Sim.PlannedRoad(Owners.Player).Count} cells)");
        await Press(Key.Escape);
        await Click(OnScreen(hq.Center));
        Check(_main.Input.BuildingId == hq.Id, "clicking the headquarters selects it");
        await Snap("range");

        // Ordering a vehicle and taking it back off the queue, then running out of steel.
        await Press(Key.Space);
        int steel = Sim.Data.Good("steel");
        float held = hq.Stock[steel];
        await ClickNamed("Order_engineering_vehicle");
        await Frames(15);
        Check(hq.Queue.Count == 1 && hq.Stock[steel] < held, "ordering a vehicle queues it and takes its steel");
        await ClickNamed("PauseProduction");
        Check(hq.Paused, "the pause button stops production");
        await ClickNamed("PauseProduction");
        Check(!hq.Paused, "pressing it again resumes");
        await Snap("queue");
        await ClickNamed("Queued0");
        await Frames(15);
        Check(hq.Queue.Count == 0 && Mathf.IsEqualApprox(hq.Stock[steel], held), "clicking it in the queue takes it off and gives the steel back");
        hq.Stock[steel] = 0;
        await Frames(15);
        Check(Named("Order_engineering_vehicle")?.Disabled == true, "without steel no vehicle can be ordered");
        await ClickNamed("Category_materials");
        await Frames(15);
        Check(_main.Input.BuildingId == 0 && Named("Build_machine_shop") is { Disabled: true } greyed && greyed.TooltipText.Contains("steel"), "nor a building placed, and its tooltip says why");
        await Snap("no_steel");
        _main.Input.Select(hq.Id);
        hq.Stock[steel] = held;
        await Press(Key.Space);
        await Frames(15);
        await Press(Key.C);
        Check(_main.Input.Tool == Tool.RouteTo, "C starts a route from the selected base");
        await Click(OnScreen(depot.Center));
        await Frames(10);
        Check(_main.Hud.ListOpen && Offered().Count > 1, "the goods are listed to choose from");
        await Snap("new_line_goods");
        await ClickNamed($"Good{Offered()[0]}");
        Check(Sim.State.Routes.Count == 1 && Sim.State.Routes[0].To == depot.Id, "choosing a good creates the route");
        // From an entry point, only what home sends there is offered.
        var rail = Sim.Hubs.First(h => h.EntryPoint == "south_rail");
        var arriving = Sim.Arrivals(rail).Select(a => a.Good).ToHashSet();
        _main.Input.Select(rail.Id);
        await Press(Key.C);
        await Click(OnScreen(hq.Center));
        await Frames(10);
        var offered = Offered();
        Check(_main.Hud.ListOpen && offered.Count > 0 && offered.All(g => arriving.Contains(g) || rail.Stock[g] >= 1),
            $"a route from the rail entry offers only what arrives there ({offered.Count} goods offered)");
        await Snap("entry_goods");
        await Press(Key.Escape);
        Check(!_main.Hud.ListOpen && _main.Input.Tool == Tool.RouteTo, "Esc closes the list first");
        _main.Input.SetTool(Tool.None);
        // A line whose trucks gave up for want of anything to load is shown at the top.
        int parts = Sim.Data.Good("parts");
        rail.Stock[parts] = 0;
        Sim.CreateRoute(rail.Id, hq.Id, parts, 0, Owners.Player);
        var dry = Sim.State.Routes[^1];
        dry.Status = RouteStatus.OriginEmpty;
        await Frames(15);
        Check(Named("WarnRoute") is { Visible: true } warn && warn.TooltipText.Contains("Nothing to load"), "a line with nothing to load is warned of");
        await Snap("route_warning");
        Sim.DeleteRoute(dry.Id, Owners.Player);

        await TopBarTotals(hq, depot);
        await StockPanel(hq, depot);

        if (Looking)
        {
            await Until(() => Sim.State.Routes.Sum(r => r.Delivered) >= 40);
            await Snap("convoys");
        }

        // Save and load. Uses its own file so a player's quicksave is never touched.
        await Press(Key.Space);
        await Press(Key.F5);
        long saved = Sim.State.Tick;
        await Press(Key.Space);
        await Frames(60);
        await Press(Key.Space);
        Check(Sim.State.Tick > saved, "the battle went on after saving");
        await Press(Key.F9);
        await Frames(5);
        Check(Sim.State.Tick == saved && Sim.State.Routes.Count == 1, "loading returns to the saved moment");
        DirAccess.RemoveAbsolute(_main.SavePath);
        // The game was paused to make that check, and loading leaves it paused.
        await Press(Key.Space);
        Check(!_main.Paused, "Space resumes the loaded battle");

        await Press(Key.Escape);
        await Frames(5);
        await ClickButton("Resume");

        await ConvoyDesign();
        await MineLine(hq, depot);
        await RepairDepot(hq);
        await SolarAndCharging(hq);
        if (Looking)
        {
            await VehiclePlant();
            await RemoteMine();
        }
        await FieldRepairs(); // in a battle of its own
        await VehicleReport();
    }

    /// <summary>A Vehicle Repair Depot: the menu, sending a vehicle with a right click, and its panel while it works.</summary>
    async Task RepairDepot(Building hq)
    {
        var map = Sim.Map;
        int type = Sim.Data.Building("vehicle_repair_depot"), size = map.Size;
        foreach (string good in new[] { "steel", "parts" }) hq.Stock[Sim.Data.Good(good)] = 400;
        string Said(string name) => (_main.Hud.FindChild(name, true, false) as Label)?.Text ?? "";
        bool Shows(string text) => _main.Hud.FindChildren("*", "Label", true, false).OfType<Label>().Any(l => l.IsVisibleInTree() && l.Text == text);

        _main.Input.Select(0);
        _main.Paused = true;
        await ClickNamed("Category_base");
        await ClickNamed("Build_vehicle_repair_depot");
        Check(_main.Input.Tool == Tool.Build && _main.Input.BuildType == type, "the depot is in the base group of the build menu");
        BarFits("the base group of the build menu");
        await Snap("depot_menu");
        await Press(Key.Escape);

        int spot = map.Nearest(map.Index(map.StartX - 10, map.StartZ + 8), 30, i => Sim.CheckPlacement(type, i % size, i / size, Owners.Player) == null);
        Sim.PlaceBuilding(type, spot % size, spot / size, Owners.Player);
        var depot = Sim.State.Buildings[^1];
        (depot.Complete, depot.Progress) = (true, 1);

        // No line wants a tank for its escort any more: one that does takes the first free one, damaged or not.
        foreach (var r in Sim.State.Routes.Where(r => r.Owner == Owners.Player && r.Company == 0).ToList())
            Sim.SetDesign(r.Id, Sim.Data.Unit("main_battle_tank"), 0, Owners.Player);
        // Two damaged tanks beside it, and a recon vehicle farther off than it would come from by itself.
        int Damaged(string unit, float health, System.Numerics.Vector2 at)
        {
            int i = Sim.AddUnit(Sim.Data.Unit(unit), Owners.Player, map.Center(map.Nearest(map.CellAt(at), 12, map.Passable)), 0);
            Sim.State.Units[i].Health = health;
            return Sim.State.Units[i].Id;
        }
        // On the headquarters' side of it, so that they are within the base's reach.
        var homeward = System.Numerics.Vector2.Normalize(hq.Center - depot.Center);
        var aside = new System.Numerics.Vector2(-homeward.Y, homeward.X);
        var tanks = new[] { Damaged("main_battle_tank", 0.3f, depot.Center + homeward * 30 + aside * 10), Damaged("main_battle_tank", 0.4f, depot.Center + homeward * 30 - aside * 10) };
        int recon = Damaged("recon_vehicle", 0.5f, hq.Center + new System.Numerics.Vector2(0, hq.H * MapState.CellSize + 130));
        Unit It(int id) => Sim.State.Units[Sim.UnitIndex(id)];
        _main.Paused = false;
        await Until(() => tanks.All(id => It(id).ArrivedAt > 0));
        _main.Paused = true;
        Check(tanks.All(id => It(id).RepairAt == depot.Id) && It(recon).RepairAt == 0, "idle damaged vehicles in the base's reach come by themselves ("
            + string.Join("; ", tanks.Select(id => Sim.UnitIndex(id) < 0 ? "gone" : $"line {It(id).Route}, company {It(id).Company}, depot {It(id).RepairAt}, health {It(id).Health:P0}")) + ")");

        _main.Input.SelectUnit(recon);
        _main.Rig.LookAtPoint(new Vector2((depot.Center.X + It(recon).Pos.X) / 2, (depot.Center.Y + It(recon).Pos.Y) / 2));
        _main.Rig.Set(520, 0);
        await Frames(10);
        await Click(OnScreen(depot.Center), MouseButton.Right);
        Check(It(recon).RepairAt == depot.Id, $"a right click on the depot sends a damaged vehicle to it ('{_main.Hud.MessageText}')");
        await Frames(20);
        Check(Shows("1 for repair"), "and the selection says it is going to be repaired");

        _main.Paused = false;
        await Until(() => It(recon).ArrivedAt > 0);
        _main.Paused = true;
        _main.Input.Select(0);
        _main.Rig.LookAtPoint(new Vector2(depot.Center.X, depot.Center.Y));
        _main.Rig.Set(170, 0);
        await Frames(10);
        await Click(OnScreen(depot.Center));
        await Frames(20);
        Check(_main.Input.BuildingId == depot.Id && Shows("Repairing 2 vehicles") && Said("RepairQueue") == "1 waiting"
            && Said("BayHealth0") == $"{It(tanks[0]).Health * 100:0}%" && Said("Depot_steel").EndsWith("/60") && Said("Depot_parts").EndsWith("/40"),
            $"the depot's panel shows its two bays, who waits and its stock ({Said("BayHealth0")}, {Said("BayHealth1")}, {Said("RepairQueue")}, {Said("Depot_steel")} {Said("Depot_parts")})");
        BarFits("a repair depot");
        await Snap("depot_working");
        await ClickNamed("Bay0");
        Check(_main.Input.Units.SetEquals(new[] { tanks[0] }), "a press on a bay selects the vehicle in it");
        await Frames(20);
        await Snap("depot_vehicle");

        // The base keeps its parts to itself, and the depot's own are gone.
        int parts = Sim.Data.Good("parts");
        Sim.SetMinimum(hq.Id, parts, 100000, Owners.Player);
        depot.Stock[parts] = 0;
        Sim.State.Units[Sim.UnitIndex(tanks[0])].Health = 0.3f;
        Sim.SendToRepair(new[] { tanks[0] }, depot.Id, Owners.Player);
        _main.Input.Select(0);
        await Click(OnScreen(depot.Center));
        _main.Paused = false;
        await Until(() => depot.Status == BuildingStatus.MissingInputs);
        _main.Paused = true;
        await Frames(20);
        Check(Shows("Waiting for parts"), "without parts it says what it waits for");
        await Snap("depot_waiting");
        Sim.SetMinimum(hq.Id, parts, 0, Owners.Player);
        _main.Paused = false;
    }

    /// <summary>The report of all vehicles: opened with U, its figures, a row that selects, and closing it.</summary>
    async Task VehicleReport()
    {
        Label? Count(string type, int column) => (_main.Hud.FindChild($"Vehicles_{type}", true, false) as Button)?.FindChild($"Count{column}", true, false) as Label;
        int trucks = Sim.CountTrucks(Owners.Player, u => Sim.IsTruck(u.Type));
        _main.Input.Select(0);
        await Press(Key.U);
        await Frames(20);
        Check(_main.Hud.VehiclesOpen && Count("cargo_truck", 0)?.Text == $"{trucks}" && Count("main_battle_tank", 0)?.Text is { } tanks && int.Parse(tanks) >= 1,
            $"U opens the report with the number of each type ({Count("cargo_truck", 0)?.Text} trucks of {trucks})");
        await Snap("vehicle_report");
        await ClickNamed("Vehicles_field_maintenance_vehicle");
        await Frames(10);
        Check(!_main.Hud.VehiclesOpen && _main.Input.Units.Count > 0 && _main.Input.Units.All(id => Sim.Data.Units[Sim.State.Units[Sim.UnitIndex(id)].Type].Id == "field_maintenance_vehicle"),
            "a row selects the vehicles of that type");
        await ClickNamed("Vehicles");
        await Frames(10);
        Check(_main.Hud.VehiclesOpen, "the button in the top bar opens it too");
        await Press(Key.Escape);
        await Frames(10);
        Check(!_main.Hud.VehiclesOpen, "and Esc closes it");
    }

    /// <summary>A right click on a damaged vehicle with a field maintenance vehicle selected: it stops beside it and repairs it.</summary>
    async Task FieldRepairs()
    {
        await Start("sandbox");
        ref Unit It(int id) => ref Sim.State.Units[Sim.UnitIndex(id)];
        bool Shows(string text) => _main.Hud.FindChildren("*", "Label", true, false).OfType<Label>().Any(l => l.IsVisibleInTree() && l.Text.Contains(text));
        _main.Paused = true;
        // Open ground out of the base's way, with room for both.
        System.Numerics.Vector2 Open(float x) => Sim.Map.Center(Sim.Map.Nearest(Sim.Map.CellAt(Sim.Hubs[0].Center + new System.Numerics.Vector2(x, 0)), 20, Sim.Map.Passable));
        var at = Open(330);
        int fmv = Sim.State.Units[Sim.AddUnit(Sim.Data.Unit("field_maintenance_vehicle"), Owners.Player, at, 0)].Id, tank = Sim.State.Units[Sim.AddUnit(Sim.Data.Unit("main_battle_tank"), Owners.Player, Open(260), 0)].Id;
        Sim.State.Units[Sim.UnitIndex(tank)].Health = 0.9f;
        var stood = It(tank).Pos;
        _main.Rig.LookAtPoint(new Vector2((at.X + stood.X) / 2, stood.Y));
        _main.Rig.Set(260, 0);
        await Frames(10);
        _main.Input.SelectUnit(fmv);
        await Frames(10);
        await Click(OnScreen(stood), MouseButton.Right);
        Check(It(fmv) is { RepairOrder: 0, Mode: UnitMode.Idle } && _main.Hud.MessageText.Contains("75%"), $"above what it can repair it stays and says so ('{_main.Hud.MessageText}')");
        Sim.State.Units[Sim.UnitIndex(tank)].Health = 0.6f;
        await Click(OnScreen(stood), MouseButton.Right);
        await Frames(20);
        Check(It(fmv).RepairOrder == tank && Shows("Going to repair main battle tank"), $"a right click on a damaged vehicle sends it to repair that ('{_main.Hud.MessageText}')");
        _main.Paused = false;
        await Until(() => It(fmv).Serving);
        await Frames(20);
        Check(System.Numerics.Vector2.Distance(It(tank).Pos, stood) < 0.1f && Shows("Repairing main battle tank"), "it repairs it from beside it, without pushing it away");
        await Snap("field_repair");
    }

    /// <summary>Clicking a supply line on the ground, then designing its convoy and putting one on it.</summary>
    async Task ConvoyDesign()
    {
        var line = Sim.State.Routes[0];
        var middle = _main.Lines.Middle(line.Id) ?? default;
        _main.Rig.LookAtPoint(new Vector2(middle.X, middle.Y));
        _main.Rig.Set(420, 0);
        // Off with the trucks, so that nothing but the line is under the mouse.
        Sim.SetRouteTrucks(line.Id, 0, Owners.Player);
        _main.Input.Select(0);
        await Until(() => Sim.CountTrucks(Owners.Player, u => u.Route == line.Id) == 0);
        await Frames(40);
        await Click(OnScreen(_main.Lines.Middle(line.Id) ?? default));
        await Frames(15);
        Check(_main.Input.RouteId == line.Id, "clicking a supply line selects it");
        await ClickNamed("AddVehicle");
        await ClickNamed("Morecargo_truck");
        await ClickNamed("AddVehicle");
        // Each vehicle that hauls is listed once; support vehicles have a slot and a list of their own.
        int fuelTanker = Sim.Data.Unit("fuel_tanker"), fuelGood = Sim.Data.Good("fuel"), crude = Sim.Data.Good("crude_oil");
        Check(Named("Morefuel_tanker") is { Disabled: false } && Listed("Fuel tanker") == 1 && Named("Supportfuel_tanker") == null,
            $"the vehicle list offers one fuel tanker, on a steel line too ({Listed("Fuel tanker")})");
        await Snap("vehicle_list");
        await ClickNamed("Moremain_battle_tank");
        int good = line.Good;
        Check(line.Design.Count == 2 && line.Max == 0, $"the + lists vehicles to add, and no maximum is set at first ({line.Design.Count})");
        await ClickNamed("RulesOut");
        await ClickNamed($"MaxUp{good}");
        Check(line.Max == 10, "plus sets a maximum for the destination");
        await ClickNamed($"MaxDown{good}");
        Check(line.Max == 0 && _main.Input.RouteId == line.Id && _main.Hud.ListOpen, "minus takes it off again, and the list stays open");
        await Press(Key.Escape);
        Check(!_main.Hud.ListOpen && _main.Input.RouteId == line.Id, "Esc closes it and leaves the line selected");
        await ClickNamed("MoreConvoys");
        Check(line.Convoys.Count == 2, "plus puts another convoy on the line");
        await ClickNamed("FewerConvoys");
        Check(line.Design.Count == 2 && line.Convoys.Count == 1 && Sim.ConvoyMembers(line, line.Convoys[0]).Count == 2,
            $"the panel designs a convoy and puts it on the line ({line.Design.Count} vehicles, {line.Convoys.Count} convoys)");
        BarFits("a convoy");
        await Snap("convoy_panel");
        // The convoy tool used the other way round gives the same line a load to bring back.
        Building near = Sim.FindBuilding(line.From)!, far = Sim.FindBuilding(line.To)!;
        int copper = Sim.Data.Good("copper"), lines = Sim.State.Routes.Count;
        far.Stock[copper] = 90;
        _main.Input.Select(far.Id);
        await Press(Key.C);
        await Click(OnScreen(near.Center));
        await ClickNamed($"Good{copper}");
        await Frames(10);
        Check(Sim.State.Routes.Count == lines && line.TwoWay && line.IsBack(copper), "a route back along a line becomes its load for the way back");
        _main.Input.SelectRoute(line.Id);
        await Frames(15);
        // A second truck, given another load there: two goods out and one back.
        int parts = Sim.Data.Good("parts"), truck = Sim.Data.Unit("cargo_truck");
        await ClickNamed("AddVehicle");
        await ClickNamed("Morecargo_truck");
        await ClickNamed("Out1");
        await Snap("load_list");
        await ClickNamed($"Good{parts}");
        Check(line.Places[1].Out == parts && line.Places[0].Out == good && line.Goods.Count == 3 && !_main.Hud.ListOpen,
            "a vehicle's load is chosen from a list: two goods out and one back");
        await ClickNamed("RulesOut");
        await ClickNamed($"Wait{parts}");
        Check(line.WaitsUntilFull(parts) && !line.WaitsUntilFull(good), "\"wait until full\" is switched on for one good");
        await Snap("rules_list");
        await ClickNamed("RulesOut");
        Check(!_main.Hud.ListOpen, "pressing what opened a list closes it");
        await ClickNamed("Back1");
        await ClickNamed("GoodNone");
        Check(line.Places[1].Back < 0 && line.Places[0].Back == copper, "one vehicle can be told to bring nothing back");
        await ClickNamed("Drop1");
        Check(line.Places.Count == 2 && line.Places.All(p => p.Out != parts) && Sim.State.Units.Take(Sim.State.UnitCount).Count(u => u.Route == line.Id && u.Type == truck && u.Place >= 0) <= 1,
            "its cross takes that truck out of the convoy");
        await Frames(15);
        BarFits("a line with loads both ways");
        await Snap("convoy_two_way");
        // The most a convoy has.
        Sim.SetDesign(line.Id, Sim.Data.Unit("main_battle_tank"), 6, Owners.Player);
        await Frames(15);
        Check(line.Places.Count == BattleSim.ConvoyLimit && Named("Drop6") != null && Named("AddVehicle") is { Disabled: true }, "seven vehicles fill the convoy");
        BarFits("a convoy of seven");
        await Snap("convoy_seven");
        Check(Named("Support") == null, "a full convoy offers no support slot");
        Sim.SetDesign(line.Id, Sim.Data.Unit("main_battle_tank"), 5, Owners.Player);
        Sim.SetSupport(line.Id, fuelTanker, Owners.Player);
        await Frames(15);
        Check(line.Places.Count == BattleSim.ConvoyLimit && Named("Support") is { Disabled: false }, "with support among its seven the slot is there to change it");
        BarFits("a convoy of seven with support");
        await Snap("convoy_seven_support");
        Sim.SetSupport(line.Id, -1, Owners.Player);
        Sim.SetDesign(line.Id, Sim.Data.Unit("main_battle_tank"), 1, Owners.Player);
        await Frames(15);
        // A tanker is added, then told what to haul; a second one goes in the support slot. A cargo truck's load list offers no liquid.
        await ClickNamed("AddVehicle");
        await ClickNamed("Morefuel_tanker");
        int hauling = line.Places.FindIndex(p => p.Type == fuelTanker);
        Check(hauling >= 0 && line.Places[hauling].Out == fuelGood, "a tanker added to a line hauls the liquid there is most of");
        await Frames(15);
        await ClickNamed($"Out{hauling}");
        Check(Named($"Good{fuelGood}") != null && Named($"Good{line.Good}") == null, "its load list offers liquids only");
        await ClickNamed($"Good{crude}");
        Check(line.Places[hauling].Out == crude, "its slot sets it to crude oil");
        await Frames(15);
        await ClickNamed("Support");
        Check(Listed("Fuel tanker") == 1, "the support slot lists the tanker once");
        await Snap("support_list");
        await ClickNamed("Supportfuel_tanker");
        await Frames(15);
        Check(line.Places.Count(p => p.Type == fuelTanker && !p.Hauls) == 1 && line.Places[hauling].Out == crude, "a tanker in the support slot leaves the hauling one alone");
        BarFits("a line with a support vehicle");
        await ClickNamed("AddVehicle");
        await ClickNamed("Morecargo_truck");
        // The escort goes last in the design, so the truck is the last place that carries.
        int lastPlace = line.Places.FindLastIndex(p => p.Type == Sim.Data.Unit("cargo_truck"));
        await Frames(15);
        await ClickNamed($"Out{lastPlace}");
        Check(Named($"Good{line.Good}") != null && Named($"Good{fuelGood}") == null && Named($"Good{crude}") == null,
            "a cargo truck's load list offers its goods but no liquid");
        await Snap("hauling_tanker");
        await ClickNamed("GoodNone");
        if (!Looking) return;
        // With every other tank spoken for, losing the escort leaves the line short.
        var tank = Sim.Data.Unit("main_battle_tank");
        for (int i = 0; i < Sim.State.UnitCount; i++)
            if (Sim.State.Units[i].Type == tank && Sim.State.Units[i].Route == 0) Sim.State.Units[i].Company = 1;
        foreach (int id in Sim.ConvoyMembers(line, line.Convoys[0]))
            if (Sim.UnitIndex(id) is >= 0 and var i && Sim.State.Units[i].Type == tank) Sim.State.Units[i].Health = 0;
        await Frames(90);
        await Snap("convoy_short");
    }

    /// <summary>How many rows of the open list have this text.</summary>
    int Listed(string text) => _main.Hud.FindChild("Choices", true, false).FindChildren("*", "Label", true, false).OfType<Label>().Count(l => l.IsVisibleInTree() && l.Text == text);

    /// <summary>The goods an open list offers, as they stand in it.</summary>
    List<int> Offered() => _main.Hud.FindChildren("Good*", "Button", true, false).OfType<Button>().Where(b => b.IsVisibleInTree())
        .Select(b => int.TryParse(b.Name.ToString()[4..], out int good) ? good : -1).Where(good => good >= 0).ToList();

    /// <summary>A factory is upgraded from its panel. Without room to grow, it waits, and the bar says where.</summary>
    async Task FactoryUpgrade(Building hq)
    {
        bool PanelSays(string text) => _main.Hud.FindChildren("*", "Label", true, false).OfType<Label>().Any(l => l.IsVisibleInTree() && l.Text == text);
        var map = Sim.Map;
        int shop = Sim.Data.Building("machine_shop"), steel = Sim.Data.Good("steel"), parts = Sim.Data.Good("parts");
        int spot = map.Nearest(map.Index(map.StartX - 14, map.StartZ + 6), 40, i => Sim.CheckPlacement(shop, i % map.Size, i / map.Size, Owners.Player) == null);
        if (Looking)
        {
            // Placing it shows how far it can grow.
            _main.Input.SetTool(Tool.Build, shop);
            _main.Rig.LookAtPoint(new Vector2(map.Center(spot).X, map.Center(spot).Y));
            await Frames(10); // the camera has to be there before the pointer is
            await Move(OnScreen(map.Center(spot)));
            await Snap("factory_placing");
            _main.Input.SetTool(Tool.None);
        }
        Sim.PlaceBuilding(shop, spot % map.Size, spot / map.Size, Owners.Player);
        var factory = Sim.State.Buildings[^1];
        factory.Complete = true;
        factory.Progress = 1;
        Sim.Tick(); // connects it to the base network
        hq.Stock[steel] = 400;
        hq.Stock[parts] = 200;
        _main.Input.Select(factory.Id);
        await Frames(15);
        Check(Named("Upgrade") is { Disabled: false }, "a finished factory offers an upgrade button");
        await ClickNamed("Upgrade");
        Check(Sim.FindBuilding(factory.Id)?.UpgradeTo == 2, $"the upgrade button starts the next level ({Sim.FindBuilding(factory.Id)?.UpgradeTo})");
        // Something in the cells the bigger footprint needs: the upgrade waits, the bar says so, and the factory keeps working.
        int blocked = map.Index(factory.X, factory.Z + factory.H);
        map.Blocked[blocked] = 1;
        for (int i = 0; i < 3; i++) Sim.Tick();
        await Frames(10);
        Check(Sim.State.Alerts.Exists(a => a.Kind == "upgrade-no-room" && a.Building == factory.Id), "no room to grow raises an alert");
        Check(Named("RoomAlert") is { Visible: true }, "the bar says the factory has no room to grow");
        await Snap("factory_no_room");
        map.Blocked[blocked] = 0;
        Sim.Tick();
        await Until(() => Sim.FindBuilding(factory.Id)?.Level == 2);
        await Frames(10);
        Check(Named("RoomAlert") is not { Visible: true }, "the alert clears once the upgrade is done");
        Check(PanelSays("6s") && PanelSays("−6"), "the panel gives the new level's speed and power");
        await Snap("factory_upgraded");
    }

    /// <summary>The headquarters' rally point, by right click, with its button and on the minimap.</summary>
    async Task RallyPoints(Building hq)
    {
        bool paused = _main.Paused;
        _main.Paused = true;
        var map = Sim.Map;
        int Of(string type) => Sim.State.Units.Take(Sim.State.UnitCount).First(u => u.Owner == Owners.Player && u.Type == Sim.Data.Unit(type)).Id;
        System.Numerics.Vector2 Place(int id) => Sim.State.Units[Sim.UnitIndex(id)].Pos;
        int lead = Of("main_battle_tank");
        Sim.FormCompany(3, new[] { lead }, Owners.Player);
        // Open ground with nobody on it, near enough to be on screen with the headquarters.
        int spot = map.Nearest(map.CellAt(hq.Center + new System.Numerics.Vector2(30, 90)), 20, c => map.Passable(c) && map.Occupant[c] == 0
            && Enumerable.Range(0, Sim.State.UnitCount).All(i => System.Numerics.Vector2.Distance(Sim.State.Units[i].Pos, map.Center(c)) > 25));
        var ground = map.Center(spot);
        async Task Look(System.Numerics.Vector2 at)
        {
            var middle = (hq.Center + at) / 2;
            _main.Rig.LookAtPoint(new Vector2(middle.X, middle.Y));
            _main.Rig.Set(300, 0);
            await Frames(5);
        }
        await Look(ground);
        _main.Input.Select(hq.Id);
        _main.Hud.Mode = HudMode.Build;
        await Frames(20);
        await Click(OnScreen(ground), MouseButton.Right);
        await Frames(5);
        Check(hq.Rally is { Unit: 0 } r && System.Numerics.Vector2.Distance(r.At, ground) < 8, "right-clicking the map with the headquarters selected sets its rally point");
        Check(_main.Input.BuildingId == hq.Id && _main.Rally.Visible && _main.Rally.Text == "", "the headquarters stays selected, and its rally point is shown");
        BarFits("a headquarters with a rally point");
        await Snap("rally_place");
        await Click(OnScreen(hq.Center), MouseButton.Right);
        await Frames(2);
        Check(hq.Rally == null && !_main.Rally.Visible, "right-clicking the building takes it away");

        // The button, onto a company's vehicle.
        await Look(Place(lead));
        await ClickNamed("RallyPoint");
        Check(_main.Input.Tool == Tool.Rally, "the flag starts placing it");
        _main.Input.TestMouse = OnScreen(Place(lead));
        await Frames(3);
        Check(_main.Input.Hint.Contains("company 3"), $"over a vehicle the hint names the company ({_main.Input.Hint})");
        _main.Input.TestMouse = null;
        await Click(OnScreen(Place(lead)));
        await Frames(5);
        Check(hq.Rally is { Company: 3 } u && u.Unit == lead && _main.Input.Tool == Tool.None && _main.Rally.Text == "Company 3", "clicking a vehicle has new ones join its company");
        await Snap("rally_company");
        _main.Input.Select(0);
        await Frames(3);
        Check(!_main.Rally.Visible, "it is shown only with its building selected");
        // With nothing that makes vehicles selected, a right click sets nothing.
        await Click(OnScreen(ground), MouseButton.Right);
        Check(hq.Rally!.Unit == lead, "a right click with nothing selected did something");

        // On the minimap, where it is always a place.
        _main.Input.Select(hq.Id);
        await Frames(3);
        Check(_main.Input.MapOrder(ground, true) && hq.Rally is { Unit: 0 }, "a right click on the minimap sets it too");
        Sim.ClearRally(hq.Id, Owners.Player);
        Sim.Disband(3, Owners.Player);
        _main.Input.Select(0);
        _main.Paused = paused;
    }

    /// <summary>The fullest panel: a vehicle plant with things in its queue, and a tooltip.</summary>
    async Task VehiclePlant()
    {
        var map = Sim.Map;
        int plant = Sim.Data.Building("vehicle_plant");
        var hq = Sim.Hubs[0];
        foreach (string good in new[] { "steel", "parts", "electronics" }) hq.Stock[Sim.Data.Good(good)] = 400;
        int spot = map.Nearest(map.Index(map.StartX, map.StartZ), 20, i => Sim.CheckPlacement(plant, i % map.Size, i / map.Size, Owners.Player) == null);
        Sim.PlaceBuilding(plant, spot % map.Size, spot / map.Size, Owners.Player);
        var site = Sim.State.Buildings[^1];
        site.Complete = true;
        await Frames(30);
        foreach (string id in new[] { "main_battle_tank", "main_battle_tank", "recon_vehicle", "mobile_command_post" }) Sim.QueueUnit(site.Id, Sim.Data.Unit(id), Owners.Player);
        _main.Input.Select(site.Id);
        _main.Hud.Mode = HudMode.Build;
        await Frames(20);
        if (Named("Order_main_battle_tank") is { } order) await Move(order.GetGlobalRect().GetCenter());
        await Frames(60);
        BarFits("a full vehicle plant");
        await Snap("plant");
        _main.Input.AskDemolish(site.Id);
        await Frames(15);
        await Snap("demolish_plant");
        site.Queue.Clear();
        await Frames(15);
        await Snap("demolish_finished");
        _main.Hud.CloseDemolish();
    }

    /// <summary>A mine far from the base with a road to it, to be photographed with its truck on the way.</summary>
    async Task RemoteMine()
    {
        var map = Sim.Map;
        var hq = Sim.Hubs[0];
        int mine = Sim.Data.Building("iron_mine");
        ExploreAll();
        hq.Stock[Sim.Data.Good("steel")] = 400;
        hq.Stock[Sim.Data.Good("parts")] = 200;
        int spot = map.Nearest(map.Index(map.StartX, map.StartZ), map.Size, i => Sim.CheckPlacement(mine, i % map.Size, i / map.Size, Owners.Player) == null
            && map.DepositGood[i + 1 + map.Size] != 0 && System.Numerics.Vector2.Distance(map.Center(i), hq.Center) > 200);
        if (spot < 0 || Sim.PlaceBuilding(mine, spot % map.Size, spot / map.Size, Owners.Player) != null) return;
        var site = Sim.State.Buildings[^1];
        site.Complete = true;
        var road = Sim.PlanRoad(map.Index(map.StartX, map.StartZ + 2), map.Nearest(map.Index(site.X - 1, site.Z + 1), 4, c => map.Occupant[c] == 0 && map.Passable(c)));
        foreach (int c in road ?? Array.Empty<int>()) map.SetRoad(c, RoadKind.Built);
        _main.Terrain.Refresh();
        await Until(() => Enumerable.Range(0, Sim.State.UnitCount).Any(i => Sim.State.Units[i].Route != 0 && Sim.State.Units[i].Cargo > 0));
        await Frames(40);
        await Click(OnScreen(hq.Center + new System.Numerics.Vector2(-90, -60)));
        _main.Rig.LookAtPoint(new Vector2(site.Center.X, site.Center.Y));
        _main.Rig.Set(260, 0);
        await Frames(5);
        await Click(OnScreen(site.Center));
        await Frames(30);
        await Snap("remote");
    }
}
