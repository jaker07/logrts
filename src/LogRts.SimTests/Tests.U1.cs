using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.SimTests;

// STRATEGY_UI.md, U1: the answer to an attack, help that comes late, and the news of the turn.
public static partial class Tests
{
    static HelpRules HelpFigures => Campaign.Rules.Operations.Help;
    static int Tank => Unit("main_battle_tank");
    static int[] Tanks(int count) => Enumerable.Range(0, Data.Units.Count).Select(u => u == Tank ? count : 0).ToArray();

    /// <summary>East's attack from Ashfields on Merrow Plain, at the point where the turn stops for it.</summary>
    /// <param name="before">What is changed before the turn ends.</param>
    static CampaignSim Attacked(OperationKind kind = OperationKind.Offensive, Action<CampaignSim>? before = null, bool play = true)
    {
        var sim = NewCampaign();
        sim.PlayBattles = play;
        before?.Invoke(sim);
        int from = At("ashfields");
        Check(sim.Give(East, new PlanOperation { Kind = kind, From = from, Target = At("merrow"), Forces = sim.View(East).ForcesIn(from).Select(f => f.Id).ToArray() }) == null, "the attack was refused");
        sim.EndTurn();
        return sim;
    }

    static void Empty(CampaignSim sim, string region) => sim.State.Forces.RemoveAll(f => f.Region == At(region));

    static Force Post(CampaignSim sim, int nation, int region, int tanks, float health = 1)
    {
        var force = new Force { Id = ++sim.State.LastId, Nation = nation, Region = region, Units = Tanks(tanks) };
        force.SetHealth(Tank, health);
        sim.State.Forces.Add(force);
        return force;
    }

    /// <summary>A region of the west's next to Merrow Plain that nobody attacks.</summary>
    static int NextDoor => Campaign.Theater.Regions[At("merrow")].Neighbors.First(r => Campaign.Theater.Regions[r].Owner == West);

    /// <summary>The same region, taken off the rail grid so that no parts are there to mend vehicles with.</summary>
    static string NoWorkshop => Campaign.Theater.Regions[NextDoor].Def.Id;

    static int[] AllOf(CampaignSim sim, int nation) => sim.State.Nations[nation].Pool.Select((n, u) => n + sim.State.Forces.Where(f => f.Nation == nation).Sum(f => f.Units[u])).ToArray();

    /// <summary>A battle's result in which each side has so many of the tanks it had left, and help has come or not.</summary>
    static BattleResult Fought(CampaignSim sim, bool held, int tanks, bool arrived, float health = 1)
    {
        var result = new BattleResult { Outcome = held ? "victory" : "defeat", Seconds = 1800 };
        for (int i = 0; i < tanks; i++) result.Survivors.Add(new SurvivorResult { Unit = Data.Units[Tank].Id, Health = health });
        foreach (var spec in sim.BattleSetup().Forces.Where(f => f.Minutes > 0)) result.Late.Add(new LateResult { Owner = spec.Owner, Unit = spec.Unit, Count = spec.Count, Arrived = arrived });
        return result;
    }

    // ---- In the battle ----

