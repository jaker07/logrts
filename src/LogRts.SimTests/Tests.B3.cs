using System.Text.Json;
using LogRts.Campaign;
using LogRts.Sim;
using LogRts.Sim.Ai;
using OperationKind = LogRts.Campaign.OperationKind;

namespace LogRts.SimTests;

// Phase 5, B3: what the player builds in a region stands there again in the next battle.
public static partial class Tests
{
    /// <summary>Stops the turn for an enemy operation against a region the player holds, with someone there to defend it.</summary>
    static CampaignSim EnemyComes(CampaignSim sim, string region = "merrow", OperationKind kind = OperationKind.Offensive)
    {
        var force = sim.State.Forces.Where(f => f.Nation == East).MaxBy(f => f.Units.Sum())!;
        sim.PlayBattles = true;
        sim.State.Nations[East].Operation = new OperationStore { Kind = kind, Region = force.Region, Target = At(region), Forces = { force.Id }, Goods = new float[Data.Goods.Count] };
        sim.State.Battle = new BattlePause { Nation = East };
        return sim;
    }

    /// <summary>An enemy that can't lose against it: hundreds of vehicles, and only a few to defend the region.</summary>
    static void Outnumber(CampaignSim sim)
    {
        foreach (var f in sim.State.Forces.Where(f => f.Region == At("merrow"))) for (int u = 0; u < f.Units.Length; u++) f.Units[u] = Math.Min(f.Units[u], 1);
        foreach (var f in sim.State.Forces.Where(f => f.Nation == East)) for (int u = 0; u < f.Units.Length; u++) f.Units[u] *= 10;
    }

    static BattleSim Fight(CampaignSim sim)
    {
        var setup = sim.BattleSetup();
        setup.Commanders.Clear();
        return BattleSim.New(Data, setup);
    }

    static void End(CampaignSim sim, BattleSim battle, bool won)
    {
        battle.State.Outcome = won ? BattleOutcome.Victory : BattleOutcome.Defeat;
        sim.EndBattle(battle.Result());
    }

    static CampaignSim Copy(CampaignSim sim)
    {
        var copy = CampaignSave.Read(CampaignSave.Write(sim), Campaign);
        copy.PlayBattles = sim.PlayBattles;
        return copy;
    }

    static List<Building> Restored(BattleSim sim) => sim.State.Buildings.Where(b => sim.Restored(b.Id)).ToList();
    static string Places(IEnumerable<Building> buildings) => string.Join("; ", buildings.Select(b => $"{Data.Buildings[b.Type].Id} {b.X},{b.Z} at {b.Health:0.00}"));
    static string Kept(CampaignSim sim, string region = "merrow") => JsonSerializer.Serialize(new { sim.State.Regions[At(region)].Built, sim.State.Regions[At(region)].BuiltRoads, sim.State.Regions[At(region)].BuiltBridges });

    /// <summary>A forward operating base some way out with a mill and a generator, and a damaged warehouse at home.</summary>
    static List<Building> BuildABase(BattleSim sim)
    {
        Fill(sim, 5000);
        int out_ = sim.Map.CellAt(Toward(sim, HomeOf(sim, Owners.Player), HomeOf(sim, Owners.Enemy), 420));
        var depot = Damaged(sim, "depot", 1, out_);
        Run(sim, 0.1f);
        int beside = sim.Map.CellAt(depot.Center);
        Array.Fill(depot.Stock, 5000);
        var list = new List<Building> { depot, Damaged(sim, "steel_mill", 1, beside), Damaged(sim, "diesel_generator", 1, beside), Damaged(sim, "warehouse", 0.5f, HqCell(sim) + 8) };
        Run(sim, 0.1f);
        return list;
    }

    public static void ABaseIsThereTheNextTime()
    {
        var war = EnemyComes(NewCampaign());
        var first = Fight(war);
        var built = BuildABase(first);
        Site(first, "warehouse", HqCell(first) - 10); // marked out, never finished
        string places = Places(built);
        End(war, first, won: true);
        string kept = Kept(war);
        Check(war.StandingIn(At("merrow")).Count == built.Count, $"kept {war.StandingIn(At("merrow")).Count}");

        for (int again = 1; again <= 3; again++)
        {
            var next = Fight(EnemyComes(war));
            var stands = Restored(next);
            Check(Places(stands) == places, $"battle {again}: {Places(stands)} instead of {places}");
            Check(stands.All(b => b.Owner == Owners.Player && b.Complete && b.Stock.All(s => s == 0)), "not the player's, or with goods in it");
            Check(stands[1].Hub == stands[0] && stands[2].Hub == stands[0] && stands[3].Hub == Hq(next), "not on their base's network");
            Check(next.State.Routes.Count == 0, "a supply line came back");
            for (int i = 0; i < stands.Count; i++) Near(next.Map.HeightAt(stands[i].Center), first.Map.HeightAt(built[i].Center), 0.01f, "the ground under it");
            // The enemy has to find them.
            Check(next.State.Memory(Owners.Enemy).Memories.Count == 0 && !stands[0].Seen, "the enemy knows of them");
            Check(stands.All(b => !new SideView(next, Owners.Player).OfTheSite(b.Id)), "taken for the region's industry");
            End(war, next, won: true);
            Check(Kept(war) == kept, $"after battle {again} something else is kept");
        }
    }

