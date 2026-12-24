using System.Numerics;
using LogRts.Sim;
using LogRts.Sim.Ai;

namespace LogRts.SimTests;

// The computer opponent's use of the formations: which it takes for what.
public static partial class Tests
{
    static Vector2 Way(float heading) => new(-MathF.Sin(heading), -MathF.Cos(heading));
    static bool AllIn(BattleSim sim, IEnumerable<int> ids, Formation shape) => ids.Where(id => sim.UnitIndex(id) >= 0).All(id => Get(sim, id).Shape == shape);

    public static void TheHomeGuardWaitsInALineTowardTheEnemy()
    {
        var (sim, guard) = Guarded();
        Until(sim, 90, () => guard.All(id => Get(sim, id).Company == 1 && Get(sim, id).Shape == Formation.Line && Get(sim, id).Mode != UnitMode.Moving), "the guard never drew up in a line");
        var home = HomeOf(sim, Owners.Enemy);
        var toward = Vector2.Normalize(HomeOf(sim, Owners.Player) - home);
        Check(guard.All(id => Vector2.Dot(Way(Get(sim, id).Face), toward) > 0.9f), "it doesn't face the enemy");
        // It stays there: drawn up is drawn up.
        var slots = guard.Select(id => Get(sim, id).Slot).ToList();
        for (int s = 0; s < 40; s++)
        {
            Run(sim, 1);
            Check(guard.All(id => Get(sim, id).Mode != UnitMode.Moving), $"it is on the move again after {s} s");
        }
        Check(guard.Select(id => Get(sim, id).Slot).SequenceEqual(slots), "its places changed");
    }

    public static void AnAssaultGoesInAsOneWedge()
    {
        var sim = Mustering();
        var depot = ShownDepot(sim, 750);
        MainGroup(sim, 4, Before(sim, Owners.Enemy, 70), 3, "armed_robot", "armed_robot", "mobile_command_post");
        MainGroup(sim, 5, Before(sim, Owners.Enemy, 110), 3, "recon_vehicle", "recon_vehicle");
        Run(sim, 20);
        var op = AssaultOn(sim, depot, 4, 5);
        Until(sim, 400, () => op.Phase == OperationPhase.Approach, $"never set out: {OpText(sim, op)}");
        Run(sim, 3); // for its orders to go out
        var units = op.Units.Select(id => Get(sim, id)).ToList();
        var front = units.Where(u => Fights(Data.Units[u.Type].Id)).ToList();
        Check(front.Select(u => u.Company).Distinct().Count() == 2, "one group stayed behind");
        Check(front.All(u => u.Shape == Formation.Wedge) && front.Select(u => u.March).Distinct().Count() == 1, "the groups don't go as one wedge");
        Check(Data.Units[front.MaxBy(u => u.Depth).Type].Id == "main_battle_tank", "no tank at the tip");
        Check(units.Where(u => !Fights(Data.Units[u.Type].Id)).All(u => u.Shape == Formation.Block), "the support vehicles go in as a wedge too");
        // A battle saved on the way goes on the same, with the order still to come.
        var loaded = SaveGame.Read(SaveGame.Write(sim), Data);
        Run(sim, 20);
        Run(loaded, 20);
        Check(SaveGame.Write(loaded).SequenceEqual(SaveGame.Write(sim)), "the loaded battle diverged");
    }

    public static void RaidersDriveInAColumnAndGoInAsAWedge()
    {
        var (sim, _) = Raiding(0);
        var op = RaidOf(sim, 30);
        Until(sim, 150, () => op.Phase == OperationPhase.Approach, "never set out");
        bool column = false, wedge = false;
        int last = op.Waypoints.Count - 1;
        Check(last > 0, "a way with one stretch only");
        Until(sim, 420, () =>
        {
            if (op.Phase != OperationPhase.Approach) return true;
            if (op.NextWaypoint < last) column |= AllIn(sim, op.Units, Formation.Column);
            else wedge |= AllIn(sim, op.Units, Formation.Wedge);
            return false;
        }, "never got there");
        Check(column, "it didn't drive in a column");
        Check(wedge, "it didn't go in as a wedge");
    }

    public static void AnOrderThatWaitsKeepsItsFormation()
    {
        var sim = Mustering();
        var tanks = Several(sim, "main_battle_tank", 6, Before(sim, Owners.Enemy, 200));
        Run(sim, 5);
        var c = sim.Commanders[0];
        c.State.Waiting.Clear();
        c.State.Sent.Clear();
        var to = Before(sim, Owners.Enemy, 400);
        for (int k = 0; k < Data.AiRules.Orders.Groups; k++) c.Orders.Move(tanks.Take(1).ToList(), to);
        c.Orders.AttackMove(tanks.Skip(1).ToList(), to, Formation.Line, new Vector2(1, 0));
        Check(c.State.Waiting.Count == 1, $"{c.State.Waiting.Count} orders wait");
        var loaded = SaveGame.Read(SaveGame.Write(sim), Data);
        var order = loaded.Commanders[0].State.Waiting.Single();
        Check(order.Shape == Formation.Line && order.Facing == new Vector2(1, 0), "the formation isn't in the save");
        loaded.Commanders[0].State.Sent.Clear();
        Run(loaded, 0.1f);
        Check(AllIn(loaded, tanks.Skip(1), Formation.Line), "it went without its formation");
        Check(tanks.Skip(1).All(id => Vector2.Dot(Way(Get(loaded, id).Face), new Vector2(1, 0)) > 0.99f), "it doesn't face as ordered");
    }
}
