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

    public static void ATruckAndATankerCanBeAddedToALineInEitherOrder()
    {
        int fuel = Data.Good("fuel"), steel = Data.Good("steel"), truck = Data.Unit("cargo_truck"), tanker = Data.Unit("fuel_tanker");
        foreach (int first in new[] { steel, fuel })
        {
            var sim = Sandbox();
            var hq = Hq(sim);
            var entry = sim.Hubs.First(h => h.EntryPoint == "west_road");
            entry.Stock[fuel] = entry.Stock[steel] = 300;
            Check(sim.CreateRoute(entry.Id, hq.Id, first, 1, Owners.Player) == null, "no line");
            var line = sim.State.Routes[^1];
            Check(sim.AddHauler(line.Id, first == fuel ? truck : tanker, Owners.Player) == null, $"nothing could be added to a {Data.Goods[first].Id} line");
            Check(line.Places.Count == 2 && line.Places.Exists(p => p.Type == tanker && p.Out == fuel) && line.Places.Exists(p => p.Type == truck && p.Out >= 0 && sim.CanHaul(truck, p.Out)),
                $"wrong vehicles on a line begun with {Data.Goods[first].Id}");
            // A second one of a type carries what the first was told to.
            int at = line.Places.FindIndex(p => p.Type == truck);
            Check(sim.SetLoad(line.Id, at, steel, -1, Owners.Player) == null && sim.AddHauler(line.Id, truck, Owners.Player) == null, "no second truck");
            Check(line.Places.Count(p => p.Type == truck && p.Out == steel) == 2, "the second truck carries something else");
            // A tanker for support is no hauler, and one doesn't take the other's place.
            Check(sim.SetSupport(line.Id, tanker, Owners.Player) == null, "no support tanker");
            Check(line.Places.Count(p => p.Type == tanker && p.Hauls) == 1 && line.Places.Count(sim.IsSupportPlace) == 1, "the two tankers were mixed up");
            for (int t = 0; t < 6000 && !(line.CarriedBoth(sim, fuel, steel)); t++) sim.Tick();
            Check(line.CarriedBoth(sim, fuel, steel), $"a line begun with {Data.Goods[first].Id} doesn't carry both: "
                + string.Join(", ", Members(sim, line).Select(u => $"{Data.Units[u.Type].Id} at {u.Place} {u.Job} with {u.Cargo:0}")));
        }
    }

    static bool CarriedBoth(this ConvoyRoute line, BattleSim sim, int a, int b) =>
        new[] { a, b }.All(good => Members(sim, line).Any(u => u.CargoGood == good && u.Cargo > 0 && u.Job == TruckJob.ToDestination));

    public static void AWellsLineTakesNoCargoTruck()
    {
        var sim = Sandbox();
        Fill(sim, 300);
        var site = RemoteSite(sim, "oil_well");
        Run(sim, 2);
        var line = sim.CollectionRoute(site)!;
        int before = line.Places.Count, truck = Data.Unit("cargo_truck");
        Check(sim.LoadFor(line, truck) == null && sim.AddHauler(line.Id, truck, Owners.Player) != null && line.Places.Count == before, "a cargo truck joined a line with only crude oil on it");
        Check(sim.AddHauler(line.Id, Data.Unit("fuel_tanker"), Owners.Player) == null && line.Places.Count == before + 1, "a second tanker couldn't join");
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
