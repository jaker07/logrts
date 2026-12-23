using LogRts.Sim;

namespace LogRts.SimTests;

// Liquids go by tanker: fuel and crude oil, which a cargo truck can't take, on any supply line.
public static partial class Tests
{
    public static void TrucksCantHaulLiquidsButTankersCan()
    {
        var sim = Sandbox();
        int fuel = Data.Good("fuel"), crude = Data.Good("crude_oil"), steel = Data.Good("steel");
        int truck = Data.Unit("cargo_truck"), tanker = Data.Unit("fuel_tanker");
        Check(!sim.CanHaul(truck, fuel) && !sim.CanHaul(truck, crude), "a cargo truck can carry a liquid");
        Check(sim.CanHaul(tanker, fuel) && sim.CanHaul(tanker, crude) && !sim.CanHaul(tanker, steel), "a tanker carries the wrong goods");
        Check(sim.HaulerFor(fuel) == tanker && sim.HaulerFor(crude) == tanker && sim.HaulerFor(steel) == truck, "the usual hauler is wrong");
    }

    public static void ATankerCanJoinAnySupplyLineAndHaulALiquid()
    {
        var (sim, line) = SteelLine(("cargo_truck", 2));
        int fuel = Data.Good("fuel"), truck = Data.Unit("cargo_truck"), tanker = Data.Unit("fuel_tanker");
        var entry = sim.Hubs.First(h => h.EntryPoint == "west_road");
        entry.Stock[fuel] = 300;
        Check(sim.AddGood(line.Id, fuel, false, 1, Owners.Player) == null, "a tanker couldn't join a steel line");
        Check(line.Places.Count(p => p.Type == tanker && p.Out == fuel) == 1 && line.Places.Count(p => p.Type == truck) == 2, "the wrong vehicles are on the line");
        Check(line.Goods.Contains(fuel), "the line doesn't carry fuel");
        // The tanker takes fuel aboard and leaves with the convoy.
        for (int t = 0; t < 6000 && !Members(sim, line).Any(u => u.Type == tanker && u.Job == TruckJob.ToDestination); t++) sim.Tick();
        Check(Members(sim, line).Any(u => u.Type == tanker && u.Job == TruckJob.ToDestination), "the tanker never set out");
        Check(Members(sim, line).Where(u => u.Type == tanker).All(u => u.CargoGood == fuel || u.Cargo <= 0), "the tanker carried something other than fuel");
    }
}
