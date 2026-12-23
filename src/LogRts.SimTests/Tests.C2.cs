using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.SimTests;

// Phase 5, C2: enemy raids can be played.
public static partial class Tests
{
    /// <summary>A campaign whose turn has stopped for a raid by the east on the west's forces.</summary>
    static CampaignSim Raided(bool play = true)
    {
        var sim = NewCampaign();
        sim.PlayBattles = play;
        int from = Campaign.Theater.Region("ashfields"), target = Campaign.Theater.Region("merrow");
        Check(sim.Give(East, new PlanOperation { Kind = OperationKind.Raid, From = from, Target = target, Forces = sim.View(East).ForcesIn(from).Where(f => f.Nation == East).Select(f => f.Id).ToArray() }) == null, "refused");
        sim.EndTurn();
        return sim;
    }

    static List<Building> Bases(BattleSim sim) => sim.State.Buildings.Where(b => b.Owner == Owners.Player && Data.Buildings[b.Type].Id == "depot" && b.Id < sim.State.FirstBuiltId
        && !sim.State.Structures.Exists(s => s.Id == b.Id)).ToList(); // the region's own industry has one that doesn't count

    public static void TheTurnStopsForAnEnemyRaid()
    {
        var sim = Raided();
        Check(sim.State.Battle != null && !sim.PlayerAttacks && sim.BattleOperation!.Kind == OperationKind.Raid && sim.State.Turn == 0, "the turn went on without the battle");
        var (raiders, met) = sim.BattleForces();
        Check(raiders.Sum() > 0 && raiders.Sum() <= Campaign.Rules.Operations.Raid.Vehicles, $"{raiders.Sum()} raiders");
        var garrison = sim.State.Forces.Where(f => f.Region == Campaign.Theater.Region("merrow")).Sum(f => f.Units.Sum());
        Check(met.Sum() > 0 && met.Sum() < garrison, $"{met.Sum()} of {garrison} meet them");

        // Left to the computer from a save: the same as a turn that never stopped.
        var loaded = CampaignSave.Read(CampaignSave.Write(sim), Campaign);
        loaded.PlayBattles = true;
        loaded.EndBattle(null);
        Check(CampaignSave.Write(loaded).SequenceEqual(CampaignSave.Write(Raided(play: false))), "stopping for the raid changes what is worked out");

        // Played: a lost raid damages the region and takes nothing.
        foreach (bool held in new[] { true, false })
        {
            var played = CampaignSave.Read(CampaignSave.Write(sim), Campaign);
            played.PlayBattles = true;
            var result = new BattleResult { Outcome = held ? "victory" : "defeat", Seconds = 1200 };
            if (!held) result.Bridges.Add(new BridgeResult { Down = true }); // damage is what was wrecked (B2)
            played.EndBattle(result);
            var told = played.State.Results.Single(r => r.Played);
            Check(!told.Captured && played.View(West).IsFriendly(told.Target), "a raid took the region");
            Check(told.TransportDamage > 0 != held, $"held {held}, damage {told.TransportDamage}");
        }
    }

    public static void LosingThreeBasesLosesTheRaid()
    {
        var setup = Raided().BattleSetup();
        Check(setup is { PlayerRaided: true, Operation: "raid", Goal: { Attacker: Owners.Enemy, Raid: 3 } }, "the setup isn't a raid on the player");
        var sim = BattleSim.New(Data, setup);
        Check(Bases(sim).Count == 4 && sim.RaidTargetsLeft == 4 && sim.State.RaidTargets == 4 && sim.RaidLeft == 3, $"{Bases(sim).Count} bases, {sim.RaidTargetsLeft} counted");
        Destroy(sim, Bases(sim)[0]);
        Destroy(sim, Bases(sim)[0]);
        Check(sim.State.Outcome == BattleOutcome.None && sim.RaidLeft == 1, $"{sim.State.Outcome} with two left");
        sim = SaveGame.Read(SaveGame.Write(sim), Data);
        Check(sim.State.Outcome == BattleOutcome.None && sim.RaidLeft == 1, "a loaded raid is another");
        Destroy(sim, Bases(sim)[0]);
        Check(sim.State.Outcome == BattleOutcome.Defeat, $"{sim.State.Outcome} with one left");
    }

    public static void AfterTheTimeTheDefenderHasHeld()
    {
        var setup = Raided().BattleSetup();
        setup.Goal!.Minutes = 0.1f;
        var sim = BattleSim.New(Data, setup);
        Run(sim, 5);
        Check(sim.State.Outcome == BattleOutcome.None, "it ended too soon");
        Run(sim, 2);
        Check(sim.State.Outcome == BattleOutcome.Victory && sim.Result().RegionControl == "held", $"{sim.State.Outcome} after the time");

        // Without the force it came with, a raid is over, whatever the enemy has built since.
        setup.Goal.Minutes = 30;
        sim = BattleSim.New(Data, setup);
        Add(sim, "main_battle_tank", Owners.Enemy, HomeOf(sim, Owners.Enemy));
        Check(sim.RaidersLeft > 0, "no raiders");
        Destroy(sim, sim.State.Units.Take(sim.State.UnitCount).Where(u => u.Owner == Owners.Enemy && u.Id < sim.State.FirstBuiltId && (Data.Units[u.Type].Weapon != null || Data.Units[u.Type].Drones != null)).Select(u => u.Id).ToList());
        Run(sim, 0.2f);
        Check(sim.RaidersLeft == 0 && sim.State.Outcome == BattleOutcome.Victory, $"{sim.State.Outcome} with {sim.RaidersLeft} raiders left");
    }
}
