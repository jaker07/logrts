namespace LogRts.Sim;

public sealed partial class BattleSim
{
    /// <summary>Where a new battle's map comes from: a map of its own, which the battle goes on to change. Only the headless
    /// test runner replaces it, so that the same map isn't generated for test after test.</summary>
    public static Func<RegionSpec, GameData, MapState> MapSource { get; set; } = MapGenerator.Generate;
}
