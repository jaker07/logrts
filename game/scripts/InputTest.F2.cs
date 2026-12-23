using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>Phase 5, F2: a base on solar with electric vehicles (base section), and what charging takes (campaign section).</summary>
public sealed partial class InputTest
{
    /// <summary>In the sandbox, last in its section.</summary>
    async Task SolarAndCharging(Building hq)
    {
        hq = Sim.FindBuilding(hq.Id)!;
        var map = Sim.Map;
        _main.Paused = true;
        System.Array.Fill(hq.Stock, 400);
        // The sandbox has no technologies: this one gets those that unlock what follows.
        var stats = Sim.StatsFor(Owners.Player);
        System.Array.Clear(stats.UnitNeeds);
        System.Array.Clear(stats.BuildingNeeds);
        _main.Input.Select(0);
        _main.Rig.LookAtPoint(new Vector2(hq.Center.X, hq.Center.Y));
        _main.Rig.Set(700, 0);
        await Frames(10);

        Building Finished(Building b) { b.Paid = b.Complete = true; b.Progress = 1; return b; }
        int SpotFor(int type) => map.Nearest(map.CellAt(hq.Center), 40, i => Sim.CheckPlacement(type, i % map.Size, i / map.Size, Owners.Player) == null);
        var def = Sim.Data.Buildings;
        int solarType = Sim.Data.Building("solar_field"), at = SpotFor(solarType);
        await ClickNamed("Category_base");
        await Frames(10);
        BarFits("the base group with solar");
        await ClickNamed("Build_solar_field");
        await Frames(10);
        await Snap("solar_palette");
        await Click(OnScreen(new System.Numerics.Vector2(at % map.Size + def[solarType].Size[0] / 2f, at / map.Size + def[solarType].Size[1] / 2f) * MapState.CellSize));
        var solar = Sim.State.Buildings[^1];
        Check(solar.Type == solarType, "a solar field is placed from the bar");
        Finished(solar);
        int stationType = Sim.Data.Building("charging_station"), plantType = Sim.Data.Building("vehicle_plant");
        foreach (int type in new[] { stationType, plantType })
        {
            int spot = SpotFor(type);
            Check(Sim.PlaceBuilding(type, spot % map.Size, spot / map.Size, Owners.Player) == null, $"room for a {def[type].Id}");
            Finished(Sim.State.Buildings[^1]);
        }
        var (station, plant) = (Sim.State.Buildings[^2], Sim.State.Buildings[^1]);
        for (int t = 0; t < 10; t++) Sim.Tick();

        // The drives share a place in the plant's panel; its corner goes from one to the next.
        _main.Input.Select(plant.Id);
        await Frames(15);
        Check(Named("Order_armed_robot") is { } robotButton && robotButton.TooltipText.StartsWith("Armed robot\n"), "the plant offers the diesel one first");
        Check(Named("Drive_drone_launcher") == null && Named("Order_armed_robot_electric") == null, "one place for all drives, and no switch where there is one drive");
        await ClickNamed("Drive_armed_robot");
        await Frames(10);
        await ClickNamed("Drive_armed_robot");
        await Frames(10);
        await ClickNamed("Drive_fuel_tanker");
        await Frames(10);
        await Snap("plant_drives");
        await ClickNamed("Order_armed_robot");
        await Frames(10);
        Check(plant.Queue.Count == 1 && plant.Queue[0] == Sim.Data.Unit("armed_robot_electric"), "after two presses it makes the electric one");
        await ClickNamed("Queued0");
        await ClickNamed("Drive_armed_robot");
        await ClickNamed("Drive_fuel_tanker");

        // One that is nearly flat, at the station and away from it.
        int robot = Beside(Sim.Data.Unit("armed_robot_electric"), hq.Center + new System.Numerics.Vector2(0, 75));
        Sim.State.Units[Sim.UnitIndex(robot)].Charge = 1;
        for (int t = 0; t < 10; t++) Sim.Tick();
        _main.Input.Select(0);
        _main.Input.Units.Add(robot);
        _main.Hud.Mode = HudMode.Fight;
        await Frames(20);
        bool Says(string text) => _main.Hud.FindChildren("*", "Label", true, false).OfType<Label>().Any(l => l.IsVisibleInTree() && l.Text == text);
        Check(Says($"{Sim.ChargeShare(Sim.State.Units[Sim.UnitIndex(robot)]) * 100:0}%") && Says("1 charging"), "its charge is a bar, and that it is charging is said");
        await Snap("charging");
        _main.Input.Select(station.Id);
        _main.Hud.Mode = HudMode.Build;
        await Frames(15);
        Check(_main.Hud.FindChildren("*", "Label", true, false).OfType<Label>().Any(l => l.IsVisibleInTree() && l.Text.StartsWith("Charging, ")), "the station says that it charges");
        station.Status = BuildingStatus.NoPower;
        await Frames(15);
        Check(Says("Needs power"), "and when it lacks power");
        _main.Input.Select(solar.Id);
        await Frames(15);
        Check(_main.Hud.FindChildren("*", "Label", true, false).OfType<Label>().Any(l => l.IsVisibleInTree() && l.Text.StartsWith("Stored power: ")), "the field says what it has stored");
        _main.Rig.Set(260, 0);
        _main.Rig.LookAtPoint(new Vector2(solar.Center.X, solar.Center.Y));
        await Snap("solar_field");
        Sim.State.Units[Sim.UnitIndex(robot)].Pos = map.Center(map.Nearest(map.CellAt(hq.Center + new System.Numerics.Vector2(0, 420)), 30, map.Passable));
        Sim.State.Units[Sim.UnitIndex(robot)].Charge = 0.5f;
        for (int t = 0; t < 10; t++) Sim.Tick();
        await Frames(15);
        Check(Named("WarnCharge") is { Visible: true } warn && warn.TooltipText.StartsWith("Low charge: 1 vehicle"), "low charge away from a station is warned of");
        _main.Paused = false;
    }

    /// <summary>With the operation window open, and leaves it so.</summary>
    async Task ChargingForAnOperation(CampaignScreen screen, Force force)
    {
        int electric = screen.Sim.Data.Game.Unit("armed_robot_electric"), solar = screen.Sim.Data.Game.Building("solar_field");
        string Said() => screen.FindChild("OperationCharging", true, false)?.FindChildren("*", "Label", true, false).OfType<Label>().FirstOrDefault()?.Text ?? "";
        async Task Again() { await ClickNamed("LeaveUp"); await ClickNamed("LeaveDown"); await Frames(5); }
        Check(Said() == "", "nothing about charging without electric vehicles");
        force.Units[electric] = 6;
        await Again();
        Check(Said().Contains("generators burn"), $"the window says what charging takes ('{Said()}')");
        await Snap("campaign_operation_electric");
        screen.Sim.State.Regions[force.Region].Facilities[solar] = 1;
        await Again();
        Check(Said().Contains("without fuel"), $"and that solar saves it ('{Said()}')");
        screen.Sim.State.Regions[force.Region].Facilities[solar] = 0;
        force.Units[electric] = 0;
        await Again();
    }
}
