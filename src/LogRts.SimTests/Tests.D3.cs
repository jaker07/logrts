using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.SimTests;

// Phase 5, D3: goods bought for a battle.
public static partial class Tests
{
    static float[] Goods(float steel, float parts)
    {
        var amounts = new float[Data.Goods.Count];
        (amounts[Good("steel")], amounts[Good("parts")]) = (steel, parts);
        return amounts;
    }

    /// <summary>What arrived of the bought goods, as a battle tells it.</summary>
    static ArrivedResult Bought(int owner, string good, float amount) => new() { EntryPoint = "x", Owner = owner, Good = good, Source = CampaignSim.BoughtSource, Amount = amount };

    public static void BoughtSuppliesArriveInTheBattle()
    {
        var sim = AtBattle();
        sim.State.Nations[West].Money = 100000;
        float before = sim.State.Nations[West].Money, usual = sim.BattleSetup().StrategicSupply.Count;
        sim.BuyForBattle(Goods(900, 450));
        Near(before - sim.State.Nations[West].Money, sim.BoughtCost(Goods(900, 450)), 0.5f, "the money set aside");
        var setup = sim.BattleSetup();
        var lines = setup.StrategicSupply.Where(s => s.Source == CampaignSim.BoughtSource).ToList();
        Check(setup.StrategicSupply.Count == usual + 2 && lines.Count == 2, "the bought goods aren't lines of their own beside the supply");

        // Through a minute of the battle, and to the end of what was ordered with a short time limit.
        setup.Commanders.Clear();
        var battle = BattleSim.New(Data, setup);
        Run(battle, 60);
        float Came(BattleSim b, string good) => b.Result().Arrivals.Where(a => a.Source == CampaignSim.BoughtSource && a.Owner == Owners.Player && a.Good == good).Sum(a => a.Amount);
        Near(Came(battle, "steel"), 10, 0.2f, "steel in the first of 90 minutes");
        Near(Came(battle, "parts"), 5, 0.2f, "parts in the first of 90 minutes");
        foreach (var line in lines) line.PerMinute = 900;
        battle = BattleSim.New(Data, setup);
        Run(battle, 70);
        Check(Came(battle, "steel") <= 900.01f && Came(battle, "parts") <= 450.01f, "more arrived than was ordered");

        // The order survives a save, and goes along with an attack that was planned with it.
        var loaded = CampaignSave.Read(CampaignSave.Write(sim), Campaign);
        Check(loaded.BoughtForBattle.SequenceEqual(sim.BoughtForBattle) && sim.BoughtForBattle.Sum() == 1350, "the order is lost in the save");
    }

    public static void OnlyWhatArrivedIsPaid()
    {
        foreach (bool ours in new[] { true, false })
        {
            var sim = ours ? AtBattle() : Raided();
            var nation = sim.State.Nations[West];
            nation.Money = 100000;
            sim.BuyForBattle(Goods(200, 100));
            sim.BuyForBattle(Goods(300, 150)); // the second order takes the place of the first
            float steel = sim.BoughtPrice(Good("steel")), parts = sim.BoughtPrice(Good("parts"));
            Near(steel, sim.PriceOf(Good("steel")) * 1.5f, 0.001f, "the price");
            Near(100000 - nation.Money, 300 * steel + 150 * parts, 0.5f, "the money set aside");
            var saved = CampaignSave.Write(sim);

            // Left to the computer: nothing is paid.
            var auto = CampaignSave.Read(saved, Campaign);
            auto.PlayBattles = true;
            auto.EndBattle(null);
            Near(auto.State.Nations[West].Money, 100000, 0.5f, "money after a battle that was worked out");

            var played = CampaignSave.Read(saved, Campaign);
            played.PlayBattles = true;
            // Over early, with a third of the steel there. The enemy's goods of the same kind aren't the player's to pay.
            var result = new BattleResult { Outcome = "victory", Seconds = 600, Arrivals = { Bought(Owners.Player, "steel", 100), Bought(Owners.Enemy, "steel", 70) } };
            result.Goods.Arrived["steel"] = 100;
            played.EndBattle(result);
            Near(played.State.Nations[West].Money, 100000 - 100 * steel, 0.5f, "money after the battle");
            Check(played.State.Reports.Any(r => r.Kind == ReportKind.SuppliesPaid && r.Nation == West && Math.Abs(r.Amount - 100 * steel) < 0.5f), "the report doesn't say what was paid");
        }

        // No stock pays for them as well, and what is left of them stays with whoever holds the region.
        var war = Plenty();
        var (attacker, defender) = (Had(war.SupplyOfBattle(true), 20, 0), Had(war.SupplyOfBattle(false), 20, 0));
        var usual = UsedBy(attacker);
        attacker.Arrived["steel"] += 500;
        var told = SettleBattle(war, attacker, defender, 500);
        SameGoods(told.Attacker.GoodsUsed, usual, "the stocks' part");
        war = Plenty();
        // All that came from the stocks is still there, and 200 of the bought steel.
        attacker.Left["steel"] = usual[Good("steel")] + 200;
        var without = Plenty();
        SettleBattle(war, attacker, defender, 500);
        attacker.Arrived["steel"] -= 500;
        attacker.Left["steel"] = usual[Good("steel")];
        SettleBattle(without, attacker, defender, 0);
        int target = Campaign.Theater.Region("ashfields");
        Near(war.State.Regions[target].Stock[Good("steel")] - without.State.Regions[target].Stock[Good("steel")], 200, 0.5f, "what is left of the bought steel");
    }

