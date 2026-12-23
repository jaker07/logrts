using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>The operation section and its steps. How the test works is in InputTest.cs.</summary>
public sealed partial class InputTest
{
    /// <summary>
    /// One base-against-base battle for several things: hidden enemies and the control network, a drone strike, the
    /// supply view and an attack alert, and finally the battle result.
    /// </summary>
    async Task Operation()
    {
        if (Looking) await HiddenRoad();
        await Start("base_vs_base");
        await NetworkControls();
        await DroneStrike();
        await SupplyAndRaid();
        await TooltipOverTheBar();
        await EndBattle();
    }

    /// <summary>An enemy road and depot, only to be photographed: before and after a scout has passed.</summary>
    async Task HiddenRoad()
    {
        await Start("base_vs_base");
        var map = Sim.Map;
        var theirs = Sim.Hubs.First(h => h.Owner == Owners.Enemy && h.EntryPoint == null);
        int n = map.Size, from = map.Index(theirs.X + 1, theirs.Z + theirs.H + 1);
        int to = map.Nearest(map.CellAt((theirs.Center * 3 + Sim.Hubs[0].Center) / 4), 20, i => Sim.PlanRoad(from, i, Owners.Enemy) != null);
        foreach (int c in Sim.PlanRoad(from, to, Owners.Enemy)!) map.SetRoad(c, RoadKind.Built);
        var middle = map.Center(Sim.PlanRoad(from, to, Owners.Enemy)![^12]);
        _main.Rig.LookAtPoint(new Vector2(middle.X, middle.Y));
        _main.Rig.Set(500, 0);
        Sim.NoDeaths = true;
        await Frames(20);
        await Snap("enemy_road_unseen");
        Sim.AddUnit(Sim.Data.Unit("recon_vehicle"), Owners.Player, middle, 0);
        long start = Sim.State.Tick;
        await Until(() => Sim.State.Tick >= start + 6);
        int scout = Sim.State.UnitCount - 1;
        Sim.State.Units[scout].Pos = Sim.State.Units[scout].PrevPos = Sim.State.Units[0].Pos;
        await Until(() => Sim.State.Tick >= start + 12);
        await Snap("enemy_road_seen");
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
        // The setup has none; put one beside the headquarters.
        var beside = Sim.Map.Center(Sim.Map.Nearest(Sim.Map.CellAt(hq.Center + new System.Numerics.Vector2(70, 70)), 30, Sim.Map.Passable));
        int launcher = Sim.AddUnit(Sim.Data.Unit("drone_launcher"), Owners.Player, beside, 0);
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
        Sim.BuildRoad(map.Index(map.StartX, map.StartZ + 2), map.Index(depot.X + 1, depot.Z + depot.H), Owners.Player);
        Sim.CreateRoute(west.Id, hq.Id, Sim.Data.Good("steel"), 3, Owners.Player);
        Sim.CreateRoute(hq.Id, depot.Id, Sim.Data.Good("fuel"), 3, Owners.Player);
        // Run ahead a minute, so that the convoys are rolling.
        while (Sim.State.Tick < 600) Sim.Tick();
        await Press(Key.L);
        await Frames(40);
        Check(_main.Overlay.Visible && _main.Overlay.Texts.Any(t => t.StartsWith("Steel")) && _main.Overlay.Texts.Any(t => t.Contains("ammunition")),
            $"L shows routes and depot stock ({string.Join(" | ", _main.Overlay.Texts)})");
        // Enemy vehicles come up beside a truck, and shoot whatever is near.
        var truck = Enumerable.Range(0, Sim.State.UnitCount).First(i => Sim.State.Units[i].Owner == Owners.Player && Sim.Stats.Units[Sim.State.Units[i].Type].IsTruck);
        var beside = Sim.Map.Center(Sim.Map.Nearest(Sim.Map.CellAt(Sim.State.Units[truck].Pos + new System.Numerics.Vector2(40, 40)), 20, Sim.Map.Passable));
        Sim.AddUnit(Sim.Data.Unit("main_battle_tank"), Owners.Enemy, beside, 0);
        Sim.AddUnit(Sim.Data.Unit("armed_robot"), Owners.Enemy, beside + new System.Numerics.Vector2(14, 0), 0);
        _main.Speed = 3;
        await Until(() => _main.Alerts.Fights.Any(f => f.Hit));
        Check(_main.Alerts.Fights.Any(f => f.Hit && f.What == "Convoy"), $"an enemy attack on a convoy raises an alert ({string.Join(", ", _main.Alerts.Fights.Select(f => f.What))})");
        // Let the fight develop for a few seconds before looking.
        long seen = Sim.State.Tick;
        await Until(() => Sim.State.Tick >= seen + 60);
        await Press(Key.Space);
        // Looking well away, so that every fight is out of sight.
        _main.Rig.LookAtPoint(new Vector2(Sim.Map.WorldSize - 100, Sim.Map.WorldSize - 100));
        await Frames(20);
        await Snap("alerts");
        await Press(Key.J);
        Check(_main.Alerts.Fights.Any(f => new Vector2(_main.Rig.Focus.X, _main.Rig.Focus.Z).DistanceTo(new Vector2(f.At.X, f.At.Y)) < 5), "J jumps to the fight");
        _main.Rig.Set(600, 0);
        await Snap("raid");
        _main.Rig.LookAtPoint(new Vector2((hq.Center.X + west.Center.X) / 2, hq.Center.Y));
        _main.Rig.Set(1300, 0);
        await Snap("supply");
        await Press(Key.L);
        await Press(Key.Space);
    }

