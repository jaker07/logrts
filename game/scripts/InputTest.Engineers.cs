using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>The engineers section and its steps. How the test works is in InputTest.cs.</summary>
public sealed partial class InputTest
{
    /// <summary>A road at an angle and a building, put up by engineering vehicles; then the status badges.</summary>
    async Task Engineers()
    {
        await Start("sandbox");
        await Fords();
        await Bridge();
        var hq = Sim.Hubs[0];
        var map = Sim.Map;
        int size = map.Size;
        // The two the sandbox starts with: the bridge's one has a job of its own.
        var engineers = Enumerable.Range(0, Sim.State.UnitCount).Where(i => Sim.IsEngineer(Sim.State.Units[i]) && Sim.State.Units[i].BuildJob == 0)
            .Select(i => Sim.State.Units[i].Id).Take(2).ToList();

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

        // A planned road is a job of its own: a right-click sends engineers to it, a click shows it.
        var ahead = hq.Center + new System.Numerics.Vector2(70, 90);
        int begin = map.Nearest(map.CellAt(ahead), 10, i => Sim.PlanRoad(i, i) != null && map.RoadCells[i] == 0);
        int end = map.Nearest(map.CellAt(ahead + new System.Numerics.Vector2(120, 0)), 14, i => Sim.PlanRoad(begin, i) != null && map.RoadCells[i] == 0);
        _main.Paused = true;
        Sim.BuildRoad(begin, end, Owners.Player);
        var road = Sim.Roads(Owners.Player).Single();
        var far = map.Center(road.Queue[^2]);
        _main.Rig.LookAtPoint(new Vector2(far.X, far.Y));
        await Frames(5);
        await Click(OnScreen(far), MouseButton.Right);
        Check(Sim.State.Units[Sim.UnitIndex(second)].BuildJob == road.Id, "right-clicking a planned road sends an engineer to that road");
        _main.Input.Select(0);
        await Click(OnScreen(far));
        await Frames(15);
        string Said(string name) => (_main.Hud.FindChild(name, true, false) as Label)?.Text ?? "";
        Check(_main.Input.RoadId == road.Id, "clicking a planned road selects it");
        Check(Said("RoadLength").EndsWith("m left to lay") && Said("RoadCost").Contains("steel") && Said("RoadCrew").StartsWith("1 engineering vehicle on it"),
            $"and shows its length, cost and engineers ({Said("RoadLength")}; {Said("RoadCost")}; {Said("RoadCrew")})");
        await Snap("road_selected");
        await ClickNamed("CancelRoad");
        await Frames(15);
        Check(!Sim.Roads(Owners.Player).Any() && _main.Input.RoadId == 0, "its button calls it off");
        Sim.BuildRoad(begin, end, Owners.Player);
        await Frames(5);
        await Click(OnScreen(far));
        await Press(Key.Delete);
        await Frames(5);
        Check(!Sim.Roads(Owners.Player).Any(), "and so does the Delete key");
        _main.Paused = false;
        if (Looking) await EngineersAtWork(second, site);
        await Repair(second);
        await Bridges(second);
    }

