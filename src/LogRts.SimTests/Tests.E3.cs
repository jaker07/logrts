using System.Numerics;
using LogRts.Sim;
using LogRts.Sim.Ai;

namespace LogRts.SimTests;

// Phase 5, E3: the opponent uses electronic warfare.
public static partial class Tests
{
    static readonly string[] Electronics = { "signal_discipline", "sensor_fusion" };

    /// <summary>The same battle with the technologies for jammers and detectors on both sides.</summary>
    static BattleSim Equipped(BattleSim sim)
    {
        sim.State.Setup.Tech = Electronics.ToList();
        sim.State.Setup.EnemyTech = Electronics.ToList();
        return SaveGame.Read(SaveGame.Write(sim), Data);
    }

    static List<SignalContact> LocatedBy(BattleSim sim) => sim.Commanders[0].Electronic.Located(Data.AiRules.Electronic.RaidError);

    /// <summary>One it can't see, but whose place two detectors give away.</summary>
    static int Overheard(BattleSim sim, string type, Vector2 at)
    {
        int id = Add(sim, type, Owners.Player, Open(sim, at));
        foreach (int side in new[] { -1, 1 }) Add(sim, "signals_vehicle", Owners.Enemy, Open(sim, at + Vector2.Normalize(HomeOf(sim, Owners.Enemy) - at) * 600 + new Vector2(side * 60, 0)));
        Run(sim, 1.5f);
        Check(!Get(sim, id).Spotted, "it is in plain view: this test shows nothing");
        return id;
    }

    public static void ItsJammerGoesWithTheAssault()
    {
        var sim = Equipped(Mustering());
        var c = sim.Commanders[0];
        var depot = ShownDepot(sim, 750);
        var force = MainGroup(sim, 4, Before(sim, Owners.Enemy, 70), 5, "mobile_command_post");
        // Those that no group has yet find their own way into the main force.
        int jammer = Add(sim, "jammer_vehicle", Owners.Enemy, Before(sim, Owners.Enemy, 60)), detector = Add(sim, "signals_vehicle", Owners.Enemy, Before(sim, Owners.Enemy, 50));
        Run(sim, 3);
        Check(Get(sim, jammer).Company == 4 && Get(sim, detector).Company == 4, "they join no group");
        Check(Get(sim, jammer).Silent && sim.Jamming(Owners.Enemy).Count == 0, "it transmits at home, with nobody there");
        // A guard for the depot, close by it.
        var guard = Several(sim, "main_battle_tank", 2, Open(sim, depot.Center + new Vector2(30, 0)), Owners.Player);
        var op = AssaultOn(sim, depot, 4);
        Until(sim, 200, () => op.Phase == OperationPhase.Approach, OpText(sim, op));
        Check(op.Units.Contains(jammer) && op.Units.Contains(detector), "they stay at home");
        Until(sim, 300, () => { if (op.Phase == OperationPhase.Approach && !force.Exists(id => sim.UnitIndex(id) >= 0 && Get(sim, id).Engaged)) Check(Get(sim, jammer).Silent, "it transmits on the way"); return !Get(sim, jammer).Silent; },
            $"it never transmits: {OpText(sim, op)}");
        Check(force.Exists(id => sim.UnitIndex(id) >= 0 && Get(sim, id).Engaged) || op.Phase == OperationPhase.Strike, $"it transmits before the fight: {op.Phase}");

        // Drones on their way to it silence it, until they are gone.
        var at = Get(sim, jammer).Pos;
        for (int i = 0; i < 2; i++) sim.Launch(Data.Unit("drone_launcher"), Owners.Player, at + new Vector2(120, i * 5), at + new Vector2(400, 0));
        Run(sim, 1.5f);
        Check(sim.UnitIndex(jammer) >= 0 && Get(sim, jammer).Silent, $"it goes on transmitting with drones about: {LogText(sim)}");

        // What it makes: some of both on every level but easy, and only out of plenty.
        foreach (string level in new[] { "easy", "normal", "hard" })
        {
            var at_ = Equipped(Mustering(level));
            var commander = at_.Commanders[0];
            Fighting(at_, 4, Before(at_, Owners.Enemy, 70), Data.AiRules.Electronic.FightingFrom);
            Run(at_, 1);
            var stock = HqOf(at_, Owners.Enemy).Stock;
            Array.Fill(stock, 500);
            Want? Next() => commander.Electronic.Wanted(commander.Quartermaster);
            Check(Next()?.Type == (level == "easy" ? null : Data.Unit("jammer_vehicle")), $"on {level} it wants {Next()?.Type}");
            if (level == "easy") continue;
            CommanderOf(at_).JammedAt = at_.State.Tick;
            Check(Next()?.Type == Data.Unit("signals_vehicle"), "it doesn't look for what jams it");
            stock[Data.Good("electronics")] = 10;
            Check(Next() == null, "it would spend its last electronics on one");
        }

        // Without the technologies it wants neither, and so never waits for one.
        var plain = Mustering();
        Fighting(plain, 4, Before(plain, Owners.Enemy, 70), Data.AiRules.Electronic.FightingFrom);
        Run(plain, 1);
        Array.Fill(HqOf(plain, Owners.Enemy).Stock, 500);
        Check(plain.Commanders[0].Electronic.Wanted(plain.Commanders[0].Quartermaster) == null, "it wants one it can't make");
    }

