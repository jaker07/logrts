using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.SimTests;

// Phase 5, B2: in a played battle the region is damaged by what was wrecked.
public static partial class Tests
{
    /// <summary>A battle on Ashfields with two iron mines and a steel mill, damaged as said, and its result with nothing wrecked.</summary>
    static (CampaignSim Sim, RegionState Region, BattleResult Result) OnIndustry(OperationKind kind, bool won, float damage = 0, int fortification = 0)
    {
        var sim = AtBattle(kind);
        var region = sim.State.Regions[At("ashfields")];
        Array.Clear(region.Facilities);
        Array.Clear(region.Damage);
        foreach (var (id, levels) in new[] { ("iron_mine", 2), ("steel_mill", 1) })
            (region.Facilities[Data.Building(id)], region.Damage[Data.Building(id)]) = (levels, damage);
        (region.TransportDamage, region.Fortification) = (0, fortification);
        var result = new BattleResult { Outcome = won ? "victory" : "defeat", Seconds = 1200 };
        // As the battle tells it, to two places.
        result.Structures.AddRange(sim.BattleSetup().Structures.Select(s => new StructureResult
        {
            Tag = s.Tag, Type = s.Type, Owner = s.Owner, StartHealth = s.Health, Health = MathF.Round(s.Health, 2),
        }));
        return (sim, region, result);
    }

    static OperationResult Ended(CampaignSim sim, BattleResult result)
    {
        sim.EndBattle(result);
        return sim.State.Results.Single(r => r.Played);
    }

    static float DamageOf(RegionState region, string facility) => region.Damage[Data.Building(facility)];

    static IEnumerable<StructureResult> Tagged(BattleResult result, string tag) => result.Structures.Where(s => s.Tag == tag);

    public static void ARaidDamagesWhatItDestroyed()
    {
        var (sim, region, result) = OnIndustry(OperationKind.Raid, won: true, fortification: 3);
        Check(Tagged(result, "facility:iron_mine").Count() == 2 && Tagged(result, "fortification").Count() == 6, "the battle doesn't have what the test wrecks");
        Tagged(result, "facility:iron_mine").First().Health = 0;
        Tagged(result, "facility:steel_mill").Single().Health = 0.6f;
        // What only serves the facilities stands for nothing.
        foreach (var s in result.Structures.Where(s => s.Tag.StartsWith("site:"))) s.Health = 0;
        foreach (var bunker in Tagged(result, "fortification").Take(5)) bunker.Health = 0;
        // One of the map's two bridges is down; one that was built in the battle is nothing to the region.
        result.Bridges.Add(new BridgeResult { Health = 0, Down = true });
        result.Bridges.Add(new BridgeResult { Health = 1 });
        result.Bridges.Add(new BridgeResult { Health = 0, Down = true, Built = true });

        var told = Ended(sim, result);
        var played = Campaign.Rules.Operations.Played;
        Near(DamageOf(region, "iron_mine"), 0.5f, 0.001f, "one of two mines destroyed");
        Near(DamageOf(region, "steel_mill"), 0.4f, 0.001f, "a mill at 60%");
        Near(region.TransportDamage, played.Bridges / 2, 0.001f, "half the bridges down");
        Check(region.Fortification == 1, $"five bunkers of six took {3 - region.Fortification} levels");
        Check(told.StockLost == 0, "a raid that hit the industry burns stock as well");
        var seen = sim.View(West).Reports.Where(r => r.Region == told.Target).Select(r => r.Kind).ToList();
        Check(seen.Count(k => k == ReportKind.FacilityWrecked) == 2 && seen.Contains(ReportKind.BridgesWrecked) && seen.Contains(ReportKind.BunkersWrecked), "the report doesn't name what was destroyed");

        // Nothing but bases: some of the stock burns, and only if the raid got through.
        foreach (bool won in new[] { true, false })
        {
            var (again, ground, empty) = OnIndustry(OperationKind.Raid, won);
            var taken = Ended(again, empty);
            Check(ground.Damage.All(d => d == 0) && ground.TransportDamage == 0, "something was damaged that nothing was wrecked of");
            Near(taken.StockLost, won ? played.RaidStock : 0, 0.001f, $"stock burnt, raid won {won}");
            Check(again.View(West).Reports.Any(r => r.Kind == ReportKind.StockBurned) == won, "the burnt stock isn't told");
        }
    }