    public static void HelpReachesTheBattleLate()
    {
        var war = Attacked(before: sim => { ByRoad(sim, NoWorkshop); Give(sim, NextDoor, ("ammunition", 500)); sim.State.Forces.RemoveAll(f => f.Nation == West); Post(sim, West, NextDoor, 6, 0.5f); sim.State.Nations[West].Pool = Tanks(4); });
        var force = war.State.Forces.Single(f => f.Region == NextDoor && f.Units[Tank] == 6);
        force.Fuel = 0.5f;
        Check(war.Answer(new[] { force.Id }, Tanks(4)) == null, "the help was refused");
        var setup = war.BattleSetup();
        Check(setup.Forces.Where(f => f.Minutes > 0).Sum(f => f.Count) == 10 && setup.Forces.Where(f => f.Minutes > 0).All(f => f.Owner == Owners.Player && f.Minutes == HelpFigures.Minutes), "it isn't in the setup");
        setup.Commanders.Clear();
        foreach (var f in setup.Forces.Where(f => f.Minutes > 0)) f.Minutes = 0.2f;
        var battle = BattleSim.New(Data, setup);
        int Tanks4(BattleSim sim) => sim.State.Units.Take(sim.State.UnitCount).Count(u => u.Owner == Owners.Player && u.Type == Tank);
        Check(Tanks4(battle) == 0 && battle.HelpComing(Owners.Player) is { Count: 10, SecondsLeft: > 11 and <= 12 } && battle.HelpComing(Owners.Enemy) == null, "help isn't announced");
        Run(battle, 11);
        // With nothing to fight with, a side whose headquarters stands goes on.
        Check(battle.State.Outcome == BattleOutcome.None && Tanks4(battle) == 0, $"{battle.State.Outcome} before help came");
        battle = SaveGame.Read(SaveGame.Write(battle), Data);
        Check(battle.HelpComing(Owners.Player) is { Count: 10, SecondsLeft: < 1.1f }, "a loaded battle has forgotten it");
        bool told = false;
        for (int i = 0; i < 15; i++)
        {
            battle.Tick();
            told |= battle.Events.Any(e => e.Kind == BattleEventKind.HelpArrived && e.Type == 10);
        }
        Check(told && Tanks4(battle) == 10 && battle.HelpComing(Owners.Player) == null, $"{Tanks4(battle)} came, told {told}");
        var came = battle.State.Units.Take(battle.State.UnitCount).Where(u => u.Owner == Owners.Player && u.Type == Tank).ToList();
        Check(came.Count(u => u.Health < 0.6f) == 6 && came.Count(u => u.Health > 0.99f) == 4, "their damage was forgotten");
        float full = came.Max(u => u.Fuel);
        Check(came.Count(u => u.Fuel < full * 0.6f) == 6 && came.All(u => u.Ammo > 0), "their fuel was forgotten");
        var gates = battle.State.Buildings.Where(b => b.Owner == Owners.Player && b.EntryPoint != null).ToList();
        Check(came.All(u => gates.Min(g => System.Numerics.Vector2.Distance(g.Center, u.Pos)) < 200), "they didn't come in where supplies do");
        battle = SaveGame.Read(SaveGame.Write(battle), Data);
        Run(battle, 2);
        Check(Tanks4(battle) == 10 && battle.Result().Late.All(l => l.Arrived), "a loaded battle brings them again");
    }

    public static void TheCommanderTakesHelpOver()
    {
        var war = AtBattle();
        var setup = war.BattleSetup();
        var before = BattleSim.New(Data, setup).State.UnitCount;
        setup.Forces.Add(new ForceSpec { Owner = Owners.Enemy, Unit = Data.Units[Tank].Id, Count = 5, Minutes = 1 });
        var battle = BattleSim.New(Data, setup);
        Check(battle.State.UnitCount == before, "it is there from the start");
        var had = battle.State.Units.Take(before).Select(u => u.Id).ToHashSet();
        Run(battle, 59);
        had.UnionWith(battle.State.Units.Take(battle.State.UnitCount).Select(u => u.Id));
        Run(battle, 45);
        var late = battle.State.Units.Take(battle.State.UnitCount).Where(u => u.Owner == Owners.Enemy && u.Type == Tank && !had.Contains(u.Id)).ToList();
        Check(late.Count == 5 && late.All(u => u.Company > 0), $"{late.Count(u => u.Company > 0)} of {late.Count} are in a group");
    }

    // ---- The turn stops ----

