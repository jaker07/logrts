using System.Numerics;
using LogRts.Sim;
using LogRts.Sim.Ai;

namespace LogRts.SimTests;

// Phase 5, C1: a commander that knows the goal.
public static partial class Tests
{
    /// <summary>A battle with a goal in which the enemy has no vehicles yet and nothing it wants, so that a test chooses its army.</summary>
    static BattleSim WithGoal(int attacker, float minutes, int raid = 0)
    {
        var setup = Steady();
        setup.Region.ExactDeposits = true;
        setup.Goal = new GoalSpec { Attacker = attacker, Minutes = minutes, Raid = raid };
        setup.PlayerRaided = raid > 0 && attacker == Owners.Enemy;
        setup.Forces.RemoveAll(f => f.Owner == Owners.Enemy && Data.Units[Data.Unit(f.Unit)].Role is not ("engineer" or "logistics"));
        // A raid is over once the vehicles it came with are gone, so those have to be there from the start.
        if (raid > 0) setup.Forces.Add(new ForceSpec { Owner = attacker, Unit = "main_battle_tank", Count = 6 });
        for (int i = 0; i < (raid > 0 ? 4 : 0); i++)
            setup.Buildings.Add(new BuildingSpec { Owner = Owners.Other(attacker), Type = "depot", At = 0.32f - 0.07f * (i % 2), Side = -0.3f + 0.2f * i });
        var sim = BattleSim.New(Data, setup);
        CommanderOf(sim).Wants.Clear();
        return sim;
    }

    static void GoTo(BattleSim sim, float seconds) => sim.State.Tick = (long)(seconds / BattleSim.TickSeconds);
    static List<Operation> Attacks(BattleSim sim) => CommanderOf(sim).Operations.Where(o => o.Kind is OperationKind.Assault or OperationKind.Raid).ToList();

    public static void WithoutAGoalItPlaysAsBefore()
    {
        // Figures for the roles, or none at all: without a goal nobody may read them, neither early nor in the final push.
        var bare = GameData.LoadFrom(DataDir);
        Check(bare.AiRules.Roles.Count == 4, $"{bare.AiRules.Roles.Count} roles");
        bare.AiRules.Roles.Clear();
        byte[] Play(GameData data, GoalSpec? goal)
        {
            var setup = Steady();
            setup.Goal = goal;
            var sim = BattleSim.New(data, setup);
            var c = sim.Commanders[0];
            if (goal == null) Check(c.View.Mission is { Name: "", AllIn: false, PaysOff: true, SecondsToLast: null } && c.View.Mission.Room(100) == 1 && c.View.Mission.Groups == data.AiRules.Forces.Groups, "it has a mission without a goal");
            Run(sim, 11);
            GoTo(sim, data.AiRules.Pacing.PushMinute * 60);
            Run(sim, 11);
            Check(goal != null || c.View.Pushing, "no final push");
            return SaveGame.Write(sim);
        }
        var with = Play(Data, null);
        Check(with.SequenceEqual(Play(bare, null)), "it reads a role's figures without having a goal");
        Check(!with.SequenceEqual(Play(Data, new GoalSpec { Attacker = Owners.Enemy, Minutes = 90 })), "with a goal it plays the same: this test shows nothing");
    }

    public static void AnAttackerLeavesInTime()
    {
        var sim = WithGoal(Owners.Enemy, 45);
        var c = sim.Commanders[0];
        var role = Data.AiRules.Roles["attacker"];
        MainGroup(sim, 4, Before(sim, Owners.Enemy, 70), 3);
        Run(sim, 2);
        Check(c.View.Mission is { Attacks: true, AllIn: false }, $"plays as '{c.View.Mission.Name}'");

        // Too weak for the headquarters, which it knows of though nobody has seen it: it builds up and waits.
        GoTo(sim, 15 * 60);
        Run(sim, 11);
        Check(Attacks(sim).Count == 0 && c.Assaults.Plan(out string shortfall) == null && shortfall.Contains("their headquarters"), $"attacks far too weak, or doesn't know why not: {LogText(sim)}");

        // Its last hour: everything goes, in time to get there and to fight.
        GoTo(sim, sim.State.Tick * BattleSim.TickSeconds + c.View.Mission.SecondsToLast!.Value - 1);
        Run(sim, 2);
        Check(c.View.Mission.ToTheEnd == true || c.View.Mission.SecondsToLast < 2, "its last hour hasn't come");
        Until(sim, role.PrepareMinutes * 60, () => Attacks(sim).Exists(o => o.Phase == OperationPhase.Approach), $"never left: {LogText(sim)}");
        var op = Attacks(sim).Single(o => o.Kind == OperationKind.Assault);
        Check(Vector2.Distance(op.Target, HomeOf(sim, Owners.Player)) < 30, "it doesn't go for the headquarters");
        float drive = Vector2.Distance(c.View.Home, c.View.EnemyHome) * Data.AiRules.Assaults.Detour / role.Pace;
        Check(c.View.SecondsLeft >= drive + role.StrikeMinutes * 60, $"with {c.View.SecondsLeft:0} s left it is too late");
        // Nothing calls it back, and nothing is begun that would come too late.
        Several(sim, "main_battle_tank", 6, Before(sim, Owners.Enemy, 330), Owners.Player);
        Run(sim, 12);
        Check(op.Phase is OperationPhase.Approach or OperationPhase.Strike, $"it turned back: {OpText(sim, op)}");
        GoTo(sim, (45 - role.PaybackMinutes) * 60 + 1);
        c.Quartermaster.Ask(new Want { Kind = WantKind.Building, Type = Data.Building("steel_mill"), Reason = "a test" });
        Check(CommanderOf(sim).Wants.Count == 0, "it still wants a steel mill");
    }

