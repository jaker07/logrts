using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.SimTests;

// Phase 5, A3: a battle is supplied by the campaign's links and out of its stocks.
public static partial class Tests
{
    static BattleRules BattleFigures => Campaign.Rules.Operations.Battle;
    static float Usual(string good) => BattleFigures.Supply[good];
    static float Floor(float usual) => MathF.Ceiling(usual * BattleFigures.LeastSupply - 0.001f);

    /// <summary>At the player's attack from Merrow Plain on Ashfields, with so much of everything in Merrow Plain and nothing anywhere else.</summary>
    /// <param name="change">What is changed in the regions first; it decides whether Merrow Plain is on the rail grid.</param>
    static CampaignSim Stocked(float amount, Action<CampaignSim>? change = null)
    {
        var sim = AtBattle();
        change?.Invoke(sim);
        sim.Settle();
        foreach (var nation in sim.State.Nations) Array.Clear(nation.Goods);
        foreach (var region in sim.State.Regions) Array.Clear(region.Stock);
        Array.Fill(sim.StockAt(West, At("merrow")), amount);
        return sim;
    }

    public static void BetterRoadsBringMoreSupply()
    {
        float before = 0, paidBefore = -1;
        foreach (int level in new[] { 0, 1, 2, 3 })
        {
            var sim = Stocked(5000, s => { foreach (string region in new[] { "merrow", "ashfields" }) (s.State.Regions[At(region)].Road, s.State.Regions[At(region)].Rail) = (level, 0); });
            var supply = sim.SupplyOfBattle(attacker: true);
            float all = supply.Rate.Sum(), paid = all - supply.RateFree.Sum();
            Check(paid > paidBefore + 5 || level == 0 && paid == 0, $"road level {level} brings {paid} a minute from the stocks, one less {paidBefore}");
            // The poorest road carries less than the floor.
            Check(level < 2 || all > before + 5, $"road level {level} brings {all} a minute, one less {before}");
            // A turn is so many minutes of battle: what arrives fits on the road, but for the floor.
            float road = Campaign.Rules.Links.Road[level] / Campaign.Rules.TurnMinutes;
            Check(level == 0 || all <= road + supply.RateFree.Sum() + 0.1f, $"{all} a minute on a road for {road}");
            (before, paidBefore) = (all, paid);
        }
        // With all the room and goods there could be, the most.
        var rich = Stocked(100000);
        foreach (string region in new[] { "merrow", "ashfields" }) (rich.State.Regions[At(region)].Road, rich.State.Regions[At(region)].Rail) = (3, 3);
        var most = rich.SupplyOfBattle(true);
        Near(most.Rate[Good("steel")], Usual("steel") * BattleFigures.MostSupply, 1.1f, "the most steel");
        Check(most.RateFree.Sum() == 0 && most.StartFree.Sum() == 0, "a rich side gets something for free");
        // What the turn's own supply sent along the defender's links is no longer free for the battle.
        var busy = AtBattle();
        float free = busy.SupplyOfBattle(false).Entries.Sum(e => e.Room);
        busy.State.Flows.Add(new Flow { From = At("corvin"), To = At("ashfields"), Amount = 1000 });
        Near(busy.SupplyOfBattle(false).Entries.Sum(e => e.Room), free - 1000, 1, "the room left");
        // Wrecked roads carry less, but only on their own side: an attacker is fed through the region it starts from.
        var wrecked = Stocked(100000);
        float whole = wrecked.SupplyOfBattle(true).Entries.Sum(e => e.Room);
        (wrecked.State.Regions[At("ashfields")].TransportDamage, wrecked.State.Regions[At("ashfields")].Rail) = (1, 0);
        Near(wrecked.SupplyOfBattle(true).Entries.Sum(e => e.Room), whole, 1, "the attacker's room, with the target's roads wrecked");
        wrecked.State.Regions[At("merrow")].TransportDamage = 0.5f;
        Near(wrecked.SupplyOfBattle(true).Entries.Sum(e => e.Room), whole / 2, 1, "the attacker's room, with its own roads half wrecked");
    }

    public static void ACutOffSideGetsOnlyTheFloor()
    {
        // The defender: nothing in the region, and none of its neighbors its own.
        var sim = AtBattle();
        int target = At("ashfields");
        foreach (int r in Campaign.Theater.Regions[target].Neighbors) sim.State.Regions[r].Controller = West;
        sim.State.Regions[target].Port = 0;
        sim.Settle();
        Array.Clear(sim.State.Regions[target].Stock);
        var cut = sim.SupplyOfBattle(attacker: false);
        foreach (var (good, usual) in BattleFigures.Supply)
        {
            Check(cut.Rate[Good(good)] == Floor(usual) && cut.RateFree[Good(good)] == cut.Rate[Good(good)], $"{cut.Rate[Good(good)]} {good} a minute, the floor is {Floor(usual)}");
            Check(cut.Rate[Good(good)] >= usual / 3 - 0.01f, $"{good} is under a third");
        }
        foreach (var (good, usual) in BattleFigures.Goods) Check(cut.Start[Good(good)] >= Floor(usual) && cut.StartFree[Good(good)] == cut.Start[Good(good)], $"it starts with {cut.Start[Good(good)]} {good}");
        Check(cut.Reserved.Count == 0 && cut.Start.Sum() < sim.SupplyOfBattle(true).Start.Sum(), "something is taken from somewhere");
        // The battle can be fought on it, and its commander finds an entry point to fetch from.
        var battle = BattleSim.New(Data, sim.BattleSetup());
        Check(battle.State.Buildings.Count(b => b.Owner == Owners.Enemy && b.EntryPoint != null) == 1, "it has another number of entry points");
        Run(battle, 2);
        Check(battle.Result().EnemyGoods.Arrived.Count == BattleFigures.Supply.Count, "not all of it arrives");
    }

