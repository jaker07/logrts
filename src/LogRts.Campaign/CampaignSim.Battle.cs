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

    /// <summary>The player's own attacks and raids, and attacks on land where the player has forces. An enemy's raid is over too soon.</summary>
    bool IsPlayed(int nation, OperationStore op)
    {
        if (!PlayBattles || op.Kind == OperationKind.Buildup) return false;
        int player = State.PlayerNation, holder = State.Regions[op.Target].Controller;
        var forces = GoingOn(nation, op);
        if (StrengthOf(forces) <= 0 || Friendly(holder, nation) || !Friendly(State.Regions[op.Region].Controller, nation)) return false;
        var defenders = DefendersOf(op);
        if (StrengthOf(defenders) <= 0) return false; // nobody there to fight
        return nation == player || op.Kind == OperationKind.Offensive && Friendly(holder, player) && defenders.Any(f => f.Nation == player);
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
    /// <param name="played">What came of it; null to have it worked out instead.</param>
    public void EndBattle(BattleResult? played)
    {
        var pause = State.Battle ?? throw new InvalidOperationException("There is no battle");
        State.Battle = null;
        var busy = pause.Busy.ToHashSet();
        if (State.Nations[pause.Nation].Operation is { } op && Attack(pause.Nation, op, played) is { } result)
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
    OperationResult FromBattle(OperationStore op, int nation, List<Force> going, BattleResult battle)
    {
        bool ours = nation == State.PlayerNation, playerWon = battle.Outcome == "victory", won = ours == playerWon;
        var defenders = DefendersOf(op);
        var attackers = Remains(nation, going, Sum(going), ours ? battle.Survivors : battle.EnemySurvivors);
        var meeting = Meeting(op, defenders);
        var others = defenders.GroupBy(f => f.Nation).OrderBy(g => g.Key).ToList();
        var sides = new List<SideResult>();
        // Allies share what is left by what they had there.
        int[] left = Data.Game.Units.Select(u => (ours ? battle.EnemySurvivors : battle.Survivors).Count(s => s.Unit == u.Id)).ToArray();
        var all = Sum(defenders);
        var lost = meeting.Select((n, u) => Math.Max(0, n - left[u])).ToArray();
        var pool = ours ? battle.EnemySurvivors : battle.Survivors;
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
            sides.Add(Side(group.Key, group.ToList(), mine, u => meeting[u] == 0 ? 0 : (float)had[u] / Sum(defenders)[u] * WoundsOf(defenders, u, meeting[u], pool)));
        }

        float Share(SideResult side, int[] units)
        {
            float total = StrengthOf(side.Nation, units, _ => 1);
            return total <= 0 ? 0 : StrengthOf(side.Nation, side.UnitsLost, _ => 1) / total;
        }
        // Decisive: the winner got off lightly, and the loser didn't. Giving up early or running out of time is no rout.
        float lostA = Share(attackers, Sum(going)), lostB = sides.Sum(s => Share(s, meeting));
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
