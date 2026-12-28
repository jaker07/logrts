using System.Numerics;
using LogRts.Sim;

namespace LogRts.SimTests;

// How a company answers a move order when some of it can't follow.
public static partial class Tests
{
    public static void ACompanyAnswersAMoveOrderWhateverItsStragglersDo()
    {
        var failed = new List<string>();
        void Case(string name, Vector2 straggler, Action<BattleSim, int>? then = null, string type = "main_battle_tank")
        {
            var sim = Bare();
            var front = Enumerable.Range(0, 4).Select(k => Put(sim, "main_battle_tank", FromHq(sim, 200, k * 14))).ToList();
            int last = Put(sim, type, FromHq(sim, 200 + straggler.X, straggler.Y));
            var all = front.Append(last).ToList();
            sim.FormCompany(1, all, Owners.Player);
            Run(sim, 1);
            then?.Invoke(sim, last);
            var from = front.Select(id => Get(sim, id).Pos).ToList();
            sim.MoveUnits(all, FromHq(sim, 700, 0), Owners.Player);
            Run(sim, 8);
            float moved = front.Select((id, k) => Vector2.Distance(Get(sim, id).Pos, from[k])).Average();
            if (moved < 25) failed.Add($"{name} ({moved:0} m)");
        }
        Case("together", new(0, 60));
        Case("60 m behind", new(-60, 0));
        Case("150 m behind", new(-150, 0));
        Case("400 m aside", new(0, 400));
        Case("empty tank", new(-40, 0), (sim, id) => sim.State.Units[sim.UnitIndex(id)].Fuel = 0);
        Case("empty tank behind", new(-100, 0), (sim, id) => sim.State.Units[sim.UnitIndex(id)].Fuel = 0);
        Check(failed.Count == 0, "the company stands: " + string.Join(", ", failed));
    }

    /// <summary>A wall of water from top to bottom, some way east of a point.</summary>
    static void Flood(BattleSim sim, float x)
    {
        var map = sim.Map;
        for (int z = 0; z < map.Size; z++)
            for (int k = 0; k < 3; k++)
            {
                int c = map.Index((int)(x / MapState.CellSize) + k, z);
                (map.GroundCells[c], map.RoadCells[c], map.Deck[c]) = ((byte)Ground.Water, 0, MapState.NoDeck);
            }
        map.RebuildCosts();
    }

    public static void AMoveOrderWithNoWayThereGoesAsNearAsItCan()
    {
        var sim = Bare();
        var tanks = Enumerable.Range(0, 3).Select(k => Put(sim, "main_battle_tank", FromHq(sim, 200, k * 14))).ToList();
        sim.FormCompany(1, tanks, Owners.Player);
        float shore = FromHq(sim, 400, 0).X;
        Flood(sim, shore);
        var to = FromHq(sim, 600, 0);
        Check(sim.NoWayTo(tanks, to) && !sim.NoWayTo(tanks, FromHq(sim, 300, 0)), "it doesn't know where there is a way");
        Check(sim.MoveUnits(tanks, to, Owners.Player) == null, "refused");
        for (int k = 0; k < 40 && tanks.Any(id => Get(sim, id).Mode == UnitMode.Moving); k++) Run(sim, 10);
        Check(tanks.All(id => Get(sim, id).Pos.X is var x && x > FromHq(sim, 340, 0).X && x < shore), "they didn't go up to the water");
    }