    public static void SupplyComesOutOfTheStocks()
    {
        var sim = Stocked(100);
        var stocked = sim.StockAt(West, At("merrow"));
        var small = sim.SupplyOfBattle(true);
        Check(small.Start[Good("steel")] == Floor(BattleFigures.Goods["steel"]) && small.StartFree[Good("steel")] == small.Start[Good("steel")] - 100, "the floor fills up what the stock lacks");
        stocked[Good("steel")] = 1000;
        var more = sim.SupplyOfBattle(true);
        Check(more.Start[Good("steel")] == BattleFigures.Goods["steel"] && more.StartFree[Good("steel")] == 0 && more.Rate[Good("steel")] == Floor(Usual("steel")), "steel in the region isn't what the headquarters starts with");

        // Over many campaigns: nothing is promised twice or that isn't there, and what isn't free is all accounted for.
        foreach (int seed in new[] { 1, 2, 3, 4 })
        {
            var war = CampaignBattles.Find(seed, 6);
            if (war == null) continue;
            var before = CampaignSave.Write(war);
            float minutes = war.BattleSetup().Goal!.Minutes;
            foreach (bool attacker in new[] { true, false })
            {
                var supply = war.SupplyOfBattle(attacker);
                foreach (var r in supply.Reserved)
                {
                    float there = war.StockAt(supply.Nation, r.Place)[r.Good];
                    Check(r.Starts >= 0 && r.Arrives >= 0 && r.Starts + r.Arrives <= there + 0.5f, $"seed {seed}: {r.Starts} and {r.Arrives} {Data.Goods[r.Good].Id} of {there}");
                }
                for (int g = 0; g < Data.Goods.Count; g++)
                {
                    var of = supply.Reserved.Where(r => r.Good == g).ToList();
                    Near(of.Sum(r => r.Starts), supply.Start[g] - supply.StartFree[g], 0.1f, $"seed {seed}: the start's {Data.Goods[g].Id}");
                    Near(of.Sum(r => r.Arrives), (supply.Rate[g] - supply.RateFree[g]) * minutes, 0.5f, $"seed {seed}: the arriving {Data.Goods[g].Id}");
                }
            }
            Check(CampaignSave.Write(war).SequenceEqual(before), "asking changed the campaign");
        }
    }

    public static void EachSideHasAnEntryPoint()
    {
        // Every way in there can be, in one region: the ground stays the same, only what comes in there differs. The roads
        // on it go by the region's road level (A4), and by nothing else.
        MapState? first = null;
        var roads = new Dictionary<int, byte[]>();
        foreach (var (road, rail, port, player) in new[] { (2, 2, 0, "road rail"), (1, 0, 0, "road"), (0, 2, 0, "rail"), (0, 0, 0, "road"), (1, 0, 3, "road port"), (0, 0, 3, "port") })
        {
            var sim = Stocked(5000);
            var op = sim.BattleOperation!;
            // From one end of a coast to the other.
            (op.Region, op.Target) = (At("tarn"), At("mallow"));
            foreach (var f in sim.State.Forces) if (f.Region == At("merrow")) f.Region = op.Region;
            Array.Fill(sim.State.Regions[op.Region].Stock, 5000);
            foreach (int r in new[] { op.Region, op.Target }) (sim.State.Regions[r].Road, sim.State.Regions[r].Rail, sim.State.Regions[r].Port) = (road, rail, port);
            if (port > 0) Check(Campaign.Theater.Regions[op.Region].SharesSea(Campaign.Theater.Regions[op.Target]), "the two share no sea");
            var setup = sim.BattleSetup();
            var battle = BattleSim.New(Data, setup);
            string Kinds(int owner) => string.Join(" ", battle.Map.EntryPoints.Where(e => e.Owner == owner).Select(e => e.Kind));
            Check(Kinds(Owners.Player) == player, $"road {road}, rail {rail}, port {port}: entries by {Kinds(Owners.Player)}");
            Check(Kinds(Owners.Enemy) != "", "the enemy has none");
            foreach (var e in battle.Map.EntryPoints)
                Check(setup.StrategicSupply.Any(l => l.EntryPoint == e.Id) && battle.State.Buildings.Count(b => b.EntryPoint == e.Id && b.Owner == e.Owner) == 1, $"nothing comes in at {e.Id}");
            // As it is before anything stands on it: buildings level the ground under them, those of the entry points too.
            var bare = BattleSim.MapSource(setup.Region, Data);
            first ??= bare;
            Check(bare.Heights.SequenceEqual(first.Heights) && bare.GroundCells.SequenceEqual(first.GroundCells) && bare.DepositGood.SequenceEqual(first.DepositGood), "another railway moved the ground");
            if (!roads.TryAdd(road, bare.RoadCells)) Check(bare.RoadCells.SequenceEqual(roads[road]), "a railway or port changed the roads");
            if (port == 0 || road == 0) continue;
            var copy = SaveGame.Read(SaveGame.Write(battle), Data);
            Check(copy.Map.EntryPoints.Select(e => e.Id).SequenceEqual(battle.Map.EntryPoints.Select(e => e.Id)), "a loaded battle has others");
        }
        Check(roads.Count == 3, "not every road level was tried");
    }

