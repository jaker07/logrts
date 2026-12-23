using System.Numerics;
using LogRts.Sim;
using LogRts.Sim.Ai;

namespace LogRts.SimTests;

// Phase 5, E1: jammers, signals detection and silent mode.
public static partial class Tests
{
    /// <summary>Open ground where the network is what the rules make of it. With equal sides the enemy needs one too.</summary>
    static BattleSim Airwaves(bool equal = true)
    {
        var sim = Bare();
        sim.FullCoverage = false;
        sim.State.Setup.EqualSides = equal;
        return sim;
    }

    static int Drop(BattleSim sim, string type, int owner, float along, float side = 0) => Add(sim, type, owner, FromHq(sim, along, side));

    static float Driven(BattleSim sim, int id, float seconds)
    {
        var from = Get(sim, id).Pos;
        Check(sim.MoveUnits(new[] { id }, Open(sim, from + new Vector2(0, from.Y > 500 ? -200 : 200)), Get(sim, id).Owner) == null, "couldn't be sent off");
        Run(sim, seconds);
        return Vector2.Distance(from, Get(sim, id).Pos);
    }

    public static void AJammerCutsTheEnemysNetwork()
    {
        var sim = Airwaves();
        int post = Drop(sim, "mobile_command_post", Owners.Enemy, 800);
        int robot = Drop(sim, "armed_robot", Owners.Enemy, 800, 40), clear = Drop(sim, "armed_robot", Owners.Enemy, 800, -200);
        Run(sim, 1);
        Check(Get(sim, robot).Linked && Get(sim, clear).Linked, "no network to take away");
        int jammer = Drop(sim, "jammer_vehicle", Owners.Player, 800, 240);
        sim.Launch(Data.Unit("drone_launcher"), Owners.Enemy, Get(sim, robot).Pos, Get(sim, robot).Pos);
        Run(sim, 1);
        Check(!Get(sim, robot).Linked && sim.IsJammed(Get(sim, robot)) && sim.IsOutOfNetwork(Get(sim, robot)), "a robot in the circle is still linked");
        Check(!Get(sim, post).Linked, "the command post itself is in the circle");
        Check(Get(sim, clear).Linked && !sim.IsJammed(Get(sim, clear)), "one outside the circle lost the network too");
        Check(sim.State.Drones.Count == 1 && !sim.State.Drones[0].Linked, "a drone in the circle kept its link");
        Check(sim.Jamming(Owners.Player).Count == 1 && sim.KnownEnemyJamming(Owners.Enemy).Count() == (Get(sim, jammer).Spotted ? 1 : 0), "who knows of the jamming");

        // It crawls while it jams.
        var other = Airwaves();
        int silent = Drop(other, "jammer_vehicle", Owners.Player, 200), working = Drop(other, "jammer_vehicle", Owners.Player, 200, 60);
        other.SetSilent(new[] { silent }, true, Owners.Player);
        float fast = Driven(other, silent, 8), slow = Driven(other, working, 8);
        Check(slow < fast * 0.6f && slow > 0, $"a jamming jammer drove {slow:0} m, a silent one {fast:0} m");

        // A scripted enemy is always linked.
        var scripted = Airwaves(equal: false);
        int theirs = Drop(scripted, "armed_robot", Owners.Enemy, 800);
        Drop(scripted, "jammer_vehicle", Owners.Player, 800, 200);
        Run(scripted, 1);
        Check(Get(scripted, theirs).Linked && !scripted.IsJammed(Get(scripted, theirs)), "a scripted enemy was cut off");

        // Both are made at a vehicle plant and belong in companies, and neither counts in a fight.
        foreach (string id in new[] { "jammer_vehicle", "signals_vehicle" })
        {
            var def = Data.Units[Data.Unit(id)];
            Check(Data.Buildings[Data.Building("vehicle_plant")].Produces.Contains(id), $"{id} can't be made");
            Check(def.Weapon == null && def.Drones == null && def.Crew > 0 && def.Cost.Count > 0 && def.Drive.Supply == "fuel", $"{id}'s figures");
            Check(Strength.Full(sim.StatsFor(Owners.Player).Units[Data.Unit(id)], Data) == 0, $"{id} counts in a computed fight");
            Check(sim.IsSupport(Data.Unit(id)) && sim.CompanyLimit(Data.Unit(id)) < int.MaxValue, $"{id} has no place in a company");
        }
        Check(sim.FormCompany(1, new[] { jammer, Drop(sim, "signals_vehicle", Owners.Player, 500) }, Owners.Player) && sim.CompanyMembers(1, Owners.Player).Count == 2, "no company of them");
    }

