namespace LogRts.Sim;

// What a side has from home: what its headquarters starts with, and what keeps arriving at its entry points.
public sealed partial class BattleSim
{
    /// <summary>The share more goods a side gets from the level its commander plays at (AI_OPPONENT.md, section 12); only
    /// Hard has any, and in a campaign its nation's home has it instead. It counts for what the side starts with and for what home sends it.</summary>
    static float GoodsBonus(GameData data, BattleSetup setup, int owner) =>
        setup.Commanders.Find(c => c.Owner == owner) is not { } c ? 0 : c.GoodsBonus is { } said ? said : data.AiRules.Difficulties.TryGetValue(c.Difficulty, out var level) ? level.GoodsBonus : 0;

    static float[] StartingGoods(GameData data, BattleSetup setup, int owner)
    {
        var goods = data.Amounts(owner == Owners.Enemy && setup.EnemyStartingGoods != null ? setup.EnemyStartingGoods : setup.StartingGoods);
        float bonus = GoodsBonus(data, setup, owner);
        for (int i = 0; i < goods.Length; i++) goods[i] = MathF.Round(goods[i] * (1 + bonus));
        return goods;
    }

    /// <summary>What comes in from home. A campaign lists it; for a battle on its own it is rolled: how strong the
    /// economy is sets every rate, and chance which extras are on offer.</summary>
    static void RollSupply(GameData data, BattleSetup setup)
    {
        if (setup.Economy is not { } economy) return;
        var rules = data.Rules.Supply;
        var rng = new Rng((ulong)(economy.Seed ?? setup.Region.Seed));
        if (economy.Strength <= 0) economy.Strength = rng.Range(rules.MinStrength, rules.MaxStrength);
        // Each side has its own entry points, and both are sent the same: the first line at each side's first, and so on.
        var sides = setup.Region.EntryPoints.GroupBy(e => e.Owner).OrderBy(e => e.Key).Select(e => e.ToList()).ToList();
        var entries = sides.Count > 0 ? sides[0] : new List<EntrySpec>();
        setup.StrategicSupply = setup.StrategicSupply.Where(s => s.Source != "").ToList();
        foreach (var line in rules.Lines)
        {
            bool offered = rng.Range(0, 1) <= line.Chance;
            float rate = MathF.Round(line.PerMinute * economy.Strength * rng.Range(0.75f, 1.25f));
            int at = line.Entry >= 0 ? Math.Min(line.Entry, entries.Count - 1) : (int)rng.Range(0, entries.Count - 0.001f);
            if (!offered) continue;
            foreach (var side in sides)
                setup.StrategicSupply.Add(new SupplySpec
                {
                    EntryPoint = side[Math.Min(at, side.Count - 1)].Id, Good = line.Good, PerMinute = MathF.Round(rate * (1 + GoodsBonus(data, setup, side[0].Owner))),
                });
        }
    }

    void TickSupply()
    {
        for (int i = 0; i < _supply.Length; i++)
        {
            var (entry, good, perTick, total, _) = _supply[i];
            float add = total > 0 ? MathF.Min(perTick, (float)(total - State.Arrived[i])) : perTick;
            if (add <= 0) continue;
            float had = entry.Stock[good];
            entry.Stock[good] = MathF.Min(entry.Capacity, had + add);
            State.Arrived[i] += MathF.Max(0, entry.Stock[good] - had);
        }
    }
}
