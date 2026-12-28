using System.Collections.Concurrent;
using System.Numerics;
using System.Text.Json;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.SimTests;

// Phase 5, A4: what stands in a region is on its battle map, and never moves the ground under it.
public static partial class Tests
{
    /// <summary>The setup of a battle for a region, with its levels as a test wants them and nobody there.</summary>
    static BattleSetup BattleIn(int region, Action<RegionState>? change = null, bool defend = false)
    {
        var sim = defend ? Raided() : AtBattle();
        int holder = defend ? West : East;
        sim.BattleOperation!.Target = region;
        var state = sim.State.Regions[region];
        state.Controller = holder;
        foreach (var f in sim.State.Forces.Where(f => f.Nation == holder)) f.Region = region;
        change?.Invoke(state);
        var setup = sim.BattleSetup();
        setup.Forces.Clear();
        setup.Commanders.Clear();
        setup.Goal = null; // a raid without raiders is over at once
        return setup;
    }

    static IEnumerable<int> AllRegions => Enumerable.Range(0, Campaign.Theater.Regions.Count);

    static RegionSpec AtLevels(RegionSpec ground, int? road, int? rail)
    {
        var copy = ground.Variation(0);
        (copy.RoadLevel, copy.RailLevel) = (road, rail);
        return copy;
    }

    /// <summary>The map of a region at other levels, to be read only.</summary>
    static MapState Developed(RegionSpec ground, int road, int rail) => ReadOnlyMap(AtLevels(ground, road, rail), Data);

    static List<(StructureSpec Spec, Building Stands)> Standing(BattleSim sim) =>
        sim.State.Setup.Structures.Zip(sim.State.Structures, (s, p) => (s, sim.FindBuilding(p.Id)!)).ToList();

    [Long]
    public static void TheRegionsIndustryStandsOnTheMap()
    {
        int ironmoor = At("ironmoor");
        foreach (bool defend in new[] { false, true })
        {
            var sim = BattleSim.New(Data, BattleIn(ironmoor, defend: defend));
            int holder = defend ? Owners.Player : Owners.Enemy;
            var stands = Standing(sim);
            Check(stands.All(s => s.Stands.Owner == holder && s.Stands.Complete), "not all of it is the holder's");
            Check(stands.Count(s => s.Spec.Tag == "facility:iron_mine") == 2 && stands.Count(s => s.Spec.Tag == "facility:steel_mill") == 1, string.Join(", ", stands.Select(s => s.Spec.Tag)));
            var depot = stands.Single(s => s.Spec.Tag == "site:depot").Stands;
            foreach (var (spec, b) in stands.Where(s => s.Spec.Tag.StartsWith("facility:")))
            {
                Check(b.Hub == depot, $"the {spec.Type} isn't on the site's network");
                if (spec.Type == "iron_mine") Check(sim.DepositShare(b) >= 0.6f, $"{sim.DepositShare(b):P0} of a mine is on iron");
            }
            Check(!sim.NoRaidTarget(depot), "there is no raid here to be a target of");
            sim.State.Setup.Goal = new GoalSpec { Attacker = Owners.Player, Raid = 3 };
            Check(sim.Hubs.Count(sim.NoRaidTarget) == 1 && sim.NoRaidTarget(depot), "in a raid the player can't tell the site's base from those that count");
            sim.State.Setup.Goal = null;
            Check(sim.RoadConnected(depot, sim.Hubs.First(h => h.Owner == holder)), "no road leads to the site");
            // It works, without anyone's help.
            Run(sim, 100);
            var goods = holder == Owners.Player ? sim.Result().Goods : sim.Result().EnemyGoods;
            Check(goods.Produced.GetValueOrDefault("iron_ore") > 0 && goods.Produced.GetValueOrDefault("steel") > 0, "it made nothing: " + string.Join(", ", stands.Select(s => $"{s.Spec.Type} {s.Stands.Status} {s.Stands.RecipeProgress:0.00} hub ore {depot.Stock[Data.Good("iron_ore")]:0}")));
        }

        // Built up as far as it goes, it finds room in every region.
        var bad = new ConcurrentBag<string>();
        Parallel.ForEach(AllRegions, region =>
        {
            var def = Campaign.Theater.Regions[region].Def;
            var setup = BattleIn(region, r =>
            {
                (r.Road, r.Rail, r.Fortification) = (3, 3, 4);
                foreach (string id in new[] { "steel_mill", "vehicle_plant" }) r.Facilities[Data.Building(id)] = 1;
                foreach (string good in def.Deposits.Keys) r.Facilities[Data.Buildings.FindIndex(b => b.Recipe != null && Data.Recipe(b.Recipe).Deposit == good)] = 4;
            });
            BattleSim sim;
            try { sim = BattleSim.New(Data, setup); }
            catch (InvalidDataException e) { bad.Add($"{def.Name}: {e.Message}"); return; }
            var works = Standing(sim).Where(s => s.Spec.Tag.StartsWith("facility:")).ToList();
            int kinds = def.Facilities.Keys.Union(works.Select(w => w.Spec.Type)).Count();
            if (works.Count > 6 || works.Select(w => w.Spec.Type).Distinct().Count() != kinds) bad.Add($"{def.Name}: {string.Join(", ", works.Select(w => w.Spec.Type))}");
            foreach (var (spec, b) in works)
            {
                bool digs = Data.Recipes.Exists(r => r.Id == Data.Buildings[b.Type].Recipe && r.Deposit != null);
                if (digs && sim.DepositShare(b) <= 0) bad.Add($"{def.Name}: a {spec.Type} off its deposit");
                // A mine that finds no room on the site's deposit stands alone on another, and runs on its own.
                if (b.Hub is not { EntryPoint: null } hub || sim.Def(hub).Id != "depot") { if (!digs) bad.Add($"{def.Name}: the {spec.Type} is on no site"); }
                if (Vector2.Distance(b.Center, HomeOf(sim, Owners.Player)) < Vector2.Distance(b.Center, HomeOf(sim, Owners.Enemy)) * 0.7f) bad.Add($"{def.Name}: a {spec.Type} at the attacker's door");
            }
            if (def.Deposits.Count > 0 && !works.Exists(w => w.Stands.Hub != null && (w.Spec.Type.EndsWith("_mine") || w.Spec.Type == "oil_well"))) bad.Add($"{def.Name}: no mine on the site");
        });
        Check(bad.IsEmpty, $"{bad.Count} problems: " + string.Join("; ", bad.OrderBy(b => b).Take(12)));
    }

