namespace LogRts.Campaign;

/// <summary>How a region of its side stands against what is thought to be next to it.</summary>
public enum ThreatLevel { None, Outnumbered, Empty }

/// <param name="Region">One of its regions with the enemy beside it.</param>
/// <param name="From">The neighbor with the most enemy strength, as it was last seen.</param>
/// <param name="Own">The strength there now.</param>
/// <param name="Enemy">What was seen in <paramref name="From"/>.</param>
/// <param name="Error">How wrong that can be, as a share.</param>
/// <param name="Key">It counts toward winning the war.</param>
public sealed record Threat(int Region, int From, float Own, float Enemy, float Error, bool Key, ThreatLevel Level)
{
    /// <summary>Worth a question before the turn ends: a key region that is empty or outnumbered.</summary>
    public bool Serious => Key && Level != ThreatLevel.None;
}

public sealed partial class NationView
{
    /// <summary>
    /// Each region of its own that the enemy could attack, the most pressing first. It goes by what the nation has seen and nothing else: what the
    /// enemy sends to the front this turn isn't in it. An attack comes from one region, so neighbors aren't added up.
    /// </summary>
    public IReadOnlyList<Threat> Threats()
    {
        var list = new List<Threat>();
        foreach (int region in Regions)
        {
            int from = Map(region).Neighbors.Where(n => IsEnemy(n) && Seen(n).Turn >= 0 && Seen(n).Strength > 0).OrderByDescending(n => Seen(n).Strength).ThenBy(n => n).DefaultIfEmpty(-1).First();
            if (from < 0) continue;
            float own = StrengthIn(region), enemy = Seen(from).Strength;
            var level = own <= 0 ? ThreatLevel.Empty : enemy > own * _sim.CoverOf(region, Region(region)!.Fortification) ? ThreatLevel.Outnumbered : ThreatLevel.None;
            list.Add(new Threat(region, from, own, enemy, Seen(from).Error, Map(region).Def.Key, level));
        }
        return list.OrderByDescending(t => t.Serious).ThenByDescending(t => t.Level).ThenByDescending(t => t.Enemy - t.Own).ThenBy(t => t.Region).ToList();
    }

    /// <summary>Vehicles at home that no order has claimed: the reserves.</summary>
    public int Reserves => Enumerable.Range(0, Data.Game.Units.Count).Sum(PoolFree);
    /// <summary>Those of them that fight.</summary>
    public int ArmedReserves => Enumerable.Range(0, Data.Game.Units.Count).Where(u => StrengthOf(u) > 0).Sum(PoolFree);
}
