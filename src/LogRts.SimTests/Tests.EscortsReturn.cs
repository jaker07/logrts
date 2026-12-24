using LogRts.Sim;

namespace LogRts.SimTests;

// Supply convoys: escorts lead and trail on the way back as well, so the convoy leaves its far end in the order of the line.
public static partial class Tests
{
    public static void EscortsLeadAndTrailOnTheWayBackToo()
    {
        var (sim, line) = SteelLine(("cargo_truck", 2), ("main_battle_tank", 2));
        var order = sim.DrivingOrder(line);
        // Only departures after the convoy has unloaded at the far end count: before that they drive out to load.
        var left = new Dictionary<int, int>();
        bool unloaded = false;
        for (int t = 0; t < 12000 && left.Count < order.Count; t++)
        {
            sim.Tick();
            var members = Members(sim, line);
            if (!unloaded && members.Any(u => u.Job == TruckJob.Unloading)) unloaded = true;
            if (!unloaded) continue;
            foreach (var u in members)
                if (u.Mode == UnitMode.Road && u.Job == TruckJob.ToOrigin) left.TryAdd(u.Place, t);
        }
        Check(left.Count == order.Count, $"only {left.Count} of {order.Count} vehicles set off back");
        for (int k = 1; k < order.Count; k++)
            Check(left[order[k - 1]] < left[order[k]], $"set off back out of order: place {order[k]} before place {order[k - 1]}");
    }
}