    public static void TheTurnStopsForEveryAttackOnThePlayersLand()
    {
        foreach (var kind in new[] { OperationKind.Offensive, OperationKind.Raid })
        {
            var sim = Attacked(kind, s => Empty(s, "merrow"));
            Check(sim.State.Battle != null && !sim.PlayerAttacks && sim.State.Turn == 0, $"{kind}: the empty region fell without a word");
            var answers = sim.Answers()!;
            Check(answers.Region == At("merrow") && answers.From == At("ashfields") && answers.Kind == kind && answers.Refuge < 0 && answers.FallBackRefusal == null, $"{kind}: {answers}");
            // It can be fought with what the headquarters is lent, and saved.
            var (raiders, met) = sim.BattleForces();
            Check(raiders.Sum() > 0 && met.Sum() == 0, "somebody is there");
            var battle = BattleSim.New(Data, sim.BattleSetup());
            Check(sim.View(West).OwnSupply().Nation == West && sim.View(West).EnemySupply().Nation == East, "somebody else feeds it");
            foreach (bool held in new[] { true, false })
            {
                var end = Copy(sim);
                battle.State.Outcome = held ? BattleOutcome.Victory : BattleOutcome.Defeat;
                end.EndBattle(battle.Result());
                var news = end.State.News.Single(n => !n.Minor);
                Check(end.State.Turn == 1 && news.Undefended && news.Played && news.Raid == (kind == OperationKind.Raid) && news.Attacker == East && news.Defender == West, "the news are wrong");
                Check(news.Kind == (held ? kind == OperationKind.Raid ? NewsKind.RaidBeaten : NewsKind.Held : kind == OperationKind.Raid ? NewsKind.RaidThrough : NewsKind.Taken), $"{news.Kind}, held {held}");
                Check((end.State.Regions[At("merrow")].Controller == West) == (held || kind == OperationKind.Raid), "the region is somebody else's");
                Check(end.State.Reports.Any(r => r.Kind == ReportKind.Attacked && r.Nation == West) && end.View(West).Results.Any(r => !r.Minor), "the west never heard of it");
            }
            // Left to the computer, it is as if the turn hadn't stopped.
            sim.EndBattle(null);
            Check(CampaignSave.Write(sim).SequenceEqual(CampaignSave.Write(Attacked(kind, s => Empty(s, "merrow"), play: false))), $"{kind}: stopping changes what is worked out");
        }
    }

    public static void AnAttackOnAnEmptyRegionIsNews()
    {
        var sim = NewCampaign();
        sim.PlayBattles = true;
        Empty(sim, "ashfields");
        int from = At("merrow");
        Check(sim.Give(West, new PlanOperation { Kind = OperationKind.Offensive, From = from, Target = At("ashfields"), Forces = sim.View(West).ForcesIn(from).Select(f => f.Id).ToArray() }) == null, "refused");
        sim.EndTurn();
        var news = sim.State.News.Single(n => !n.Minor);
        Check(sim.State.Battle == null && news is { Kind: NewsKind.Taken, Undefended: true, Played: false, Raid: false } && news.Attacker == West && news.Defender == East && news.Region == At("ashfields") && news.From == from, "there is no news of it");
        Check(sim.Answers() == null && sim.Answer(Array.Empty<int>(), new int[Data.Units.Count]) != null && sim.FallBack() != null, "there is something to answer");
        Check(sim.View(West).News.Contains(news) && sim.View(East).News.Contains(news) && Copy(sim).State.News.Count == sim.State.News.Count, "the news aren't told, or saved");
        sim.EndTurn();
        Check(!sim.State.News.Contains(news), "old news are kept");
    }

    public static void TheComputersHelpMakesABattleOfAnEmptyRegion()
    {
        foreach (bool reserves in new[] { false, true })
        {
            var (sim, attack) = OnTheEast(20, 1, s => { Empty(s, "ashfields"); if (reserves) s.State.Nations[East].Pool = Tanks(40); });
            sim.PlayBattles = true;
            sim.State.Nations[West].Operation = attack;
            // The turn goes on with the west's operation.
            sim.State.Battle = new BattlePause { Nation = East, Left = { West } };
            sim.EndBattle(null);
            Check(sim.State.Battle != null == reserves, $"reserves {reserves}, battle {sim.State.Battle != null}");
            if (!reserves) { Check(sim.State.News.Single(n => !n.Minor).Undefended, "it was defended"); continue; }
            Check(sim.PlayerAttacks && sim.Answers() == null && sim.State.Battle!.Help!.Reserves[Tank] == 40, "the player answers for the computer");
            var battle = BattleSim.New(Data, sim.BattleSetup());
            Check(battle.HelpComing(Owners.Enemy) is { Count: 40 } && battle.State.Outcome == BattleOutcome.None, "nobody comes");
            sim.EndBattle(new BattleResult { Outcome = "victory", Seconds = 300 });
            Check(sim.State.Regions[At("ashfields")].Controller == West && sim.State.Nations[East].Pool[Tank] == 40, "a battle won before help came cost the enemy his reserves");
        }
    }

