using LogRts.Sim;

namespace LogRts.SimTests;

// Supply convoys: escorts drive in front and at the rear, the rest spaced between, and leave in that order.
public static partial class Tests
{
    public static void EscortsLeadAndTrailAConvoyInTheOrderOfTheLine()
    {
        int tank = Data.Unit("main_battle_tank");
        string Shape(BattleSim sim, ConvoyRoute line) => string.Concat(sim.DrivingOrder(line).Select(i => line.Places[i].Type == tank ? "E" : "C"));

        var (one, oneLine) = SteelLine(("cargo_truck", 2), ("main_battle_tank", 1));
        Check(Shape(one, oneLine) == "ECC", $"one escort not in front: {Shape(one, oneLine)}");
        var (two, twoLine) = SteelLine(("cargo_truck", 2), ("main_battle_tank", 2));
        Check(Shape(two, twoLine) == "ECCE", $"two escorts not in front and at the rear: {Shape(two, twoLine)}");
        var (three, threeLine) = SteelLine(("cargo_truck", 3), ("main_battle_tank", 3));
        Check(Shape(three, threeLine) == "ECECCE", $"three escorts not spaced through the convoy: {Shape(three, threeLine)}");

        // Live: the front escort leaves first and the rear one last, and the trucks keep their own order between.
        var (sim, line) = SteelLine(("cargo_truck", 2), ("main_battle_tank", 2));
        var left = new Dictionary<int, int>();
        for (int t = 0; t < 6000 && left.Count < Members(sim, line).Count; t++)
        {
            sim.Tick();
            foreach (var u in Members(sim, line))
                if (u.Mode == UnitMode.Road && u.Job == TruckJob.ToDestination) left.TryAdd(u.Place, t);
        }
        var order = sim.DrivingOrder(line);
        Check(left.Count == order.Count, $"only {left.Count} of {order.Count} vehicles left");
        for (int k = 1; k < order.Count; k++)
            Check(left[order[k - 1]] < left[order[k]], $"left out of order: place {order[k]} before place {order[k - 1]}");
    }
}
