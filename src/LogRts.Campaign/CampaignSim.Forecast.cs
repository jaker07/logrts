using LogRts.Sim;

namespace LogRts.Campaign;

/// <summary>What a nation can expect of an operation, going by what it knows.</summary>
/// <param name="Chance">Of winning, 0 to 1.</param>
/// <param name="OwnLoss">The share of the strength that goes which would be lost on average.</param>
/// <param name="EnemyLoss">The same for the defender, going by the estimate.</param>
/// <param name="Goods">What it takes, by good, besides upkeep.</param>
/// <param name="Strength">What would go.</param>
/// <param name="EnemyStrength">What is thought to be there.</param>
/// <param name="Error">How wrong that can be, as a share.</param>
/// <param name="Seen">The turn it was seen, or -1 for never: then the forecast is worth nothing.</param>
public sealed record Forecast(float Chance, float OwnLoss, float EnemyLoss, float[] Goods, float Strength, float EnemyStrength, float Error, int Seen)
{
    /// <summary>The chance if help comes to the defender, as far as it can be expected; the same as <see cref="Chance"/> when nobody could come.</summary>
    public float Reinforced { get; init; } = Chance;
    /// <summary>The strength that may come, before what coming late takes off it.</summary>
    public float Help { get; init; }
}

public sealed partial class CampaignSim
{
    /// <summary>
    /// Plays an operation out a few hundred times by the model that will decide it, against what the nation believes is
    /// there. It has dice of its own, so asking changes nothing.
    /// </summary>
    /// <param name="supply">The supply the forces are expected to have.</param>
    public Forecast Forecast(int nation, OperationKind kind, int target, IReadOnlyList<Force> forces, float leave = 0, float supply = 1)
    {
        var units = Committed(kind, forces, leave);
        float strength = 0;
        for (int u = 0; u < units.Length; u++)
        {
            int all = forces.Sum(f => f.Units[u]);
            if (units[u] > 0) strength += units[u] * StrengthOf(nation, u) * forces.Sum(f => f.Units[u] * f.HealthOf(u)) / all;
        }
        var seen = State.Nations[nation].Seen[target];
        float met = kind == OperationKind.Raid ? Data.Rules.Operations.Raid.Met : 1;
        var dice = new Rng(((ulong)(uint)State.Turn << 40) ^ ((ulong)(uint)target << 32) ^ ((ulong)(uint)nation << 48) ^ (uint)BitConverter.SingleToInt32Bits(strength));
        var attacker = new FightSide(strength, Fed(nation, units, forces.Count > 0 ? forces[0].Region : Home, supply));
        var defender = new FightSide(seen.Strength * met, 1, CoverOf(target, seen.Fortification));
        ulong thrown = dice.State;
        var (chance, own, enemy) = AutoResolve.Forecast(Data.Rules.Combat, attacker, defender, seen.Error, dice);
        // With the same throws, so that what differs is the help and not the luck.
        float help = HelpExpected(nation, target), late = help * Data.Rules.Operations.Help.WorthFor(kind);
        float reinforced = late <= 0 ? chance : AutoResolve.Forecast(Data.Rules.Combat, attacker, defender with { Strength = defender.Strength + late }, seen.Error, new Rng(thrown)).Chance;
        return new Forecast(chance, own, enemy * met, OperationNeeds(nation, units, forces.Count > 0 ? forces[0].Region : Home), strength, seen.Strength, seen.Error, seen.Turn) { Reinforced = reinforced, Help = help };
    }

    /// <summary>
    /// The supply an operation would have, 0 to 1, if its nation gave no more orders. It has what is in the stock it draws on once the
    /// factories have run, on the rail grid all of the nation's: what is sent by road now comes too late. It and the upkeep of the forces
    /// that share that stock are served in the good's order.
    /// </summary>
    internal float SupplyExpected(int nation, OperationKind kind, int from, IReadOnlyList<Force> forces, float leave = 0)
    {
        var units = Committed(kind, forces, leave);
        var needs = OperationNeeds(nation, units, from);
        var stock = (float[])StockAt(nation, from).Clone();
        if (Holds(nation, from)) Work(nation, PlansSharing(nation, from), stock, false);
        var upkeep = new float[stock.Length];
        foreach (int r in OnGrid(from) ? GridOf(nation) : new[] { from }) Add(upkeep, UpkeepAt(nation, r));
        float Got(int good)
        {
            // Whichever comes first in the good's order is served before the other.
            bool first = RankOf(nation, good, SupplyUse.Operation) < RankOf(nation, good, SupplyUse.Forces);
            float left = first ? Math.Max(0, stock[good] - needs[good]) : stock[good];
            float usual = upkeep[good] <= 0 ? 1 : Math.Min(1, left / upkeep[good]);
            if (needs[good] <= 0) return usual;
            return Math.Min(usual, (first ? stock[good] : Math.Max(0, stock[good] - upkeep[good])) / needs[good]);
        }
        return Math.Min(Got(Data.FuelGood), AmmunitionShare(nation, units, Got(Data.Ammunition), Got(Data.Drones)));
    }

    /// <summary>
    /// What each major nation can see now: forces next to land its side holds, with an error that recon vehicles near them
    /// make smaller. Of the rest it keeps what it last knew.
    /// </summary>
    internal void Look()
    {
        var recon = Enumerable.Range(0, Data.Game.Units.Count).Where(Data.IsRecon).ToArray();
        for (int n = 0; n < State.Nations.Count; n++)
        {
            if (!Data.Nations[n].Def.Major) continue;
            for (int r = 0; r < State.Regions.Count; r++)
            {
                var region = State.Regions[r];
                var near = Data.Theater.Regions[r].Neighbors;
                bool friend = Friendly(region.Controller, n);
                if (!friend && !near.Any(o => Friendly(State.Regions[o].Controller, n))) continue;
                float error = 0, wrong = 0;
                if (!friend)
                {
                    int scouts = State.Forces.Where(f => Friendly(f.Nation, n) && near.Contains(f.Region)).Sum(f => recon.Sum(u => f.Units[u]));
                    error = Data.Rules.View.Error * (State.Nations[n].Level is { } level ? Data.Ai.Levels[level].Error : 1);
                    error = Math.Min(0.9f, error) / (1 + Data.Rules.View.Recon * scouts);
                    wrong = State.Rng.Range(-error, error);
                }
                State.Nations[n].Seen[r] = new Sighting
                {
                    Turn = State.Turn, Error = error, Fortification = region.Fortification,
                    // Forces only passing through don't defend it, and aren't counted.
                    Strength = StrengthOf(State.Forces.Where(f => f.Region == r && !Friendly(f.Nation, n) && Friendly(f.Nation, region.Controller))) * (1 + wrong),
                };
            }
        }
    }
}