    public static void DestroyedBuildingsDontComeBack()
    {
        var war = EnemyComes(NewCampaign());
        var first = Fight(war);
        BuildABase(first);
        End(war, first, won: true);
        var second = Fight(EnemyComes(war));
        var stands = Restored(second);
        Destroy(second, stands[1]);
        Check(second.Demolish(stands[2].Id, Owners.Player) == null, "can't be demolished");
        stands[0].Health = 0.7f;
        End(war, second, won: true);
        Check(Places(Restored(Fight(EnemyComes(war)))) == Places(new[] { stands[0], stands[3] }), "a building that is gone came back, or damage is forgotten");

        // A raid left to the computer wrecks them by the share it does facilities.
        CampaignSim? raided = null;
        for (int i = 0; i < 40 && raided == null; i++)
        {
            var copy = Copy(war);
            copy.State.Rng = new Rng((ulong)i + 1);
            if (i > 0) Outnumber(copy); // the first is an ordinary raid, which fails
            EnemyComes(copy, kind: OperationKind.Raid).EndBattle(null);
            var told = copy.State.Results.First(r => r.Target == At("merrow") && r.Kind == OperationKind.Raid);
            if (told.Outcome <= FightOutcome.Win) raided = copy;
            else Check(Kept(copy) == Kept(war), "a raid that failed did damage");
        }
        Check(raided != null, "no raid got through");
        float share = Campaign.Rules.Operations.Raid.Damage;
        var left = raided!.StandingIn(At("merrow"));
        Check(left.Count == 2, $"{left.Count} left");
        Near(left[0].Health, 0.7f - share, 0.006f, "the base");
        Near(left[1].Health, 0.5f - share, 0.006f, "the warehouse");
    }

    /// <summary>Lays road as engineers would, in a moment.</summary>
    static void Lay(BattleSim sim, IEnumerable<int> cells)
    {
        foreach (int c in cells.Where(c => sim.Map.RoadCells[c] == 0 && sim.Map.Occupant[c] == 0 && sim.Map.Blocked[c] == 0))
        {
            sim.Map.SetRoad(c, RoadKind.Built);
            sim.State.RoadsLaid.Add(new LaidRoad { Cell = c, Owner = Owners.Player });
        }
        Run(sim, 0.1f);
    }

    /// <summary>A row of cells on land and one over water without a bridge, far from the enemy's base.</summary>
    static (List<int> Land, List<int> Water) RoadPlaces(BattleSim sim)
    {
        var map = sim.Map;
        List<int> Row(Func<int, bool> fits) => Enumerable.Range(0, map.Size * map.Size)
            .Where(c => c % map.Size is > 8 and < 240 && c / map.Size is > 8 and < 240 && Enumerable.Range(c, 4).All(fits))
            .OrderBy(c => System.Numerics.Vector2.Distance(map.Center(c), HomeOf(sim, Owners.Player))).Select(c => Enumerable.Range(c, 4).ToList()).First();
        return (Row(c => map.Passable(c) && map.RoadCells[c] == 0 && map.GroundAt(c) != Ground.Water && System.Numerics.Vector2.Distance(map.Center(c), HomeOf(sim, Owners.Player)) > 100),
            Row(c => map.GroundAt(c) == Ground.Water && map.Deck[c] == MapState.NoDeck && map.Blocked[c] == 0
                && new[] { -2, -1, 1, 2 }.All(d => map.Deck[c + d * map.Size] == MapState.NoDeck) && map.Deck[c - 2] == MapState.NoDeck && map.Deck[c + 2] == MapState.NoDeck));
    }

