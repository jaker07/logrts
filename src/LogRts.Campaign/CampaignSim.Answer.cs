using LogRts.Sim;

namespace LogRts.Campaign;

/// <summary>A force next door to a region under attack.</summary>
/// <param name="Region">Where it stands.</param>
/// <param name="Refusal">Why it can't come, or null when it can.</param>
public sealed record HelpOption(int Force, int Region, int[] Units, float Strength, string? Refusal);

/// <summary>What the player can do about the attack the turn has stopped for, and what has been decided so far.</summary>
/// <param name="Region">The region attacked, and <paramref name="From"/> the one the enemy comes from.</param>
/// <param name="Forces">Each of the player's forces next door, those that can come first and the strongest of them first.</param>
/// <param name="Reserves">What waits at home, by unit type.</param>
/// <param name="ReservesRefusal">Why reserves can't come, or null.</param>
/// <param name="SentForces">The help decided on so far, and <paramref name="SentReserves"/> by unit type.</param>
/// <param name="Minutes">When help reaches the battle, in minutes after it began.</param>
/// <param name="Refuge">Where the forces there would go if the region were given up; -1 when nobody has to go, or nowhere is left.</param>
/// <param name="FallBackRefusal">Why it can't be given up, or null.</param>
public sealed record BattleAnswers(int Region, int From, OperationKind Kind, IReadOnlyList<HelpOption> Forces, int[] Reserves, float ReserveStrength, string? ReservesRefusal,
    IReadOnlyList<int> SentForces, int[] SentReserves, float Minutes, int Refuge, string? FallBackRefusal);

// The answer to an attack (CAMPAIGN.md, section 7): help from next door and from home, which reaches the battle late, or giving the
// region up. Until the battle is settled help is only a list: forces stay where they are, and reserves in the pool.
public sealed partial class CampaignSim
{
    // ---- What the player can do ----

    /// <summary>What can be done about the enemy's attack the turn has stopped for; null when it hasn't stopped for one.</summary>
    public BattleAnswers? Answers()
    {
        if (BattleOperation is not { } op || PlayerAttacks) return null;
        int me = State.PlayerNation;
        var pool = AnswererOf(op) == me ? (int[])State.Nations[me].Pool.Clone() : new int[Data.Game.Units.Count];
        var sent = State.Battle!.Help;
        bool moves = op.Kind != OperationKind.Raid && State.Forces.Any(f => f.Region == op.Target && f.Nation == me);
        return new BattleAnswers(op.Target, op.Region, op.Kind, HelpOptions(op), pool, StrengthOf(me, pool, _ => 1), ReservesRefusal(op),
            sent?.Forces.ToList() ?? new(), (int[]?)sent?.Reserves.Clone() ?? new int[pool.Length], Data.Rules.Operations.Help.Minutes,
            moves ? RefugeOf(me, op.Target) : -1, FallBackRefusal(op));
    }

    /// <summary>Decides on the help for the region attacked, in place of what was decided before. It can be changed until the battle begins.</summary>
    /// <param name="forces">By id, each whole.</param>
    /// <param name="reserves">By unit type.</param>
    /// <returns>Why it was refused, or null if it was taken.</returns>
    public string? Answer(IReadOnlyList<int> forces, int[] reserves)
    {
        if (AnswerRefusal(forces, reserves) is { } no) return no;
        State.Battle!.Help = forces.Count == 0 && reserves.Sum() == 0 ? null : new HelpStore { Forces = forces.ToList(), Reserves = (int[])reserves.Clone() };
        return null;
    }

    string? AnswerRefusal(IReadOnlyList<int> forces, int[] reserves)
    {
        if (BattleOperation is not { } op || PlayerAttacks) return "There is no attack to answer";
        if (State.Battle!.Begun) return "The battle has begun";
        if (forces.Distinct().Count() != forces.Count) return "Each force can come only once";
        var options = HelpOptions(op);
        foreach (int id in forces)
        {
            if (options.FirstOrDefault(o => o.Force == id) is not { } option) return "That force isn't next door";
            if (option.Refusal != null) return option.Refusal;
        }
        var pool = State.Nations[State.PlayerNation].Pool;
        if (reserves.Length != pool.Length || reserves.Any(r => r < 0)) return "Say which reserves";
        if (reserves.Sum() == 0) return null;
        if (ReservesRefusal(op) is { } closed) return closed;
        return Enumerable.Range(0, pool.Length).Any(u => reserves[u] > pool[u]) ? "There aren't that many reserves" : null;
    }

