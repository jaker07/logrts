using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.SimTests;

// Phase 5, F2: solar fields, stored power, and what electric forces need in the campaign.
public static partial class Tests
{
    /// <summary>A base with finished buildings and nothing that moves.</summary>
    static (BattleSim Sim, List<Building> Built) Powered(params string[] buildings)
    {
        var sim = Bare("tactical_solar", "electric_drive");
        Fill(sim);
        var built = new List<Building>();
        foreach (string id in buildings)
        {
            var b = Place(sim, id, sim.Map.CellAt(Hq(sim).Center));
            b.Progress = 0.9999f;
            for (int i = 0; i < 300 && !b.Complete; i++) sim.Tick();
            Check(b.Complete, $"{id} wasn't finished");
            built.Add(b);
        }
        sim.State.Units.AsSpan(0, sim.State.UnitCount).Clear();
        sim.State.UnitCount = 0;
        return (sim, built);
    }

    public static void SolarNeedsNoFuel()
    {
        var (sim, built) = Powered("solar_field", "charging_station");
        var hq = Hq(sim);
        int fuel = Data.Good("fuel");
        hq.Stock[fuel] = 0;
        Run(sim, 1);
        var solar = built[0];
        Check(hq.PowerSupply >= sim.StatsOf(hq).PowerOutput + sim.StatsOf(solar).PowerOutput - 0.01f, $"{hq.PowerSupply:0.0} power");
        // It keeps what nobody uses, up to what it holds, and that is saved.
        float before = solar.PowerStored;
        Run(sim, 5);
        Near(solar.PowerStored - before, 5 * (sim.StatsOf(hq).PowerOutput + sim.StatsOf(solar).PowerOutput), 2, "what it kept in 5 s");
        solar.PowerStored = sim.StatsOf(solar).PowerStorage - 1;
        Run(sim, 2);
        Near(solar.PowerStored, sim.StatsOf(solar).PowerStorage, 0.01f, "it is full");
        Check(SaveGame.Read(SaveGame.Write(sim), Data).State.Buildings.Find(b => b.Id == solar.Id)!.PowerStored == solar.PowerStored, "the stored power isn't saved");
        // The station works on it alone.
        Check(hq.ChargeRate > 0 && hq.Stock[fuel] == 0, "no charge without fuel");
    }

    public static void StorageCarriesAShortage()
    {
        // Two mills and a station want more than the headquarters and the field make.
        var (sim, built) = Powered("solar_field");
        var hq = Hq(sim);
        var solar = built[0];
        for (int i = 0; i < 4; i++)
            sim.State.Buildings.Add(new Building { Id = 99990 + i, Type = Data.Building("steel_mill"), Owner = Owners.Player, X = solar.X, Z = solar.Z, W = 1, H = 1, Complete = true, Working = true, Stock = new float[Data.Goods.Count] });
        solar.PowerStored = 300;
        sim = SaveGame.Read(SaveGame.Write(sim), Data);
        hq = Hq(sim);
        solar = sim.State.Buildings.Find(b => b.Id == solar.Id)!;
        Run(sim, 2);
        float made = sim.StatsOf(hq).PowerOutput + sim.StatsOf(solar).PowerOutput;
        Check(hq.PowerDemand > made, $"no shortage: {hq.PowerDemand:0.0} of {made:0.0}");
        Check(hq.PowerSupply >= hq.PowerDemand - 0.01f && solar.PowerStored < 300 && solar.PowerStored > 0, $"{hq.PowerSupply:0.0} for {hq.PowerDemand:0.0}, {solar.PowerStored:0} left");
        // Never more at once than it can give, and empty it is a field like any other.
        for (int s = 0; s < 120 && solar.PowerStored > 0.01f; s++) { Supply(); Run(sim, 1); }
        Supply();
        Run(sim, 1);
        Check(solar.PowerStored < 1 && hq.PowerSupply < hq.PowerDemand, $"{solar.PowerStored:0} left, {hq.PowerSupply:0.0} for {hq.PowerDemand:0.0}");

        // Ore for the mills and room for their steel.
        void Supply() { Fill(sim); hq.Stock[Data.Good("steel")] = 0; }

        // With a generator beside it, stored power goes before fuel.
        var (both, two) = Powered("solar_field", "diesel_generator");
        two[0].PowerStored = 600;
        for (int i = 0; i < 4; i++)
            both.State.Buildings.Add(new Building { Id = 99990 + i, Type = Data.Building("steel_mill"), Owner = Owners.Player, X = two[0].X, Z = two[0].Z, W = 1, H = 1, Complete = true, Working = true, Stock = new float[Data.Goods.Count] });
        both = SaveGame.Read(SaveGame.Write(both), Data);
        Run(both, 2);
        Check(both.State.Buildings.Find(b => b.Id == two[1].Id)!.Status == BuildingStatus.Idle, "the generator burns fuel while there is power stored");
    }