    public static void RoadsAndBridgesComeBack()
    {
        var war = EnemyComes(NewCampaign());
        var first = Fight(war);
        var (land, water) = RoadPlaces(first);
        Lay(first, land.Concat(water));
        var bridge = first.BridgeAt(water[1])!;
        (bridge.Health, bridge.Down) = (0.3f, true);
        End(war, first, won: true);
        Check(war.State.Regions[At("merrow")].BuiltRoads.Count == 8, "not every cell once");
        string kept = Kept(war);

        var second = Fight(EnemyComes(war));
        Check(land.Concat(water).All(c => second.Map.RoadCells[c] == (byte)RoadKind.Built && second.KnownRoad(c)), "the road isn't there");
        Check(water.All(c => !second.KnownRoad(c, Owners.Enemy) && !new SideView(second, Owners.Enemy).Bridged(c)), "the enemy knows it without having seen it");
        var again = second.BridgeAt(water[1])!;
        Check(again is { Down: true, Health: 0.3f, SeenDown: true } && !second.Map.Passable(water[1]), $"the fallen bridge: down {again.Down}, {again.Health}, seen {again.SeenDown}");
        End(war, second, won: true);
        Check(Kept(war) == kept, "it grew, or changed");

        // Repaired, it is whole the next time, and laid again it isn't kept twice.
        var third = Fight(EnemyComes(war));
        var fixed_ = third.BridgeAt(water[1])!;
        (fixed_.Health, fixed_.Down) = (1, false);
        foreach (int c in land) third.State.RoadsLaid.Add(new LaidRoad { Cell = c, Owner = Owners.Player });
        third.State.RoadsLaid.Add(new LaidRoad { Cell = land[0] + 3 * third.Map.Size, Owner = Owners.Enemy });
        End(war, third, won: true);
        Check(war.State.Regions[At("merrow")] is { BuiltRoads.Count: 8, BuiltBridges.Count: 0 }, "kept twice, or still broken");
        var fourth = Fight(EnemyComes(war));
        Check(fourth.BridgeAt(water[1]) is { Down: false, Health: 1 } && fourth.Map.Passable(water[1]), "the repaired bridge");
    }

    public static void ALostRegionKeepsItsRoads()
    {
        int merrow = At("merrow"), ashfields = At("ashfields");
        var war = EnemyComes(NewCampaign());
        var battle = Fight(war);
        BuildABase(battle);
        var (land, _) = RoadPlaces(battle);
        Lay(battle, land);
        var lost = Copy(war);
        End(lost, battle, won: false);
        Check(!lost.View(West).IsFriendly(merrow) && lost.State.Regions[merrow] is { Built.Count: 0, BuiltRoads.Count: 4 }, "buildings and roads after a defeat");
        End(war, battle, won: true);
        Check(war.StandingIn(merrow).Count == 4, "a base that was held");

        // Taken without a battle.
        for (int i = 0; ; i++)
        {
            Check(i < 40, "never taken");
            var copy = Copy(war);
            copy.State.Rng = new Rng((ulong)i + 1);
            Outnumber(copy);
            EnemyComes(copy).EndBattle(null);
            if (copy.View(West).IsFriendly(merrow)) continue;
            Check(copy.State.Regions[merrow] is { Built.Count: 0, BuiltRoads.Count: 4 }, "buildings and roads after a capture");
            break;
        }

        // What was built on an attack stays only if the region was taken.
        foreach (var (kind, won) in new[] { (OperationKind.Offensive, true), (OperationKind.Offensive, false), (OperationKind.Raid, true) })
        {
            var attack = AtBattle(kind);
            var there = new BattleResult { Outcome = won ? "victory" : "defeat", Seconds = 600 };
            there.BuildingsBuilt.Add(new BuiltResult { Type = "depot", X = 60, Z = 60 });
            there.Roads.Add(new RoadCellResult { X = 50, Z = 50, Owner = Owners.Player });
            attack.EndBattle(there);
            Check(attack.StandingIn(ashfields).Count == (won && kind == OperationKind.Offensive ? 1 : 0) && attack.State.Regions[ashfields].BuiltRoads.Count == 1, $"{kind}, won {won}");
        }
    }

    public static void RestoringTwiceChangesNothing()
    {
        var war = EnemyComes(NewCampaign());
        var first = Fight(war);
        BuildABase(first);
        Lay(first, RoadPlaces(first).Land);
        End(war, first, won: true);
        EnemyComes(war);
        BattleSim a = Fight(war), b = Fight(Copy(war));
        Check(WholeMapHash(a.Map) == WholeMapHash(b.Map) && a.State.Buildings.Select(x => (x.Type, x.X, x.Z)).SequenceEqual(b.State.Buildings.Select(x => (x.Type, x.X, x.Z))), "two battles from the same campaign differ");
        Check(SaveGame.Read(SaveGame.Write(a), Data).Result().ToJson() == a.Result().ToJson() && Restored(SaveGame.Read(SaveGame.Write(a), Data)).Count == 4, "lost in the battle's save");

        // An entry point that opens where a building stands: it is left out of that battle, and nothing happens to it.
        var setup = war.BattleSetup();
        setup.Commanders.Clear();
        var entry = a.Map.EntryPoints[0];
        setup.Structures.Add(new StructureSpec { Owner = Owners.Player, Type = "warehouse", Tag = StructureSpec.RestoredTag, X = entry.X, Z = entry.Z, Health = 0.8f });
        var crowded = BattleSim.New(Data, setup);
        Check(Restored(crowded).Count == 4 && crowded.Result().Structures[^1] is { Health: 0.8f } left && (left.X, left.Z) == (entry.X, entry.Z), "one without room is lost");
    }