    /// <summary>The chance that the region holds with some help, going by what the player has seen of the enemy. 0 when there is no attack to answer.</summary>
    public float HoldChance(IReadOnlyList<int> forces, int[] reserves) =>
        BattleOperation is { } op && !PlayerAttacks ? HoldChance(op, new HelpStore { Forces = forces.ToList(), Reserves = reserves }) : 0;

    /// <summary>
    /// Gives the region up without a fight and goes on with the turn: its forces fall back next door and the enemy takes it. From a raid nobody
    /// has to leave, but the raiders do what they came for.
    /// </summary>
    /// <returns>Why it can't be done, or null if it was.</returns>
    public string? FallBack()
    {
        if (BattleOperation is not { } op || PlayerAttacks) return "There is no attack to answer";
        if (FallBackRefusal(op) is { } no) return no;
        AfterBattle(null, givenUp: true);
        return null;
    }

    string? FallBackRefusal(OperationStore op)
    {
        if (State.Battle!.Begun) return "The battle has begun";
        if (State.Regions[op.Target].Controller != State.PlayerNation) return "Only land you hold yourself can be given up";
        return op.Kind != OperationKind.Raid && State.Forces.Any(f => f.Region == op.Target && f.Nation == State.PlayerNation) && RefugeOf(State.PlayerNation, op.Target) < 0
            ? "The forces there have nowhere to go" : null;
    }

    // ---- What could come ----

    /// <summary>The nation that can send help to a region attacked, or -1: the major one that holds it, or that has forces there with an ally. Local nations send none.</summary>
    int AnswererOf(OperationStore op)
    {
        int holder = State.Regions[op.Target].Controller, side = SideOf(holder);
        return side >= 0 && (side == holder || State.Forces.Exists(f => f.Nation == side && f.Region == op.Target)) ? side : -1;
    }

    /// <summary>Every force of the attacked side's next door, those that can come first.</summary>
    internal List<HelpOption> HelpOptions(OperationStore op)
    {
        int nation = AnswererOf(op);
        if (nation < 0) return new();
        var near = Data.Theater.Regions[op.Target].Neighbors;
        return State.Forces.Where(f => f.Nation == nation && f.Region >= 0 && near.Contains(f.Region))
            .Select(f => new HelpOption(f.Id, f.Region, (int[])f.Units.Clone(), StrengthOf(f), HelpRefusal(f)))
            .OrderBy(o => o.Refusal != null).ThenByDescending(o => o.Strength).ThenBy(o => o.Force).ToList();
    }

    string? HelpRefusal(Force force)
    {
        if (!MayStartFrom(force.Nation, force.Region)) return "It stands on land that isn't your side's";
        if (force.Fought) return "It has fought this turn";
        if (force.Moved) return "It has moved this turn";
        if (Committed(force)) return "It is taking part in your own operation";
        return StrengthOf(force) <= 0 ? "It has nothing to fight with" : null;
    }

    /// <summary>It is part of an operation of this turn that is still to come.</summary>
    bool Committed(Force force) => State.Nations[force.Nation].Operation is { Kind: not OperationKind.Buildup } next && next.Forces.Contains(force.Id);

    internal string? ReservesRefusal(OperationStore op)
    {
        int nation = AnswererOf(op);
        if (nation < 0) return "Your forces aren't there";
        if (State.Nations[nation].Pool.Sum() == 0) return "There are no reserves";
        return FromHome(nation, op.Target) ? null : "There is no way there from home";
    }

    /// <summary>Whether a region can be reached from a nation's home through land its side holds.</summary>
    bool FromHome(int nation, int region)
    {
        var seen = new HashSet<int> { region };
        var open = new Queue<int>(seen);
        while (open.TryDequeue(out int r))
        {
            if (!Friendly(State.Regions[r].Controller, nation)) continue;
            if (Data.Theater.Regions[r].Entry == nation) return true;
            foreach (int next in Data.Theater.Regions[r].Neighbors) if (seen.Add(next)) open.Enqueue(next);
        }
        return false;
    }

