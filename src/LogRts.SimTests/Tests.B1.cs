using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.SimTests;

// Phase 5, B1: both sides pay for what they used in a battle, and what is left goes back.
public static partial class Tests
{
    static float CaptureShare => Campaign.Rules.Operations.Capture.Stock;

    /// <summary>At a battle like <see cref="AtBattle"/>, with so much everywhere and such good links that nothing is for free.</summary>
    /// <param name="grid">All on the rail grid, with one stock for each side; otherwise every region has its own.</param>
    static CampaignSim Plenty(OperationKind kind = OperationKind.Offensive, float amount = 1000, bool grid = false)
    {
        var sim = AtBattle(kind);
        foreach (var region in sim.State.Regions) (region.Road, region.Rail, region.TransportDamage) = (3, 3, 0);
        // With no rail over the map's edge, that in the theater leads nowhere and brings goods only to a battle.
        if (!grid) foreach (var region in Campaign.Theater.Regions.Where(r => r.Entry >= 0)) sim.State.Regions[region.Index].Rail = 0;
        sim.Settle();
        foreach (var nation in sim.State.Nations) Array.Fill(nation.Goods, grid ? 10 * amount : amount);
        foreach (var region in sim.State.Regions) Array.Fill(region.Stock, region.Grid >= 0 ? 0 : amount);
        return sim;
    }

    /// <summary>A side's goods in a battle that lasted so long: it has this share left of what it started with and what arrived.</summary>
    static SideGoods Had(BattleSupply supply, float minutes, float kept)
    {
        Dictionary<string, float> ById(Func<int, float> amount) => Enumerable.Range(0, Data.Goods.Count).ToDictionary(g => Data.Goods[g].Id, amount);
        return new SideGoods
        {
            Started = ById(g => supply.Start[g]), Arrived = ById(g => supply.Rate[g] * minutes),
            Left = ById(g => (supply.Start[g] + supply.Rate[g] * minutes) * kept),
        };
    }

    /// <summary>What a side got and doesn't have any more.</summary>
    static float[] UsedBy(SideGoods had) => Data.Goods.Select(g => had.Started.GetValueOrDefault(g.Id) + had.Arrived.GetValueOrDefault(g.Id)
        + had.Produced.GetValueOrDefault(g.Id) - had.Left.GetValueOrDefault(g.Id)).ToArray();

    static float[] AllGoods(CampaignSim sim) => Data.Goods.Select((_, g) => sim.State.Regions.Sum(r => r.Stock[g]) + sim.State.Nations.Sum(n => n.Goods[g])).ToArray();

    /// <summary>Settles a battle's goods and applies what else it does to the stocks, without the rest of the turn around it.</summary>
    static OperationResult Settle(CampaignSim sim, bool won, SideGoods attacker, SideGoods defender) =>
        Settle(sim, won, new BattleResult { Goods = sim.PlayerAttacks ? attacker : defender, EnemyGoods = sim.PlayerAttacks ? defender : attacker });

    static OperationResult Settle(CampaignSim sim, bool won, BattleResult battle)
    {
        var op = sim.BattleOperation!;
        var goods = Data.Goods.Count;
        SideResult Side(int nation) => new()
        {
            Nation = nation, UnitsLost = new int[Data.Units.Count], Wounds = new float[Data.Units.Count], GoodsUsed = new float[goods],
        };
        bool captured = won && op.Kind != OperationKind.Raid;
        var result = new OperationResult
        {
            Kind = op.Kind, From = op.Region, Target = op.Target, Outcome = won ? FightOutcome.Win : FightOutcome.Loss, Captured = captured,
            Attacker = Side(sim.State.Battle!.Nation),
            Defenders = sim.State.Forces.Where(f => f.Region == op.Target).Select(f => f.Nation).Distinct().Select(Side).ToList(),
            StockLost = captured ? 1 - CaptureShare : 0, Damage = new float[Data.Buildings.Count], VehiclesCaptured = new int[Data.Units.Count],
        };
        sim.State.Battle = null;
        sim.SettleGoods(result, op, battle);
        sim.Apply(result);
        return result;
    }

    static void SameGoods(float[] got, float[] expected, string what)
    {
        for (int g = 0; g < Data.Goods.Count; g++) Near(got[g], expected[g], 0.5f, $"{what}: {Data.Goods[g].Id}");
    }

    public static void TheDefenderPaysForWhatItUsed()
    {
        var sim = Plenty();
        var (ours, theirs) = (sim.SupplyOfBattle(true), sim.SupplyOfBattle(false));
        Check(theirs.RateFree.Sum() + theirs.StartFree.Sum() == 0 && theirs.Reserved.Any(r => r.Place != sim.BattleOperation!.Target), "the case has free goods, or one stock only");
        var (attacker, defender) = (Had(ours, 20, 1), Had(theirs, 20, 0.25f));
        var before = AllGoods(sim);
        var result = Settle(sim, false, attacker, defender);
        var used = UsedBy(defender);
        Check(used[Good("steel")] > 0, "nothing was used");
        // The attacker had all it got left when it was beaten: it is gone from its stocks, and the winner has his share of it.
        var lost = Data.Goods.Select(g => attacker.Left[g.Id] * (1 - CaptureShare)).ToArray();
        SameGoods(before.Select((v, g) => v - AllGoods(sim)[g]).ToArray(), used.Select((v, g) => v + lost[g]).ToArray(), "what is gone");
        SameGoods(result.Defenders.Single().GoodsUsed, used, "what the defender is told it used");
    }

