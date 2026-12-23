using LogRts.Sim;

namespace LogRts.Campaign;

/// <summary>How a fight ended for the side that attacked.</summary>
public enum FightOutcome { DecisiveWin, Win, Draw, Loss, DecisiveLoss }

/// <summary>One side of a fight that is worked out rather than played.</summary>
/// <param name="Strength">Counted as the battle AI counts it.</param>
/// <param name="Supply">0 to 1: how much of the fuel and ammunition it needs it has.</param>
/// <param name="Cover">What ground and fortification do for it.</param>
public readonly record struct FightSide(float Strength, float Supply, float Cover = 1);

/// <param name="LossA">The share of its strength the attacker lost.</param>
/// <param name="LossB">The same for the defender.</param>
public readonly record struct FightResult(FightOutcome Outcome, float LossA, float LossB, int Rounds);

/// <summary>
/// A fight in rounds (CAMPAIGN.md, section 10). In each, the shares two sides lose differ by the ratio of their effect
/// to a power that is fitted to what the real battle does on open ground (campaigns --clash).
///
/// What it can't say, because the clash it is fitted to has none of it: bases and what is built during a battle, long
/// sieges, supply lines cut while it goes on, drones, and a technology only one side has beyond what it does to strength.
/// Battles the player plays can have all of these, so the two ways are still to be compared (PHASE5.md, G1).
/// </summary>
public static class AutoResolve
{
    /// <summary>The part of its effect a side has with this much supply.</summary>
    public static float SupplyFactor(CombatRules rules, float supply) =>
        rules.Unsupplied + (1 - rules.Unsupplied) * Math.Clamp(supply, 0, 1);

    /// <param name="rounds">Fewer than the rules' for a passing clash; 0 for a full fight.</param>
    public static FightResult Fight(CombatRules rules, FightSide a, FightSide b, Rng rng, int rounds = 0)
    {
        // Drawn first and always, so that one fight's chances don't depend on the strengths in it.
        float luck = MathF.Exp(rules.Luck * (Normal(rng) - Normal(rng)));
        if (b.Strength <= 0) return new FightResult(FightOutcome.DecisiveWin, 0, 0, 0);
        if (a.Strength <= 0) return new FightResult(FightOutcome.DecisiveLoss, 0, 0, 0);

        if (rounds <= 0) rounds = rules.Rounds;
        float odds = a.Strength * SupplyFactor(rules, a.Supply) * a.Cover / (b.Strength * SupplyFactor(rules, b.Supply) * b.Cover) * luck;
        int lastA = Endurance(rules, a.Supply), lastB = Endurance(rules, b.Supply);
        float leftA = 1, leftB = 1, power = rules.Exponent / 2;
        int round = 0;
        bool beatenA = false, beatenB = false;
        while (round < rounds && !beatenA && !beatenB)
        {
            round++;
            float ratio = MathF.Pow(odds * leftA / leftB, power);
            leftA *= MathF.Exp(-rules.RoundLoss / ratio);
            leftB *= MathF.Exp(-rules.RoundLoss * ratio);
            beatenA = 1 - leftA >= rules.BreakAt || round >= lastA;
            beatenB = 1 - leftB >= rules.BreakAt || round >= lastB;
        }
        // Both at once: the one that has lost more gives way.
        if (beatenA && beatenB) (beatenA, beatenB) = (leftA < leftB, leftB <= leftA);

        float wonA = 1 - leftA, wonB = 1 - leftB;
        if (beatenA) leftA *= 1 - rules.Pursuit;
        if (beatenB) leftB *= 1 - rules.Pursuit;
        var outcome = beatenB ? wonA <= rules.Decisive ? FightOutcome.DecisiveWin : FightOutcome.Win
            : beatenA ? wonB <= rules.Decisive ? FightOutcome.DecisiveLoss : FightOutcome.Loss
            : FightOutcome.Draw;
        return new FightResult(outcome, 1 - leftA, 1 - leftB, round);
    }

    /// <summary>The rounds a side can fight before it has nothing left to fight with.</summary>
    static int Endurance(CombatRules rules, float supply) =>
        supply >= 0.999f ? int.MaxValue : Math.Max(rules.LeastRounds, (int)MathF.Ceiling(supply * rules.Rounds));

    /// <summary>A bell curve around zero, near enough: most within 1, nothing beyond 3.</summary>
    static float Normal(Rng rng) => (rng.Float() + rng.Float() + rng.Float() - 1.5f) * 2;

    /// <summary>
    /// Plays a fight many times against what a nation believes. What it isn't sure of counts too: each time the enemy is
    /// as strong as he could be, given how wrong the estimate can be.
    /// </summary>
    /// <returns>The share won, and the average losses of each side.</returns>
    public static (float Chance, float LossA, float LossB) Forecast(CombatRules rules, FightSide a, FightSide b, float error, Rng rng)
    {
        int won = 0;
        float lossA = 0, lossB = 0;
        for (int i = 0; i < rules.Forecasts; i++)
        {
            float wrong = error > 0 ? rng.Range(-error, error) : 0;
            var result = Fight(rules, a, b with { Strength = b.Strength / (1 + wrong) }, rng);
            if (result.Outcome <= FightOutcome.Win) won++;
            lossA += result.LossA;
            lossB += result.LossB;
        }
        return ((float)won / rules.Forecasts, lossA / rules.Forecasts, lossB / rules.Forecasts);
    }
}