    /// <summary>Where a nation's forces go when they lose a region: to its strongest neighbor on their side, or -1 for nowhere. A local nation's never leave its own land,
    /// not even for an ally's.</summary>
    int RefugeOf(int nation, int region) => Data.Theater.Regions[region].Neighbors
        .Where(r => Friendly(State.Regions[r].Controller, nation) && (Data.Nations[nation].Def.Major || State.Regions[r].Owner == nation))
        .OrderByDescending(r => StrengthOf(ForcesOf(nation, r))).ThenBy(r => r).DefaultIfEmpty(-1).First();

    // ---- What it is worth ----

    /// <summary>The side that defends in a fight that is worked out. Help comes late, so only part of it counts.</summary>
    FightSide Defending(OperationStore op, List<Force> there, List<Force> help)
    {
        var region = State.Regions[op.Target];
        float met = op.Kind == OperationKind.Raid ? Data.Rules.Operations.Raid.Met : 1;
        var all = help.Count == 0 ? there : there.Concat(help).ToList();
        return new FightSide(StrengthOf(there) * met + StrengthOf(help) * Data.Rules.Operations.Help.WorthFor(op.Kind),
            Fed(region.Controller, Sum(all), op.Target, SupplyOf(all)), CoverOf(op.Target, region.Fortification));
    }

    /// <summary>The chance that a region holds, as the side attacked can judge it: from its own forces, and what it has seen of those that come.</summary>
    internal float HoldChance(OperationStore op, HelpStore? help)
    {
        int nation = AnswererOf(op);
        if (nation < 0) return 0;
        var seen = State.Nations[nation].Seen[op.Region];
        float come = seen.Strength;
        if (op.Kind == OperationKind.Raid)
        {
            // It can't tell who comes, but no more than the rules let: as many of its own vehicles as an average one counts for.
            var own = Sum(State.Forces.Where(f => f.Nation == nation)).Select((n, u) => StrengthOf(nation, u) > 0 ? n : 0).ToArray();
            if (own.Sum() > 0) come = Math.Min(come, Data.Rules.Operations.Raid.Vehicles * StrengthOf(nation, own, _ => 1) / own.Sum());
        }
        var coming = (help?.Forces ?? new()).Select(FindForce).OfType<Force>().ToList();
        if (help != null && help.Reserves.Sum() > 0) coming.Add(new Force { Nation = nation, Region = Home, Units = help.Reserves });
        var dice = new Rng(((ulong)(uint)State.Turn << 40) ^ ((ulong)(uint)op.Target << 32) ^ ((ulong)(uint)nation << 48) ^ 0x5bd1e995);
        return 1 - AutoResolve.Forecast(Data.Rules.Combat, new FightSide(come, 1), Defending(op, DefendersOf(op), coming), seen.Error, dice).Chance;
    }

    /// <summary>
    /// The strength an attacker has to expect as help for a region, going by what it has seen next door to it and an allowance for reserves. What it
    /// can't know isn't in it.
    /// </summary>
    internal float HelpExpected(int nation, int target)
    {
        int holder = State.Regions[target].Controller;
        if (!Data.Nations[holder].Def.Major) return 0;
        var rules = Data.Rules.Operations.Help;
        var seen = State.Nations[nation].Seen;
        float SeenIn(int r) => State.Regions[r].Controller == holder && seen[r].Turn >= 0 ? seen[r].Strength : 0;
        return rules.Neighbors * Data.Theater.Regions[target].Neighbors.Sum(SeenIn) + rules.Reserves * Enumerable.Range(0, State.Regions.Count).Sum(SeenIn);
    }

    // ---- Both sides: how it is carried out ----

    /// <summary>What the computer sends when it is attacked; null for nothing, and for a nation that isn't the computer's.</summary>
    HelpStore? ComputersAnswer(OperationStore op)
    {
        int nation = AnswererOf(op);
        if (nation < 0 || State.Nations[nation].Level is not { } level) return null;
        return new StrategicAi(View(nation), Data.Ai.Levels[level], _ => "It isn't the time for orders", why => Report(ReportKind.Reason, nation, note: why)).Answer(op);
    }