    public static void AnElectricForceNeedsLessFuelBrought()
    {
        var sim = Quiet();
        int fuel = Good("fuel"), region = At("ironmoor"), solar = Data.Building("solar_field");
        float[] Of(string type, int where)
        {
            var units = new int[Data.Units.Count];
            units[Data.Unit(type)] = 6;
            return sim.OperationNeeds(West, units, where);
        }
        float diesel = Of("armed_robot", region)[fuel], electric = Of("armed_robot_electric", region)[fuel];
        Near(electric, diesel / 3, diesel * 0.01f, "a third of what diesel robots take");
        Check(Of("armed_robot_electric", region)[Good("ammunition")] == Of("armed_robot", region)[Good("ammunition")], "it shoots as much");
        sim.State.Regions[region].Facilities[solar] = 1;
        Check(Of("armed_robot_electric", region)[fuel] == 0 && Of("armed_robot", region)[fuel] == diesel, "solar charges it, and nothing else");
        sim.State.Regions[region].Damage[solar] = 0.5f;
        Near(Of("armed_robot_electric", region)[fuel], electric / 2, 0.01f, "a damaged field charges half");
        Check(Of("armed_robot_electric", At("merrow"))[fuel] == electric, "it helps in its own region only");
        Check(Campaign.IsRecon(Data.Unit("recon_vehicle_electric")) && !Campaign.IsRecon(Data.Unit("armed_robot")), "an electric recon vehicle is one");
    }

    public static void SolarStandsInRegions()
    {
        var sim = Quiet();
        int solar = Data.Building("solar_field"), mill = Data.Building("steel_mill"), region = At("ironmoor");
        sim.State.Regions[region].Controller = West;
        // It gives its power to the region's industry, and burns nothing itself.
        float before = sim.PowerFuel(West, mill, region);
        sim.State.Regions[region].Facilities[mill] = 4;
        sim.State.Regions[region].Facilities[solar] = 1;
        float share = Data.Buildings[solar].Power.Output / sim.State.Regions[region].Facilities.Select((l, b) => b == solar ? 0 : l * Data.Buildings[b].Power.Use).Sum();
        Near(sim.PowerFuel(West, mill, region), before * (1 - share), 0.1f, "its part of the power");
        sim.State.Regions[region].Facilities[solar] = 40;
        Near(sim.PowerFuel(West, mill, region), 0, 0.001f, "enough of it takes over all");
        Near(sim.PowerFuel(West, mill), before, 0.001f, "at home nothing changes");
        // Not at home.
        Check(sim.MaxFacilityLevel(West, CampaignSim.Home, solar) == 0 && sim.MaxFacilityLevel(West, region, solar) > 0, "where it can stand");
        Check(new Build { Region = CampaignSim.Home, Kind = ProjectKind.Facility, Building = solar }.Refusal(sim, West) != null, "it can be built at home");
        Check(Campaign.Descriptions.Facilities.ContainsKey("solar_field"), "it has no description");
    }
}
