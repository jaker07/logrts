using LogRts.Sim;

namespace LogRts.Campaign;

// The goods a battle used and left (CAMPAIGN.md, section 9). Both sides are supplied out of the campaign's stocks, which
// SupplyOfBattle only reserves: what is paid is settled here. A side's goods are used up in this order: those from nowhere
// (the floor of its supply), those bought for the battle, those from its stocks, those made in the battle. So what was made is the
// first to be left over.
public sealed partial class CampaignSim
{
    /// <summary>One side's goods after a battle, by good.</summary>
    /// <param name="Taken">What it had from each stock, a region or <see cref="Home"/>.</param>
    /// <param name="From">The sum of those.</param>
    /// <param name="Back">What is left of them.</param>
    /// <param name="Made">What is left of what was made in the battle or bought for it: no stock had it, and it stays in the region.</param>
    sealed record Spent(int Nation, Dictionary<int, float[]> Taken, float[] From, float[] Back, float[] Made);

    internal void SettleGoods(OperationResult result, OperationStore op, BattleResult battle)
    {
        int nation = result.Attacker.Nation, goods = Data.Game.Goods.Count;
        bool player = nation == State.PlayerNation;
        // The battle is over by now, but what it was supplied with is asked for as while it was open.
        var open = State.Battle;
        State.Battle = new BattlePause { Nation = nation };
        BattleSupply attackers = SupplyOfBattle(true), defenders = SupplyOfBattle(false);
        State.Battle = open;
        var attacker = SpentBy(attackers, player ? battle.Goods : battle.EnemyGoods, BoughtThatArrived(battle, player ? Owners.Player : Owners.Enemy));
        var defender = SpentBy(defenders, player ? battle.EnemyGoods : battle.Goods, BoughtThatArrived(battle, player ? Owners.Enemy : Owners.Player));

        // A side that leaves the field leaves its goods there. A raided side stays where it is, whoever won.
        bool attackerBeaten = result.Outcome is not (FightOutcome.Win or FightOutcome.DecisiveWin), defenderBeaten = result.Captured;
        float share = Data.Rules.Operations.Capture.Stock;
        var target = StockAt(defender.Nation, op.Target);
        if (result.Defenders.Find(s => s.Nation == defender.Nation) is not { } paying)
            result.Defenders.Add(paying = Side(defender.Nation, new(), new int[Data.Game.Units.Count], _ => 0)); // it had nobody there
        var paidThere = Pay(defender, paying, target, defenderBeaten);
        Pay(attacker, result.Attacker, StockAt(nation, op.Region), attackerBeaten);
        result.LeftoverGoods = attackerBeaten ? new float[goods] : attacker.Back;

        // What lies in a region that is taken off the rail grid is its own: its share of the stock comes to it when it changes hands (Apply).
        bool leaves = defenderBeaten && OnGrid(op.Target);
        int regions = leaves ? GridOf(State.Regions[op.Target].Grid).Count() : 0;
        for (int g = 0; g < goods; g++)
        {
            // What the region has once the defender's side of the account is paid; the payment itself may still be to come.
            float there = target[g] - paidThere[g], room = leaves ? Data.Rules.Storage.Region : Storage(defender.Nation, op.Target), add = 0;
            if (leaves) there = ShareOf(there, regions);
            void Add(float amount) => add += Math.Clamp(amount, 0, Math.Max(0, room - there - add));
            if (defenderBeaten)
            {
                // All of it lies in the region, which is then taken: the winner has his share of everything there.
                Add(defender.Back[g] + defender.Made[g]);
                // Except for what he made himself, which is all his.
                if (share > 0) add += Math.Clamp(attacker.Made[g], 0, Math.Max(0, room - (there + add) * share)) / share;
            }
            else
            {
                Add(defender.Made[g]);
                if (attackerBeaten) Add((attacker.Back[g] + attacker.Made[g]) * share);
            }
            (leaves ? State.Regions[op.Target].Stock : target)[g] += add;
        }
    }

    /// <summary>What a side had from the stocks and what it has left of it.</summary>
    /// <param name="bought">What arrived of the goods bought for the battle, by good. They are in what arrived, but no stock pays for them.</param>
    Spent SpentBy(BattleSupply supply, SideGoods had, float[] bought)
    {
        int goods = Data.Game.Goods.Count;
        float[] started = ByGood(had.Started), arrived = ByGood(had.Arrived), produced = ByGood(had.Produced), left = ByGood(had.Left);
        for (int g = 0; g < goods; g++) arrived[g] = Math.Max(0, arrived[g] - bought[g]);
        var taken = new Dictionary<int, float[]>();
        float[] from = new float[goods], back = new float[goods], made = new float[goods];
        foreach (var r in supply.Reserved)
        {
            int g = r.Good;
            // Of what arrived, the floor's part is nobody's.
            float all = supply.Reserved.Where(o => o.Good == g).Sum(o => o.Arrives);
            float paid = supply.Rate[g] > 0 ? Math.Min(all, arrived[g] * (supply.Rate[g] - supply.RateFree[g]) / supply.Rate[g]) : 0;
            float amount = r.Starts + (all > 0 ? paid * r.Arrives / all : 0);
            if (!taken.ContainsKey(r.Place)) taken[r.Place] = new float[goods];
            taken[r.Place][g] += amount;
            from[g] += amount;
        }
        for (int g = 0; g < goods; g++)
        {
            // What its vehicles came loaded with beyond the supply is theirs, and goes home with them.
            float rest = Math.Max(0, left[g] - Math.Max(0, started[g] - supply.Start[g]));
            made[g] = Math.Min(produced[g], rest);
            back[g] = Math.Min(from[g], rest - made[g]);
            made[g] += Math.Min(bought[g], rest - made[g] - back[g]);
        }
        return new Spent(supply.Nation, taken, from, back, made);
    }

    /// <summary>
    /// Takes what a side used from the stocks it came from, or all it had from them if it was beaten. Its side of the result
    /// says how much, and <see cref="Apply"/> takes that from one stock, so that one is set right for it here.
    /// </summary>
    /// <returns>What the stock of the result's side pays.</returns>
    float[] Pay(Spent spent, SideResult side, float[] own, bool beaten)
    {
        int goods = Data.Game.Goods.Count;
        var total = new float[goods];
        var here = new float[goods];
        foreach (var (place, taken) in spent.Taken)
        {
            var stock = StockAt(spent.Nation, place);
            for (int g = 0; g < goods; g++)
            {
                if (spent.From[g] <= 0) continue;
                float paid = Math.Min(stock[g], beaten ? taken[g] : taken[g] * (1 - spent.Back[g] / spent.From[g]));
                total[g] += paid;
                if (stock == own) here[g] += paid;
                else stock[g] -= paid;
            }
        }
        for (int g = 0; g < goods; g++) own[g] += total[g] - here[g];
        side.GoodsUsed = total;
        return total;
    }
}
