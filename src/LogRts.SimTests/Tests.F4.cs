using LogRts.Campaign;
using LogRts.Sim;
using LogRts.Sim.Ai;

namespace LogRts.SimTests;

// Phase 5, F4: the opponent goes electric.
public static partial class Tests
{
    static readonly string[] Electrified = { "tactical_solar", "hybrid_drives", "efficient_motors", "electric_drive" };

    /// <summary>A computer's base after its opening, with the technologies, a vehicle plant and so much of everything.</summary>
    static BattleSim Electrifying(float stock, params string[] tech)
    {
        var sim = Mustering();
        sim.State.Setup.Tech = tech.ToList();
        sim.State.Setup.EnemyTech = tech.ToList();
        sim = SaveGame.Read(SaveGame.Write(sim), Data);
        CommanderOf(sim).OpeningDoneAt = 1;
        CommanderOf(sim).Wants.Clear();
        Array.Fill(HqOf(sim, Owners.Enemy).Stock, 600);
        Standing(sim, "vehicle_plant");
        Array.Fill(HqOf(sim, Owners.Enemy).Stock, stock);
        // It has to have looked around once.
        Run(sim, 2);
        return sim;
    }

    public static void ItBuildsAChargingStationFirst()
    {
        int station = Data.Building("charging_station"), robot = Data.Unit("armed_robot"), electric = Data.Unit("armed_robot_electric"), hybrid = Data.Unit("armed_robot_hybrid");
        var guard = Data.AiRules.Forces.Groups.Find(g => g.Purpose == "guard")!;

        var sim = Electrifying(500, Electrified);
        var c = sim.Commanders[0];
        Check(c.Drives.Wanted()?.Want is { Kind: WantKind.Building } first && first.Type == station || sim.State.Buildings.Any(b => b.Type == station), "it doesn't want a station");
        Check(c.Drives.Choose(robot, guard) == hybrid, "without a station it makes something other than a hybrid");
        Until(sim, 240, () => { Array.Fill(HqOf(sim, Owners.Enemy).Stock, 500);
            Check(!sim.State.Buildings.Any(b => b.Owner == Owners.Enemy && b.Queue.Contains(electric)) || sim.State.Buildings.Any(b => b.Type == station && b.Complete), "an electric vehicle before the station");
            return sim.State.Buildings.Any(b => b.Owner == Owners.Enemy && b.Type == station && b.Complete); }, $"no station: {LogText(sim)}");
        // Its home guard, which lives beside the station, loses its robots: the next ones are electric.
        for (int i = 0; i < sim.State.UnitCount; i++)
            if (sim.State.Units[i] is { Owner: Owners.Enemy } u && Data.BaseOf(u.Type) == robot) sim.State.Units[i].Health = 0;
        Until(sim, 240, () => { Array.Fill(HqOf(sim, Owners.Enemy).Stock, 500); return sim.State.Units.Take(sim.State.UnitCount).Any(u => u.Owner == Owners.Enemy && u.Type == electric); },
            $"no electric robot after it: {LogText(sim)}");

        // Out of plenty only: with little in store it makes what it always has, and nothing waits for a station.
        var poor = Electrifying(15, Electrified);
        Array.Fill(HqOf(poor, Owners.Enemy).Stock, 15);
        Check(poor.Commanders[0].Drives.Wanted() == null && poor.Commanders[0].Drives.Choose(robot, guard) == robot, "it would spend its last on them");
        // And without the technologies none of it exists.
        var plain = Electrifying(500);
        Check(plain.Commanders[0].Drives.Wanted() == null && plain.Commanders[0].Drives.Choose(robot, guard) == robot, "it wants what it can't make");

        // Short of fuel, it gets more power from the sun; with fuel, from a generator.
        foreach (float fuel in new[] { 20f, 500f })
        {
            var dark = Electrifying(0, Electrified);
            CommanderOf(dark).Wants.Clear();
            Array.Fill(HqOf(dark, Owners.Enemy).Stock, 500);
            HqOf(dark, Owners.Enemy).Stock[Data.Good("fuel")] = fuel;
            CommanderOf(dark).Wants.Add(new Want { Kind = WantKind.Building, Type = station, Reason = "for the test" });
            dark.Commanders[0].Quartermaster.Think();
            string ahead = dark.State.Buildings[^1] is { Complete: false } begun ? dark.Def(begun).Id : Wants(dark).Split(' ')[0];
            Check(ahead == (fuel < 100 ? "solar_field" : "diesel_generator"), $"with {fuel} fuel it goes for {ahead}");
        }
    }

    public static void ItDoesntStrandAnElectricCompany()
    {
        var sim = Electrifying(500, Electrified);
        Standing(sim, "diesel_generator");
        Standing(sim, "charging_station");
        // More than its guard can use, and nothing to charge them in the field.
        var robots = Several(sim, "armed_robot_electric", 14, Before(sim, Owners.Enemy, 60));
        Run(sim, 5);
        var rules = Data.AiRules.Drives;
        int In(int company) => robots.Count(id => sim.UnitIndex(id) >= 0 && Get(sim, id).Company == company);
        var field = Data.AiRules.Forces.Groups.Where(g => g.Purpose != "guard").Select(g => g.Company).ToList();
        Check(field.All(g => In(g) == 0), $"in the field without a battery carrier: {string.Join(", ", field.Select(In))}");
        Check(In(1) > 0, "the home guard, beside the station, has none");
        Check(sim.Commanders[0].Drives.Wanted()?.Want.Type == Data.Unit("battery_carrier") || sim.State.Buildings.Any(b => b.Queue.Contains(Data.Unit("battery_carrier"))), "it wants no battery carrier");
        int carrier = Add(sim, "battery_carrier", Owners.Enemy, Before(sim, Owners.Enemy, 50));
        Run(sim, 5);
        int with = Get(sim, carrier).Company;
        Check(field.Contains(with) && In(with) > 0 && In(with) <= rules.ByCarrier, $"the carrier is in group {with}, with {(with > 0 ? In(with) : 0)} of them");
        Check(field.All(g => g == with || In(g) == 0), "others without one have some");

        // How far one gets is what is in its battery.
        var squads = new Squads(sim.Commanders[0].View);
        var one = Get(sim, robots[0]);
        one.Charge = 1;
        Check(!squads.Reaches(one, 1000) && squads.Reaches(one, 200) && squads.FuelShare(one) < 0.3f, "it takes an empty battery for a full one");
    }

