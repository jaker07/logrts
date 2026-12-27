using LogRts.Campaign;

namespace LogRts.SimTests;

public static partial class Tests
{
    public static void TheMapKnowsWhereAMineCanStillBeBuilt()
    {
        var sim = Quiet();
        var view = sim.View(West);
        int iron = Data.Building("iron_mine"), ironmoor = At("ironmoor");
        // A deposit of size 3 with a mine of level 2.
        sim.State.Regions[ironmoor].Facilities[iron] = 2;
        Check(view.Deposits(ironmoor) is [{ Size: 3, Level: 2, Coming: 0, Room: true } site] && site.Good == Data.Good("iron_ore") && site.Building == iron,
            $"Ironmoor has {string.Join(", ", view.Deposits(ironmoor))}");
        Check(sim.Give(West, new Build { Region = ironmoor, Building = iron }) == null, "raising it refused");
        Check(view.Deposits(ironmoor) is [{ Level: 2, Coming: 1, Room: false }], "an ordered mine still leaves room");
        Carry(sim);
        Check(view.Deposits(ironmoor) is [{ Level: 2, Coming: 1, Room: false }], "a mine being built still leaves room");
        // Of the enemy's land only the deposit is known, and nothing can be built there.
        Check(view.Deposits(At("corvin")) is [{ Size: 3, Level: -1, Room: false }], "the enemy's mines are told");
        // Wherever the map says there is room the order is taken, and nowhere else.
        for (int r = 0; r < view.Count; r++)
            foreach (var d in view.Deposits(r).Where(d => d.Coming == 0))
                Check(d.Room == (view.Refusal(new Build { Region = r, Building = d.Building }) == null), $"{view.Map(r).Def.Name} says room: {d.Room}");
        Check(view.Deposits(At("cadmere")).Count == 0, "a deposit where there is none");
    }
}