    /// <summary>A won attack of the west's with so much bought steel among what arrived.</summary>
    static OperationResult SettleBattle(CampaignSim sim, SideGoods attacker, SideGoods defender, float bought)
    {
        var result = new BattleResult { Goods = attacker, EnemyGoods = defender };
        if (bought > 0) result.Arrivals.Add(Bought(Owners.Player, "steel", bought));
        return Settle(sim, true, result);
    }

    public static void TheLimitHolds()
    {
        var sim = NewCampaign();
        int from = Campaign.Theater.Region("merrow"), target = Campaign.Theater.Region("ashfields");
        var most = sim.View(West).BoughtLimit(OperationKind.Offensive);
        Check(most[Good("steel")] == 1350 && most[Good("parts")] == 1125 && most.Count(m => m > 0) == 2, $"{most[Good("steel")]} steel and {most[Good("parts")]} parts at most");
        Check(sim.View(West).BoughtLimit(OperationKind.Raid)[Good("steel")] == 450, "a raid's limit isn't by its time");
        PlanOperation Plan(float[] supplies) => new() { Kind = OperationKind.Offensive, From = from, Target = target, Forces = sim.View(West).ForcesIn(from).Select(f => f.Id).ToArray(), Supplies = supplies };
        Check(sim.Give(West, Plan(Goods(1400, 0))) != null && sim.Give(West, Plan(Goods(-1, 0))) != null && sim.Give(West, Plan(Goods(float.NaN, 0))) != null, "an order past the limit is taken");
        sim.PlayBattles = true;
        Check(sim.Give(West, Plan(most)) == null, "the most there can be is refused");
        sim.EndTurn();
        Check(sim.State.Battle != null && sim.BoughtForBattle.SequenceEqual(most), "what was ordered with the attack isn't bought for its battle");

        // No more than there is money for, and never more than the limit.
        sim.BuyForBattle(new float[Data.Goods.Count]);
        sim.State.Nations[West].Money = 1000;
        sim.BuyForBattle(Goods(9999, 9999));
        var got = sim.BoughtForBattle;
        Check(got.Sum() > 0 && sim.BoughtCost(got) <= 1000 && sim.State.Nations[West].Money >= 0, $"{sim.BoughtCost(got)} of goods for 1000 money");
        sim.BuyForBattle(new float[Data.Goods.Count]);
        Near(sim.State.Nations[West].Money, 1000, 0.5f, "money after calling it off");
    }

    public static void TheAiBuysOnlyWhatItCanAfford()
    {
        // The same war with little and with much money: never more than there is to spare, and with much it does buy.
        foreach (float money in new[] { 1100f, 60000f })
        {
            int bought = 0;
            for (ulong seed = 1; seed <= 2; seed++)
            {
                var sim = CampaignSim.New(Campaign, seed, "west", "normal");
                foreach (var nation in sim.State.Nations.Where((_, n) => Campaign.Nations[n].Def.Major)) nation.Level = "normal";
                for (int turn = 0; turn < 8; turn++)
                {
                    foreach (var nation in sim.State.Nations) nation.Money = money;
                    sim.GiveAiOrders();
                    foreach (var plan in sim.State.Orders.Where(o => o.Order is PlanOperation { Supplies: not null }).ToList())
                    {
                        var supplies = ((PlanOperation)plan.Order).Supplies!;
                        // What it sells this turn is there before the battle, and the turn's crews are paid first.
                        var outlook = sim.View(plan.Nation).MoneyOutlook();
                        float has = outlook.Money + outlook.Trade - outlook.Recurring - Campaign.Ai.Economy.Reserve;
                        Check(sim.BoughtCost(supplies) <= has && outlook.ShortIn != 1, $"{sim.BoughtCost(supplies)} for a battle with {has} to spare, short in {outlook.ShortIn}");
                        bought++;
                    }
                    sim.State.Orders.Clear();
                    sim.EndTurn();
                }
            }
            Check(money < 2000 || bought > 0, $"bought for {bought} battles with {money} money");
        }
    }
}
