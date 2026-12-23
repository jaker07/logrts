namespace LogRts.Campaign;

/// <summary>Where goods come into a battle for one side.</summary>
/// <param name="Kind">"road", "rail" or "port".</param>
/// <param name="Room">What the links behind it have left for a turn, in goods.</param>
public sealed record SupplyEntry(string Kind, float Room);

/// <summary>Goods of one place that are spoken for by a battle. Nothing has been taken from the place yet.</summary>
/// <param name="Place">A region, or <see cref="CampaignSim.Home"/>.</param>
/// <param name="Starts">What the headquarters starts with.</param>
/// <param name="Arrives">What would arrive if the battle went on to its last minute.</param>
public sealed record ReservedGoods(int Place, int Good, float Starts, float Arrives);

/// <summary>
/// What one side is supplied with in a battle. All lists are by good. Asking changes nothing, and while the turn waits for the
/// battle the answer stays the same, so whoever settles the account afterwards can ask again.
/// </summary>
public sealed class BattleSupply
{
    /// <summary>Whose goods they are.</summary>
    public int Nation { get; init; }
    /// <summary>One or two; a side is never without.</summary>
    public List<SupplyEntry> Entries { get; init; } = new();
    /// <summary>What the headquarters starts with, and the part of it that no stock had: the floor's, which nobody pays for.</summary>
    public float[] Start { get; init; } = Array.Empty<float>();
    public float[] StartFree { get; init; } = Array.Empty<float>();
    /// <summary>What arrives in a minute, and the part of it that is the floor's.</summary>
    public float[] Rate { get; init; } = Array.Empty<float>();
    public float[] RateFree { get; init; } = Array.Empty<float>();
    /// <summary>Which of the entries each good comes in by.</summary>
    public int[] By { get; init; } = Array.Empty<int>();
    /// <summary>Everything that isn't free, by where it is taken from.</summary>
    public List<ReservedGoods> Reserved { get; init; } = new();
}
