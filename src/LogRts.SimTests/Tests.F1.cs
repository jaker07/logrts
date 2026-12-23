using System.Numerics;
using LogRts.Sim;

namespace LogRts.SimTests;

// Phase 5, F1: hybrid and electric drives, charging stations and battery carriers.
public static partial class Tests
{
    /// <summary>A base with a finished charging station, and a generator if it is to have power.</summary>
    static (BattleSim Sim, Building Station) Charged(bool generator)
    {
        var sim = Bare("electric_drive");
        Fill(sim);
        int at = sim.Map.CellAt(Hq(sim).Center);
        var station = Place(sim, "charging_station", at);
        Finish(station);
        if (generator) Finish(Place(sim, "diesel_generator", at));
        sim.State.Units.AsSpan(0, sim.State.UnitCount).Clear();
        sim.State.UnitCount = 0;
        Run(sim, 0.1f);
        return (sim, station);

        void Finish(Building b)
        {
            b.Progress = 0.9999f;
            for (int i = 0; i < 300 && !b.Complete; i++) sim.Tick();
            Check(b.Complete, "the station wasn't finished");
        }
    }

    public static void AnElectricVehicleUsesNoFuel()
    {
        var sim = Bare();
        int robot = Add(sim, "armed_robot_electric", Owners.Player, FromHq(sim, 400, 0)), same = Add(sim, "armed_robot", Owners.Player, FromHq(sim, 400, 40));
        var def = sim.StatsOf(Get(sim, robot));
        var diesel = sim.StatsOf(Get(sim, same));
        Check(def.FuelCapacity == 0 && Get(sim, robot).Fuel == 0 && !sim.BurnsFuel(Get(sim, robot)) && sim.FuelShare(Get(sim, robot)) == 1, "it has a tank");
        Check(MathF.Abs(def.ChargeCapacity / def.ChargePerKm / (diesel.FuelCapacity / diesel.FuelPerKm) - 2 / 3f) < 0.01f, "its range isn't two thirds");
        Check(sim.ChargeShare(Get(sim, robot)) == 1, "it doesn't start full");
        Driven(sim, robot, 10);
        Check(sim.ChargeShare(Get(sim, robot)) < 0.98f, "driving costs no charge");
        float full = Driven(sim, robot, 6);
        Ref(sim, robot).Charge = 0;
        float empty = Driven(sim, robot, 6);
        Check(sim.IsOutOfCharge(Get(sim, robot)) && sim.ChargeLevel(Get(sim, robot)) == 2 && empty < full * 0.5f && empty > 0, $"flat it drove {empty:0} m, charged {full:0} m");
        // Saved and loaded with the rest.
        Ref(sim, robot).Charge = 2.5f;
        Check(Get(SaveGame.Read(SaveGame.Write(sim), Data), robot).Charge == 2.5f, "the charge isn't saved");
    }

