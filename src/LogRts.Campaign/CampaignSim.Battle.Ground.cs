using LogRts.Sim;

namespace LogRts.Campaign;

// The ground of a battle: the region's own map and what stands in it.
public sealed partial class CampaignSim
{
    /// <summary>The most buildings that a region's facilities are on the map, and the bunkers for each level of fortification.</summary>
    const int MostWorks = 6, BunkersPerLevel = 2;

    /// <summary>The tags in the battle's result: a facility's is this and the building's id, the same for all buildings of one
    /// facility, which share its levels evenly. A site's other buildings stand for nothing in the campaign.</summary>
    const string FacilityTag = "facility:", SiteTag = "site:", BunkerTag = "fortification";

    void BattleGround(BattleSetup setup, int target)
    {
        var def = Data.Theater.Regions[target].Def;
        var region = State.Regions[target];
        var ground = Data.Game.Terrain[def.Terrain];
        setup.Region = new RegionSpec
        {
            Seed = def.Seed, Layout = "even", Terrain = def.Terrain, Urbanization = def.Urbanization, Hilliness = ground.Hills, Water = ground.Water,
            RoadLevel = region.Road, RailLevel = region.Rail,
        };
        // Each side has what it takes to build near it; what the region is known for lies between them.
        foreach (int owner in new[] { Owners.Player, Owners.Enemy })
        {
            setup.Region.Deposits.Add(new DepositSpec { Good = "crude_oil", Amount = 12000, Place = "near", Owner = owner });
            setup.Region.Deposits.Add(new DepositSpec { Good = "iron_ore", Amount = 12000, Place = "near", Owner = owner });
            setup.Region.Deposits.Add(new DepositSpec { Good = "copper", Amount = 9000, Place = "home", Owner = owner });
            setup.Region.Deposits.Add(new DepositSpec { Good = "rare_earths", Amount = 5000, Place = "home", Owner = owner });
        }
        foreach (var (good, size) in def.Deposits.OrderBy(d => d.Key))
            setup.Region.Deposits.Add(new DepositSpec { Good = good, Amount = 5000 * size, Place = "middle" });

        int holder = PlayerAttacks ? Owners.Enemy : Owners.Player;
        Works(setup, region, holder, def.Seed);
        Bunkers(setup, region.Fortification, holder);
    }

    /// <summary>The way from the headquarters of the side that holds the region (0) to the attacker's (1), as the setup counts it.</summary>
    static float FromHolder(int holder, float share) => holder == Owners.Player ? share : 1 - share;

    /// <summary>The region's facilities as buildings of whoever holds it, with a forward operating base and the power they need.
    /// With a mine among them they stand by the deposit in the middle, otherwise on the holder's half.</summary>
    void Works(BattleSetup setup, RegionState region, int holder, int seed)
    {
        var buildings = Data.Game.Buildings;
        // The largest facility first, and one building of each before the second of any.
        var kinds = Enumerable.Range(0, region.Facilities.Length).Where(b => region.Facilities[b] > 0).OrderByDescending(b => region.Facilities[b]).ThenBy(b => b).ToList();
        var works = new List<int>();
        for (int level = 1; kinds.Exists(b => region.Facilities[b] >= level); level++)
            works.AddRange(kinds.Where(b => region.Facilities[b] >= level));
        works = works.Take(MostWorks).ToList();
        if (works.Count == 0) return;

        bool digs = works.Exists(b => buildings[b].Recipe is { } r && Data.Game.Recipe(r).Deposit != null);
        float at = FromHolder(holder, digs ? 0.5f : 0.36f), side = new Rng((ulong)seed * 131 + 5).Range(-0.12f, 0.12f);
        void Add(string type, string tag, float health = 1) => setup.Structures.Add(new StructureSpec { Owner = holder, Type = type, Tag = tag, At = at, Side = side, Health = health });
        foreach (int b in works) Add(buildings[b].Id, FacilityTag + buildings[b].Id, Math.Clamp(1 - region.Damage[b], 0.05f, 1));
        var depot = buildings[Data.Game.Building("depot")];
        var generator = buildings[Data.Generator];
        Add(depot.Id, SiteTag + depot.Id);
        for (float lack = works.Sum(b => buildings[b].Power.Use - buildings[b].Power.Output) - depot.Power.Output; lack > 0; lack -= generator.Power.Output) Add(generator.Id, SiteTag + generator.Id);
    }

    /// <summary>Round the holder's headquarters, on the side the attacker comes from. Another level adds two and moves none.</summary>
    static void Bunkers(BattleSetup setup, int level, int holder)
    {
        // From the headquarters, as shares of the way to the attacker's: outside the base, and a second row farther out.
        (float Out, float Degrees)[] rows = { (0.15f, 18), (0.15f, 52), (0.24f, 14), (0.15f, 86) };
        for (int i = 0; i < Math.Min(level, rows.Length) * BunkersPerLevel; i++)
        {
            var (far, degrees) = rows[i / BunkersPerLevel];
            float angle = degrees * MathF.PI / 180 * (i % 2 == 0 ? 1 : -1);
            setup.Structures.Add(new StructureSpec
            {
                Owner = holder, Type = "bunker", Tag = BunkerTag, At = FromHolder(holder, far * MathF.Cos(angle)), Side = far * MathF.Sin(angle),
            });
        }
    }
}