    public static void ALargeForceDoesntWaitForItself()
    {
        // As many as a campaign brings: in formation some of them always stand outside the circle in which a force counts as there.
        var sim = WithGoal(Owners.Enemy, 45);
        foreach (int company in new[] { 4, 5 }) MainGroup(sim, company, Before(sim, Owners.Enemy, 60 + company * 12), 22);
        var c = sim.Commanders[0];
        GoTo(sim, c.View.Mission.SecondsToLast!.Value + 1);
        Until(sim, 240, () => Attacks(sim).Exists(o => o.Phase == OperationPhase.Approach), $"never left: {LogText(sim)}");
        var op = Attacks(sim).Single(o => o.Phase == OperationPhase.Approach);
        Check(op.SetOut >= 40, $"only {op.SetOut} set out");
        // It has come to a stop at its first waypoint, two thirds of it within the circle and the rest just outside.
        int first = op.NextWaypoint;
        float reach = Data.AiRules.Assaults.Reached * c.View.Mission.Room(op.SetOut);
        for (int i = 0, n = 0; i < sim.State.UnitCount; i++)
        {
            ref var u = ref sim.State.Units[i];
            if (!op.Units.Contains(u.Id)) continue;
            float angle = n * 2.4f, away = n++ % 3 == 0 ? reach * 1.3f : reach * 0.7f;
            u.Pos = op.Waypoints[first] + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * away;
            u.Mode = UnitMode.Idle;
            u.Order = UnitOrder.None;
            u.Speed = 0;
        }
        op.OrderedAt = sim.State.Tick - 200;
        Run(sim, 1.2f);
        Check(op.NextWaypoint == first + 1, $"it stands at waypoint {op.NextWaypoint} of {op.Waypoints.Count}: {OpText(sim, op)}");
    }

    public static void TheRegionsWorksDontStandInForTheOpening()
    {
        List<Want> Opening(bool works, out BattleSim sim)
        {
            var setup = Steady();
            setup.Commanders[0].Opening = "standard";
            if (works)
                foreach (string type in new[] { "depot", "steel_mill", "refinery" })
                    setup.Structures.Add(new StructureSpec { Owner = Owners.Enemy, Type = type, Tag = "site:" + type, At = 0.7f, Side = 0.2f });
            sim = BattleSim.New(Data, setup);
            Run(sim, 3);
            return CommanderOf(sim).Wants.Where(w => w.Opening).ToList();
        }
        string Names(List<Want> wants) => string.Join(", ", wants.Where(w => w.Kind == WantKind.Building).Select(w => Data.Buildings[w.Type].Id));
        var plain = Opening(false, out _);
        var with = Opening(true, out var sim);
        Check(sim.State.Structures.Count == 3 && sim.State.Structures.All(s => sim.FindBuilding(s.Id) is { Owner: Owners.Enemy, Complete: true }), "the works don't stand");
        Check(Names(plain).Contains("steel_mill") && Names(with) == Names(plain), $"with the works it means to build {Names(with)}, without {Names(plain)}");
    }