    public static void ItLeavesItsOwnAlone()
    {
        var sim = Airwaves();
        Drop(sim, "mobile_command_post", Owners.Player, 800);
        int robot = Drop(sim, "armed_robot", Owners.Player, 800, 40);
        Drop(sim, "jammer_vehicle", Owners.Player, 800, 80);
        sim.Launch(Data.Unit("drone_launcher"), Owners.Player, Get(sim, robot).Pos, Get(sim, robot).Pos);
        Run(sim, 1);
        Check(Get(sim, robot).Linked && !sim.IsJammed(Get(sim, robot)), "its own robot was cut off");
        Check(sim.State.Drones.Count == 1 && sim.State.Drones[0].Linked, "its own drone lost the link");
        Check(sim.MoveUnits(new[] { robot }, FromHq(sim, 700, 0), Owners.Player) == null, "its own robot takes no orders");
    }

    public static void ATransmitterIsLocated()
    {
        var sim = Airwaves();
        int post = Drop(sim, "mobile_command_post", Owners.Enemy, 850);
        Drop(sim, "signals_vehicle", Owners.Player, 250);
        var truth = Get(sim, post).Pos;
        Trees(sim, Vector2.Lerp(truth, FromHq(sim, 250, 0), 0.5f));
        Run(sim, 2);
        var heard = sim.SignalsOf(Owners.Player).ToList();
        Check(heard.Count == 1, $"{heard.Count} places heard");
        var rough = heard[0];
        Check(!rough.Exact && rough.Id == 0 && rough.Type == -1 && !rough.Building && rough.Live, "one detector said what it is");
        float off = Vector2.Distance(rough.Pos, truth);
        Check(rough.Error >= Data.Rules.Signals.LeastError && off > 1 && off <= rough.Error, $"{off:0} m off, within {rough.Error:0} m");
        Check(!sim.SignalsOf(Owners.Enemy).Any(), "a side without detectors heard something");
        var view = new SideView(sim, Owners.Player);
        Check(view.Signals.Count == 1 && !view.Signals[0].Exact, "the commander reads something else");

        // A second detector places it.
        int second = Drop(sim, "signals_vehicle", Owners.Player, 500, 250);
        Run(sim, 1);
        var exact = sim.SignalsOf(Owners.Player).Single();
        Check(exact.Exact && exact.Error == 0 && exact.Id == post && exact.Type == Data.Unit("mobile_command_post") && exact.Number == rough.Number, "two detectors don't place it");
        Check(Vector2.Distance(exact.Pos, truth) < 1, "the exact place is wrong");

        // Falling silent leaves the last place, growing old, and then nothing.
        sim.SetSilent(new[] { post }, true, Owners.Enemy);
        Run(sim, 10);
        var old = sim.SignalsOf(Owners.Player).Single();
        Check(!old.Live && old.Age >= 8, $"still live, {old.Age:0.0} s old");
        Run(sim, Data.Rules.Signals.ForgetSeconds);
        Check(!sim.SignalsOf(Owners.Player).Any(), "never forgotten");

        // So does one detector that has moved on; and a launcher is heard only while its drones fly.
        var moved = Airwaves();
        int launcher = Drop(moved, "drone_launcher", Owners.Enemy, 850), ear = Drop(moved, "signals_vehicle", Owners.Player, 350);
        Run(moved, 1);
        Check(!moved.SignalsOf(Owners.Player).Any(), "a launcher with nothing in the air was heard");
        moved.Launch(Data.Unit("drone_launcher"), Owners.Enemy, Get(moved, launcher).Pos, Get(moved, launcher).Pos, launcher);
        Run(moved, 1);
        Check(!moved.SignalsOf(Owners.Player).Single().Exact, "a launcher with drones up isn't a rough place");
        moved.State.Units[moved.UnitIndex(ear)].Pos = FromHq(moved, 350, Data.Rules.Signals.MoveOn + 40);
        Run(moved, 1);
        Check(moved.SignalsOf(Owners.Player).Single() is { Exact: true } fix && fix.Id == launcher, "having moved on didn't place it");

        // A headquarters is heard too.
        var home = Airwaves();
        Drop(home, "signals_vehicle", Owners.Enemy, 600);
        Run(home, 1);
        Check(home.SignalsOf(Owners.Enemy).Single() is { Exact: false }, "the headquarters isn't heard");
        Drop(home, "signals_vehicle", Owners.Enemy, 600, 100);
        Run(home, 1);
        Check(home.SignalsOf(Owners.Enemy).Single() is { Building: true } hq && hq.Id == Hq(home).Id, "nor placed");
    }