    public static void ItChargesFromTheGrid()
    {
        var (sim, station) = Charged(generator: true);
        var hq = Hq(sim);
        Check(hq.ChargeRate == Data.Buildings[station.Type].Charging!.PerSecond && station.Status == BuildingStatus.Idle && hq.PowerDemand == 0, "an idle station");
        int robot = Add(sim, "armed_robot_electric", Owners.Player, Open(sim, hq.Center + new Vector2(0, 60)));
        int truck = Add(sim, "cargo_truck_electric", Owners.Player, hq.Center);
        (Ref(sim, truck).Mode, Ref(sim, truck).Dock) = (UnitMode.Docked, hq.Id);
        int away = Add(sim, "armed_robot_electric", Owners.Player, FromHq(sim, 500, 0));
        foreach (int id in new[] { robot, truck, away }) Ref(sim, id).Charge = 1;
        var goods = hq.Stock.ToArray();
        Run(sim, 5);
        float got = Get(sim, robot).Charge - 1, each = Data.Buildings[station.Type].Charging!.PerVehicle;
        Check(got > 5 * each * 0.9f && got <= 5 * each + 0.01f && MathF.Abs(Get(sim, truck).Charge - 1 - 5 * each) < 0.06f, $"{got:0.00} in 5 s");
        Check(Get(sim, away).Charge < 1, "one out of reach was charged");
        Check(station.Status == BuildingStatus.Working && hq.PowerDemand > 0 && hq.PowerDemand < sim.StatsOf(station).PowerUse, "two vehicles take only part of its power");
        Check(goods.Where((_, g) => g != Data.Good("fuel")).SequenceEqual(hq.Stock.Where((_, g) => g != Data.Good("fuel"))), "charging took goods");
        // Many share what it gives.
        var more = Enumerable.Range(0, 5).Select(i => Add(sim, "armed_robot_electric", Owners.Player, Open(sim, hq.Center + new Vector2(20 * i - 40, 75)))).ToList();
        foreach (int id in more) Ref(sim, id).Charge = 0;
        float before = Total();
        Run(sim, 4);
        float rate = (Total() - before) / 4;
        Check(rate > 1.2f && rate <= Data.Buildings[station.Type].Charging!.PerSecond + 0.02f, $"{rate:0.00} a second for all");

        float Total() => Get(sim, robot).Charge + Get(sim, truck).Charge + more.Sum(id => Get(sim, id).Charge);
    }

    public static void NoPowerNoCharge()
    {
        // The headquarters' own power is not enough for all of it, and the factories have the first call on that.
        var (sim, station) = Charged(generator: false);
        var hq = Hq(sim);
        float full = Data.Buildings[station.Type].Charging!.PerSecond;
        Check(hq.ChargeRate > 0 && hq.ChargeRate < full, $"{hq.ChargeRate:0.00} on the headquarters' power alone");
        var mill = new Building { Id = 99999, Type = Data.Building("steel_mill"), Owner = Owners.Player, X = station.X, Z = station.Z, W = 1, H = 1, Complete = true, Working = true, Stock = new float[Data.Goods.Count] };
        var second = new Building { Id = 99998, Type = mill.Type, Owner = Owners.Player, X = station.X, Z = station.Z, W = 1, H = 1, Complete = true, Working = true, Stock = new float[Data.Goods.Count] };
        sim.State.Buildings.Add(mill);
        sim.State.Buildings.Add(second);
        sim = SaveGame.Read(SaveGame.Write(sim), Data);
        hq = Hq(sim);
        station = sim.State.Buildings.Find(b => b.Id == station.Id)!;
        int robot = Add(sim, "armed_robot_electric", Owners.Player, Open(sim, hq.Center + new Vector2(0, 60)));
        Ref(sim, robot).Charge = 1;
        Run(sim, 2);
        Check(hq.PowerSupply < hq.PowerDemand && hq.ChargeRate == 0 && station.Status == BuildingStatus.NoPower, $"{hq.PowerSupply:0} power for {hq.PowerDemand:0}: {station.Status}");
        Check(Get(sim, robot).Charge <= 1 && !sim.CanCharge(Get(sim, robot)), "charged without power");
        Check(sim.State.Buildings.Find(b => b.Id == 99999)!.RecipeProgress > 0, "the factory stands still");
    }