    // ---- What can be answered ----

    public static void AnAnswerCanBeChangedUntilTheBattleBegins()
    {
        int far = Enumerable.Range(0, Campaign.Theater.Regions.Count).First(r => Campaign.Theater.Regions[r].Owner == West && r != At("merrow") && !Campaign.Theater.Regions[At("merrow")].Neighbors.Contains(r));
        int near = 0, moved = 0, away = 0;
        var sim = Attacked(before: s =>
        {
            s.State.Forces.RemoveAll(f => f.Nation == West && f.Region != At("merrow"));
            near = Post(s, West, NextDoor, 5).Id;
            moved = Post(s, West, NextDoor, 3).Id;
            away = Post(s, West, far, 5).Id;
            s.State.Nations[West].Pool = Tanks(8);
        });
        sim.FindForce(moved)!.Moved = true;
        var before = CampaignSave.Write(sim);
        var answers = sim.Answers()!;
        Check(answers.Forces.Count == 2 && answers.Forces[0].Force == near && answers.Forces[0].Refusal == null && answers.Forces[1].Refusal != null, "the wrong forces can come");
        Check(answers.Reserves[Tank] >= 8 && answers.ReserveStrength > 0 && answers.ReservesRefusal == null && answers.Minutes == HelpFigures.Minutes && answers.Refuge >= 0, "the reserves can't");
        float alone = sim.HoldChance(Array.Empty<int>(), Tanks(0)), helped = sim.HoldChance(new[] { near }, Tanks(8));
        Check(helped >= alone && sim.HoldChance(new[] { near }, Tanks(8)) == helped, $"{alone} alone, {helped} with help");
        Check(CampaignSave.Write(sim).SequenceEqual(before), "asking changed something");

        foreach (var (forces, reserves) in new[] { (new[] { moved }, 0), (new[] { away }, 0), (new[] { near, near }, 0), (Array.Empty<int>(), 9999), (new[] { 987654 }, 0), (Array.Empty<int>(), -1) })
            Check(sim.Answer(forces, Tanks(reserves)) != null, $"{forces.Length} forces and {reserves} reserves were let go");
        Check(CampaignSave.Write(sim).SequenceEqual(before), "a refusal changed something");

        Check(sim.Answer(new[] { near }, Tanks(8)) == null && sim.Answers()!.SentForces.Single() == near && sim.Answers()!.SentReserves[Tank] == 8, "it wasn't kept");
        Check(Copy(sim).Answers()!.SentReserves[Tank] == 8, "it isn't saved");
        Check(sim.Answer(Array.Empty<int>(), Tanks(0)) == null && CampaignSave.Write(sim).SequenceEqual(before), "it can't be taken back");
        sim.State.Battle!.Begun = true;
        Check(sim.Answer(new[] { near }, Tanks(0)) != null && sim.FallBack() != null, "it can be changed in the middle of the battle");

        // Reserves need a way there through land of their own side.
        sim.State.Battle.Begun = false;
        foreach (int r in Campaign.Theater.Regions[At("merrow")].Neighbors) sim.State.Regions[r].Controller = East;
        Check(sim.Answers() is { ReservesRefusal: not null, FallBackRefusal: not null, Refuge: < 0 } && sim.Answer(Array.Empty<int>(), Tanks(1)) != null && sim.FallBack() != null, "a cut-off region is reached");
    }

