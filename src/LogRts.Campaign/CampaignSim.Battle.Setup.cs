using LogRts.Sim;

namespace LogRts.Campaign;

// The battle the turn has stopped for, as a battle setup (CAMPAIGN.md, section 8).
public sealed partial class CampaignSim
{
    /// <summary>The vehicles each side brings to the battle the turn has stopped for.</summary>
    public (int[] Attackers, int[] Defenders) BattleForces()
    {
        var op = BattleOperation ?? throw new InvalidOperationException("There is no battle");
        return (Committed(op.Kind, GoingOn(State.Battle!.Nation, op), op.Leave), Meeting(op, DefendersOf(op)));
    }

    /// <summary>
    /// The battle the turn has stopped for, as a battle setup. The player is always side 1. The ground is the region's own and the
    /// same every time; both sides have a headquarters, and losing it loses the battle.
    /// </summary>
    public BattleSetup BattleSetup()
    {
        var op = BattleOperation ?? throw new InvalidOperationException("There is no battle");
        var rules = Data.Rules.Operations.Battle;
        var def = Data.Theater.Regions[op.Target].Def;
        int attacker = State.Battle!.Nation;
        bool ours = PlayerAttacks, raid = op.Kind == OperationKind.Raid;
        var (going, meeting) = BattleForces();
        List<Force> attackers = GoingOn(attacker, op), defenders = DefendersOf(op);

        var setup = new BattleSetup
        {
            Id = "campaign", Name = $"{(raid ? "Raid on" : ours ? "Attack on" : "Defense of")} {def.Name}", Operation = raid ? "raid" : ours ? "offensive" : "defense",
            EqualSides = true,
            Goal = new GoalSpec { Attacker = ours ? Owners.Player : Owners.Enemy, Minutes = raid ? rules.Raid : ours ? rules.Attack : rules.Defense, Raid = raid ? rules.DepotsToDestroy : 0 },
            PlayerRaided = raid && !ours,
            Commanders = { new CommanderSpec { Owner = Owners.Enemy, Difficulty = State.Difficulty } },
        };
        BattleGround(setup, op.Target);
        void Bring(int owner, int[] units, List<Force> from)
        {
            float fuel = from.Count == 0 ? 1 : from.Average(f => f.Fuel), ammunition = from.Count == 0 ? 1 : from.Average(f => f.Ammunition);
            for (int u = 0; u < units.Length; u++)
            {
                string id = Data.Game.Units[u].Id;
                if (units[u] > 0) setup.Forces.Add(new ForceSpec { Owner = owner, Unit = id, Count = units[u], Health = HealthOf(from, u), Fuel = fuel, Ammunition = ammunition });
                int lent = rules.Support.GetValueOrDefault(id) - units[u];
                if (lent > 0) setup.Forces.Add(new ForceSpec { Owner = owner, Unit = id, Count = lent });
            }
        }
        Bring(ours ? Owners.Player : Owners.Enemy, going, attackers);
        Bring(ours ? Owners.Enemy : Owners.Player, meeting, defenders);
        BringHelp(setup, op, ours ? Owners.Enemy : Owners.Player);

        BattleSupply(setup);
        BattleTech(setup);
        BattleStructures(setup, op.Target);

        if (raid)
            for (int i = 0; i < rules.Depots; i++)
            {
                // On the raided side's half, some way out from its headquarters.
                float at = 0.68f + 0.07f * (i % 2);
                setup.Buildings.Add(new BuildingSpec { Owner = ours ? Owners.Enemy : Owners.Player, Type = "depot", At = ours ? at : 1 - at, Side = -0.3f + 0.6f * i / Math.Max(1, rules.Depots - 1) });
            }
        return setup;
    }
}
