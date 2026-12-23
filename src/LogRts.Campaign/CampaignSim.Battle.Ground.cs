using LogRts.Sim;

namespace LogRts.Campaign;

// The ground of a battle: the region's own map and what lies in it.
public sealed partial class CampaignSim
{
    void BattleGround(BattleSetup setup, RegionDef def)
    {
        var ground = Data.Rules.Operations.Battle.Ground[def.Terrain];
        setup.Region = new RegionSpec { Seed = def.Seed, Layout = "even", Urbanization = def.Urbanization, Hilliness = ground[0], Water = ground[1] };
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
    }
}
