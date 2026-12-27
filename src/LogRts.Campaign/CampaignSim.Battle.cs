using LogRts.Sim;

namespace LogRts.Campaign;

// Battles the player fights: the turn stops for them, they start from the campaign, and what came of them goes back into it
// (CAMPAIGN.md, sections 8 and 9).
public sealed partial class CampaignSim
{
    /// <summary>Stop the turn for the player's battles. Without it every operation is worked out, as between two computers. Not saved.</summary>
    public bool PlayBattles { get; set; }

    /// <summary>The operation the turn has stopped for; null when it hasn't.</summary>
    public OperationStore? BattleOperation => State.Battle is { } pause ? State.Nations[pause.Nation].Operation : null;

    /// <summary>Whether the player is the one who attacks in it.</summary>
    public bool PlayerAttacks => State.Battle?.Nation == State.PlayerNation;

    /// <summary>The player's own attacks and raids where somebody defends, and those of the enemy on land the player holds or has forces on.</summary>
    bool IsPlayed(int nation, OperationStore op, HelpStore? help)
    {
        if (!PlayBattles || op.Kind == OperationKind.Buildup) return false;
        int player = State.PlayerNation, holder = State.Regions[op.Target].Controller;
        var forces = GoingOn(nation, op);
        if (StrengthOf(forces) <= 0 || Friendly(holder, nation) || !MayStartFrom(nation, op.Region)) return false;
        var defenders = DefendersOf(op);
        if (nation == player) return StrengthOf(defenders) > 0 || help != null; // otherwise there is nobody to fight
        // Its own land always, even with nobody there: help can come, or what the headquarters is lent has to hold.
        return holder == player || Friendly(holder, player) && StrengthOf(defenders) > 0 && defenders.Any(f => f.Nation == player);
    }

    List<Force> GoingOn(int nation, OperationStore op) =>
        op.Forces.Select(FindForce).OfType<Force>().Where(f => f.Nation == nation && f.Region == op.Region).ToList();

    List<Force> DefendersOf(OperationStore op) =>
        State.Forces.Where(f => f.Region == op.Target && Friendly(f.Nation, State.Regions[op.Target].Controller)).ToList();

    /// <summary>The part of the defenders that meets an operation, by type.</summary>
    int[] Meeting(OperationStore op, List<Force> defenders)
    {
        float met = op.Kind == OperationKind.Raid ? Data.Rules.Operations.Raid.Met : 1;
        return Sum(defenders).Select(n => (int)MathF.Ceiling(n * met - 0.001f)).ToArray();
    }

    static float HealthOf(List<Force> forces, int unit)
    {
        int count = forces.Sum(f => f.Units[unit]);
        return count == 0 ? 1 : forces.Sum(f => f.Units[unit] * f.HealthOf(unit)) / count;
    }

    /// <summary>Ends the battle the turn has stopped for and goes on with the turn, perhaps to the next battle.</summary>
    /// <param name="played">What came of it; null to have it worked out instead, with the help that was sent.</param>
    public void EndBattle(BattleResult? played) => AfterBattle(played, givenUp: false);

    void AfterBattle(BattleResult? played, bool givenUp)
    {
        var pause = State.Battle ?? throw new InvalidOperationException("There is no battle");
        State.Battle = null;
        SettleBought(pause, played);
        var busy = pause.Busy.ToHashSet();
        if (State.Nations[pause.Nation].Operation is { } op && Attack(pause.Nation, op, played, pause.Help, givenUp) is { } result)
        {
            busy.Add(result.From);
            busy.Add(result.Target);
        }
        State.Nations[pause.Nation].Operation = null;
        Operate(pause.Left, busy);
        if (State.Battle == null) FinishTurn();
    }