    /// <summary>Only to be looked at: a building and a road going up, then the status badges.</summary>
    async Task EngineersAtWork(int second, Building site)
    {
        var hq = Sim.Hubs[0];
        var map = Sim.Map;
        Sim.AssignBuild(new[] { second }, site.Id, Owners.Player);

        await Until(() => Sim.Builders(site.Id, Owners.Player) == 2);
        await Snap("building");
        await Until(() => site.Complete);

        // A road off at an angle from the base's own.
        var start = hq.Center + new System.Numerics.Vector2(40, -40);
        int from = map.Nearest(map.CellAt(start), 10, i => Sim.PlanRoad(i, i) != null && map.RoadCells[i] == 0);
        int to = map.Nearest(map.CellAt(start + new System.Numerics.Vector2(200, -120)), 14, i => Sim.PlanRoad(from, i) != null && map.RoadCells[i] == 0);
        Sim.BuildRoad(from, to, Owners.Player);
        _main.Rig.LookAtPoint(new Vector2((map.Center(from).X + map.Center(to).X) / 2, (map.Center(from).Y + map.Center(to).Y) / 2));
        _main.Rig.Set(330, 0);
        await Until(() => Sim.PlannedRoad(Owners.Player).Count <= 14);
        await Snap("road_building");
        await Until(() => Sim.PlannedRoad(Owners.Player).Count == 0);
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

    /// <summary>A damaged building: right-clicked, an engineering vehicle repairs it with the steel it takes on; a headquarters can't be.</summary>
    async Task Repair(int engineer)
    {
        var map = Sim.Map;
        var hq = Sim.Hubs[0];
        int type = Sim.Data.Building("vehicle_plant"), size = map.Size;
        int spot = map.Nearest(map.Index(map.StartX + 9, map.StartZ - 8), 20, i => Sim.CheckPlacement(type, i % size, i / size, Owners.Player, paid: true) == null);
        Sim.PlaceBuilding(type, spot % size, spot / size, Owners.Player);
        var plant = Sim.State.Buildings[^1];
        _main.Paused = true;
        (plant.Complete, plant.Progress, plant.Health) = (true, 1, 0.3f);
        Unit It() => Sim.State.Units[Sim.UnitIndex(engineer)];
        string Said(string name) => (_main.Hud.FindChild(name, true, false) as Label)?.Text ?? "";
        bool Shows(Func<string, bool> text) => _main.Hud.FindChildren("*", "Label", true, false).OfType<Label>().Any(l => l.IsVisibleInTree() && text(l.Text));

        _main.Input.Select(0);
        _main.Input.Units.Add(engineer);
        _main.Rig.LookAtPoint(new Vector2(plant.Center.X, plant.Center.Y));
        _main.Rig.Set(220, 0);
        await Frames(10);
        await Click(OnScreen(plant.Center), MouseButton.Right);
        Check(It() is { Repairing: true } && It().BuildJob == plant.Id, $"right-clicking a damaged building sends an engineer to repair it ('{_main.Hud.MessageText}')");
        // A click on it, so that the bar turns to it.
        async Task SelectEngineer()
        {
            _main.Input.Select(0);
            _main.Rig.LookAtPoint(new Vector2(It().Pos.X, It().Pos.Y));
            await Frames(10);
            await Click(OnScreen(It().Pos));
            await Frames(20);
        }
        await SelectEngineer();
        Check(_main.Input.Units.SetEquals(new[] { engineer }) && Shows(t => t.EndsWith("/20")), "the engineer's panel shows the steel aboard");

        hq.Health = 0.5f;
        _main.Rig.LookAtPoint(new Vector2(hq.Center.X, hq.Center.Y));
        await Frames(10);
        await Click(OnScreen(hq.Center), MouseButton.Right);
        Check(_main.Hud.MessageText == "A headquarters can't be repaired" && It().BuildJob == plant.Id, $"the headquarters is refused, and says why ('{_main.Hud.MessageText}')");
        hq.Health = 1;

        _main.Paused = false;
        await Until(() => plant.Health > 0.55f);
        _main.Paused = true;
        _main.Input.Select(0);
        _main.Rig.LookAtPoint(new Vector2(plant.Center.X, plant.Center.Y));
        _main.Rig.Set(170, 0);
        await Frames(10);
        await Click(OnScreen(plant.Center));
        await Frames(20);
        Check(Said("RepairSteel") == $"{MathF.Ceiling(Sim.RepairCost(plant)):0}" && Shows(t => t == "Being repaired, 1 on it"),
            $"the building's panel shows the steel still needed and who is on it ({Said("RepairSteel")})");
        await Snap("repairing");
        if (Looking)
        {
            await SelectEngineer();
            await Snap("repairing_engineer");
        }
        _main.Paused = false;
        await Until(() => plant.Health >= 1);
        _main.Paused = true;
        _main.Input.Select(0);
    }

    /// <summary>Attack-move onto the bridge near the base, bring it down, and send an engineer to put it back.</summary>
    async Task Bridge()
    {
        var map = Sim.Map;
        var bridge = Sim.State.Bridges.MinBy(b => System.Numerics.Vector2.Distance(Sim.BridgeCenter(b), Sim.Hubs[0].Center));
        var middle = Sim.BridgeCenter(bridge);
        bridge.Health = 0.25f; // three tanks would need minutes for all of it
        // Dry land near a point, for putting vehicles on.
        System.Numerics.Vector2 Bank(System.Numerics.Vector2 near) => map.Center(map.Nearest(map.CellAt(near), 30, c => map.Passable(c) && map.Deck[c] == 0));
        var toHq = System.Numerics.Vector2.Normalize(Sim.Hubs[0].Center - middle);
        var guns = Enumerable.Range(0, 3).Select(k => Sim.State.Units[Sim.AddUnit(Sim.Data.Unit("main_battle_tank"), Owners.Player,
            Bank(middle + toHq * 90 + new System.Numerics.Vector2(-toHq.Y, toHq.X) * (k - 1) * 20), 0)].Id).ToList();
        _main.Rig.LookAtPoint(new Vector2(middle.X, middle.Y));
        _main.Rig.Set(260, 0);
        await Frames(10);
        await Snap("bridge");

        _main.Input.Select(0);
        _main.Input.Units.UnionWith(guns);
        bool Attacking() => guns.All(id => Sim.State.Units[Sim.UnitIndex(id)].OrderTarget == bridge.Id);
        // The deck is drawn past its last cell, over the bank: a click there means the bridge too.
        var end = bridge.Cells.Where(c => map.RoadCells[c] != 0).Select(map.Center).MaxBy(p => System.Numerics.Vector2.Distance(p, middle));
        await Press(Key.F);
        await Click(OnScreen(end + System.Numerics.Vector2.Normalize(end - middle) * 9));
        Check(Attacking(), "F and a click at the end of a bridge attacks it");
        await Click(OnScreen(middle), MouseButton.Right);
        Check(!Attacking(), "a right click only moves onto it");
        await Press(Key.F);
        _main.Input.MapOrder(middle + new System.Numerics.Vector2(16, 0), right: false);
        Check(Attacking(), "F and a click near a bridge on the minimap attacks it");
        await Click(OnScreen(middle), MouseButton.Right);
        await Press(Key.F);
        _main.Input.TestMouse = OnScreen(middle);
        await Frames(5);
        Check(_main.Input.Hint.Contains("destroy this bridge"), $"aiming at a bridge says what a click does ('{_main.Input.Hint}')");
        await Snap("bridge_aim");
        _main.Input.TestMouse = null;
        await Click(OnScreen(middle));
        Check(Attacking(), "F and a click on a bridge attacks it");
        await Until(() => bridge.Down);
        if (Looking)
        {
            long fell = Sim.State.Tick; // let the smoke clear
            await Until(() => Sim.State.Tick >= fell + 80);
            await Frames(30);
        }
        await Frames(30); // the panels only update a few times a second
        await Snap("bridge_down");
        Check(_main.Hud.AlertText.StartsWith("Steel bridge destroyed, "), $"a fallen bridge raises an alert ('{_main.Hud.AlertText}')");

        int engineer = Sim.State.Units[Sim.AddUnit(Sim.Data.Unit("engineering_vehicle"), Owners.Player, Bank(middle + toHq * 60), 0)].Id;
        _main.Input.Select(0);
        _main.Input.Units.Add(engineer);
        await Frames(5);
        await Click(OnScreen(middle), MouseButton.Right);
        Check(Sim.State.Units[Sim.UnitIndex(engineer)].BuildJob == bridge.Id, "right-clicking a fallen bridge sends an engineer to repair it");
        if (Looking)
        {
            await Until(() => !bridge.Down);
            await Snap("bridge_repaired");
        }
        _main.Input.Select(0);
    }
}