    public static void AnUntouchedMillWorksAfterTheCapture()
    {
        // Already damaged by an amount that two places don't hold exactly.
        var (sim, region, result) = OnIndustry(OperationKind.Offensive, won: true, damage: 0.2667f, fortification: 2);
        var told = Ended(sim, result);
        Check(told.Captured, "the region wasn't taken");
        Near(DamageOf(region, "steel_mill"), 0.2667f, 0.0001f, "the untouched mill");
        Near(DamageOf(region, "iron_mine"), 0.2667f, 0.0001f, "the untouched mines");
        Check(region.TransportDamage == 0 && region.Fortification == 1, "a capture costs more than its level of fortification");
    }

    public static void RepairedInTheBattleIsRepairedAfter()
    {
        var (sim, region, result) = OnIndustry(OperationKind.Offensive, won: false, damage: 0.4f);
        Tagged(result, "facility:steel_mill").Single().Health = 1;
        Tagged(result, "facility:iron_mine").First().Health = 1;
        Ended(sim, result);
        Near(DamageOf(region, "steel_mill"), 0, 0.001f, "the repaired mill");
        Near(DamageOf(region, "iron_mine"), 0.2f, 0.001f, "one mine of two repaired");
    }

    public static void DamageNeverPassesTheWhole()
    {
        // At 0.97 the buildings start at the least health there is, so destroying them takes less than that off them.
        foreach (float before in new[] { 0.5f, 0.97f, 1f })
        {
            var (sim, region, result) = OnIndustry(OperationKind.Raid, won: true, damage: before);
            region.TransportDamage = 0.9f;
            foreach (var s in result.Structures) s.Health = 0;
            result.Bridges.Add(new BridgeResult { Health = 0, Down = true });
            var told = Ended(sim, result);
            Near(DamageOf(region, "steel_mill"), 1, 0.001f, $"a mill destroyed from {before}");
            Near(DamageOf(region, "iron_mine"), 1, 0.001f, $"mines destroyed from {before}");
            Check(region.Damage.All(d => d is >= 0 and <= 1) && told.Damage.Sum() <= 2 * (1 - before) + 0.001f && region.TransportDamage == 1, "damage passes the whole");
        }
    }

    public static void RetreatingFromARaidLeavesTheRegionToIt()
    {
        // The same raid, lost on the field and left at once, with nothing wrecked in either.
        foreach (bool left in new[] { false, true })
        {
            var sim = Raided();
            var region = sim.State.Regions[sim.BattleOperation!.Target];
            Array.Clear(region.Damage);
            region.TransportDamage = 0;
            region.Built.Add(new BuiltResult { Type = "warehouse", X = 10, Z = 10, Health = 1 });
            var result = new BattleResult { Outcome = left ? "withdrawn" : "defeat", Seconds = 5 };
            result.Structures.Add(new StructureResult { Tag = StructureSpec.RestoredTag, Type = "warehouse", Owner = Owners.Player, X = 10, Z = 10, StartHealth = 1, Health = 1 });
            var told = Ended(sim, result);
            var raid = Campaign.Rules.Operations.Raid;
            Near(told.TransportDamage, left ? raid.Transport : 0, 0.001f, $"damage to the roads, left {left}");
            Near(told.StockLost, left ? raid.Stock : Campaign.Rules.Operations.Played.RaidStock, 0.001f, $"stock burnt, left {left}");
            Near(region.Built.Single().Health, left ? 1 - raid.Damage : 1, 0.001f, $"what was built there, left {left}");
        }
    }
}