    public static void ADefenderKeepsItsArmyHome()
    {
        var sim = WithGoal(Owners.Player, 90);
        var c = sim.Commanders[0];
        var depot = PlayerDepot(sim, Before(sim, Owners.Enemy, 750));
        Show(sim, depot);
        foreach (int company in new[] { 4, 5 }) MainGroup(sim, company, Before(sim, Owners.Enemy, 40 + company * 15), 4);
        Several(sim, "recon_vehicle", 6, Before(sim, Owners.Enemy, 60));
        GoTo(sim, 30 * 60);
        Run(sim, 12);
        // Strong enough for the depot, and in an even battle it would go: here it only has to hold.
        Check(c.Assaults.Plan(out string shortfall)?.Target.Building == depot.Id, $"it isn't strong enough to begin with: {shortfall}");
        Check(Attacks(sim).Count == 0 && c.Strategist.Last.Any(r => r.Why.Contains("only has to hold")), $"it left: {LogText(sim)}");

        // A part of their army as strong as its own is still no reason to go; a beaten one is.
        CommanderOf(sim).EnemyMost = c.Strength.Of(c.View.Own);
        CommanderOf(sim).EnemyMostAt = sim.State.Tick;
        Run(sim, 11);
        Check(Attacks(sim).Count == 0, $"it threw itself at an army as strong as itself: {LogText(sim)}");
        CommanderOf(sim).EnemyMost = Data.AiRules.Strategist.DefendLeast + 1;
        // It keeps the stance it is in for a while first.
        Until(sim, Data.AiRules.Strategist.HoldSeconds + 10, () => Attacks(sim).Exists(o => o.Kind == OperationKind.Assault), $"clearly stronger, it still stays: {LogText(sim)}");
        Check(Attacks(sim).All(o => o.Kind != OperationKind.Raid), "it raids");
    }

    public static void ARaiderGoesForTheBases()
    {
        var sim = WithGoal(Owners.Enemy, 30, raid: 3);
        var c = sim.Commanders[0];
        var bases = Bases(sim);
        var raiders = sim.State.Units.Take(sim.State.UnitCount).Where(u => u.Owner == Owners.Enemy && sim.IsArmed(u)).Select(u => u.Id).ToList();
        GoTo(sim, Data.AiRules.Difficulties["exact"].FirstAssaultMinute * Data.AiRules.Roles["raider"].FirstAssault * 60);
        Until(sim, 100, () => Attacks(sim).Count > 0, $"it doesn't leave: {LogText(sim)}");

        // It knows of none yet, so it goes to look for them, and is told nothing it hasn't seen.
        var op = Attacks(sim).Single();
        Check(op.TargetBuilding == 0 && c.View.Mission.Search.Any(p => Vector2.Distance(p, op.Target) < 1), "it goes for something it can't know of");
        Check(raiders.All(id => Get(sim, id).Company == 4), "some of the raiders are left out");
        // One that a scout sees becomes the target; the headquarters doesn't, though it is known too.
        Show(sim, bases[0]);
        Show(sim, HqOf(sim, Owners.Player));
        Run(sim, 2);
        Check(op.TargetBuilding == bases[0].Id && op.Phase < OperationPhase.Withdraw, $"it doesn't turn to the base it has found: {OpText(sim, op)}");
        Check(c.Targets.All(c.View.Home).All(t => bases.Exists(b => b.Id == t.Building)), "it would go for something that doesn't count");
        // Nor does the base of the region's own industry.
        Show(sim, bases[1]);
        Run(sim, 2);
        Check(c.Targets.All(c.View.Home).Exists(t => t.Building == bases[1].Id), "it doesn't know of the second base");
        sim.State.Structures.Add(new PlacedStructure { Id = bases[1].Id });
        Check(!c.Targets.All(c.View.Home).Exists(t => t.Building == bases[1].Id), "it would go for the site's own base");
        sim.State.Structures.Clear();
        // No economy, and home before nothing is left.
        c.Quartermaster.Ask(new Want { Kind = WantKind.Unit, Type = Data.Unit("main_battle_tank"), Count = 99, Reason = "a test" });
        Check(CommanderOf(sim).Wants.Count == 0, "it wants to build");
        Until(sim, 120, () => op.Phase == OperationPhase.Approach, $"never set out: {OpText(sim, op)}");
        Destroy(sim, raiders.Take(4));
        Run(sim, 3);
        Check(op.Phase >= OperationPhase.Withdraw && LogText(sim).Contains("too few are left"), $"with a third of its force it stays: {OpText(sim, op)}");
        var copy = SaveGame.Read(SaveGame.Write(sim), Data);
        Run(sim, 5);
        Run(copy, 5);
        Check(SaveGame.Write(sim).SequenceEqual(SaveGame.Write(copy)), "a loaded raid goes on differently");
    }
}
