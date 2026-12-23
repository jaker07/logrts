namespace LogRts.Sim;

public sealed partial class BattleSim
{
    /// <summary>Where a new battle's map comes from: a map of its own, which the battle goes on to change. Only the headless
    /// test runner replaces it, so that the same map isn't generated for test after test.</summary>
    public static Func<RegionSpec, GameData, MapState> MapSource
    {
        get => Opened;
        set => _maps = value;
    }
    static Func<RegionSpec, GameData, MapState> _maps = MapGenerator.Generate;

    /// <summary>The region's map with its entry points as they are now. That is settled on the finished map, because the ground must
    /// stay the same whatever comes in.</summary>
    static MapState Opened(RegionSpec region, GameData data)
    {
        // The generator isn't told, so it can't make another map of it.
        var ground = region.Variation(0);
        ground.EntryPoints = region.EntryPoints.Select(e => new EntrySpec { Id = e.Id, Kind = e.Kind, Edge = e.Edge, Owner = e.Owner }).ToList();
        var map = _maps(ground, data);
        foreach (var entry in region.EntryPoints)
        {
            if (entry.Opens == null) continue;
            var there = map.EntryPoints.Find(e => e.Id == entry.Id)!;
            if (entry.Opens == "") map.EntryPoints.Remove(there);
            else (there.Id, there.Kind) = (entry.OpenId, entry.Opens);
        }
        return map;
    }
}