    /// <summary>A tooltip for something in the bar stands above the bar, and the names in the world are in the interface's font.</summary>
    async Task TooltipOverTheBar()
    {
        var names = _main.FindChildren("*", "Label3D", true, false).OfType<Label3D>().ToList();
        Check(names.Count > 0 && names.All(l => l.Font == Ui.Font), $"the {names.Count} names in the world are in the interface's font");

        var bar = (Control)_main.Hud.FindChild("Bar", true, false);
        var mode = Named("ModeBuild")!;
        await Move(mode.GetGlobalRect().GetCenter());
        var clock = System.Diagnostics.Stopwatch.StartNew();
        PopupPanel? tooltip = null;
        while (tooltip == null && clock.Elapsed.TotalSeconds < 5)
        {
            await Frames(1);
            tooltip = Tooltip(_main.GetTree().Root);
        }
        await Frames(2);
        Check(tooltip != null && tooltip.Position.Y + tooltip.Size.Y <= bar.GetGlobalRect().Position.Y,
            $"the tooltip of a control in the bar covers none of it ({tooltip?.Position} {tooltip?.Size}, bar from {bar.GetGlobalRect().Position.Y:0})");
        await Snap("tooltip");
        await Move(new Vector2(20, 400));

        static PopupPanel? Tooltip(Node under) => under is PopupPanel { Visible: true } p && p.ThemeTypeVariation == "TooltipPanel" ? p
            : under.GetChildren(true).Select(Tooltip).FirstOrDefault(found => found != null);
    }

    async Task EndBattle()
    {
        _main.ResultFolder = "user://test_results";
        Sim.Withdraw();
        await Frames(5);
        Check(_main.Hud.ResultShown, "ending the battle shows the result");
        Check(System.IO.File.Exists(_main.ResultPath) && System.IO.File.ReadAllText(_main.ResultPath).Contains("\"withdrawn\""), "the battle result file is written");
        var result = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(_main.ResultPath)).RootElement;
        // Each row has an icon and a count for each kind, with what the result file says.
        void Cells(string row, List<(string Id, int Count)> expected)
        {
            var box = _main.Hud.FindChild("Result" + row, true, false);
            var wrong = expected.Where(e => box?.GetNodeOrNull<Control>(e.Id) is not { } cell || cell.TooltipText == "" || cell.GetChild<Label>(1).Text != e.Count.ToString()
                || cell.GetChild(0) is not TextureRect).Select(e => e.Id).ToList();
            Check(expected.Count > 0 && wrong.Count == 0, $"the result shows {row.ToLowerInvariant()} as icons with counts ({expected.Count} kinds, wrong: {string.Join(", ", wrong)})");
        }
        Cells("Survivors", result.GetProperty("survivors").EnumerateArray().GroupBy(u => u.GetProperty("unit").GetString()!).Select(g => (g.Key, g.Count())).ToList());
        Cells("Goods", result.GetProperty("leftoverGoods").EnumerateObject().Select(g => (g.Name, g.Value.GetInt32())).ToList());
        await Snap("result");
    }
}
