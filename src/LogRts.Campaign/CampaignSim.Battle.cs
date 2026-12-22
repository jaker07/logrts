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

        var ground = rules.Ground[def.Terrain];
        var setup = new BattleSetup
        {
            Id = "campaign", Name = $"{(raid ? "Raid on" : ours ? "Attack on" : "Defense of")} {def.Name}", Operation = raid ? "raid" : ours ? "offensive" : "defense",
            EqualSides = true, Economy = new EconomySpec { Strength = 1 },
            Goal = new GoalSpec { Attacker = ours ? Owners.Player : Owners.Enemy, Minutes = raid ? rules.Raid : ours ? rules.Attack : rules.Defense, Raid = raid ? rules.DepotsToDestroy : 0 },
            Commanders = { new CommanderSpec { Owner = Owners.Enemy, Difficulty = State.Difficulty } },
            Region = new RegionSpec { Seed = def.Seed, Layout = "even", Urbanization = def.Urbanization, Hilliness = ground[0], Water = ground[1] },
        };
        setup.Region.EntryPoints = new()
        {
            new() { Id = "west_road", Kind = "road", Edge = "west", Owner = Owners.Player }, new() { Id = "south_rail", Kind = "rail", Edge = "south", Owner = Owners.Player },
            new() { Id = "east_road", Kind = "road", Edge = "east", Owner = Owners.Enemy }, new() { Id = "north_rail", Kind = "rail", Edge = "north", Owner = Owners.Enemy },
        };
        // Each side has what it takes to build near it; what the region is known for lies between them.
        foreach (int owner in new[] { Owners.Player, Owners.Enemy })
        {
            setup.Region.Deposits.Add(new DepositSpec { Good = "crude_oil", Amount = 12000, Place = "near", Owner = owner });
            setup.Region.Deposits.Add(new DepositSpec { Good = "iron_ore", Amount = 12000, Place = "near", Owner = owner });
            setup.Region.Deposits.Add(new DepositSpec { Good = "copper", Amount = 9000, Place = "home", Owner = owner });
            setup.Region.Deposits.Add(new DepositSpec { Good = "rare_earths", Amount = 5000, Place = "home", Owner = owner });
        }
        foreach (var (good, size) in def.Deposits.OrderBy(d => d.Key))
            setup.Region.Deposits.Add(new DepositSpec { Good = good, Amount = 5000 * size, Place = "middle" });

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

        // The attacker has what was gathered for the operation, the defender what ground and fortification are worth.
        Dictionary<string, float> Goods(Func<string, float, float> amount) => rules.Goods.ToDictionary(g => g.Key, g => MathF.Round(amount(g.Key, g.Value)));
        var brought = Goods((id, base_) => base_ + (op.Goods.Length > 0 ? Math.Min(op.Goods[Data.Game.Good(id)], State.Regions[op.Region].Stock[Data.Game.Good(id)]) : 0));
        float cover = CoverOf(op.Target, State.Regions[op.Target].Fortification);
        var kept = Goods((id, base_) => base_ * cover + OperationNeeds(defenders[0].Nation, meeting)[Data.Game.Good(id)] * SupplyOf(defenders));
        (setup.StartingGoods, setup.EnemyStartingGoods) = ours ? (brought, kept) : (kept, brought);

        if (raid)
            for (int i = 0; i < rules.Depots; i++)
                setup.Buildings.Add(new BuildingSpec { Owner = Owners.Enemy, Type = "depot", At = 0.68f + 0.07f * (i % 2), Side = -0.3f + 0.6f * i / Math.Max(1, rules.Depots - 1) });
        return setup;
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
        // As in a fight that is worked out: half goes on the way, the rest over the time it takes.
        var stock = State.Regions[op.Region].Stock;
        float spent = Math.Min(1, 0.5f + battle.Seconds / 3600f);
        result.Attacker.GoodsUsed = stock.Select((v, g) => Math.Min(v, op.Goods.Length > g ? op.Goods[g] : 0) * spent).ToArray();
        result.LeftoverGoods = stock.Select((v, g) => Math.Min(v, op.Goods.Length > g ? op.Goods[g] : 0) * (1 - spent)).ToArray();
        Aftermath(result, won);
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
