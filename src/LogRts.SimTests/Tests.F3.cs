using LogRts.Sim;

namespace LogRts.SimTests;

// Phase 5, F3: the technologies that unlock the vehicles and buildings of their names.
public static partial class Tests
{
    /// <summary>The vehicles and buildings that only a technology makes, and the one that does: the table in PHASE5.md, F3.</summary>
    static readonly Dictionary<string, string> Unlocker = new()
    {
        ["jammer_vehicle"] = "signal_discipline",
        ["signals_vehicle"] = "sensor_fusion",
        ["armed_robot_hybrid"] = "hybrid_drives",
        ["recon_vehicle_hybrid"] = "hybrid_drives",
        ["cargo_truck_hybrid"] = "hybrid_drives",
        ["main_battle_tank_hybrid"] = "hybrid_drives",
        ["armed_robot_electric"] = "electric_drive",
        ["recon_vehicle_electric"] = "electric_drive",
        ["cargo_truck_electric"] = "electric_drive",
        ["battery_carrier"] = "electric_drive",
        ["solar_field"] = "tactical_solar",
        ["charging_station"] = "electric_drive",
    };

    /// <summary>A vehicle that is new since the start: a hybrid or electric drive, or a role that only a technology gives.</summary>
    static bool NewVehicle(UnitDef u) => u.Drive.Type is "hybrid" or "electric" || u.Role is "jammer" or "signals" or "battery";

    public static void EveryNewVehicleHasATechnology()
    {
        var newVehicles = Data.Units.Where(NewVehicle).Select(u => u.Id).ToList();
        foreach (string id in newVehicles)
            Check(Unlocker.ContainsKey(id), $"{id} is new but has no technology in the table");

        // Each one is unlocked by exactly one technology, the one the table names.
        foreach (string id in newVehicles)
        {
            var unlocking = Data.Techs.Where(t => t.Unlocks.Units.Contains(id)).Select(t => t.Id).ToList();
            Check(unlocking.Count == 1 && unlocking[0] == Unlocker[id], $"{id} is unlocked by {string.Join(", ", unlocking)}, not {Unlocker[id]}");
        }
        // And no technology unlocks a vehicle that is not new, or a building the table doesn't give it.
        foreach (var tech in Data.Techs)
        {
            foreach (string id in tech.Unlocks.Units)
                Check(newVehicles.Contains(id), $"{tech.Id} unlocks {id}, which is not a new vehicle");
            foreach (string id in tech.Unlocks.Buildings)
                Check(Unlocker.TryGetValue(id, out string? owner) && owner == tech.Id, $"{tech.Id} unlocks {id}, which the table doesn't give it");
        }
    }

    public static void NothingFromBeforeIsLocked()
    {
        // With no technology held, only the new vehicles and buildings are held back; everything else is open.
        bool None(string _) => false;
        foreach (var unit in Data.Units)
        {
            bool locked = Data.LockedBy(unit.Id, false, None) != null;
            Check(locked == Unlocker.ContainsKey(unit.Id), $"{unit.Id} is {(locked ? "locked" : "open")} with no technology");
        }
        foreach (var building in Data.Buildings)
        {
            bool locked = Data.LockedBy(building.Id, true, None) != null;
            Check(locked == Unlocker.ContainsKey(building.Id), $"{building.Id} is {(locked ? "locked" : "open")} with no technology");
        }

        // Holding its technology opens each new one, and nothing else opens with it.
        foreach (var (id, tech) in Unlocker)
        {
            bool building = Data.Buildings.Any(b => b.Id == id);
            Check(Data.LockedBy(id, building, h => h == tech) == null, $"{id} stays locked with {tech}");
        }
    }
}