    public static void AForceInItsOwnOperationCantHelp()
    {
        var sim = Attacked(before: s => Post(s, West, NextDoor, 5));
        var force = sim.State.Forces.Last(f => f.Region == NextDoor && f.Nation == West);
        sim.State.Nations[West].Operation = new OperationStore { Kind = OperationKind.Offensive, Region = NextDoor, Target = At("ashfields"), Forces = { force.Id }, Goods = new float[Data.Goods.Count] };
        Check(sim.Answers()!.Forces.Single(f => f.Force == force.Id).Refusal != null, "it is in two places");
        sim.State.Nations[West].Operation = null;
        force.Fought = true;
        Check(sim.Answers()!.Forces.Single(f => f.Force == force.Id).Refusal != null, "it fights twice in a turn");
    }

    // ---- The account of who was there ----

    public static void HelpCountsOnce()
    {
        foreach (var kind in new[] { OperationKind.Offensive, OperationKind.Raid })
            foreach (string end in new[] { "held", "lost", "never", "worked out" })
            {
                string what = $"{kind}, {end}: ";
                // A raid that is worked out is over before help is there.
                bool never = end == "never" || end == "worked out" && HelpFigures.WorthFor(kind) == 0;
                int near = 0;
                var sim = Attacked(kind, s =>
                {
                    ByRoad(s, NoWorkshop);
                    s.State.Forces.RemoveAll(f => f.Nation == West);
                    Post(s, West, At("merrow"), 6);
                    near = Post(s, West, NextDoor, 9, 0.8f).Id;
                    s.State.Nations[West].Pool = Tanks(12);
                });
                int pool = sim.State.Nations[West].Pool[Tank];
                Check(sim.Answer(new[] { near }, Tanks(10)) == null, what + "refused");
                Check(sim.State.Nations[West].Pool[Tank] == pool && sim.FindForce(near)!.Region == NextDoor, what + "they have left already");
                var before = AllOf(sim, West);
                int meeting = sim.BattleForces().Defenders[Tank];
                float manpower = sim.State.Nations[West].Manpower;
                int left = end == "never" ? meeting : 11;
                sim.EndBattle(end == "worked out" ? null : Fought(sim, end != "lost", left, end != "never", 0.7f));

                var told = sim.State.Results.Single(r => !r.Minor);
                var side = told.Defenders.Single(d => d.Nation == West);
                // Clashes of the same turn have losses of their own.
                var clashes = sim.State.Results.Where(r => r.Minor).SelectMany(r => r.Defenders.Append(r.Attacker)).Where(d => d.Nation == West).ToList();
                int lost = side.UnitsLost[Tank] + clashes.Sum(d => d.UnitsLost[Tank]);
                var after = AllOf(sim, West);
                Check(after[Tank] == before[Tank] - lost, what + $"{before[Tank]} before, {lost} lost, {after[Tank]} after");
                if (end is "held" or "lost") Check(side.UnitsLost[Tank] == meeting + 19 - left, what + $"{side.UnitsLost[Tank]} lost of {meeting} and 19, with {left} left");
                float back = (side.UnitsLost[Tank] * Data.Units[Tank].Crew - side.Casualties) + clashes.Sum(d => d.UnitsLost.Select((n, u) => n * Data.Units[u].Crew).Sum() - d.Casualties);
                Near(sim.State.Nations[West].Manpower - manpower, back, 1, what + "the crews that came back");
                Check(side.HelpLost.Sum() <= side.UnitsLost.Sum() && sim.State.Forces.All(f => f.Region >= 0 && f.Units.Sum() > 0 && !f.Moved && !f.Fought), what + "forces are left in a muddle");
                Check(sim.State.Regions.All(r => r.Stock.All(s => s >= 0)), what + "goods below nothing");

                var force = sim.FindForce(near);
                bool helped = sim.State.News.Single(n => !n.Minor).Helped;
                Check(helped == !never && (side.Help.Count > 0) == helped, what + $"helped {helped}");
                if (never)
                {
                    Check(force!.Region == NextDoor && force.Units[Tank] == 9 && sim.State.Nations[West].Pool[Tank] == pool, what + "help that never came was changed");
                    Near(force.HealthOf(Tank), 0.8f, 0.001f, what + "its health");
                }
                else if (!told.Captured)
                {
                    Check(sim.State.Forces.Where(f => f.Nation == West).All(f => f.Region == At("merrow")) && sim.State.Nations[West].Pool[Tank] == pool - 10, what + "help didn't stay");
                    Check(sim.State.Forces.Count(f => f.Nation == West) == 2, what + "the reserves didn't join a force there");
                }
                else Check((force == null || force.Region == NextDoor) && sim.State.Nations[West].Pool[Tank] == pool - (side.HelpLost[Tank] - (9 - (force?.Units[Tank] ?? 0))), what + $"{sim.State.Nations[West].Pool[Tank]} in the pool");
            }
    }

