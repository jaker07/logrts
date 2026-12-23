using LogRts.Sim;

namespace LogRts.Campaign;

// The goods a battle used and left.
public sealed partial class CampaignSim
{
    void SettleGoods(OperationResult result, OperationStore op, BattleResult battle)
    {
        // As in a fight that is worked out: half goes on the way, the rest over the time it takes.
        var stock = State.Regions[op.Region].Stock;
        float spent = Math.Min(1, 0.5f + battle.Seconds / 3600f);
        result.Attacker.GoodsUsed = stock.Select((v, g) => Math.Min(v, op.Goods.Length > g ? op.Goods[g] : 0) * spent).ToArray();
        result.LeftoverGoods = stock.Select((v, g) => Math.Min(v, op.Goods.Length > g ? op.Goods[g] : 0) * (1 - spent)).ToArray();
    }
}