    public static void ABatteryCarrierFillsItsCompany()
    {
        var sim = Bare();
        var at = FromHq(sim, 600, 0);
        var robots = Enumerable.Range(0, 4).Select(i => Add(sim, "armed_robot_electric", Owners.Player, Open(sim, at + new Vector2(16 * i, 0)))).ToList();
        int carrier = Add(sim, "battery_carrier", Owners.Player, Open(sim, at + new Vector2(20, 25))), tank = Add(sim, "main_battle_tank", Owners.Player, Open(sim, at + new Vector2(0, 25)));
        Check(sim.FormCompany(1, robots.Append(carrier).Append(tank).ToList(), Owners.Player), "no company");
        foreach (int id in robots) Ref(sim, id).Charge = 1.5f;
        Ref(sim, tank).Fuel = 5;
        Run(sim, 40);
        Check(robots.All(id => sim.ChargeShare(Get(sim, id)) > 0.85f), $"charged to {string.Join(", ", robots.Select(id => $"{sim.ChargeShare(Get(sim, id)):0.00}"))}");
        Check(Get(sim, carrier).Store < Data.Units[Data.Unit("battery_carrier")].Tender!.Capacity - 15, "it gave nothing away");
        Check(Get(sim, tank).Fuel <= 5 && Get(sim, tank).Charge == 0, "it filled a diesel tank");

        // One standing farther off goes to it by itself.
        int far = Add(sim, "armed_robot_electric", Owners.Player, Open(sim, at + new Vector2(0, -120)));
        Check(sim.JoinCompany(far, 1, Owners.Player) == null, "can't join");
        Run(sim, 20);
        Ref(sim, far).Pos = Open(sim, at + new Vector2(0, -150));
        (Ref(sim, far).Mode, Ref(sim, far).Joining, Ref(sim, far).Charge) = (UnitMode.Idle, JoinPhase.None, 1);
        Run(sim, 1);
        Check(Get(sim, far).SupplyNeed == SupplyNeed.Charge, "it doesn't go for charge");
        Run(sim, 60);
        Check(sim.ChargeShare(Get(sim, far)) > 0.8f, $"it came away with {sim.ChargeShare(Get(sim, far)):0.00}");

        // Empty, the carrier fills up at a station.
        var (home, _) = Charged(generator: true);
        int empty = Add(home, "battery_carrier", Owners.Player, FromHq(home, 250, 0));
        Ref(home, empty).Store = 0;
        Run(home, 60);
        Check(Get(home, empty).Store > 10, "it didn't go for more");
    }

    public static void AVariantCountsAsItsBase()
    {
        foreach (var def in Data.Units.Where(u => u.VariantOf != null))
        {
            var origin = Data.Units[Data.Unit(def.VariantOf!)];
            Check((def.Role, def.Speed, def.Health, def.Armor, def.Sight, def.Cargo, def.Crew, def.Autonomous) == (origin.Role, origin.Speed, origin.Health, origin.Armor, origin.Sight, origin.Cargo, origin.Crew, origin.Autonomous)
                && def.Weapon?.Damage == origin.Weapon?.Damage && def.Drive.Type != origin.Drive.Type && def.Cost["electronics"] > origin.Cost.GetValueOrDefault("electronics"), $"{def.Id} is another vehicle");
            Check(Data.Buildings[Data.Building("vehicle_plant")].Produces.Contains(def.Id), $"{def.Id} can't be made");
        }
        Check(Data.Units.Count(u => u.VariantOf != null) == 7, "variants");
        // What a technology does for a vehicle it does for its variants.
        var with = new ResolvedStats(Data, new[] { "composite_armor", "improved_trucks" });
        Check(with.Units[Data.Unit("main_battle_tank_hybrid")].MaxHealth == with.Units[Data.Unit("main_battle_tank")].MaxHealth
            && with.Units[Data.Unit("cargo_truck_electric")].Cargo == 25, "a technology passes a variant by");

        // It fills a place meant for its base, and not the other way round.
        var sim = Bare();
        int first = Add(sim, "main_battle_tank", Owners.Player, FromHq(sim, 300, 0)), hybrid = Add(sim, "main_battle_tank_hybrid", Owners.Player, FromHq(sim, 340, 0));
        int tank = Data.Unit("main_battle_tank"), other = Data.Unit("main_battle_tank_hybrid");
        sim.FormCompany(1, new[] { first }, Owners.Player);
        Check(sim.NearestUnassigned(1, tank, Owners.Player) == hybrid, "no variant for a company that wants its base");
        Check(sim.Reinforce(1, tank, Owners.Player) == null && Get(sim, hybrid).Company == 1, "it can't join");
        Add(sim, "main_battle_tank", Owners.Player, FromHq(sim, 340, 40));
        Check(sim.NearestUnassigned(1, other, Owners.Player) == 0, "the base stands in for its variant");
        Check(Data.Suits(other, tank) && !Data.Suits(tank, other), "what suits what");
    }