    public static void LeftoversGoBackToTheStock()
    {
        // Nothing used: a raid that comes home leaves every stock as it was, also with vehicles that brought loads of their own.
        var sim = Plenty(OperationKind.Raid);
        var (attacker, defender) = (Had(sim.SupplyOfBattle(true), 20, 1), Had(sim.SupplyOfBattle(false), 20, 1));
        attacker.Started["ammunition"] += 100;
        attacker.Left["ammunition"] += 100;
        var before = sim.State.Regions.Select(r => (float[])r.Stock.Clone()).ToList();
        Settle(sim, true, attacker, defender);
        for (int r = 0; r < before.Count; r++) SameGoods(sim.State.Regions[r].Stock, before[r], Campaign.Theater.Regions[r].Def.Id);

        // What is made in the battle stays with whoever holds the region, as far as there is room.
        foreach (float there in new[] { 1000f, Campaign.Rules.Storage.Region - 50 })
        {
            sim = Plenty();
            int target = sim.BattleOperation!.Target, oil = Good("crude_oil");
            defender = Had(sim.SupplyOfBattle(false), 20, 0);
            (defender.Produced["crude_oil"], defender.Left["crude_oil"]) = (200, 200);
            sim.State.Regions[target].Stock[oil] = there;
            Settle(sim, false, new SideGoods(), defender);
            Near(sim.State.Regions[target].Stock[oil], Math.Min(Campaign.Rules.Storage.Region, there + 200), 0.5f, "the oil dug up");
        }
    }

    public static void NothingIsPaidTwice()
    {
        // The goods an attack brings are part of what it starts with: paid once, from the region it starts from, and told as used.
        var sim = Plenty();
        var op = sim.BattleOperation!;
        op.Goods = new float[Data.Goods.Count];
        op.Goods[Good("fuel")] = 300;
        var (ours, theirs) = (sim.SupplyOfBattle(true), sim.SupplyOfBattle(false));
        var (attacker, defender) = (Had(ours, 30, 0.5f), Had(theirs, 30, 0.5f));
        var used = UsedBy(attacker);
        Check(ours.Start[Good("fuel")] >= 300, "the fuel brought isn't among what it starts with");
        // As the campaign does it, with the rest of the turn after it.
        sim.EndBattle(new BattleResult { Outcome = "victory", Goods = attacker, EnemyGoods = defender });
        var told = sim.State.Results.Single(r => r.Played);
        SameGoods(told.Attacker.GoodsUsed, used, "the attacker's account");
        SameGoods(told.Defenders.Single(d => d.Nation == theirs.Nation).GoodsUsed, Data.Goods.Select((g, i) => theirs.Start[i] + theirs.Rate[i] * 30).ToArray(), "a beaten defender's account");

        // With nothing in any stock, all of it is the floor's: nobody pays, nothing goes below zero, and nothing left over turns into goods.
        sim = Plenty(amount: 0);
        (attacker, defender) = (Had(sim.SupplyOfBattle(true), 30, 0.5f), Had(sim.SupplyOfBattle(false), 30, 0.5f));
        Check(attacker.Left["steel"] > 0, "nothing was supplied");
        foreach (bool won in new[] { false, true })
        {
            var war = won ? Plenty(amount: 0) : sim;
            Settle(war, won, attacker, defender);
            SameGoods(AllGoods(war), new float[Data.Goods.Count], "goods out of nothing");
            Check(war.State.Regions.All(r => r.Stock.All(v => v >= 0)) && war.State.Nations.All(n => n.Goods.All(v => v >= 0)), "a stock is below zero");
        }
    }

    public static void TheWinnerTakesPartOfWhatIsLeft()
    {
        // A region that is taken: the winner has his share of all that lies there, the defender's goods from elsewhere too.
        var sim = Plenty();
        int target = sim.BattleOperation!.Target;
        var (attacker, defender) = (Had(sim.SupplyOfBattle(true), 20, 0), Had(sim.SupplyOfBattle(false), 20, 0.5f));
        // What the attacker made there is all his.
        (attacker.Produced["steel"], attacker.Left["steel"]) = (100, 100);
        var theirs = sim.SupplyOfBattle(false);
        var fromThere = Data.Goods.Select((_, g) => theirs.Reserved.Where(r => r.Good == g && r.Place == target)
            .Sum(r => r.Starts + r.Arrives * (theirs.Rate[g] * 20) / (theirs.Rate[g] * sim.BattleSetup().Goal!.Minutes))).ToArray();
        Settle(sim, true, attacker, defender);
        var expected = Data.Goods.Select((g, i) => (1000 - fromThere[i] + defender.Left[g.Id]) * CaptureShare + (g.Id == "steel" ? 100 : 0)).ToArray();
        SameGoods(sim.State.Regions[target].Stock, expected, "what the winner finds");
    }
}
