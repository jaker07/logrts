using LogRts.Sim;

namespace LogRts.Campaign;

// Goods bought for a battle (CAMPAIGN.md, section 8). They come on top of a side's supply, evenly over the battle's time. The money
// is set aside when the battle opens, after the crews are paid, and what didn't arrive is given back. A fight that is worked out
// uses none and costs nothing.
public sealed partial class CampaignSim
{
    /// <summary>What a line of bought goods is called in the battle's setup and result.</summary>
    public const string BoughtSource = "bought";

    /// <summary>The most of each good that can be ordered for a battle, for its whole time.</summary>
    public float[] BoughtLimit(OperationKind kind, bool byPlayer)
    {
        var rules = Data.Rules.Operations.Battle;
        var normal = ByGood(rules.Supply);
        return ByGood(rules.Buy).Select((share, g) => MathF.Floor(share * normal[g] * BattleMinutes(kind, byPlayer) + 0.001f)).ToArray();
    }

    /// <summary>What one unit of a good costs when it is ordered for a battle.</summary>
    public float BoughtPrice(int good) => PriceOf(good) * Data.Rules.Operations.Battle.BuyPrice;

    public float BoughtCost(float[] amounts) => amounts.Select((a, g) => a * BoughtPrice(g)).Sum();

    /// <summary>What the player has ordered for the battle the turn has stopped for, by good.</summary>
    public float[] BoughtForBattle => (PlayerAttacks ? State.Battle?.Attacker : State.Battle?.Defender)?.Amounts ?? new float[Data.Game.Goods.Count];

    /// <summary>Changes what the player buys for the battle the turn has stopped for, as far as limit and money go.</summary>
    public void BuyForBattle(float[] amounts)
    {
        if (State.Battle is not { Begun: false } pause || BattleOperation is not { } op) return;
        GiveBack(State.PlayerNation, PlayerAttacks ? pause.Attacker : pause.Defender, null);
        var bought = SetAside(State.PlayerNation, op.Kind, amounts);
        if (PlayerAttacks) pause.Attacker = bought;
        else pause.Defender = bought;
    }

    /// <summary>Takes the money for an order, which shrinks to what there is money for.</summary>
    BoughtGoods? SetAside(int nation, OperationKind kind, float[] amounts)
    {
        var limit = BoughtLimit(kind, nation == State.PlayerNation);
        var wanted = limit.Select((most, g) => amounts.Length > g ? Math.Clamp(amounts[g], 0, most) : 0).ToArray();
        float cost = BoughtCost(wanted), money = Math.Max(0, State.Nations[nation].Money);
        if (cost > money) wanted = wanted.Select(a => MathF.Floor(a * money / cost)).ToArray();
        if (wanted.Sum() <= 0) return null;
        ChangeMoney(nation, -BoughtCost(wanted), LedgerCause.BattleSupplies);
        return new BoughtGoods { Amounts = wanted, Prices = wanted.Select((_, g) => BoughtPrice(g)).ToArray() };
    }

    /// <summary>Gives back the money for what didn't arrive.</summary>
    /// <param name="arrived">By good; null when nothing did.</param>
    /// <returns>What was paid in the end.</returns>
    float GiveBack(int nation, BoughtGoods? bought, float[]? arrived)
    {
        if (bought == null) return 0;
        float paid = 0;
        for (int g = 0; g < bought.Amounts.Length; g++)
        {
            float came = arrived == null ? 0 : Math.Clamp(arrived[g], 0, bought.Amounts[g]);
            paid += came * bought.Prices[g];
            ChangeMoney(nation, (bought.Amounts[g] - came) * bought.Prices[g], LedgerCause.BattleSupplies);
        }
        return paid;
    }

    /// <summary>Settles what both sides bought, once the battle is over or has been left to the computer.</summary>
    void SettleBought(BattlePause pause, BattleResult? played)
    {
        bool ours = pause.Nation == State.PlayerNation;
        void Settle(int nation, BoughtGoods? bought, int owner)
        {
            if (GiveBack(nation, bought, played == null ? null : BoughtThatArrived(played, owner)) is > 0.5f and var paid)
                Report(ReportKind.SuppliesPaid, nation, State.Nations[pause.Nation].Operation?.Target ?? -1, amount: paid);
        }
        Settle(pause.Nation, pause.Attacker, ours ? Owners.Player : Owners.Enemy);
        Settle(State.PlayerNation, pause.Defender, Owners.Player);
    }

    float[] BoughtThatArrived(BattleResult battle, int owner)
    {
        var amounts = new float[Data.Game.Goods.Count];
        foreach (var a in battle.Arrivals.Where(a => a.Owner == owner && a.Source == BoughtSource)) amounts[Data.Game.Good(a.Good)] += a.Amount;
        return amounts;
    }
}
