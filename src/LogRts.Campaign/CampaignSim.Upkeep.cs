namespace LogRts.Campaign;

public sealed partial class CampaignSim
{
    /// <summary>What a force uses in a turn, by good: fuel, ammunition and drones.</summary>
    public float[] NeedsOf(Force force) => Uses(force.Nation, force.Units, Data.Rules.Upkeep.Tanks, Data.Rules.Upkeep.Loads);

    /// <summary>What it takes to fill some vehicles' tanks and magazines so many times.</summary>
    internal float[] Uses(int nation, int[] units, float tanks, float loads)
    {
        var needs = new float[Data.Game.Goods.Count];
        // Local nations supply their own garrisons, as they do their industry: they have no home to ship it from.
        if (!Data.Nations[nation].Def.Major) return needs;
        var stats = Stats(nation);
        for (int u = 0; u < units.Length; u++)
        {
            int count = units[u];
            if (count == 0) continue;
            needs[Data.FuelGood] += count * stats.Units[u].FuelCapacity * tanks;
            needs[Data.Ammunition] += count * stats.Units[u].AmmoCapacity * loads;
            needs[Data.Drones] += count * stats.Units[u].DroneCapacity * loads;
        }
        return needs;
    }

    /// <summary>What the forces in a place use in a turn, by good.</summary>
    internal float[] UpkeepAt(int nation, int place)
    {
        var total = new float[Data.Game.Goods.Count];
        foreach (var force in State.Forces.Where(f => f.Nation == nation && f.Region == place))
        {
            var needs = NeedsOf(force);
            for (int g = 0; g < total.Length; g++) total[g] += needs[g];
        }
        return total;
    }

    /// <summary>What repairs, projects and lines in a region want brought in, on top of what its facilities take.</summary>
    void AddOtherNeeds(int nation, int place, float[] takes, Priority[] rank)
    {
        if (place == Home) return; // home's projects and lines get what is left there
        var stats = Stats(nation);
        var repairs = RepairNeeds(nation, place);
        var vehicles = ForceRepairNeeds(nation, place);
        for (int g = 0; g < takes.Length; g++)
        {
            takes[g] += repairs[g] + vehicles[g];
            if (vehicles[g] > 0 && rank[g] == Priority.Low) rank[g] = Priority.Normal;
        }
        foreach (var project in State.Projects.Where(p => p.Nation == nation && p.Place == place))
        {
            var instalment = Instalment(project);
            for (int g = 0; g < takes.Length; g++)
            {
                takes[g] += instalment[g];
                if (instalment[g] > 0 && rank[g] == Priority.Low) rank[g] = Priority.Normal;
            }
        }
        foreach (var (plant, lines) in LinesAt(nation, place))
        {
            var priority = PrioritiesAt(nation, place)[plant];
            void Need(int good, float amount)
            {
                if (amount <= 0) return;
                takes[good] += amount;
                if (priority == Priority.High || priority == Priority.Normal && rank[good] == Priority.Low) rank[good] = priority;
            }
            Need(Data.FuelGood, FacilitiesAt(nation, place)[plant] * (1 - DamageAt(place, plant)) * PowerFuel(nation, plant));
            var capacity = Capacity(nation, place, plant, lines);
            for (int i = 0; i < lines.Count; i++)
                for (int g = 0; g < takes.Length; g++)
                    Need(g, stats.UnitCosts[lines[i].Unit][g] * capacity[i]);
        }
    }

    /// <summary>
    /// Step 6: forces use what was brought to them, damage is mended, projects go forward, and then the vehicle plants
    /// work with what is left, so that nothing asked for elsewhere is held up by them.
    /// </summary>
    internal void Upkeep()
    {
        foreach (var here in State.Forces.GroupBy(f => (f.Nation, f.Region)).OrderBy(g => g.Key.Region).ThenBy(g => g.Key.Nation))
        {
            var (nation, region) = here.Key;
            var needs = UpkeepAt(nation, region);
            var stock = State.Regions[region].Stock;
            bool held = Friendly(State.Regions[region].Controller, nation);
            var got = new float[needs.Length];
            for (int g = 0; g < needs.Length; g++)
            {
                got[g] = needs[g] > 0 ? (held ? Math.Min(1, stock[g] / needs[g]) : 0) : 1;
                if (needs[g] > 0 && held) stock[g] = Math.Max(0, stock[g] - needs[g]);
                if (got[g] < 0.999f) Report(ReportKind.Unsupplied, nation, region, g, got[g]);
            }
            foreach (var force in here)
            {
                force.Fuel = got[Data.FuelGood];
                force.Ammunition = AmmunitionShare(nation, force.Units, got[Data.Ammunition], got[Data.Drones]);
            }
        }
        RepairForces();
        RegrowGarrisons();
        Repair();
        Construct();
        for (int n = 0; n < State.Nations.Count; n++)
            if (Data.Nations[n].Def.Major) ProduceLines(n, Home);
        for (int r = 0; r < State.Regions.Count; r++)
            ProduceLines(State.Regions[r].Controller, r);
    }
}