    public static void QuietVehiclesAreSeenLater()
    {
        bool Seen(string type, float share)
        {
            var sim = Airwaves();
            var at = FromHq(sim, 700, 0);
            int watcher = Add(sim, "main_battle_tank", Owners.Player, at);
            int target = Add(sim, type, Owners.Enemy, at + new Vector2(0, sim.StatsOf(Get(sim, watcher)).Sight * share));
            Ref(sim, target).Ammo = Ref(sim, watcher).Ammo = 0;
            Run(sim, 0.6f);
            return Get(sim, target).Spotted;
        }
        Check(Seen("armed_robot", 0.95f) && !Seen("armed_robot_hybrid", 0.95f) && !Seen("armed_robot_electric", 0.95f), "at 95% of its sight");
        Check(Seen("armed_robot_hybrid", 0.83f) && !Seen("armed_robot_electric", 0.83f), "at 83%");
        Check(Seen("armed_robot_electric", 0.7f), "at 70%");
    }

    public static void DieselIsUnchanged()
    {
        var sim = Bare();
        foreach (var (u, def) in Data.Units.Select((d, i) => (sim.StatsFor(Owners.Player).Units[i], d)).Where(x => x.d.Drive.Type == "diesel"))
            Check(u.FuelCapacity == def.Drive.Capacity && u.FuelPerKm == def.Drive.PerKm && u.ChargeCapacity == 0 && u.Signature == 1, def.Id);
        // Hybrids burn 40% less.
        foreach (var def in Data.Units.Where(u => u.Drive.Type == "hybrid"))
            Check(MathF.Abs(def.Drive.PerKm / Data.Units[Data.Unit(def.VariantOf!)].Drive.PerKm - 0.6f) < 0.001f && def.Drive.Capacity == Data.Units[Data.Unit(def.VariantOf!)].Drive.Capacity, def.Id);
        int tank = Add(sim, "main_battle_tank", Owners.Player, FromHq(sim, 500, 0));
        Run(sim, 60);
        Check(MathF.Abs(24 - Get(sim, tank).Fuel - 0.5f) < 0.02f && sim.ChargeShare(Get(sim, tank)) == 1, "a minute of idling");
    }

    /// <summary>The task's own measure: a company of electric robots fights without a drop of fuel anywhere.</summary>
    public static void AnElectricCompanyFightsWithoutFuel()
    {
        var sim = Bare();
        var hq = Hq(sim);
        hq.Stock[Data.Good("fuel")] = 0;
        var robots = Enumerable.Range(0, 6).Select(i => Add(sim, "armed_robot_electric", Owners.Player, FromHq(sim, 200, 14 * i - 35))).ToList();
        int carrier = Add(sim, "battery_carrier", Owners.Player, FromHq(sim, 170, 0));
        sim.FormCompany(1, robots.Append(carrier).ToList(), Owners.Player);
        var target = FromHq(sim, 700, 0);
        int enemy = Add(sim, "recon_vehicle", Owners.Enemy, target);
        Check(sim.AttackMove(robots, target, Owners.Player) == null, "no attack");
        for (int s = 0; s < 150 && sim.UnitIndex(enemy) >= 0; s++) { hq.Stock[Data.Good("fuel")] = 0; Run(sim, 1); }
        Check(sim.UnitIndex(enemy) < 0, "the enemy is still there");
        Check(robots.Any(id => sim.UnitIndex(id) >= 0 && sim.ChargeShare(Get(sim, id)) > 0.3f), "nobody has charge left");
    }
}
