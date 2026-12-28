using LogRts.Sim;

namespace LogRts.Campaign;

// What the player builds in a region's battles stays there for the next one (CAMPAIGN.md, section 12). Buildings stay as long as the
// player's side holds the region; roads and bridges stay whoever does. Goods, supply lines and settings aren't kept.
public sealed partial class CampaignSim
{
    /// <summary>The player's buildings from earlier battles that stand in a region. None where the player's side doesn't hold it.</summary>
    public IReadOnlyList<BuiltResult> StandingIn(int region) =>
        Friendly(State.Regions[region].Controller, State.PlayerNation) ? State.Regions[region].Built : Array.Empty<BuiltResult>();

    /// <summary>Puts what was saved in a region into its battle.</summary>
    void BattleStructures(BattleSetup setup, int region)
    {
        foreach (var b in StandingIn(region))
            setup.Structures.Add(new StructureSpec { Owner = Owners.Player, Type = b.Type, Tag = StructureSpec.RestoredTag, X = b.X, Z = b.Z, Turn = b.Turn, Health = b.Health, Level = b.Level });
        setup.Roads.AddRange(State.Regions[region].BuiltRoads);
        setup.Bridges.AddRange(State.Regions[region].BuiltBridges);
        setup.Bridges.AddRange(State.Regions[region].Bridges);
    }

    /// <summary>After an operation, whether it was fought as a battle or worked out.</summary>
    /// <param name="played">What came of the battle; null when it was worked out.</param>
    void KeepStructures(OperationResult result, BattleResult? played)
    {
        var region = State.Regions[result.Target];
        bool held = Friendly(region.Controller, State.PlayerNation);
        if (played == null)
        {
            // Raiders wreck a base as they do a facility. A capture has cleared it already.
            if (!held || result.Kind != OperationKind.Raid || result.Outcome > FightOutcome.Win) return;
            Raided(region);
            return;
        }
        // Those of before first, in their order: each levels the ground after the one before it, as when they were built.
        region.Built = !held ? new() : played.Structures.Where(s => s.Tag == StructureSpec.RestoredTag && s.Health > 0)
            .Select(s => new BuiltResult { Type = s.Type, X = s.X, Z = s.Z, Turn = s.Turn, Health = s.Health, Level = s.Level }).Concat(played.BuildingsBuilt).ToList();
        if (LeftToRaiders(result, played)) Raided(region);
        var known = region.BuiltRoads.Select(c => (c.X, c.Z)).ToHashSet();
        region.BuiltRoads.AddRange(played.Roads.Where(c => c.Owner == Owners.Player && known.Add((c.X, c.Z))).Select(c => new CellSpec { X = c.X, Z = c.Z }));
        region.BuiltBridges = played.Bridges.Where(b => b.Built && (b.Down || b.Health < 1))
            .Select(b => new BridgeSpec { X = b.X, Z = b.Z, Health = b.Health, Down = b.Down }).ToList();
        Settle(); // bridges have fallen, or been mended
    }

    /// <summary>
    /// How a played battle left the map's own bridges. With all of them down the region is off the rail grid until they are rebuilt.
    /// This is done before the fight is settled, so a region taken in it doesn't join the taker's grid for a moment.
    /// </summary>
    /// <param name="own">The map's own bridges as the battle left them; none where the map has none.</param>
    void KeepBridges(OperationResult result, List<BridgeResult> own)
    {
        var region = State.Regions[result.Target];
        int holder = region.Controller;
        var before = JoinedTo(holder);
        region.Bridges = own.Where(b => b.Down || b.Health < 1)
            .Select(b => new BridgeSpec { X = b.X, Z = b.Z, Health = b.Health, Down = b.Down }).ToList();
        region.BridgesOut = own.Count > 0 && own.All(b => b.Down);
        var after = JoinedTo(holder);
        // What a taken region's loss cuts off behind it is not the bridges' doing.
        foreach (int cut in before.Except(after).Where(r => r == result.Target || !result.Captured).Order())
            foreach (int nation in result.Defenders.Select(d => d.Nation).Append(result.Attacker.Nation).Append(holder).Distinct())
                Report(ReportKind.OffTheGrid, nation, cut);
    }

    void Raided(RegionState region)
    {
        foreach (var b in region.Built) b.Health = MathF.Round(b.Health - Data.Rules.Operations.Raid.Damage, 2);
        region.Built.RemoveAll(b => b.Health <= 0);
    }

    /// <summary>A region has changed hands, by an operation or by a passing clash. The enemy keeps none of the player's buildings.</summary>
    void StructuresChangeHands(int region, int before, int now)
    {
        if (!Friendly(now, State.PlayerNation)) State.Regions[region].Built.Clear();
    }
}