    public static void BasesOfBeforeDontCountInARaid()
    {
        var war = EnemyComes(NewCampaign());
        var first = Fight(war);
        BuildABase(first);
        End(war, first, won: true);
        var raid = Fight(EnemyComes(war, kind: OperationKind.Raid));
        var depot = Restored(raid)[0];
        Check(raid.State.RaidTargets == 4 && raid.RaidTargetsLeft == 4 && raid.NoRaidTarget(depot), $"{raid.State.RaidTargets} targets");
        var raiders = new SideView(raid, Owners.Enemy);
        Check(raiders.NoRaidTarget(depot.Id) && !raiders.OfTheSite(depot.Id) && Bases(raid).All(b => !raiders.NoRaidTarget(b.Id)), "the raiders would go for it");
        Check(raid.RaidTarget(depot) == false && Bases(raid).All(b => raid.RaidTarget(b) == true) && raid.OtherBasesLost == 0, "the player can't tell which bases count");
        Check(raid.State.Buildings.Where(b => b.Owner == Owners.Enemy || Data.Buildings[b.Type].Id != "depot").All(b => raid.RaidTarget(b) == null), "something else is marked for the raid");
        Destroy(raid, depot);
        Check(raid.OtherBasesLost == 1 && raid.RaidTargetsLeft == 4, $"{raid.OtherBasesLost} others lost, {raid.RaidTargetsLeft} targets left");
        Check(raid.RaidLeft == 3 && raid.State.Outcome == BattleOutcome.None, "it counted");
        Check(raiders.NoRaidTarget(depot.Id), "one that fell unseen turns into a target");
        Destroy(raid, Bases(raid)[0]);
        Check(raid.OtherBasesLost == 1 && raid.RaidTargetsLeft == 3, $"a target counts among the others: {raid.OtherBasesLost}, {raid.RaidTargetsLeft} left");
    }

    public static void BasesInTenRegionsAreSaved()
    {
        var war = NewCampaign();
        var regions = AllRegions.Take(10).ToList();
        BattleResult Result() => new()
        {
            Outcome = "victory", Seconds = 600,
            BuildingsBuilt = Enumerable.Range(0, 20).Select(i => new BuiltResult { Type = "warehouse", X = 40 + i * 4, Z = 60, Health = 0.9f }).ToList(),
            Roads = Enumerable.Range(0, 300).Select(i => new RoadCellResult { X = 20 + i % 200, Z = 80 + i / 200, Owner = Owners.Player }).ToList(),
            Bridges = { new BridgeResult { X = 30, Z = 80, Built = true, Down = true, Health = 0.2f }, new BridgeResult { X = 90, Z = 90, Down = true } },
        };
        int plain = CampaignSave.Write(war).Length, turn = 0;
        foreach (int r in regions)
        {
            // Only the keeping is tried here, with a few vehicles of both sides that nobody misses.
            string id = Campaign.Theater.Regions[r].Def.Id;
            war.State.Regions[r].Controller = West;
            var units = new int[Data.Units.Count];
            units[Data.Unit("main_battle_tank")] = 50;
            int near = Enumerable.Range(0, war.State.Regions.Count).First(x => x != r && war.Friendly(war.State.Regions[x].Controller, East));
            war.State.Forces.Add(new Force { Id = 9000 + 2 * r, Nation = West, Region = r, Units = (int[])units.Clone() });
            war.State.Forces.Add(new Force { Id = 9001 + 2 * r, Nation = East, Region = near, Units = units });
            EnemyComes(war, id).EndBattle(Result());
            Check(war.State.Turn == ++turn && war.StandingIn(r).Count == 20, $"{id}: turn {war.State.Turn}, {war.StandingIn(r).Count} buildings");
        }
        foreach (int r in regions) war.State.Regions[r].Controller = West;
        var loaded = Copy(war);
        foreach (int r in regions)
        {
            string id = Campaign.Theater.Regions[r].Def.Id;
            Check(Kept(loaded, id) == Kept(war, id) && loaded.State.Regions[r] is { BuiltRoads.Count: 300, BuiltBridges.Count: 1 }, $"{id} after loading");
        }
        Check(CampaignSave.Write(war).Length < plain + 60_000, $"the save grew from {plain} to {CampaignSave.Write(war).Length} bytes");
    }
}
