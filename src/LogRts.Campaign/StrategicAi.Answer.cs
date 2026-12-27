namespace LogRts.Campaign;

// The computer is attacked: does it send help? (CAMPAIGN.md, section 11)
public sealed partial class StrategicAi
{
    /// <summary>
    /// Help goes when it makes the region a good deal more likely to hold, and no more of it than that takes: reserves first, then the forces next
    /// door. A key region or a way in from home that is threatened itself keeps its guard.
    /// </summary>
    internal HelpStore? Answer(OperationStore attack)
    {
        var rules = _rules.Answer;
        float before = _view.HoldChance(attack, null);
        if (before >= rules.Enough) return null;

        var steps = new List<HelpStore>();
        if (_view.ReservesRefusal(attack) == null)
        {
            var armed = _view.Own.Pool.Select((n, u) => _view.StrengthOf(u) > 0 ? n : 0).ToArray();
            // A quarter at a time: what isn't needed there is wanted elsewhere.
            for (int part = 1; part <= 4 && armed.Sum() > 0; part++)
                steps.Add(new HelpStore { Reserves = armed.Select(n => (int)MathF.Ceiling(n * part / 4f)).ToArray() });
        }
        var left = _view.Regions.ToDictionary(r => r, _view.StrengthIn);
        foreach (var option in _view.HelpOptions(attack).Where(o => o.Refusal == null))
        {
            // Of a region of its own; what stands with an ally guards nothing of its.
            if (left.TryGetValue(option.Region, out float there))
            {
                if (IsVital(option.Region) && Threat(option.Region) > 0 && there - option.Strength < GuardFor(option.Region)) continue;
                left[option.Region] = there - option.Strength;
            }
            steps.Add(new HelpStore { Forces = { option.Force } });
        }
        if (steps.Count == 0) return null;
        HelpStore First(int count) => new()
        {
            Forces = steps.Take(count).SelectMany(s => s.Forces).ToList(),
            Reserves = steps.Take(count).Select(s => s.Reserves).LastOrDefault(r => r.Length > 0) ?? new int[Data.Game.Units.Count],
        };
        float best = _view.HoldChance(attack, First(steps.Count));
        if (best - before < rules.Gain) return null;
        for (int count = 1; count <= steps.Count; count++)
        {
            var help = First(count);
            float chance = count == steps.Count ? best : _view.HoldChance(attack, help);
            if (chance < Math.Min(rules.Enough, best)) continue;
            _why(Text($"Sends {help.Reserves.Sum()} reserves and {help.Forces.Count} forces to {Name(attack.Target)}: it holds with {chance:0%} instead of {before:0%}"));
            return help;
        }
        return null;
    }
}
