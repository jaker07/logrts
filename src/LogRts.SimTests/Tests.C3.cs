using System.Collections.Concurrent;
using System.Numerics;
using System.Security.Cryptography;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.SimTests;

// Phase 5, C3: the terrain of a region decides what its battle map is like.
public static partial class Tests
{
    /// <summary>The ground a campaign battle for a region is fought on.</summary>
    static RegionSpec GroundOf(CampaignSim sim, int region)
    {
        sim.BattleOperation!.Target = region;
        sim.State.Regions[region].Controller = East;
        foreach (var f in sim.State.Forces.Where(f => f.Nation == East).ToList()) f.Region = region;
        return sim.BattleSetup().Region;
    }

    static string WholeMapHash(MapState map)
    {
        var heights = new byte[map.Heights.Length * sizeof(float)];
        Buffer.BlockCopy(map.Heights, 0, heights, 0, heights.Length);
        return Convert.ToHexString(SHA256.HashData(heights.Concat(map.GroundCells).Concat(map.RoadCells).Concat(map.DepositGood).Concat(map.Blocked).ToArray()))[..16];
    }

    /// <summary>The first terrain type stays the map it was, to the last tree.</summary>
    public static void IndustrialMapsAreUnchanged()
    {
        string[] expected = { "ABEB8615A21FB1D6", "442851C2EB89289C", "7E5816E07F86EFE8", "502A23526CF977D9", "29B63FDDDD5CE7F4" };
        var sim = AtBattle();
        var got = Enumerable.Range(0, Campaign.Theater.Regions.Count).Where(r => Campaign.Theater.Regions[r].Def.Terrain == "industrial_mixed")
            .Select(r => WholeMapHash(ReadOnlyMap(GroundOf(sim, r), Data))).Append(WholeMapHash(ReadOnlyMap(Setup("base_vs_base").Region, Data))).ToArray();
        Check(got.SequenceEqual(expected), string.Join(", ", got.Select(h => $"\"{h}\"")));
    }

    [Long]
    public static void EveryTerrainMakesAFairMap()
    {
        var sim = AtBattle();
        var grounds = Enumerable.Range(0, Campaign.Theater.Regions.Count).Select(r => (Campaign.Theater.Regions[r].Def, Ground: GroundOf(sim, r))).ToList();
        Check(grounds.Select(g => g.Ground.Terrain).Distinct().Count() == 6, "the theater has another number of terrain types");
        var bad = new ConcurrentBag<string>();
        Parallel.ForEach(grounds, g =>
        {
            MapState map;
            try { map = ReadOnlyMap(g.Ground, Data); }
            catch (InvalidDataException e) { bad.Add($"{g.Def.Name}: {e.Message}"); return; }
            CheckFair(map, g.Def.Name, bad);
            float open = map.Cost.Count(c => c != 0) / (float)map.Cost.Length;
            if (open < 0.6f) bad.Add($"{g.Def.Name}: only {open:P0} can be driven over");
            // A base needs room: most of the ground in a headquarters' reach can be driven over and built on.
            foreach (var (x, z) in new[] { (map.StartX, map.StartZ), (map.EnemyX, map.EnemyZ) })
            {
                var near = Enumerable.Range(0, map.Cost.Length).Where(i => Vector2.Distance(map.Center(i), map.Center(map.Index(x, z))) <= 128).ToList();
                float room = near.Count(i => map.Blocked[i] == 0 && map.GroundAt(i) is not (Ground.Water or Ground.Rock)) / (float)near.Count;
                if (room < 0.7f) bad.Add($"{g.Def.Name}: only {room:P0} of the ground round a headquarters is free");
            }
        });
        Check(bad.IsEmpty, $"{bad.Count} problems: " + string.Join("; ", bad.Take(12)));
    }

    public static void TerrainTypesDiffer()
    {
        var sim = AtBattle();
        // The average share of the map under each kind of ground, by terrain.
        var shares = Enumerable.Range(0, Campaign.Theater.Regions.Count).GroupBy(r => Campaign.Theater.Regions[r].Def.Terrain).ToDictionary(g => g.Key, g =>
        {
            var maps = g.Select(r => ReadOnlyMap(GroundOf(sim, r), Data)).ToList();
            float Of(Ground kind) => maps.Average(m => m.GroundCells.Count(c => c == (byte)kind) / (float)m.GroundCells.Length);
            return (Woods: Of(Ground.Forest), Water: Of(Ground.Water), Town: Of(Ground.Urban), Rock: Of(Ground.Rock), High: maps.Average(m => m.Heights.Average()));
        });
        var first = shares["industrial_mixed"];
        Check(shares["forest"].Woods > 0.28f && shares["forest"].Woods > first.Woods * 2.5f, $"forest: {shares["forest"].Woods:P0} woods");
        Check(shares["plains"].Woods < first.Woods * 0.6f && shares["plains"].Town < first.Town, $"plains: {shares["plains"].Woods:P0} woods, {shares["plains"].Town:P1} town");
        Check(shares["urban"].Town > 0.25f && shares.Where(s => s.Key != "urban").All(s => s.Value.Town < 0.05f), $"urban: {shares["urban"].Town:P0} town");
        Check(shares["coast"].Water > 0.17f && shares.Where(s => s.Key != "coast").All(s => s.Value.Water < shares["coast"].Water - 0.05f), $"coast: {shares["coast"].Water:P0} water");
        Check(shares.Where(s => s.Key != "hills").All(s => s.Value.High < shares["hills"].High - 1 && s.Value.Rock < shares["hills"].Rock), $"hills: {shares["hills"].High:0.0} m high, {shares["hills"].Rock:P1} rock");
        Check(DataWith("terrain.json", "\"sea\": 58", "\"sea\": 0").Terrain["coast"].Sea == 0, "the figures aren't read from terrain.json");
    }
}
