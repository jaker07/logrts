using System.Numerics;
using LogRts.Sim;
using LogRts.Sim.Ai;

namespace LogRts.SimTests;

// Deposits are known only once their ground has been explored, for both sides.
public static partial class Tests
{
    static BattleSim DepositBattle(bool commander = false)
    {
        var setup = Setup("base_vs_base");
        if (!commander) { setup.Commanders.Clear(); setup.Forces.Clear(); }
        var sim = BattleSim.New(Data, setup);
        sim.Tick();
        return sim;
    }

    public static void ADepositIsUnknownToEachSideUntilItHasExploredIt()
    {
        foreach (int owner in new[] { Owners.Player, Owners.Enemy })
        {
            var sim = DepositBattle();
            var map = sim.Map;
            int other = Owners.Other(owner);
            var view = new SideView(sim, owner);
            int cell = Enumerable.Range(0, map.DepositGood.Length).First(i => map.DepositGood[i] != 0 && !sim.CellExplored(i, owner) && !sim.CellExplored(i, other));
            int good = map.DepositGood[cell] - 1, x = cell % map.Size, z = cell / map.Size;
            int mine = Data.Buildings.ToList().FindIndex(b => b.Recipe != null && Data.Recipe(b.Recipe).Deposit == Data.Goods[good].Id);
            int store = Data.Building("warehouse");
            Check(!sim.DepositKnown(cell, owner) && view.Deposit(cell) == -1, $"side {owner} knows a deposit it hasn't seen");
            Check(owner != Owners.Player || sim.DepositAt(cell) == null, "the unfound deposit can be asked about");

            // The answer about an unexplored spot says nothing about what is in it.
            string?[] Ask() => new[] { sim.CheckPlacement(mine, x, z, owner, paid: true), sim.CheckPlacement(store, x, z, owner, paid: true) };
            var with = Ask();
            byte had = map.DepositGood[cell];
            var kept = (byte[])map.DepositGood.Clone();
            Array.Clear(map.DepositGood);
            var without = Ask();
            kept.CopyTo(map.DepositGood, 0);
            Check(with.SequenceEqual(without), $"side {owner}: {string.Join(" / ", with)} where there is a deposit, {string.Join(" / ", without)} where not");

            var scout = Add(sim, "recon_vehicle", owner, map.Center(map.Nearest(cell, 8, map.Passable)));
            Run(sim, 2);
            Check(sim.DepositKnown(cell, owner) && view.Deposit(cell) == good && sim.SeenGround(cell, owner) == map.GroundAt(cell), $"side {owner} doesn't know it after looking");
            Check(!sim.DepositKnown(cell, other), "the other side learned of it too");

            // It stays known, out of sight again and after loading.
            sim.State.Units[sim.UnitIndex(scout)].Pos = map.Center(map.Index(map.StartX, map.StartZ + 4));
            Run(sim, 2);
            Check(sim.DepositKnown(cell, owner), "forgotten");
            Check(SaveGame.Read(SaveGame.Write(sim), Data).DepositKnown(cell, owner), "forgotten in a save");
        }
    }

    public static void TheDepositsBesideAHeadquartersAreKnownFromTheStart()
    {
        var sim = DepositBattle();
        var map = sim.Map;
        foreach (int owner in new[] { Owners.Player, Owners.Enemy })
        {
            var hq = sim.Hubs.First(h => h.Owner == owner && sim.Def(h).Id == "headquarters");
            foreach (string id in new[] { "crude_oil", "iron_ore" })
                Check(Enumerable.Range(0, map.DepositGood.Length).Any(i => map.DepositGood[i] == Data.Good(id) + 1
                    && Vector2.Distance(map.Center(i), hq.Center) < 128 && sim.DepositKnown(i, owner)), $"side {owner} doesn't know its {id} by the headquarters");
        }
    }

    public static void ADepositsGoodIsLookedForWhenNoneIsKnown()
    {
        var sim = DepositBattle(commander: true);
        var view = sim.Commanders[0].View;
        var map = sim.Map;
        // What it doesn't know yet of the goods it digs for: it must go and find each.
        var unknown = new[] { "copper", "rare_earths" }.Select(Data.Good)
            .Where(g => !Enumerable.Range(0, map.DepositGood.Length).Any(i => view.Deposit(i) == g)).ToList();
        Check(unknown.Count > 0, "this map shows it everything from the start");
        for (int minute = 1; unknown.Count > 0; minute++)
        {
            Check(minute <= 10, $"after ten minutes it still knows no {string.Join(" or ", unknown.Select(g => Data.Goods[g].Id))}");
            Run(sim, 60);
            unknown.RemoveAll(g => Enumerable.Range(0, map.DepositGood.Length).Any(i => view.Deposit(i) == g));
        }
    }
}
