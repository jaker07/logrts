using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>
/// Plays through the controls with real input events and checks what they did. Run with --inputtest.
/// Each section starts its own battle, so any of them can run alone: --only=combat+companies.
/// With --inputtest=FOLDER it also saves screenshots there, and plays the extra steps that only exist to be looked at.
/// Rules that don't involve input or the interface belong in the headless simulation tests, not here.
///
/// Adding a check:
/// - Put it in the section that already has the battle it needs. Add a section only for a new area of the
///   interface: its own method that begins with Start(...), listed in Run() and in CLAUDE.md.
/// - A section must not depend on another having run.
/// - Wait with Until, which runs the battle fast; never loop on frames until something happens in the battle.
/// - Set state up through the simulation and use real input only for what is being tested.
/// - Steps that exist to be photographed go behind "if (Looking)", with no checks of their own.
/// - Remove a check once another test covers it.
/// </summary>
public sealed class InputTest
{
    /// <summary>How fast the battle runs while a step waits for something to happen in it.</summary>
    const float WaitSpeed = 8;

    readonly Main _main;
    readonly string _shots, _only;
    int _failed;

    public InputTest(Main main, string shots, string only) { _main = main; _shots = shots; _only = only; }

    BattleSim Sim => _main.Sim;
    bool Looking => _shots != "";

