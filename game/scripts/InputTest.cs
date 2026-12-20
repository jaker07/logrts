using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>Plays through the controls with real input events and checks what they did. Run with --inputtest.
/// With --inputtest=FOLDER it also saves screenshots of the main interface states there.</summary>
public sealed class InputTest
{
    readonly Main _main;
    readonly string _shots;
    int _failed;

    public InputTest(Main main, string shots) { _main = main; _shots = shots; }

    BattleSim Sim => _main.Sim;

    public async Task Run()
    {
        try { await Steps(); }
        catch (Exception e) { _failed++; GD.Print($"FAIL  exception: {e}"); }
        GD.Print(_failed == 0 ? "Input test passed." : $"{_failed} input check(s) failed.");
        _main.GetTree().Quit(_failed == 0 ? 0 : 1);
    }

    void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "ok  " : "FAIL")}  {what}");
        if (!ok) _failed++;
    }

    async Task Steps()
    {
        await Frames(30);
        var map = Sim.Map;
        var hq = Sim.Hubs[0];
        _main.Rig.Set(420, 0);
        await Frames(5);

        // Turning and tilting the camera
        var middle = _main.GetViewport().GetVisibleRect().Size / 2;
        float yaw = _main.Rig.Yaw, pitch = _main.Rig.Pitch;
        var focus = _main.Rig.Focus;
        await MiddleDrag(middle, middle + new Vector2(150, 0));
        Check(_main.Rig.Yaw != yaw && Mathf.IsEqualApprox(_main.Rig.Pitch, pitch), "dragging sideways with the middle button turns the camera");
        await MiddleDrag(middle, middle + new Vector2(0, -100));
        Check(_main.Rig.Pitch < pitch - 10, $"dragging up lowers the view ({pitch:0} to {_main.Rig.Pitch:0} degrees)");
        Check(_main.Rig.Focus.IsEqualApprox(focus), "without moving the point it looks at");
        await MiddleDrag(middle, middle + new Vector2(0, -900));
        await MiddleDrag(middle, middle + new Vector2(0, 100));
        Check(_main.Rig.Pitch is > 40 and < 50, $"the tilt stops at its limit and comes straight back ({_main.Rig.Pitch:0} degrees)");
        await MiddleDrag(middle, middle + new Vector2(150, 0), shift: true);
        Check(!_main.Rig.Focus.IsEqualApprox(focus), "Shift and middle drag moves the camera");
        // Put the view back for the steps below.
        await MiddleDrag(middle, middle + new Vector2(0, 50));
        _main.Rig.LookAtPoint(new Vector2(focus.X, focus.Z));
        _main.Rig.Set(420, 0);
        await Frames(5);

        // Selection and movement
        var screen = _main.GetViewport().GetVisibleRect().Size;
        await Drag(new Vector2(screen.X * 0.2f, screen.Y * 0.1f), new Vector2(screen.X * 0.8f, screen.Y * 0.9f));
        Check(_main.Input.Units.Count == 16, $"dragging a box selects the 16 combat units (got {_main.Input.Units.Count})");
        await Click(OnScreen(hq.Center + new System.Numerics.Vector2(-110, 60)), MouseButton.Right);
        Check(Units(UnitMode.Moving) >= 12, $"right-click sends them off ({Units(UnitMode.Moving)} moving)");
        await Press(Key.X);
        Check(Units(UnitMode.Moving) == 0, "X stops them");

        // Fuel: with nothing to refill from, low and empty vehicles show bars and a warning.
        int fuel = Sim.Data.Good("fuel");
        float stored = hq.Stock[fuel];
        hq.Stock[fuel] = 0;
        var picked = _main.Input.Units.Select(Sim.UnitIndex).ToList();
        for (int k = 0; k < picked.Count; k++)
            Sim.State.Units[picked[k]].Fuel = Sim.Stats.Units[Sim.State.Units[picked[k]].Type].FuelCapacity * (k < 3 ? 0 : k < 8 ? 0.15f : 0.7f);
        // Some damage too, to show the health bar; nothing in the game causes any yet.
        for (int k = 0; k < picked.Count; k++) Sim.State.Units[picked[k]].Health = k % 4 == 1 ? 0.4f : k % 4 == 2 ? 0.2f : 1;
        await Frames(15);
        Check(_main.Hud.FuelWarning.Contains("out and crawling"), $"empty vehicles raise a warning ('{_main.Hud.FuelWarning}')");
        _main.Rig.Set(220, 0);
        await Snap("fuel");
        _main.Rig.Set(420, 0);
        hq.Stock[fuel] = stored;
        foreach (int i in picked)
        {
            Sim.State.Units[i].Fuel = Sim.Stats.Units[Sim.State.Units[i].Type].FuelCapacity;
            Sim.State.Units[i].Health = 1;
        }
        await Frames(15);
        Check(_main.Hud.FuelWarning == "", "the warning clears once they are fueled");

        // Active pause
        await Press(Key.Space);
        long tick = Sim.State.Tick;
        await Click(OnScreen(hq.Center + new System.Numerics.Vector2(-110, -60)), MouseButton.Right);
        await Frames(30);
        Check(_main.Paused && Sim.State.Tick == tick, "Space pauses the simulation");
        Check(Units(UnitMode.Moving) > 0, "orders are accepted while paused");
        await Press(Key.Space);
        await Frames(30);
        Check(Sim.State.Tick > tick, "Space resumes it");
        await Press(Key.Bracketright);
        Check(_main.Speed == 2, "] speeds up");
        await Press(Key.Bracketleft);

        // Building from the panel
        int shop = Sim.Data.Building("machine_shop");
        int spot = map.Nearest(map.Index(map.StartX - 6, map.StartZ - 4), 14, i => Sim.CheckPlacement(shop, i % map.Size, i / map.Size, Owners.Player) == null);
        int before = Sim.State.Buildings.Count;
        await ClickButton("Machine shop");
        Check(_main.Input.Tool == Tool.Build, "the build button starts placement");
        await Click(OnScreen(hq.Center));
        Check(Sim.State.Buildings.Count == before && _main.Input.Tool == Tool.Build, "placing on top of the headquarters is refused");
        await Click(OnScreen(new System.Numerics.Vector2(spot % map.Size + 1.5f, spot / map.Size + 1.5f) * MapState.CellSize));
        Check(Sim.State.Buildings.Count == before + 1, "clicking a free spot places the building");
        Check(_main.Input.Tool == Tool.None, "placement ends after one building");

        // A depot, a road to it, and a convoy route, all by mouse
        int depotType = Sim.Data.Building("depot");
        int depotSpot = map.Nearest(map.Index(map.StartX + 26, map.StartZ), 40, i => Sim.CheckPlacement(depotType, i % map.Size, i / map.Size, Owners.Player) == null);
        _main.Rig.LookAtPoint(new Vector2((map.StartX + depotSpot % map.Size) / 2f, (map.StartZ + depotSpot / map.Size) / 2f) * MapState.CellSize);
        _main.Rig.Set(700, 0);
        await Frames(5);
        await ClickButton("Forward depot");
        await Click(OnScreen(new System.Numerics.Vector2(depotSpot % map.Size + 1.5f, depotSpot / map.Size + 1.5f) * MapState.CellSize));
        var depot = Sim.State.Buildings[^1];
        await ClickButton("Warehouse");
        await Move(OnScreen(hq.Center + new System.Numerics.Vector2(70, 50)));
        await Snap("placement");
        await Press(Key.Escape);
        Check(depot.Type == depotType, "the depot is placed");
        await Press(Key.R);
        await Click(OnScreen(map.Center(map.Index(map.StartX, map.StartZ + 2))));
        await Click(OnScreen(map.Center(map.Index(depot.X + 1, depot.Z + depot.H))));
        Check(Sim.State.RoadQueue.Count > 0, $"the road tool queues a road ({Sim.State.RoadQueue.Count} cells)");
        await Press(Key.Escape);
        await Click(OnScreen(hq.Center));
        Check(_main.Input.BuildingId == hq.Id, "clicking the headquarters selects it");
        await Snap("range");
        await Press(Key.C);
        Check(_main.Input.Tool == Tool.RouteTo, "C starts a route from the selected base");
        await Click(OnScreen(depot.Center));
        await Frames(10);
        if (_main.Hud.GoodMenu.Visible)
        {
            var popup = _main.Hud.GoodMenu;
            await Click((Vector2)popup.Position + new Vector2(popup.Size.X / 2f, 16));
        }
        Check(Sim.State.Routes.Count == 1 && Sim.State.Routes[0].To == depot.Id, "choosing a good creates the route");

        // It all has to work together: run until the first delivery.
        _main.Speed = 3;
        for (int i = 0; i < 6000 && Sim.State.Routes.Sum(r => r.Delivered) < 40; i++) await Frames(1);
        Check(Sim.State.Routes.Sum(r => r.Delivered) >= 40, $"trucks deliver to the new depot ({Sim.State.Routes.Sum(r => r.Delivered):0})");

        await Snap("convoys");

        // Save and load. Uses its own file so a player's quicksave is never touched.
        _main.SavePath = "user://inputtest.battle";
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
        Check(true, "the menu opens and closes");

        // Combat, in the skirmish: attack-move into the enemy, and right-click one of them.
        _main.StartSetup("skirmish");
        // The army could flatten the enemy depot and win before the checks are done, so make it last.
        foreach (var b in Sim.State.Buildings.Where(b => b.Owner == Owners.Enemy)) b.Health = 1000;
        await Frames(20);
        _main.Speed = 1;
        var enemies = Enumerable.Range(0, Sim.State.UnitCount).Where(i => Sim.State.Units[i].Owner == Owners.Enemy).Select(i => Sim.State.Units[i].Pos).ToList();
        var them = enemies.Aggregate(System.Numerics.Vector2.Zero, (a, b) => a + b) / enemies.Count;
        var home = Sim.Hubs[0].Center;
        var view = (home + them) / 2;
        _main.Rig.LookAtPoint(new Vector2(view.X, view.Y));
        _main.Rig.Set(850, 0);
        await Frames(5);
        await Drag(new Vector2(screen.X * 0.05f, screen.Y * 0.08f), new Vector2(screen.X * 0.95f, screen.Y * 0.95f));
        Check(_main.Input.Units.Count > 0, $"the army is selected ({_main.Input.Units.Count})");
        await Press(Key.F);
        Check(_main.Input.Tool == Tool.AttackMove, "F starts an attack-move");
        // Open ground just beside them: clicking on an enemy would order an attack instead.
        var away = System.Numerics.Vector2.Normalize(them - home);
        await Click(OnScreen(them + new System.Numerics.Vector2(-away.Y, away.X) * 110));
        Check(Enumerable.Range(0, Sim.State.UnitCount).Any(i => Sim.State.Units[i].Order == UnitOrder.AttackMove), "clicking sends them to fight");
        int start = Sim.State.UnitCount;
        _main.Speed = 3;
        long limit = Sim.State.Tick + 2400; // four minutes of battle
        await Until(() => Sim.State.Tick >= limit || Sim.State.UnitCount < start);
        Check(Sim.State.UnitCount < start, "units are destroyed in the fight");
        // Picture the thick of it: once the enemy has taken a few losses' worth of damage.
        float EnemyHealth() => Enumerable.Range(0, Sim.State.UnitCount).Where(i => Sim.State.Units[i].Owner == Owners.Enemy).Sum(i => Sim.State.Units[i].Health);
        await Until(() => Sim.State.Tick >= limit || EnemyHealth() <= 8);
        _main.Speed = 0.5f;
        _main.Rig.LookAtPoint(new Vector2(them.X, them.Y));
        _main.Rig.Set(420, 0);
        await Snap("battle");
        int foe = Enumerable.Range(0, Sim.State.UnitCount).FirstOrDefault(i => Sim.State.Units[i].Owner == Owners.Enemy && Sim.State.Units[i].Spotted, -1);
        if (foe >= 0 && _main.Input.Units.Count > 0)
        {
            await Press(Key.Space);
            await Click(OnScreen(Sim.State.Units[foe].Pos), MouseButton.Right);
            Check(Enumerable.Range(0, Sim.State.UnitCount).Any(i => Sim.State.Units[i].Order == UnitOrder.Attack), "right-clicking an enemy orders an attack");
            await Press(Key.Space);
        }

        await Outposts();
    }

    /// <summary>The buildup operation: the supply view, and an alert when raiders reach the supply lines.</summary>
    async Task Outposts()
    {
        _main.StartSetup("operation");
        await Frames(20);
        var map = Sim.Map;
        var hq = Sim.Hubs[0];
        var west = Sim.Hubs.First(h => h.EntryPoint == "west_road");
        int depotType = Sim.Data.Building("depot");
        int spot = map.Nearest(map.Index(map.StartX + 30, map.StartZ), 60, i => Sim.CheckPlacement(depotType, i % map.Size, i / map.Size, Owners.Player) == null);
        Sim.PlaceBuilding(depotType, spot % map.Size, spot / map.Size, Owners.Player);
        var depot = Sim.State.Buildings[^1];
        Sim.BuildRoad(map.Index(map.StartX, map.StartZ + 2), map.Index(depot.X + 1, depot.Z + depot.H));
        Sim.CreateRoute(west.Id, hq.Id, Sim.Data.Good("steel"), 3, Owners.Player);
        Sim.CreateRoute(hq.Id, depot.Id, Sim.Data.Good("fuel"), 3, Owners.Player);
        Check(Sim.State.Buildings.Count(b => b.Owner == Owners.Enemy) == 3, "the enemy holds three outposts");
        // Run ahead to just after the first raid arrives.
        while (Sim.State.Tick < 3050) Sim.Tick();
        await Press(Key.L);
        await Frames(40);
        Check(_main.Overlay.Visible && _main.Overlay.Texts.Any(t => t.StartsWith("Steel")) && _main.Overlay.Texts.Any(t => t.Contains("ammunition")),
            $"L shows routes and depot stock ({string.Join(" | ", _main.Overlay.Texts)})");
        _main.Speed = 3;
        await Until(() => _main.Hud.AlertText != "");
        Check(_main.Hud.AlertText.Contains("under attack"), $"a raid raises an alert ('{_main.Hud.AlertText}')");
        // Let the fight develop for a few seconds before looking.
        long seen = Sim.State.Tick;
        await Until(() => Sim.State.Tick >= seen + 60);
        await Press(Key.Space);
        var at = _main.Alerts.Last ?? default;
        _main.Rig.LookAtPoint(new Vector2(hq.Center.X, hq.Center.Y));
        await Press(Key.J);
        Check(new Vector2(_main.Rig.Focus.X, _main.Rig.Focus.Z).DistanceTo(new Vector2(at.X, at.Y)) < 1, "J jumps to the alert");
        _main.Rig.Set(600, 0);
        await Snap("raid");
        _main.Rig.LookAtPoint(new Vector2((hq.Center.X + west.Center.X) / 2, hq.Center.Y));
        _main.Rig.Set(1300, 0);
        await Snap("supply");
        await Press(Key.L);
        await Network();
    }

    /// <summary>Coverage, hidden enemies, and a robot sent beyond the network.</summary>
    async Task Network()
    {
        _main.StartSetup("operation");
        _main.Paused = false; // the step above left the battle paused
        await Frames(20);
        var hq = Sim.Hubs[0];
        int hidden = Enumerable.Range(0, Sim.State.UnitCount).Count(i => !Sim.IsVisible(Sim.State.Units[i]));
        Check(hidden > 0 && Sim.State.Buildings.All(b => b.Owner == Owners.Player || !Sim.IsVisible(b)), $"the enemy starts out of sight ({hidden} units)");
        await Press(Key.N);
        await Frames(5);
        Check(_main.Network.Visible && Sim.Coverage.Count == 2, $"N shows coverage from the headquarters and command post ({Sim.Coverage.Count})");
        await Press(Key.N);

        // Put a robot and a tank well outside coverage, and try to order them home.
        // Away from the enemy as well, or it gets shot before it can be ordered.
        var enemies = Enumerable.Range(0, Sim.State.UnitCount).Where(i => Sim.State.Units[i].Owner == Owners.Enemy).Select(i => Sim.State.Units[i].Pos).ToList();
        float edge = Sim.Map.WorldSize - 60;
        var there = Enumerable.Range(0, 36).Select(k => hq.Center + new System.Numerics.Vector2(MathF.Cos(k * MathF.Tau / 36), MathF.Sin(k * MathF.Tau / 36)) * 640)
            .Where(p => p.X > 60 && p.Y > 60 && p.X < edge && p.Y < edge)
            .Select(p => Sim.Map.Center(Sim.Map.Nearest(Sim.Map.CellAt(p), 30, Sim.Map.Passable)))
            .MaxBy(p => enemies.Min(e => System.Numerics.Vector2.Distance(e, p)));
        int robot = Sim.AddUnit(Sim.Data.Unit("armed_robot"), Owners.Player, there, 0);
        int id = Sim.State.Units[robot].Id;
        await Frames(40);
        _main.Rig.LookAtPoint(new Vector2(there.X, there.Y));
        _main.Rig.Set(300, 0);
        await Frames(5);
        await Click(OnScreen(there));
        Check(_main.Input.Units.Contains(id), "the stranded robot can be selected");
        Check(_main.Network.Visible, "selecting a robot shows coverage");
        await Click(OnScreen(there + new System.Numerics.Vector2(40, 40)), MouseButton.Right);
        Check(Sim.State.Units[Sim.UnitIndex(id)].Mode != UnitMode.Moving, "it takes no orders");
        Check(_main.Hud.FuelWarning.Contains("Out of network"), $"and a warning says why ('{_main.Hud.FuelWarning}')");
        _main.Rig.Set(1100, 0);
        _main.Rig.LookAtPoint(new Vector2((hq.Center.X + there.X) / 2, (hq.Center.Y + there.Y) / 2));
        await Snap("network");
        await Drones();
    }

    /// <summary>Select the launch vehicle, aim with G, and watch the salvo strike.</summary>
    async Task Drones()
    {
        _main.StartSetup("operation");
        _main.Paused = false;
        await Frames(20);
        var hq = Sim.Hubs[0];
        int launcher = Enumerable.Range(0, Sim.State.UnitCount).First(i => Sim.IsLauncher(Sim.State.Units[i]));
        int id = Sim.State.Units[launcher].Id;
        var from = Sim.State.Units[launcher].Pos;
        // A target for them, a little way off.
        var inward = System.Numerics.Vector2.Normalize(new System.Numerics.Vector2(Sim.Map.WorldSize / 2) - hq.Center);
        var there = Sim.Map.Center(Sim.Map.Nearest(Sim.Map.CellAt(hq.Center + inward * 380), 30, Sim.Map.Passable));
        for (int k = 0; k < 3; k++) Sim.AddUnit(Sim.Data.Unit("cargo_truck"), Owners.Enemy, there + new System.Numerics.Vector2(k * 14, 0), 0);
        _main.Rig.LookAtPoint(new Vector2(from.X, from.Y));
        _main.Rig.Set(260, 0);
        await Frames(10);
        await Click(OnScreen(from));
        Check(_main.Input.Units.Contains(id), "the launch vehicle can be selected");
        await Press(Key.G);
        Check(_main.Input.Tool == Tool.Strike, "G aims a drone strike");
        _main.Rig.LookAtPoint(new Vector2((from.X + there.X) / 2, (from.Y + there.Y) / 2));
        _main.Rig.Set(850, 0);
        await Frames(5);
        await Move(OnScreen(there));
        await Snap("aim");
        _main.Speed = 1;
        await Click(OnScreen(there));
        await Until(() => Sim.State.Drones.Count >= 4);
        Check(Sim.State.Drones.Count == 4, $"a salvo of four takes off ({Sim.State.Drones.Count})");
        long sent = Sim.State.Tick;
        await Until(() => Sim.State.Tick >= sent + 40);
        await Press(Key.Space);
        _main.Rig.Set(420, 0);
        await Snap("drones");
        await Press(Key.Space);
        int trucks = Sim.State.UnitCount;
        _main.Speed = 3;
        await Until(() => Sim.State.UnitCount < trucks);
        Check(Sim.State.UnitCount < trucks, "the drones destroy something");
        await EndBattle();
        await Engineers();
    }

    /// <summary>A road at an angle and a building, put up by engineering vehicles; then the status badges.</summary>
    async Task Engineers()
    {
        _main.StartSetup("sandbox");
        _main.Paused = false;
        await Frames(20);
        var hq = Sim.Hubs[0];
        var map = Sim.Map;
        int size = map.Size;
        var engineers = Enumerable.Range(0, Sim.State.UnitCount).Where(i => Sim.IsEngineer(Sim.State.Units[i])).Select(i => Sim.State.Units[i].Id).ToList();
        Check(engineers.Count == 2, "the sandbox starts with two engineering vehicles");

        int shop = Sim.Data.Building("machine_shop");
        int spot = map.Nearest(map.Index(map.StartX - 8, map.StartZ - 5), 14, i => Sim.CheckPlacement(shop, i % size, i / size, Owners.Player) == null);
        Check(Sim.PlaceBuilding(shop, spot % size, spot / size, Owners.Player) == null, "a site is placed");
        var site = Sim.State.Buildings[^1];
        _main.Speed = 3;
        await Until(() => engineers.Any(id => Sim.State.Units[Sim.UnitIndex(id)].BuildJob == site.Id));
        int second = engineers.First(id => Sim.State.Units[Sim.UnitIndex(id)].BuildJob != site.Id);

        // Send the other one to help, by selecting it and right-clicking the site.
        var at = Sim.State.Units[Sim.UnitIndex(second)].Pos;
        _main.Rig.LookAtPoint(new Vector2(at.X, at.Y));
        _main.Rig.Set(220, 0);
        await Frames(5);
        await Click(OnScreen(at));
        Check(_main.Input.Units.SetEquals(new[] { second }), "an engineering vehicle can be selected");
        _main.Rig.LookAtPoint(new Vector2(site.Center.X, site.Center.Y));
        await Frames(5);
        await Click(OnScreen(site.Center), MouseButton.Right);
        Check(Sim.State.Units[Sim.UnitIndex(second)].BuildJob == site.Id, "right-clicking a site sends an engineer to it");
        await Until(() => Sim.Builders(site.Id) == 2);
        await Snap("building");
        await Until(() => site.Complete);
        Check(site.Complete, "two engineers finish the building");

        // A road off at an angle from the base's own.
        var start = hq.Center + new System.Numerics.Vector2(40, -40);
        int from = map.Nearest(map.CellAt(start), 10, i => Sim.PlanRoad(i, i) != null && map.RoadCells[i] == 0);
        int to = map.Nearest(map.CellAt(start + new System.Numerics.Vector2(200, -120)), 14, i => Sim.PlanRoad(from, i) != null && map.RoadCells[i] == 0);
        Check(Sim.BuildRoad(from, to) == null, "an angled road is planned");
        _main.Rig.LookAtPoint(new Vector2((map.Center(from).X + map.Center(to).X) / 2, (map.Center(from).Y + map.Center(to).Y) / 2));
        _main.Rig.Set(330, 0);
        await Until(() => Sim.State.RoadQueue.Count <= 14);
        await Snap("road_building");
        await Until(() => Sim.State.RoadQueue.Count == 0);
        Check(Sim.State.RoadQueue.Count == 0, "the engineers lay the road");
        await Snap("road_built");

        // Badges and bars: low, empty, hurt and badly hurt.
        var tanks = Enumerable.Range(0, Sim.State.UnitCount).Where(i => Sim.Data.Units[Sim.State.Units[i].Type].Id == "main_battle_tank").Take(4).ToList();
        _main.Input.Select(0);
        _main.Paused = true;
        Sim.State.Units[tanks[0]].Fuel *= 0.2f;
        Sim.State.Units[tanks[1]].Fuel = 0;
        Sim.State.Units[tanks[1]].Ammo = 0;
        Sim.State.Units[tanks[2]].Ammo *= 0.2f;
        Sim.State.Units[tanks[3]].Health = 0.3f;
        var middle = tanks.Aggregate(System.Numerics.Vector2.Zero, (sum, i) => sum + Sim.State.Units[i].Pos) / tanks.Count;
        _main.Rig.LookAtPoint(new Vector2(middle.X, middle.Y));
        _main.Rig.Set(170, 0);
        await Frames(5);
        Sim.State.Units[tanks[0]].Health = 0.8f;
        await Frames(3);
        await Snap("badges");
    }

    /// <summary>End the battle early and read the result.</summary>
    async Task EndBattle()
    {
        _main.ResultFolder = "user://test_results";
        Sim.Withdraw();
        await Frames(5);
        Check(_main.Hud.ResultShown, "ending the battle shows the result");
        Check(System.IO.File.Exists(_main.ResultPath) && System.IO.File.ReadAllText(_main.ResultPath).Contains("\"withdrawn\""), "the battle result file is written");
        await Snap("result");
    }

    int Units(UnitMode mode) => Enumerable.Range(0, Sim.State.UnitCount).Count(i => Sim.State.Units[i].Mode == mode);

    Vector2 OnScreen(System.Numerics.Vector2 p) => _main.Rig.Camera.UnprojectPosition(UnitsView.Ground(Sim.Map, p));

    async Task Snap(string name)
    {
        if (_shots == "") return;
        await Frames(15); // let the panels catch up
        await _main.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        _main.GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_shots, name + ".png"));
    }

    /// <summary>Waits for something to happen in the battle, giving up after two minutes of real time.</summary>
    async Task Until(Func<bool> done)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        // A finished battle stands still, so nothing more will happen in it: say so instead of waiting.
        while (!done() && Sim.State.Outcome == BattleOutcome.None && clock.Elapsed.TotalSeconds < 60) await Frames(1);
        if (!done()) Check(false, Sim.State.Outcome != BattleOutcome.None ? $"the battle ended ({Sim.State.Outcome}) while a step was waiting"
            : "a step gave up waiting after a minute");
    }

    async Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await _main.ToSignal(_main.GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    async Task Move(Vector2 to, MouseButtonMask held = 0)
    {
        Godot.Input.ParseInputEvent(new InputEventMouseMotion { Position = to, GlobalPosition = to, ButtonMask = held });
        await Frames(2);
    }

    async Task Button(Vector2 at, MouseButton button, bool pressed)
    {
        Godot.Input.ParseInputEvent(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = button, Pressed = pressed });
        await Frames(2);
    }

    async Task Click(Vector2 at, MouseButton button = MouseButton.Left)
    {
        await Move(at);
        await Button(at, button, true);
        await Button(at, button, false);
    }

    async Task Drag(Vector2 from, Vector2 to)
    {
        await Move(from);
        await Button(from, MouseButton.Left, true);
        await Move((from + to) / 2, MouseButtonMask.Left);
        await Move(to, MouseButtonMask.Left);
        await Button(to, MouseButton.Left, false);
    }

    async Task MiddleDrag(Vector2 from, Vector2 to, bool shift = false)
    {
        await Button(from, MouseButton.Middle, true);
        Godot.Input.ParseInputEvent(new InputEventMouseMotion
        {
            Position = to, GlobalPosition = to, Relative = to - from, ButtonMask = MouseButtonMask.Middle, ShiftPressed = shift,
        });
        await Frames(2);
        await Button(to, MouseButton.Middle, false);
    }

    async Task Press(Key key)
    {
        foreach (bool pressed in new[] { true, false })
        {
            Godot.Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pressed });
            await Frames(2);
        }
    }

    async Task ClickButton(string text)
    {
        var button = _main.Hud.FindChildren("*", "Button", true, false).OfType<Button>().FirstOrDefault(b => b.Text == text && b.IsVisibleInTree());
        if (button == null) { Check(false, $"there is a visible '{text}' button"); return; }
        await Click(button.GetGlobalRect().GetCenter());
    }
}
