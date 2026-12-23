using LogRts.Campaign;

namespace LogRts.SimTests;

// Phase 5, G1: fights that are worked out against battles that are played.
public static partial class Tests
{
    public static void AWorkedOutOperationHasTheFreeGoodsOfABattle()
    {
        // Four to one, with nothing in store: what a battle gives for free carries a few vehicles, not an army.
        (float With, float Without, FightOutcome Fought) Attack(int size)
        {
            var sim = Quiet();
            var force = Army(sim, West, "merrow", size);
            Army(sim, East, "ashfields", size / 4);
            Stocked(sim, "ashfields");
            sim.EndTurn();
            float Chance(float supply) => sim.View(West).Forecast(OperationKind.Offensive, At("ashfields"), new[] { force }, 0, supply).Chance;
            var chances = (Chance(1), Chance(0));
            // The fight itself goes by the same figure as its forecast.
            foreach (var nation in sim.State.Nations) Array.Clear(nation.Goods);
            Array.Clear(sim.State.Regions[At("merrow")].Stock);
            Check(sim.Give(West, Plan(OperationKind.Offensive, force, "ashfields")) == null, "the offensive is refused");
            sim.EndTurn();
            return (chances.Item1, chances.Item2, sim.State.Results.Single(r => !r.Minor).Outcome);
        }
        var few = Attack(8);
        var many = Attack(200);
        Check(few.With > 0.9f && few.Without > 0.75f && few.Fought <= FightOutcome.Win, $"8 against 2 win {few.With:P0} with supply and {few.Without:P0} without: {few.Fought}");
        Check(many.With > 0.9f && many.Without < 0.25f && many.Fought >= FightOutcome.Draw, $"200 against 50 win {many.With:P0} with supply and {many.Without:P0} without: {many.Fought}");
    }
}