    public static void ReservesFormAForceWhereNobodyWas()
    {
        var sim = Attacked(before: s => { Empty(s, "merrow"); s.State.Nations[West].Pool = Tanks(12); });
        Check(sim.Answer(Array.Empty<int>(), Tanks(12)) == null, "refused");
        sim.EndBattle(Fought(sim, held: true, 7, arrived: true, 0.5f));
        var force = sim.State.Forces.Single(f => f.Region == At("merrow"));
        Check(force.Nation == West && force.Units[Tank] == 7 && sim.State.LastId >= force.Id, "seven of them aren't there");
        Check(force.HealthOf(Tank) is > 0.45f and < 0.75f, $"their health is {force.HealthOf(Tank)}"); // some of it may be mended by now
        Check(sim.Give(West, new MoveForce { Force = force.Id, To = NextDoor }) == null, "it can't go anywhere in the next turn");
    }

    public static void FallingBackGivesTheRegionUp()
    {
        var sim = Attacked(before: s => s.State.Nations[West].Pool = Tanks(5));
        var before = AllOf(sim, West);
        int refuge = sim.Answers()!.Refuge;
        var there = sim.State.Forces.Where(f => f.Region == At("merrow")).Select(f => f.Id).ToList();
        sim.BuyForBattle(ByGoods(("steel", 100)));
        sim.Answer(Array.Empty<int>(), Tanks(5));
        Check(sim.FallBack() == null, "it was refused");
        Check(sim.State.Battle == null && sim.State.Turn == 1 && (sim.State.Regions[At("merrow")].Controller == East), "the region wasn't given up");
        var result = sim.State.Results.Single(r => !r.Minor);
        Check(result is { GivenUp: true, Captured: true, Played: false } && result.Defenders.Count == 0 && result.Attacker.UnitsLost.Sum() == 0, "somebody fought");
        Check(there.All(id => sim.FindForce(id)!.Region == refuge) && AllOf(sim, West).Zip(before).All(p => p.First == p.Second), "forces were lost on the way back");
        Check(sim.State.News.Single(n => !n.Minor) is { Kind: NewsKind.GivenUp, Undefended: false }, "the news are wrong");

        // From a raid nobody has to go.
        sim = Attacked(OperationKind.Raid);
        there = sim.State.Forces.Where(f => f.Region == At("merrow")).Select(f => f.Id).ToList();
        before = AllOf(sim, West);
        Check(sim.Answers()!.Refuge < 0 && sim.FallBack() == null, "it was refused");
        Check((sim.State.Regions[At("merrow")].Controller == West) && there.All(id => sim.FindForce(id)!.Region == At("merrow")) && AllOf(sim, West).SequenceEqual(before), "the region or its forces were lost");
        Check(sim.State.News.Single(n => !n.Minor) is { Kind: NewsKind.RaidThrough, Raid: true } && sim.State.Results.Single(r => !r.Minor).TransportDamage > 0, "the raiders did nothing");
    }

    static float[] ByGoods(params (string Good, float Amount)[] goods)
    {
        var all = new float[Data.Goods.Count];
        foreach (var (good, amount) in goods) all[Good(good)] = amount;
        return all;
    }

    // ---- The computer ----