    /// <summary>The help that takes part, as forces: those from next door still stand there, and the reserves are a force nowhere yet. The pool has
    /// given them up.</summary>
    List<Force> Muster(OperationStore op, HelpStore? help)
    {
        int nation = AnswererOf(op);
        if (help == null || nation < 0) return new();
        var options = HelpOptions(op).Where(o => o.Refusal == null).Select(o => o.Force).ToHashSet();
        var come = help.Forces.Where(options.Contains).Select(FindForce).OfType<Force>().ToList();
        var pool = State.Nations[nation].Pool;
        var units = pool.Select((n, u) => help.Reserves.Length > u ? Math.Clamp(help.Reserves[u], 0, n) : 0).ToArray();
        if (units.Sum() == 0 || ReservesRefusal(op) != null) return come;
        for (int u = 0; u < units.Length; u++) pool[u] -= units[u];
        var reserves = NewForce(nation, Home);
        reserves.Units = units;
        come.Add(reserves);
        return come;
    }

    /// <summary>The help on its way, as forces that reach the battle later. Each comes as it is; reserves are whole.</summary>
    void BringHelp(BattleSetup setup, OperationStore op, int owner)
    {
        if (State.Battle!.Help is not { } help) return;
        float minutes = Data.Rules.Operations.Help.Minutes;
        void Bring(int[] units, Force? force)
        {
            for (int u = 0; u < units.Length; u++)
                if (units[u] > 0)
                    setup.Forces.Add(new ForceSpec
                    {
                        Owner = owner, Unit = Data.Game.Units[u].Id, Count = units[u], Minutes = minutes,
                        Health = force?.HealthOf(u) ?? 1, Fuel = force?.Fuel ?? 1, Ammunition = force?.Ammunition ?? 1,
                    });
        }
        foreach (var force in help.Forces.Select(FindForce).OfType<Force>()) Bring(force.Units, force);
        Bring(help.Reserves, null);
    }

    /// <summary>Adds what help lost to its nation's side of a result.</summary>
    static void AddHelp(List<SideResult> sides, SideResult help)
    {
        (help.Help, help.Forces) = (help.Forces, new());
        (help.HelpLost, help.HelpWounds) = ((int[])help.UnitsLost.Clone(), (float[])help.Wounds.Clone());
        if (sides.Find(s => s.Nation == help.Nation) is not { } side)
        {
            sides.Add(help);
            return;
        }
        (side.Help, side.HelpLost, side.HelpWounds) = (help.Help, help.HelpLost, help.HelpWounds);
        side.UnitsLost = side.UnitsLost.Zip(help.UnitsLost, (a, b) => a + b).ToArray();
        side.Wounds = side.Wounds.Zip(help.Wounds, (a, b) => a + b).ToArray();
        side.Casualties += help.Casualties;
    }

    /// <summary>After the fight: help stays in a region that was held, and goes back where it came from when it was lost. Either way it has done its part this turn.</summary>
    void Station(List<Force> help, int region, bool held)
    {
        foreach (var force in help)
        {
            force.Moved = force.Fought = true;
            if (force.Units.Sum() == 0) continue;
            bool reserves = force.Region == Home;
            if (!held)
            {
                if (!reserves) continue;
                for (int u = 0; u < force.Units.Length; u++) State.Nations[force.Nation].Pool[u] += force.Units[u];
                State.Forces.Remove(force);
                continue;
            }
            force.Region = region;
            Report(ReportKind.Moved, force.Nation, region, amount: force.Units.Sum());
            // One that is still to attack this turn goes without them: nobody fights twice.
            if (reserves && State.Forces.Where(f => f != force && f.Nation == force.Nation && f.Region == region && !Committed(f)).MaxBy(StrengthOf) is { } there) Merge(there, force);
        }
    }

    // ---- What happened, in order ----

    void Tell(NewsKind kind, int attacker, int defender, int region, int from, bool undefended = false, bool raid = false, bool minor = false, bool played = false, bool helped = false) =>
        State.News.Add(new TurnNews { Kind = kind, Attacker = attacker, Defender = defender, Region = region, From = from, Undefended = undefended, Raid = raid, Minor = minor, Played = played, Helped = helped });
}