    static void Know(CampaignSim sim, int nation, params string[] techs) =>
        sim.State.Nations[nation].Techs.AddRange(techs.Select(id => Data.Techs.FindIndex(t => t.Id == id)));

    public static void TheStrategicAiElectrifiesWhenFuelIsShort()
    {
        // Two turns in which one good keeps running out, with nobody doing anything about it, and what it then decides.
        (List<CampaignOrder> Orders, CampaignSim Sim) Short(string good, params string[] techs)
        {
            var sim = NewCampaign();
            Know(sim, West, techs);
            sim = CampaignSave.Read(CampaignSave.Write(sim), Campaign);
            var west = sim.State.Nations[West];
            for (int i = 0; i < west.Goods.Length; i++) west.Goods[i] = i == Good(good) ? 0 : 6000;
            foreach (var r in sim.State.Regions.Where(r => r.Controller == West)) r.Stock[Good(good)] = 0;
            foreach (int b in Enumerable.Range(0, Data.Buildings.Count).Where(b => Data.Buildings[b].Recipe is { } recipe && Data.Recipe(recipe).Outputs.ContainsKey(good))) west.Facilities[b] = 0;
            sim.EndTurn();
            west.Goods[Good(good)] = 0;
            return (Thoughts(sim, West).Orders, sim);
        }
        bool Saves(int unit) => Data.Units[unit].Drive.Type != "diesel";
        List<int> Lines((List<CampaignOrder> Orders, CampaignSim Sim) it) => it.Orders.OfType<SetLine>().Where(l => l.Share > 0).Select(l => l.Unit).ToList();

        var fuel = Short("fuel", Electrified);
        Check(Lines(fuel).Any(Saves), $"short of fuel it makes {string.Join(", ", Lines(fuel).Select(u => Data.Units[u].Id))}");
        var electronics = Short("electronics", Electrified);
        Check(!Lines(electronics).Any(Saves), $"short of electronics it makes {string.Join(", ", Lines(electronics).Select(u => Data.Units[u].Id))}");

        // Without the technologies it goes after them, and only for the one reason.
        bool Seeks(List<CampaignOrder> orders) => orders.OfType<StartResearch>().Any() && orders.OfType<StartResearch>().All(o => Electrified.Contains(Data.Techs[o.Tech].Id));
        Check(Seeks(Short("fuel").Orders), "short of fuel it researches something else");
        Check(!Seeks(Short("electronics").Orders), "short of electronics it researches drives");
        Check(!Lines(Short("fuel")).Any(Saves), "it makes what it hasn't developed");

        // What makes hybrids worth it: they burn as much less as in a battle.
        var some = new int[Data.Units.Count];
        some[Data.Unit("main_battle_tank")] = 10;
        float diesel = fuel.Sim.View(West).Upkeep(some)[Good("fuel")];
        (some[Data.Unit("main_battle_tank")], some[Data.Unit("main_battle_tank_hybrid")]) = (0, 10);
        Near(fuel.Sim.View(West).Upkeep(some)[Good("fuel")], diesel * 0.6f, diesel * 0.01f, "hybrids burn 40% less");
    }

    public static void TheStrategicAiBuysSomeUnarmedVehicles()
    {
        var sim = NewCampaign();
        Know(sim, West, "signal_discipline", "sensor_fusion");
        sim = CampaignSave.Read(CampaignSave.Write(sim), Campaign);
        int jammer = Data.Unit("jammer_vehicle"), detector = Data.Unit("signals_vehicle");
        // An army large enough to want a few.
        var force = sim.State.Forces.Where(f => f.Nation == West).MaxBy(sim.StrengthOf)!;
        force.Units[Data.Unit("main_battle_tank")] = 100;
        var lines = Thoughts(sim, West).Orders.OfType<SetLine>().Where(l => l.Share > 0).Select(l => l.Unit).ToList();
        Check(lines.Contains(jammer) && lines.Contains(detector), $"it makes {string.Join(", ", lines.Select(u => Data.Units[u].Id))}");

        // Those made go to the army, no more than it wants, and no more are made.
        sim.State.Nations[West].Pool[jammer] = 50;
        var orders = Thoughts(sim, West).Orders;
        int sent = orders.OfType<ReinforceForce>().Where(o => o.Unit == jammer && o.Force == force.Id).Sum(o => o.Count);
        Check(sent >= 2 && sent <= 6, $"{sent} jammers go to its largest force");
        Check(!orders.OfType<SetLine>().Any(l => l.Unit == jammer && l.Share > 0), "it makes more than it wants");

        // The enemy, without the technologies, makes neither.
        Check(!Thoughts(sim, East).Orders.OfType<SetLine>().Any(l => l.Share > 0 && (l.Unit == jammer || l.Unit == detector)), "one that can't makes them");
    }
}