    public static void ChangingLevelsNeverMovesTheGround()
    {
        var bad = new ConcurrentBag<string>();
        Parallel.ForEach(AllRegions, region =>
        {
            string name = Campaign.Theater.Regions[region].Def.Name;
            var ground = BattleIn(region).Region;
            var plain = ReadOnlyMap(AtLevels(ground, null, null), Data);
            var roads = new List<int>();
            for (int level = 0; level <= 3; level++)
            {
                var map = Developed(ground, level, level);
                if (!map.Heights.SequenceEqual(plain.Heights) || !map.GroundCells.SequenceEqual(plain.GroundCells) || !map.Deck.SequenceEqual(plain.Deck) || !map.Blocked.SequenceEqual(plain.Blocked)
                    || !map.DepositGood.SequenceEqual(plain.DepositGood) || !map.DepositAmount.SequenceEqual(plain.DepositAmount)
                    || (map.StartX, map.StartZ, map.EnemyX, map.EnemyZ) != (plain.StartX, plain.StartZ, plain.EnemyX, plain.EnemyZ)
                    || JsonSerializer.Serialize(map.EntryPoints) != JsonSerializer.Serialize(plain.EntryPoints)) bad.Add($"{name} at level {level}: the ground is another");
                roads.Add(map.RoadCells.Count(c => c != 0));
                int rails = map.Neutrals.Count(s => s.Kind.StartsWith("railway"));
                if (level == 0 ? rails > 0 : rails < map.Size) bad.Add($"{name}: {rails} cells of rail at level {level}");
            }
            // In a city the streets stay at every level, and what leads out of it may all be needed for the bridges.
            bool city = ground.Terrain == "urban";
            if (!(roads[0] <= roads[1] && (roads[1] < roads[2] || city && roads[1] == roads[2]) && roads[2] < roads[3])) bad.Add($"{name}: roads {string.Join(", ", roads)}");
        });
        Check(bad.IsEmpty, $"{bad.Count} problems: " + string.Join("; ", bad.OrderBy(b => b).Take(12)));

        // The generator itself comes to the same, and nothing else about the region reaches it.
        var spec = BattleIn(At("ironmoor")).Region;
        Check(WholeMapHash(MapGenerator.Generate(AtLevels(spec, 3, 1), Data)) == WholeMapHash(Developed(spec, 3, 1)), "a generated map isn't its ground with the levels added");
        var other = BattleIn(At("ironmoor"), r => { r.Fortification = 3; Array.Fill(r.Damage, 0.5f); r.Facilities[Data.Building("refinery")] = 2; }).Region;
        Check(JsonSerializer.Serialize(other) == JsonSerializer.Serialize(spec), "facilities or forts change what the generator is asked for");
    }