    public static void HardCountsItsBonusOnce()
    {
        var sim = AtBattle();
        var normal = sim.BattleSetup();
        sim.State.Difficulty = "hard";
        var hard = sim.BattleSetup();
        Check(hard.Commanders.Single().Difficulty == "hard" && Data.AiRules.Difficulties["hard"].GoodsBonus > 0 && Campaign.Ai.Levels["hard"].Goods > 0, "there is no bonus to count");
        float[] StockOf(BattleSetup setup) => BattleSim.New(Data, setup).State.Buildings.First(b => b.Owner == Owners.Enemy && Data.Buildings[b.Type].Id == "headquarters").Stock;
        Check(StockOf(hard).SequenceEqual(StockOf(normal)), "Hard starts the battle with more");
        string Lines(BattleSetup setup) => string.Join(" ", BattleSim.New(Data, setup).State.Setup.StrategicSupply.Select(l => $"{l.EntryPoint} {l.Good} {l.PerMinute}"));
        Check(Lines(hard) == Lines(normal), "Hard is sent more");
        // Ground and fortification no longer give goods.
        sim.State.Regions[At("ashfields")].Fortification = 3;
        Check(StockOf(sim.BattleSetup()).SequenceEqual(StockOf(normal)), "fortification still gives goods");
    }

    public static void TheBattleBringsWhatTheForecastCounted()
    {
        // Before the turn ends, and at the battle it leads to: the same share of what the attack takes.
        foreach (float there in new[] { 0f, 150, 400, 9000 })
        {
            var sim = NewCampaign();
            sim.PlayBattles = true;
            int from = At("merrow");
            foreach (string good in new[] { "fuel", "ammunition", "strike_drones" })
            {
                foreach (var region in sim.State.Regions) region.Stock[Good(good)] = 0;
                Give(sim, CampaignSim.Home, (good, there));
            }
            var forces = sim.View(West).ForcesIn(from).ToList();
            Check(sim.Give(West, new PlanOperation { Kind = OperationKind.Offensive, From = from, Target = At("ashfields"), Forces = forces.Select(f => f.Id).ToArray() }) == null, "refused");
            sim.EndTurn();
            var op = sim.BattleOperation!;
            var needs = sim.OperationNeeds(West, sim.Committed(op.Kind, forces, 0));
            float fuel = Math.Min(op.Goods[Good("fuel")], sim.StockAt(West, from)[Good("fuel")]);
            var supply = sim.SupplyOfBattle(true);
            Check(supply.Start[Good("fuel")] >= MathF.Floor(fuel) && supply.Reserved.Where(r => r.Good == Good("fuel")).Sum(r => r.Starts) >= MathF.Floor(fuel), $"{fuel} fuel was brought and {supply.Start[Good("fuel")]} is there");
            Check(fuel <= needs[Good("fuel")] + 0.5f, "more was brought than it takes");
        }
        // Of the enemy a nation knows the map, not his stocks or what he has built.
        var battle = AtBattle();
        string Known() { var s = battle.View(West).EnemySupply(); return string.Join(" ", s.Rate) + string.Join(" ", s.Entries); }
        string known = Known();
        foreach (string region in new[] { "ashfields", "corvin", "mallow" })
        {
            Array.Fill(battle.StockAt(East, At(region)), 4000);
            (battle.State.Regions[At(region)].Road, battle.State.Regions[At(region)].TransportDamage) = (3, 0.4f);
        }
        battle.State.Nations[East].Techs.Add(Tech("composite_armor"));
        Check(Known() == known, "the enemy's stocks and roads show");
        Check(!battle.View(West).KnownTechs(East).Contains(Tech("composite_armor")) && battle.View(West).KnownTechs(East).Contains(Tech("swarm_drones")), "what he has researched shows, or his traits don't");
        battle.State.Nations[West].Techs.AddRange(new[] { Tech("composite_armor"), Tech("port_handling") });
        Check(battle.View(West).BattleTechs().Contains(Tech("composite_armor")) && !battle.View(West).BattleTechs().Contains(Tech("port_handling")), "the wrong technologies count");
    }
}