    /// <summary>
    /// A played battle in the campaign's terms. What a side has left of the vehicles it sent goes home; those built or lent during the
    /// battle make up for losses, but nobody comes back with more than he sent.
    /// </summary>
    OperationResult FromBattle(OperationStore op, int nation, List<Force> going, List<Force> defenders, List<Force> help, BattleResult battle)
    {
        bool ours = nation == State.PlayerNation, playerWon = battle.Outcome == "victory", won = ours == playerWon;
        var attackers = Remains(nation, going, Sum(going), ours ? battle.Survivors : battle.EnemySurvivors);
        var meeting = Meeting(op, defenders);
        var others = defenders.GroupBy(f => f.Nation).OrderBy(g => g.Key).ToList();
        var sides = new List<SideResult>();
        // Allies share what is left by what they had there.
        int[] left = Data.Game.Units.Select(u => (ours ? battle.EnemySurvivors : battle.Survivors).Count(s => s.Unit == u.Id)).ToArray();
        var all = Sum(defenders);
        var late = Sum(help);
        var lost = meeting.Select((n, u) => Math.Max(0, n + late[u] - left[u])).ToArray();
        var pool = ours ? battle.EnemySurvivors : battle.Survivors;
        // Nobody can tell in the end who was there from the start and who came later, so both have lost alike.
        var lateLost = late.Select((n, u) => n == 0 ? 0 : Math.Clamp((int)MathF.Round((float)lost[u] * n / (n + meeting[u])), Math.Max(0, lost[u] - meeting[u]), Math.Min(n, lost[u]))).ToArray();
        for (int u = 0; u < lost.Length; u++) lost[u] -= lateLost[u];
        float[] wounds = new float[lost.Length], lateWounds = new float[lost.Length];
        for (int u = 0; u < lost.Length; u++)
        {
            if (late[u] == 0) wounds[u] = meeting[u] == 0 ? 0 : WoundsOf(defenders, u, meeting[u], pool);
            else
            {
                float health = HealthOf(defenders, u) * (meeting[u] - lost[u]), lateHealth = HealthOf(help, u) * (late[u] - lateLost[u]);
                float now = pool.Where(s => s.Unit == Data.Game.Units[u].Id).OrderByDescending(s => s.Health).Take(meeting[u] + late[u]).Sum(s => s.Health);
                float gone = health + lateHealth <= 0 ? 0 : Math.Max(0, 1 - now / (health + lateHealth));
                (wounds[u], lateWounds[u]) = (health * gone, lateHealth * gone);
            }
        }
        foreach (var group in others)
        {
            var had = Sum(group);
            var mine = new int[had.Length];
            for (int u = 0; u < had.Length; u++)
            {
                if (all[u] == 0) continue;
                mine[u] = Math.Min(had[u], (int)MathF.Ceiling((float)lost[u] * had[u] / all[u] - 0.001f));
                all[u] -= had[u];
                lost[u] -= mine[u];
            }
            sides.Add(Side(group.Key, group.ToList(), mine, u => meeting[u] == 0 ? 0 : (float)had[u] / Sum(defenders)[u] * wounds[u]));
        }

        float Share(SideResult side, int[] units)
        {
            float total = StrengthOf(side.Nation, units, _ => 1);
            return total <= 0 ? 0 : StrengthOf(side.Nation, side.UnitsLost, _ => 1) / total;
        }
        // Decisive: the winner got off lightly, and the loser didn't. Giving up early or running out of time is no rout.
        float lostA = Share(attackers, Sum(going)), lostB;
        if (help.Count == 0) lostB = sides.Sum(s => Share(s, meeting));
        else
        {
            var helping = Side(help[0].Nation, help, lateLost, u => lateWounds[u]);
            float LostOf(SideResult side) => StrengthOf(side.Nation, side.UnitsLost, _ => 1);
            float had = StrengthOf(help[0].Nation, meeting, _ => 1) + StrengthOf(help[0].Nation, late, _ => 1);
            lostB = had <= 0 ? 0 : (sides.Sum(LostOf) + LostOf(helping)) / had;
            AddHelp(sides, helping);
        }
        bool decisive = (won ? lostA : lostB) <= Data.Rules.Combat.Decisive && (won || lostA > Data.Rules.Combat.Decisive);
        var result = new OperationResult
        {
            Kind = op.Kind, From = op.Region, Target = op.Target, Attacker = attackers, Defenders = sides, Played = true,
            Outcome = won ? decisive ? FightOutcome.DecisiveWin : FightOutcome.Win : decisive ? FightOutcome.DecisiveLoss : FightOutcome.Loss,
            Captured = won && op.Kind != OperationKind.Raid,
        };
        SettleGoods(result, op, battle);
        Aftermath(result, won, battle);
        return result;
    }

    SideResult Remains(int nation, List<Force> forces, int[] sent, List<SurvivorResult> survivors) =>
        Side(nation, forces, sent.Select((n, u) => Math.Max(0, n - survivors.Count(s => s.Unit == Data.Game.Units[u].Id))).ToArray(), u => WoundsOf(forces, u, sent[u], survivors));

    /// <summary>The health that those who came back have lost, in whole vehicles. The healthiest come back.</summary>
    float WoundsOf(List<Force> forces, int unit, int sent, List<SurvivorResult> survivors)
    {
        var back = survivors.Where(s => s.Unit == Data.Game.Units[unit].Id).OrderByDescending(s => s.Health).Take(sent).ToList();
        return Math.Max(0, back.Count * HealthOf(forces, unit) - back.Sum(s => s.Health));
    }

    SideResult Side(int nation, List<Force> forces, int[] lost, Func<int, float> wounds) => new()
    {
        Nation = nation, Forces = forces.Select(f => f.Id).ToList(), UnitsLost = lost, Wounds = lost.Select((_, u) => wounds(u)).ToArray(),
        GoodsUsed = new float[Data.Game.Goods.Count],
        Casualties = lost.Select((n, u) => n * Data.Game.Units[u].Crew).Sum() * Data.Rules.Operations.Casualties,
    };
}