    public static void EveryRegionMakesAFairMap()
    {
        var bad = new ConcurrentBag<string>();
        Parallel.ForEach(AllRegions, region =>
        {
            var ground = BattleIn(region).Region;
            for (int level = 0; level <= 3; level++) CheckFair(Developed(ground, level, level), $"{Campaign.Theater.Regions[region].Def.Name} with roads {level}", bad);
        });
        Check(bad.IsEmpty, $"{bad.Count} problems: " + string.Join("; ", bad.OrderBy(b => b).Take(40)));
    }

    public static void DamagedFacilitiesStartDamaged()
    {
        int mine = Data.Building("iron_mine"), mill = Data.Building("steel_mill");
        var sim = BattleSim.New(Data, BattleIn(At("ironmoor"), r => (r.Damage[mine], r.Damage[mill]) = (0.4f, 1)));
        foreach (var (spec, b) in Standing(sim))
            Near(b.Health, spec.Type == "iron_mine" ? 0.6f : spec.Type == "steel_mill" ? 0.05f : 1, 0.001f, spec.Type);
        Check(sim.Result().Structures.Where(s => s.Tag == "facility:iron_mine").All(s => s is { StartHealth: 0.6f, Health: 0.6f }), "the result says something else");
    }

    public static void FortificationPutsUpBunkers()
    {
        int region = At("tarn"), type = Data.Building("bunker");
        List<Building> Bunkers(BattleSim sim) => sim.State.Buildings.Where(b => b.Type == type).ToList();
        BattleSim? last = null;
        for (int level = 0; level <= 3; level++)
        {
            var sim = BattleSim.New(Data, BattleIn(region, r => r.Fortification = level));
            var bunkers = Bunkers(sim);
            Check(bunkers.Count == level * 2 && bunkers.All(b => b.Owner == Owners.Enemy), $"{bunkers.Count} bunkers at level {level}");
            var (home, away) = (HomeOf(sim, Owners.Enemy), HomeOf(sim, Owners.Player));
            foreach (var b in bunkers) Check(Vector2.Distance(b.Center, home) is > 130 and < 520 && Vector2.Distance(b.Center, home) < Vector2.Distance(b.Center, away), $"a bunker {Vector2.Distance(b.Center, home):0} m from the base");
            if (last != null) Check(Bunkers(last).All(o => bunkers.Exists(b => (b.X, b.Z) == (o.X, o.Z))), "another level moves the bunkers there were");
            last = sim;
        }
        Check(BattleSim.New(Data, BattleIn(region, r => r.Fortification = 1, defend: true)).State.Buildings.Count(b => b.Type == type && b.Owner == Owners.Player) == 2, "the player who defends has none");
        Check(!last!.Data.Buildings[type].Buildable && last.CheckPlacement(type, 100, 100, Owners.Player) != null, "a bunker can be built");

        // A vehicle beside its own side's bunker takes less; one of the other side's doesn't, nor one farther off.
        var bunker = Bunkers(last)[0];
        var shelter = Data.Buildings[type].Shelter!;
        var near = bunker.Center + new Vector2(20, 0);
        Near(last.ShelterAt(near, Owners.Enemy), shelter.Damage, 0.001f, "beside it");
        Near(last.ShelterAt(near, Owners.Player), 1, 0.001f, "for the other side");
        Near(last.ShelterAt(bunker.Center + new Vector2(shelter.Radius + 5, 0), Owners.Enemy) , 1, 0.001f, "out of its reach");

        BattleSim Beside(out Building stands)
        {
            var setup = Paired();
            setup.Structures.Add(new StructureSpec { Type = "bunker", Tag = "fortification", At = 0.5f });
            var sim = BattleSim.New(Data, setup);
            sim.FullCoverage = true;
            ClearTrees(sim);
            stands = Standing(sim)[0].Stands;
            return sim;
        }
        float Hurt(float away)
        {
            var sim = Beside(out var by);
            var at = by.Center + new Vector2(away, 0);
            int foe = Add(sim, "main_battle_tank", Owners.Enemy, at);
            Add(sim, "main_battle_tank", Owners.Player, at + new Vector2(60, 0));
            Run(sim, 2);
            return 1 - Get(sim, foe).Health;
        }
        float covered = Hurt(20), open = Hurt(shelter.Radius + 20);
        Check(open > 0, "nobody fired");
        Near(covered / open, shelter.Damage, 0.02f, "the share that comes through");

        // Nobody wastes ammunition on an empty bunker unless told to.
        var quiet = Beside(out var target);
        int tank = Add(quiet, "main_battle_tank", Owners.Player, target.Center + new Vector2(60, 0));
        Run(quiet, 5);
        Check(target.Seen && target.Health == 1, "fired on without an order, or never seen");
        Check(quiet.Attack(new[] { tank }, target.Id, Owners.Player) == null, "it can't be attacked");
        Run(quiet, 8);
        Check(target.Health is < 1 and > 0.5f, $"{target.Health:P0} left after eight seconds of one tank's fire");
    }
}
