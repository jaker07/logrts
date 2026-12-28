using LogRts.Sim;

namespace LogRts.Campaign;

// What a fight wrecks in a region. One that is worked out goes by the set figures (Aftermath); in one that was played,
// the region is damaged by what was wrecked on its map (CAMPAIGN.md, section 9).
public sealed partial class CampaignSim
{
    /// <summary>Health is told to two places, so a building that is out by less than this hasn't been touched.</summary>
    const float Untouched = 0.006f;

    /// <summary>Called once the rules have set the damage, the stock lost and the vehicles captured.</summary>
    /// <param name="played">What came of the battle; null when the fight was worked out.</param>
    void BattleDamage(OperationResult result, bool won, BattleResult? played)
    {
        if (played == null) return;
        var rules = Data.Rules.Operations.Played;
        var region = State.Regions[result.Target];
        var buildings = Data.Game.Buildings;
        // Whoever leaves the field to raiders leaves them the time to do what they came for: at least the set figures.
        var least = LeftToRaiders(result, played) ? (result.Damage, result.TransportDamage, result.StockLost) : (new float[buildings.Count], 0, 0);
        float labLeast = LeftToRaiders(result, played) ? result.LabDamage : 0;
        result.LabDamage = 0;
        result.Damage = new float[buildings.Count];
        result.BuildingsDestroyed = new int[buildings.Count];

        // A facility's buildings share its levels evenly: each stands for the same part of what still works.
        bool industry = false;
        foreach (var group in played.Structures.Where(s => s.Tag.StartsWith(FacilityTag)).GroupBy(s => s.Tag))
        {
            int b = Data.Game.Building(group.Key[FacilityTag.Length..]);
            float working = 1 - region.Damage[b];
            float after = group.Average(s => MathF.Abs(s.Health - s.StartHealth) < Untouched ? working
                : s.Health > s.StartHealth ? s.Health // repaired in the battle
                : working * s.Health / s.StartHealth);
            result.Damage[b] = working - after;
            result.BuildingsDestroyed[b] = group.Count(s => s.Health <= 0);
            industry |= group.Any(s => s.Health < s.StartHealth - Untouched);
        }

        // The laboratory has no building on the map: it suffers as the facilities there did on the whole.
        var works = played.Structures.Where(s => s.Tag.StartsWith(FacilityTag)).Select(s => Data.Game.Building(s.Tag[FacilityTag.Length..])).Distinct().ToList();
        if (region.Lab > 0)
            result.LabDamage = Math.Max(labLeast, works.Count == 0 ? 0 : Math.Clamp(works.Average(b => Math.Max(0, result.Damage[b])), 0, 1 - region.LabDamage));

        // Neither entry roads nor road cells can be destroyed, so what shows the damage to the roads is the map's own bridges. They are
        // kept between battles, so only what this battle added counts (or took away, by mending).
        var bridges = played.Bridges.Where(b => !b.Built).ToList();
        float broken = bridges.Count == 0 ? 0 : bridges.Average(b => Broken(b.Down, b.Health));
        float before = bridges.Count == 0 ? 0 : region.Bridges.Sum(b => Broken(b.Down, b.Health)) / bridges.Count;
        result.TransportDamage = (broken - before) * rules.Bridges;
        result.BridgesDestroyed = Math.Max(0, bridges.Count(b => b.Down) - region.Bridges.Count(b => b.Down));

        result.BunkersDestroyed = played.Structures.Count(s => s.Tag == BunkerTag && s.Health <= 0);
        result.FortificationLost = Math.Min(region.Fortification, result.BunkersDestroyed / BunkersPerLevel);

        // What a taken region's stock loses stays by the rules. A raid that got through and left the industry alone burns some.
        if (!result.Captured) result.StockLost = result.Kind == OperationKind.Raid && won && !industry ? rules.RaidStock : 0;

        for (int b = 0; b < buildings.Count; b++)
            if (least.Item1[b] > 0) result.Damage[b] = Math.Max(result.Damage[b], Math.Min(least.Item1[b], 1 - region.Damage[b]));
        if (least.Item2 > 0) result.TransportDamage = Math.Max(result.TransportDamage, least.Item2);
        result.StockLost = Math.Max(result.StockLost, least.Item3);

        TellDamage(result);
        KeepBridges(result, bridges);
    }

    static float Broken(bool down, float health) => down ? 1 : Math.Clamp(1 - health, 0, 1);

    /// <summary>The player was raided and retreated from the battle.</summary>
    bool LeftToRaiders(OperationResult result, BattleResult played) =>
        result.Kind == OperationKind.Raid && result.Attacker.Nation != State.PlayerNation && played.Outcome == "withdrawn";

    /// <summary>What was wrecked, to everyone who was in the fight.</summary>
    void TellDamage(OperationResult result)
    {
        int at = result.Target;
        foreach (int nation in result.Defenders.Select(d => d.Nation).Append(result.Attacker.Nation).Distinct())
        {
            for (int b = 0; b < result.Damage.Length; b++)
                if (result.Damage[b] >= 0.005f || result.BuildingsDestroyed[b] > 0)
                    Report(ReportKind.FacilityWrecked, nation, at, amount: result.Damage[b], item: b, note: result.BuildingsDestroyed[b].ToString());
            if (result.TransportDamage >= 0.005f) Report(ReportKind.BridgesWrecked, nation, at, amount: result.TransportDamage, note: result.BridgesDestroyed.ToString());
            if (result.LabDamage >= 0.005f) Report(ReportKind.LabWrecked, nation, at, amount: result.LabDamage);
            if (result.BunkersDestroyed > 0) Report(ReportKind.BunkersWrecked, nation, at, amount: result.BunkersDestroyed, note: result.FortificationLost.ToString());
            if (result.Kind == OperationKind.Raid && result.StockLost > 0) Report(ReportKind.StockBurned, nation, at, amount: result.StockLost);
        }
    }
}