    public static void SilentIsHiddenAndUseless()
    {
        var sim = Airwaves();
        int post = Drop(sim, "mobile_command_post", Owners.Enemy, 800), jammer = Drop(sim, "jammer_vehicle", Owners.Enemy, 800, 60);
        int robot = Drop(sim, "armed_robot", Owners.Enemy, 800, 30), mine = Drop(sim, "armed_robot", Owners.Player, 800, 240);
        Drop(sim, "signals_vehicle", Owners.Player, 350);
        Run(sim, 1);
        Check(sim.SignalsOf(Owners.Player).Count() == 2 && Get(sim, robot).Linked && sim.IsJammed(Get(sim, mine)), "not transmitting to begin with");

        Check(sim.SetSilent(new[] { Drop(sim, "main_battle_tank", Owners.Player, 100) }, true, Owners.Player) != null, "a tank was silenced");
        Check(sim.SetSilent(new[] { post, jammer }, true, Owners.Player) != null, "the other side's were silenced");
        Check(sim.SetSilent(new[] { post, jammer }, true, Owners.Enemy) == null, "they can't be silenced");
        Run(sim, 2);
        Check(!sim.IsTransmitting(Get(sim, post)) && !sim.IsTransmitting(Get(sim, jammer)), "still transmitting");
        Check(sim.SignalsOf(Owners.Player).All(s => !s.Live), "a silent one was heard");
        Check(!Get(sim, robot).Linked, "a silent command post still provides network");
        Check(!sim.IsJammed(Get(sim, mine)) && sim.Jamming(Owners.Enemy).Count == 0, "a silent jammer still jams");

        sim.SetSilent(new[] { post, jammer }, false, Owners.Enemy);
        Run(sim, 1);
        Check(Get(sim, robot).Linked && sim.IsJammed(Get(sim, mine)) && sim.SignalsOf(Owners.Player).Count(s => s.Live) == 2, "they don't come back");
    }

    public static void JammedRobotsKeepTheirLastOrders()
    {
        var sim = Airwaves(equal: false);
        int robot = Drop(sim, "armed_robot", Owners.Player, 100), tank = Drop(sim, "main_battle_tank", Owners.Player, 140, 30);
        Run(sim, 1);
        var target = FromHq(sim, 330, 0);
        Check(sim.MoveUnits(new[] { robot }, target, Owners.Player) == null, "no order before the jamming");
        Run(sim, 2);
        Drop(sim, "jammer_vehicle", Owners.Enemy, 200, 180);
        Run(sim, 1);
        Check(sim.IsJammed(Get(sim, robot)) && Get(sim, robot).Mode == UnitMode.Moving, "not jammed on its way");
        Check(sim.MoveUnits(new[] { robot }, FromHq(sim, 60, 0), Owners.Player) != null, "it took a new order");
        Check(sim.MoveUnits(new[] { tank }, FromHq(sim, 160, 30), Owners.Player) == null, "a crewed vehicle takes none");
        Run(sim, 40);
        Check(Vector2.Distance(Get(sim, robot).Pos, target) < 5, $"{Vector2.Distance(Get(sim, robot).Pos, target):0} m short of where it was going");
    }

    public static void ElectronicWarfareIsSavedAndLoaded()
    {
        var sim = Airwaves();
        int post = Drop(sim, "mobile_command_post", Owners.Enemy, 850), jammer = Drop(sim, "jammer_vehicle", Owners.Player, 850, 150);
        int launcher = Drop(sim, "drone_launcher", Owners.Enemy, 600, -200);
        Drop(sim, "signals_vehicle", Owners.Player, 350);
        Drop(sim, "signals_vehicle", Owners.Player, 350, 200);
        sim.SetSilent(new[] { jammer }, true, Owners.Player);
        sim.Launch(Data.Unit("drone_launcher"), Owners.Enemy, Get(sim, launcher).Pos, Get(sim, launcher).Pos, launcher);
        Run(sim, 1);

        var copy = SaveGame.Read(SaveGame.Write(sim), Data);
        Check(copy.SignalsOf(Owners.Player).SequenceEqual(sim.SignalsOf(Owners.Player)) && copy.SignalsOf(Owners.Player).Count() == 2, "the places aren't the same");
        Check(Get(copy, jammer).Silent && copy.IsTransmitting(Get(copy, launcher)) && copy.Jamming(Owners.Player).Count == 0, "silence or the drones were lost");
        copy.SetSilent(new[] { jammer }, false, Owners.Player);
        sim.SetSilent(new[] { jammer }, false, Owners.Player);
        Run(sim, 2);
        Run(copy, 2);
        Check(copy.IsJammed(Get(copy, post)) && copy.SignalsOf(Owners.Player).SequenceEqual(sim.SignalsOf(Owners.Player)), "they go on differently");
    }
}
