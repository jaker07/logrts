using LogRts.Sim;

namespace LogRts.Campaign;

// What each side is supplied with in a battle: where it arrives, how fast, and what the headquarters starts with.
public sealed partial class CampaignSim
{
    void BattleSupply(BattleSetup setup, OperationStore op, List<Force> defenders, int[] meeting)
    {
        var rules = Data.Rules.Operations.Battle;
        bool ours = PlayerAttacks;
        // The rates are rolled as for an ordinary home economy.
        setup.Economy = new EconomySpec { Strength = 1 };
        setup.Region.EntryPoints = new()
        {
            new() { Id = "west_road", Kind = "road", Edge = "west", Owner = Owners.Player }, new() { Id = "south_rail", Kind = "rail", Edge = "south", Owner = Owners.Player },
            new() { Id = "east_road", Kind = "road", Edge = "east", Owner = Owners.Enemy }, new() { Id = "north_rail", Kind = "rail", Edge = "north", Owner = Owners.Enemy },
        };

        // The attacker has what was gathered for the operation, the defender what ground and fortification are worth.
        Dictionary<string, float> Goods(Func<string, float, float> amount) => rules.Goods.ToDictionary(g => g.Key, g => MathF.Round(amount(g.Key, g.Value)));
        var brought = Goods((id, base_) => base_ + (op.Goods.Length > 0 ? Math.Min(op.Goods[Data.Game.Good(id)], State.Regions[op.Region].Stock[Data.Game.Good(id)]) : 0));
        float cover = CoverOf(op.Target, State.Regions[op.Target].Fortification);
        var kept = Goods((id, base_) => base_ * cover + OperationNeeds(defenders[0].Nation, meeting)[Data.Game.Good(id)] * SupplyOf(defenders));
        (setup.StartingGoods, setup.EnemyStartingGoods) = ours ? (brought, kept) : (kept, brought);
    }
}