    public static void SupportVehiclesKeepOutOfFireBehindTheirCompany()
    {
        var sim = Bare();
        var tanks = Enumerable.Range(0, 3).Select(k => Put(sim, "main_battle_tank", FromHq(sim, 400, k * 16))).ToList();
        // The tanker stands in front of its tanks.
        int tanker = Put(sim, "fuel_tanker", FromHq(sim, 450, 16)), engineer = Put(sim, "engineering_vehicle", FromHq(sim, 460, 40));
        sim.FormCompany(1, tanks.Append(tanker).ToList(), Owners.Player);
        Run(sim, 1);
        var home = Get(sim, tanker).Pos;
        int enemy = Add(sim, "main_battle_tank", Owners.Enemy, Open(sim, FromHq(sim, 600, 16)));
        sim.NoDeaths = true;
        Run(sim, 20);
        var foe = Get(sim, enemy).Pos;
        float Off(int id) => Vector2.Distance(Get(sim, id).Pos, foe);
        float reach = sim.StatsOf(Get(sim, enemy)).Range;
        Check(Get(sim, tanker).Evading && Off(tanker) > reach && tanks.All(t => Off(t) < Off(tanker)), $"the tanker is at {Off(tanker):0} of {reach:0} m, not behind the tanks");
        Check(Vector2.Distance(Get(sim, tanker).Pos, Get(sim, tanks[1]).Pos) < 250, "it ran far from its company");
        Run(sim, 20); // it is slow, and has a way to go
        Check(Get(sim, engineer).Evading && Off(engineer) > reach, $"the engineer stayed under fire, at {Off(engineer):0} m");
        // An order comes first.
        sim.MoveUnits(new[] { engineer }, FromHq(sim, 500, 60), Owners.Player);
        Run(sim, 2);
        Check(!Get(sim, engineer).Evading && Get(sim, engineer).Mode == UnitMode.Moving, "it doesn't obey");
        // Back once it is quiet.
        sim.State.Units[sim.UnitIndex(enemy)].Health = 0;
        Run(sim, 60);
        Check(!Get(sim, tanker).Evading && Vector2.Distance(Get(sim, tanker).Pos, home) < 20, "it didn't come back");
    }

    public static void SupportVehiclesInAnAttackStayBehindAndGoOnAfterIt()
    {
        var sim = Bare();
        var tanks = Enumerable.Range(0, 4).Select(k => Put(sim, "main_battle_tank", FromHq(sim, 200, k * 16))).ToList();
        int truck = Put(sim, "supply_truck", FromHq(sim, 230, 20));
        var all = tanks.Append(truck).ToList();
        sim.FormCompany(1, all, Owners.Player);
        int enemy = Add(sim, "main_battle_tank", Owners.Enemy, Open(sim, FromHq(sim, 520, 20)));
        sim.AttackMove(all, FromHq(sim, 700, 0), Owners.Player);
        bool behind = false;
        for (int s = 0; s < 150 && sim.UnitIndex(enemy) >= 0; s++)
        {
            Run(sim, 1);
            behind |= Get(sim, truck).Evading;
        }
        Check(behind && sim.UnitIndex(enemy) < 0 && Get(sim, truck).Health >= 1, $"it was hit, or didn't keep back (evaded {behind}, health {Get(sim, truck).Health:P0})");
        Run(sim, 120);
        Check(Vector2.Distance(Get(sim, truck).Pos, FromHq(sim, 700, 0)) < 90, "it didn't follow the attack to its end");
    }

    public static void RobotsLeftWithoutNetworkComeBackToABase()
    {
        var sim = Bare();
        sim.FullCoverage = false;
        var at = FromHq(sim, 1100, 0);
        int idle = Put(sim, "armed_robot", at), moving = Put(sim, "armed_robot", at + new Vector2(0, 40)), tank = Put(sim, "main_battle_tank", at + new Vector2(0, 80));
        Run(sim, 1);
        Check(sim.IsOutOfNetwork(Get(sim, idle)), "it isn't out of the network");
        // One is still on a move it was given.
        ref var m = ref sim.State.Units[sim.UnitIndex(moving)];
        (m.Mode, m.Slot, m.GoalCell) = (UnitMode.Moving, Open(sim, at + new Vector2(0, 440)), sim.Map.CellAt(Open(sim, at + new Vector2(0, 440))));
        var tankAt = Get(sim, tank).Pos;
        Run(sim, 25);
        Check(!Get(sim, idle).ComingBack && !Get(sim, moving).ComingBack, "too early");
        Run(sim, 10);
        Check(Get(sim, idle).ComingBack && !Get(sim, moving).ComingBack, "the idle one stays, or the other broke off its move");
        for (int s = 0; s < 200 && sim.IsOutOfNetwork(Get(sim, idle)); s++) Run(sim, 1);
        Check(!sim.IsOutOfNetwork(Get(sim, idle)) && sim.MoveUnits(new[] { idle }, FromHq(sim, 150, 0), Owners.Player) == null && !Get(sim, idle).ComingBack, "it can't be commanded again");
        Run(sim, 60);
        Check(Get(sim, moving).ComingBack || !sim.IsOutOfNetwork(Get(sim, moving)), "the other never came back");
        Check(Vector2.Distance(Get(sim, tank).Pos, tankAt) < 5, "a crewed vehicle left too");
    }
}