    public static void ItShootsAtWhatJamsItFirst()
    {
        var sim = Equipped(Mustering());
        ClearTrees(sim);
        MainGroup(sim, 4, Before(sim, Owners.Enemy, 70), 3);
        int theirs = Add(sim, "jammer_vehicle", Owners.Player, Before(sim, Owners.Enemy, 230));
        // Kept whole, or it wouldn't outlive the first shots.
        void Look() { for (int i = 0; i < 20; i++) { sim.State.Units[sim.UnitIndex(theirs)].Health = 1; sim.Tick(); } }
        Look();
        var c = sim.Commanders[0];
        var line = c.View.Own.Where(u => u.Company == 4 && sim.IsArmed(u)).ToList();
        Check(CommanderOf(sim).JammedAt > 0, "it doesn't notice that it is jammed");
        Check(c.Electronic.Culprit(line)?.Id == theirs, "it doesn't know what jams it");
        sim.SetSilent(new[] { theirs }, true, Owners.Player);
        Look();
        Check(c.Electronic.Culprit(line) == null, "it goes for a jammer that does it no harm");
    }

    public static void ItHuntsWhatItHasLocated()
    {
        var sim = Equipped(Raiding(0).Sim);
        CommanderOf(sim).Trucks.Clear();
        int post = Overheard(sim, "mobile_command_post", Before(sim, Owners.Player, 700));
        var op = RaidOf(sim, 30);
        Check(op.Signal != 0 && Vector2.Distance(op.Target, Get(sim, post).Pos) < 5, $"it raids {op.Why}");
        // It has driven on by the time they come: they follow what the detectors hear.
        sim.State.Units[sim.UnitIndex(post)].Pos = Open(sim, Get(sim, post).Pos + new Vector2(60, 40));
        Run(sim, 2);
        Check(Vector2.Distance(op.Target, Get(sim, post).Pos) < 5 && op.Waypoints[^1] == op.Target, "they go to where it was");

        // Drones go for one in their range, though nobody sees it.
        var drones = Equipped(Mustering());
        int jammer = Overheard(drones, "jammer_vehicle", Before(drones, Owners.Enemy, 850));
        int launcher = Add(drones, "drone_launcher", Owners.Enemy, Open(drones, Before(drones, Owners.Enemy, 430)));
        drones.State.Units[drones.UnitIndex(launcher)].Drones = 4;
        Run(drones, 2.5f);
        Check(drones.State.Drones.Count > 0 && drones.State.Drones.All(d => d.Owner == Owners.Enemy && Vector2.Distance(d.Area, Get(drones, jammer).Pos) < 5), $"no drones went for it: {LogText(drones)}");
        Until(drones, 25, () => drones.UnitIndex(jammer) < 0, "the drones didn't find it");
    }

    public static void ItKnowsOnlyWhatItsDetectorsFound()
    {
        // One that transmits far from anyone, and one that doesn't: without a detector there is no telling them apart.
        string Did(bool silent)
        {
            var sim = Equipped(Mustering());
            int id = Add(sim, "jammer_vehicle", Owners.Player, Before(sim, Owners.Player, 700));
            sim.SetSilent(new[] { id }, silent, Owners.Player);
            Run(sim, 15);
            Check(!Get(sim, id).Spotted && sim.Commanders[0].View.Signals.Count == 0 && LocatedBy(sim).Count == 0, "it knows of one that nobody has found");
            return System.Text.Json.JsonSerializer.Serialize(CommanderOf(sim), new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
        }
        Check(Did(true) == Did(false), "it acted on a transmitter it hasn't located");

        // With detectors it is a place, on normal only after the time it takes to react, and gone again some time after it falls silent.
        var heard = Equipped(Mustering("normal"));
        var c = heard.Commanders[0];
        int jammer = Overheard(heard, "jammer_vehicle", Before(heard, Owners.Player, 700));
        Check(c.View.Signals.Count > 0 && LocatedBy(heard).Count == 0, "it reacts at once");
        Until(heard, 20, () => LocatedBy(heard).Count == 1, "it never reacts");
        Check(LocatedBy(heard)[0].Id == jammer, "it has located something else");
        heard.SetSilent(new[] { jammer }, true, Owners.Player);
        Run(heard, Data.AiRules.Electronic.FreshSeconds + 2);
        Check(LocatedBy(heard).Count == 0, "it still goes by the old place");

        // A detector hears the headquarters too, and the command post beside it: that is no news, and nothing to raid.
        var home = Equipped(Mustering());
        Add(home, "signals_vehicle", Owners.Enemy, Before(home, Owners.Player, 450));
        Run(home, 1.5f);
        Check(home.Commanders[0].View.Signals.Count > 0 && LocatedBy(home).Count == 0, "it means to raid the headquarters for its radio");

        // And on easy it makes nothing of what a captured one hears.
        var easy = Equipped(Mustering("easy"));
        Overheard(easy, "jammer_vehicle", Before(easy, Owners.Player, 700));
        Run(easy, 1);
        Check(easy.Commanders[0].View.Signals.Count > 0 && LocatedBy(easy).Count == 0, "on easy it uses electronic warfare");
    }
}