    /// <summary>East next to Merrow Plain is attacked at Ashfields by the west, whose forces are as many as given.</summary>
    static (CampaignSim Sim, OperationStore Attack) OnTheEast(int attackers, int defenders, Action<CampaignSim>? before = null)
    {
        var sim = NewCampaign();
        sim.State.Forces.Clear();
        var force = Post(sim, West, At("merrow"), attackers);
        Post(sim, East, At("ashfields"), defenders);
        before?.Invoke(sim);
        sim.Look();
        sim.State.Nations[East].Level = "normal";
        var goods = sim.OperationNeeds(West, force.Units, force.Region);
        for (int g = 0; g < goods.Length; g++) sim.StockAt(West, force.Region)[g] = goods[g] * 2;
        return (sim, new OperationStore { Kind = OperationKind.Offensive, Region = At("merrow"), Target = At("ashfields"), Forces = { force.Id }, Goods = goods });
    }

    static HelpStore? AnswerOf(CampaignSim sim, OperationStore attack) => new StrategicAi(sim.View(East), Campaign.Ai.Levels["normal"], _ => "", _ => { }).Answer(attack);

    public static void TheComputerSendsHelpThatMatters()
    {
        var (sim, attack) = OnTheEast(40, 25, s => s.State.Nations[East].Pool = Tanks(40));
        byte[] before = CampaignSave.Write(sim);
        var help = AnswerOf(sim, attack);
        Check(help != null && help.Reserves[Tank] is > 0 and < 40 && help.Forces.Count == 0, $"{help?.Reserves[Tank]} of 40 reserves for an open fight");
        float with = sim.HoldChance(attack, help), alone = sim.HoldChance(attack, null);
        Check(with >= Campaign.Ai.Answer.Enough && with - alone >= Campaign.Ai.Answer.Gain, $"it holds with {with} instead of {alone}");
        Check(CampaignSave.Write(sim).SequenceEqual(before), "thinking changed the campaign");
        Check(AnswerOf(sim, attack)!.Reserves.SequenceEqual(help!.Reserves), "the same question has two answers");
        (sim, attack) = OnTheEast(10, 80, s => s.State.Nations[East].Pool = Tanks(40));
        Check(AnswerOf(sim, attack) == null, "it helps where it wins anyway");
        (sim, attack) = OnTheEast(400, 5, s => s.State.Nations[East].Pool = Tanks(5));
        Check(AnswerOf(sim, attack) == null, "it helps where nothing helps");

        // A key region that is threatened itself keeps its guard; without the threat it sends what it has.
        int key = Campaign.Theater.Regions[At("ashfields")].Neighbors.First(r => Campaign.Theater.Regions[r].Def.Key && Campaign.Theater.Regions[r].Owner == East);
        int enemy = Campaign.Theater.Regions[key].Neighbors.First(r => r != At("ashfields"));
        foreach (bool threatened in new[] { false, true })
        {
            (sim, attack) = OnTheEast(40, 25, s =>
            {
                foreach (int r in Campaign.Theater.Regions[key].Neighbors) if (r != At("ashfields")) s.State.Regions[r].Controller = East;
                Post(s, East, key, 40);
                if (!threatened) return;
                s.State.Regions[enemy].Controller = West;
                Post(s, West, enemy, 60);
            });
            help = AnswerOf(sim, attack);
            Check((help == null) == threatened, $"threatened {threatened}, help {help != null}");
        }
    }

    public static void HelpChangesAFightThatIsWorkedOut()
    {
        // The computer's own answer, in a turn between two computers' forces.
        int Held(bool reserves)
        {
            int held = 0;
            for (int i = 0; i < 40; i++)
            {
                var (sim, attack) = OnTheEast(55, 25, s => { if (reserves) s.State.Nations[East].Pool = Tanks(60); });
                sim.State.Rng.State += (ulong)i * 7919;
                sim.State.Nations[West].Operation = attack;
                sim.State.Battle = new BattlePause { Nation = West, Help = AnswerOf(sim, attack) };
                sim.State.Nations[East].Level = null;
                sim.EndBattle(null);
                var news = sim.State.News.Single(n => !n.Minor);
                Check(news.Helped == reserves, $"helped {news.Helped} with reserves {reserves}");
                if (news.Kind == NewsKind.Held) held++;
            }
            return held;
        }
        int without = Held(false), with = Held(true);
        Check(with >= without + 8, $"held {without} of 40 without help and {with} with it");
    }