    public async Task Run()
    {
        (string Name, Func<Task> Play)[] sections =
        {
            ("controls", Controls), ("base", Base), ("combat", Combat), ("operation", Operation), ("engineers", Engineers), ("companies", Companies),
        };
        var wanted = _only.Split(new[] { '+', ',' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (string name in wanted)
            Check(sections.Any(s => s.Name == name), $"'{name}' is a section ({string.Join(", ", sections.Select(s => s.Name))})");
        await Frames(30);
        foreach (var (name, play) in sections)
        {
            if (wanted.Length > 0 && !wanted.Contains(name)) continue;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try { await play(); }
            catch (Exception e) { _failed++; GD.Print($"FAIL  exception in {name}: {e}"); }
            GD.Print($"----  {name} took {clock.Elapsed.TotalSeconds:0} s");
        }
        GD.Print(_failed == 0 ? "Input test passed." : $"{_failed} input check(s) failed.");
        _main.GetTree().Quit(_failed == 0 ? 0 : 1);
    }

    /// <summary>A fresh battle, running at normal speed with the camera on the base.</summary>
    async Task Start(string setup)
    {
        _main.StartSetup(setup);
        _main.Paused = false;
        _main.Speed = 1;
        _main.Rig.Set(420, 0);
        await Frames(20);
    }

    void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "ok  " : "FAIL")}  {what}");
        if (!ok) _failed++;
    }

    /// <summary>Camera, box selection, orders, the fuel warning and active pause.</summary>
    async Task Controls()
    {
        await Start("sandbox");
        var hq = Sim.Hubs[0];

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
        Check(_main.Input.Units.Count == 17, $"dragging a box selects the 16 combat units and the command post (got {_main.Input.Units.Count})");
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

    }

    /// <summary>Building, roads and convoy routes by mouse, then saving, loading and the menu.</summary>
    async Task Base()
    {
        await Start("sandbox");
        var map = Sim.Map;
        var hq = Sim.Hubs[0];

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

        if (Looking)
        {
            await Until(() => Sim.State.Routes.Sum(r => r.Delivered) >= 40);
            await Snap("convoys");
        }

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

    }

    /// <summary>Attack-move and attack orders, in the skirmish.</summary>
    async Task Combat()
    {
        await Start("skirmish");
        // The army could flatten the enemy depot and win before the checks are done, so make it last.
        foreach (var b in Sim.State.Buildings.Where(b => b.Owner == Owners.Enemy)) b.Health = 1000;
        var screen = _main.GetViewport().GetVisibleRect().Size;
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
        bool Spotted(int i) => Sim.State.Units[i].Owner == Owners.Enemy && Sim.State.Units[i].Spotted;
        await Until(() => Enumerable.Range(0, Sim.State.UnitCount).Any(Spotted));
        int foe = Enumerable.Range(0, Sim.State.UnitCount).FirstOrDefault(Spotted, -1);
        Check(foe >= 0, "an enemy comes into sight");
        if (foe < 0) return;
        await Press(Key.Space);
        _main.Rig.LookAtPoint(new Vector2(Sim.State.Units[foe].Pos.X, Sim.State.Units[foe].Pos.Y));
        await Frames(5);
        await Click(OnScreen(Sim.State.Units[foe].Pos), MouseButton.Right);
        Check(Enumerable.Range(0, Sim.State.UnitCount).Any(i => Sim.State.Units[i].Order == UnitOrder.Attack), "right-clicking an enemy orders an attack");
        await Press(Key.Space);

        if (Looking)
        {
            // Picture the thick of it: once the enemy has taken a few losses' worth of damage.
            float EnemyHealth() => Enumerable.Range(0, Sim.State.UnitCount).Where(i => Sim.State.Units[i].Owner == Owners.Enemy).Sum(i => Sim.State.Units[i].Health);
            long limit = Sim.State.Tick + 2400; // four minutes of battle
            await Until(() => Sim.State.Tick >= limit || EnemyHealth() <= 8);
            _main.Rig.LookAtPoint(new Vector2(them.X, them.Y));
            _main.Rig.Set(420, 0);
            await Snap("battle");
        }
    }

    /// <summary>
    /// One buildup battle for several things: hidden enemies and the control network, a drone strike, the supply view
    /// and a raid alert, and finally the battle result.
    /// </summary>
    async Task Operation()
    {
        await Start("operation");
        await NetworkControls();
        await DroneStrike();
        await SupplyAndRaid();
        await EndBattle();
    }

    async Task NetworkControls()
    {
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
        await Press(Key.Escape); // drop the selection
    }

    /// <summary>Select the launch vehicle, aim with G, and send a salvo.</summary>
    async Task DroneStrike()
    {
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
        if (!Looking) return;
        long sent = Sim.State.Tick;
        await Until(() => Sim.State.Tick >= sent + 40);
        await Press(Key.Space);
        _main.Rig.Set(420, 0);
        await Snap("drones");
        await Press(Key.Space);
    }

    async Task SupplyAndRaid()
    {
        var hq = Sim.Hubs[0];
        _main.Speed = 1;
        var map = Sim.Map;
        var west = Sim.Hubs.First(h => h.EntryPoint == "west_road");
        int depotType = Sim.Data.Building("depot");
        int spot = map.Nearest(map.Index(map.StartX + 30, map.StartZ), 60, i => Sim.CheckPlacement(depotType, i % map.Size, i / map.Size, Owners.Player) == null);
        Sim.PlaceBuilding(depotType, spot % map.Size, spot / map.Size, Owners.Player);
        var depot = Sim.State.Buildings[^1];
        Sim.BuildRoad(map.Index(map.StartX, map.StartZ + 2), map.Index(depot.X + 1, depot.Z + depot.H));
        Sim.CreateRoute(west.Id, hq.Id, Sim.Data.Good("steel"), 3, Owners.Player);
        Sim.CreateRoute(hq.Id, depot.Id, Sim.Data.Good("fuel"), 3, Owners.Player);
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
        await Press(Key.Space);
    }

    async Task EndBattle()
    {
        _main.ResultFolder = "user://test_results";
        Sim.Withdraw();
        await Frames(5);
        Check(_main.Hud.ResultShown, "ending the battle shows the result");
        Check(System.IO.File.Exists(_main.ResultPath) && System.IO.File.ReadAllText(_main.ResultPath).Contains("\"withdrawn\""), "the battle result file is written");
        await Snap("result");
    }

    /// <summary>A road at an angle and a building, put up by engineering vehicles; then the status badges.</summary>
    async Task Engineers()
    {
        await Start("sandbox");
        var hq = Sim.Hubs[0];
        var map = Sim.Map;
        int size = map.Size;
        var engineers = Enumerable.Range(0, Sim.State.UnitCount).Where(i => Sim.IsEngineer(Sim.State.Units[i])).Select(i => Sim.State.Units[i].Id).ToList();

        int shop = Sim.Data.Building("machine_shop");
        int spot = map.Nearest(map.Index(map.StartX - 8, map.StartZ - 5), 14, i => Sim.CheckPlacement(shop, i % size, i / size, Owners.Player) == null);
        Sim.PlaceBuilding(shop, spot % size, spot / size, Owners.Player);
        var site = Sim.State.Buildings[^1];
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
        if (!Looking) return;

        await Until(() => Sim.Builders(site.Id) == 2);
        await Snap("building");
        await Until(() => site.Complete);

        // A road off at an angle from the base's own.
        var start = hq.Center + new System.Numerics.Vector2(40, -40);
        int from = map.Nearest(map.CellAt(start), 10, i => Sim.PlanRoad(i, i) != null && map.RoadCells[i] == 0);
        int to = map.Nearest(map.CellAt(start + new System.Numerics.Vector2(200, -120)), 14, i => Sim.PlanRoad(from, i) != null && map.RoadCells[i] == 0);
        Sim.BuildRoad(from, to);
        _main.Rig.LookAtPoint(new Vector2((map.Center(from).X + map.Center(to).X) / 2, (map.Center(from).Y + map.Center(to).Y) / 2));
        _main.Rig.Set(330, 0);
        await Until(() => Sim.State.RoadQueue.Count <= 14);
        await Snap("road_building");
        await Until(() => Sim.State.RoadQueue.Count == 0);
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

    async Task Companies()
    {
        await Start("sandbox");
        List<int> Of(string type) => Enumerable.Range(0, Sim.State.UnitCount)
            .Where(i => Sim.State.Units[i].Owner == Owners.Player && Sim.State.Units[i].Type == Sim.Data.Unit(type)).Select(i => Sim.State.Units[i].Id).ToList();
        List<int> Members(int n) => Sim.CompanyMembers(n, Owners.Player);
        var tanks = Of("main_battle_tank");
        var scouts = Of("recon_vehicle");
        var first = tanks.Take(3).Concat(scouts.Take(2)).ToList();
        var middle = first.Aggregate(System.Numerics.Vector2.Zero, (sum, id) => sum + Sim.State.Units[Sim.UnitIndex(id)].Pos) / first.Count;
        _main.Rig.LookAtPoint(new Vector2(middle.X, middle.Y));
        _main.Rig.Set(260, 0);

        _main.Input.Select(0);
        _main.Input.Units.UnionWith(first);
        await Press(Key.Key1, ctrl: true);
        Check(Members(1).Count == 5, "Ctrl+1 makes the selection a company");
        _main.Input.Select(0);
        _main.Input.Units.UnionWith(Of("armed_robot").Take(3));
        await Press(Key.Key2, ctrl: true);
        await Press(Key.Escape);
        await Press(Key.Key1);
        Check(_main.Input.Units.SetEquals(first), "pressing 1 selects company 1 again");
        await Frames(20);
        Button Card(int n) => (Button)_main.Hud.FindChild($"Company{n}", true, false);
        Check(Card(1) != null && Card(2) != null, "each company has a card");
        await Click(Card(2).GetGlobalRect().Position + new Vector2(20, 55));
        Check(_main.Input.Units.SetEquals(Members(2)), "clicking a card selects its company");
        _main.Paused = true; // or the headquarters fills them up again
        Sim.State.Units[Sim.UnitIndex(tanks[0])].Fuel *= 0.2f;
        Sim.State.Units[Sim.UnitIndex(tanks[1])].Ammo = 0;
        await Frames(30);
        await Snap("cards");

        async Task ClickNamed(Node under, string name)
        {
            if (under.FindChild(name, true, false) is not Button b) { Check(false, $"there is a '{name}' button"); return; }
            await Click(b.GetGlobalRect().GetCenter());
            await Frames(20);
        }
        await ClickNamed(Card(1), "Open");
        Check(_main.Hud.OpenCompany == 1, "the card's corner opens the company panel");
        await Snap("company");
        string add = $"Add{Sim.Data.Unit("main_battle_tank")}";
        await ClickNamed(_main.Hud, add);
        Check(Members(1).Count == 6, "+ adds a tank to the company");
        await ClickNamed(_main.Hud, add);
        await ClickNamed(_main.Hud, add);
        await ClickNamed(_main.Hud, add);
        await ClickNamed(_main.Hud, add);
        Check(((Button)_main.Hud.FindChild(add, true, false)).Disabled, "+ is disabled once no tank is left");
        // Support vehicles go in through their cards at the top of the panel.
        int post = Sim.Data.Unit("mobile_command_post"), tanker = Sim.Data.Unit("fuel_tanker"), supply = Sim.Data.Unit("supply_truck");
        await ClickNamed(_main.Hud, $"Slot{post}_0");
        await ClickNamed(_main.Hud, $"Slot{tanker}_0");
        await ClickNamed(_main.Hud, $"Slot{supply}_0");
        await ClickNamed(_main.Hud, $"Slot{supply}_1");
        Check(Members(1).Count(id => Sim.State.Units[Sim.UnitIndex(id)].Type == supply) == 2 && Members(1).Any(id => Sim.State.Units[Sim.UnitIndex(id)].Type == post)
            && Members(1).Any(id => Sim.State.Units[Sim.UnitIndex(id)].Type == tanker), "the support cards add a command post, a tanker and supply trucks");
        await Snap("support");
        int before = Members(1).Count;
        await ClickNamed(_main.Hud, $"Remove{scouts[0]}");
        Check(Members(1).Count == before - 1 && !Members(1).Contains(scouts[0]), "Remove takes one vehicle out");
        await ClickButton("Disband company");
        await Frames(20);
        Check(Members(1).Count == 0 && _main.Hud.OpenCompany == 0 && Card(1) == null, "Disband removes the company and its card");

        if (!Looking) return;

        // A mixed company driving off and drawing up.
        var all = tanks.Take(3).Concat(scouts.Take(3)).Concat(Of("fuel_tanker")).Concat(Of("supply_truck")).Concat(Of("mobile_command_post")).ToList();
        Sim.FormCompany(1, all, Owners.Player);
        _main.Paused = false;
        _main.Speed = 3;
        var goal = Sim.Hubs[0].Center + new System.Numerics.Vector2(150, 60);
        Sim.MoveUnits(all, goal, Owners.Player);
        _main.Rig.LookAtPoint(new Vector2(goal.X - 40, goal.Y));
        _main.Rig.Set(300, 0);
        await Frames(120);
        await Snap("marching");
        await Until(() => all.All(id => Sim.State.Units[Sim.UnitIndex(id)].Mode == UnitMode.Idle));
        var halted = all.Aggregate(System.Numerics.Vector2.Zero, (sum, id) => sum + Sim.State.Units[Sim.UnitIndex(id)].Pos) / all.Count;
        _main.Rig.LookAtPoint(new Vector2(halted.X, halted.Y));
        _main.Rig.Set(200, 0);
        await Frames(40);
        await Snap("formation");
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
        float speed = _main.Speed;
        _main.Speed = WaitSpeed;
        // A finished battle stands still, so nothing more will happen in it: say so instead of waiting.
        while (!done() && Sim.State.Outcome == BattleOutcome.None && clock.Elapsed.TotalSeconds < 60) await Frames(1);
        if (!done()) Check(false, Sim.State.Outcome != BattleOutcome.None ? $"the battle ended ({Sim.State.Outcome}) while a step was waiting"
            : "a step gave up waiting after a minute");
        _main.Speed = speed;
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

    async Task Press(Key key, bool ctrl = false)
    {
        foreach (bool pressed in new[] { true, false })
        {
            Godot.Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pressed, CtrlPressed = ctrl });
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