    public static void TheForecastReckonsWithHelp()
    {
        var (sim, attack) = OnTheEast(40, 25);
        Forecast Ask() => sim.View(West).Forecast(OperationKind.Offensive, At("ashfields"), sim.View(West).ForcesIn(At("merrow")).ToList());
        // Nobody next door has been seen: only the allowance for reserves is left.
        var alone = Ask();
        Near(alone.Help, HelpFigures.Reserves * sim.State.Nations[West].Seen[At("ashfields")].Strength, 1, "the allowance for reserves");
        Check(alone.Reinforced <= alone.Chance, $"{alone.Reinforced} with help, {alone.Chance} without");
        int beside = Campaign.Theater.Regions[At("ashfields")].Neighbors.First(r => sim.State.Regions[r].Controller == East);
        // What it can't see changes nothing; what it has seen does.
        Post(sim, East, beside, 60);
        sim.State.Nations[East].Pool = Tanks(200);
        Check(Ask().Reinforced == alone.Reinforced && Ask().Help == alone.Help, "it knows what nobody saw");
        sim.State.Nations[West].Seen[beside] = new Sighting { Turn = 0, Strength = 1500 };
        var seen = Ask();
        Check(seen.Chance == alone.Chance && seen.Reinforced < alone.Reinforced && seen.Help > alone.Help + 1500 * HelpFigures.Neighbors - 1, $"{seen.Reinforced} with help next door, {alone.Reinforced} without");
        // Local nations send none.
        int local = Enumerable.Range(0, Campaign.Theater.Regions.Count).First(r => Campaign.Theater.Regions[r].Owner >= 0 && !Campaign.Nations[Campaign.Theater.Regions[r].Owner].Def.Major);
        Check(sim.View(West).HelpExpected(local) == 0, "a local nation is thought to send help");
    }

    // ---- Saves ----

    public static void SavesFromBeforeHelpStillLoad()
    {
        static byte[] Without(byte[] save, params string[] names)
        {
            using var zip = new GZipStream(new MemoryStream(save), CompressionMode.Decompress);
            var root = JsonNode.Parse(zip)!;
            int gone = 0;
            void Strip(JsonNode? node)
            {
                if (node is JsonObject all)
                {
                    foreach (string name in names) if (all.Remove(name)) gone++;
                    foreach (var child in all.ToList()) Strip(child.Value);
                }
                else if (node is JsonArray list) foreach (var child in list) Strip(child);
            }
            Strip(root);
            Check(gone >= names.Length, $"{gone} fields were left out");
            using var buffer = new MemoryStream();
            using (var packed = new GZipStream(buffer, CompressionLevel.Fastest)) packed.Write(Encoding.UTF8.GetBytes(root.ToJsonString()));
            return buffer.ToArray();
        }
        var sim = Attacked();
        var old = CampaignSave.Read(Without(CampaignSave.Write(sim), "News", "Help", "Fought"), Campaign);
        old.PlayBattles = true;
        Check(old.State.Battle != null && old.Answers() != null && old.State.News.Count == 0, "the battle is gone");
        old.EndBattle(null);
        sim.EndBattle(null);
        Check(CampaignSave.Write(old).SequenceEqual(CampaignSave.Write(sim)), "an old save goes on differently");

        var battle = BattleSim.New(Data, Attacked().BattleSetup());
        Run(battle, 1);
        var loaded = SaveGame.Read(Without(SaveGame.Write(battle), "Minutes", "LateArrived"), Data);
        Run(loaded, 1);
        Check(loaded.HelpComing(Owners.Player) == null && loaded.State.UnitCount == battle.State.UnitCount, "an old battle is another");
    }
}
