namespace LogRts.Sim.Ai;

/// <summary>The figures the commander goes by, from ai.json. Every number to tune belongs there, not in code.</summary>
public sealed class AiRules
{
    public RhythmRules Rhythm { get; set; } = new();
    public OrderRules Orders { get; set; } = new();
    public StrengthRules Strength { get; set; } = new();
    public EconomyRules Economy { get; set; } = new();
    /// <summary>"easy", "normal" and "hard".</summary>
    public Dictionary<string, DifficultyDef> Difficulties { get; set; } = new();
    public Dictionary<string, OpeningDef> Openings { get; set; } = new();

    public sealed class RhythmRules
    {
        // Whole seconds between the turns of each part.
        public int Strategist { get; set; } = 10;
        public int Quartermaster { get; set; } = 2;
        public int Scouts { get; set; } = 5;
        public int Operations { get; set; } = 1;
    }

    public sealed class OrderRules
    {
        /// <summary>Most group orders that go out within so many ticks.</summary>
        public int Groups { get; set; } = 2;
        public int WithinTicks { get; set; } = 10;
    }

    public sealed class StrengthRules
    {
        public float LoadedLauncher { get; set; } = 60;
        /// <summary>How long an enemy out of sight counts in full, and after how long not at all.</summary>
        public float ContactFullSeconds { get; set; } = 30;
        public float ContactGoneSeconds { get; set; } = 300;
    }

    public sealed class EconomyRules
    {
        /// <summary>A good that takes longer than this to collect is worth building something to make it.</summary>
        public float CollectSeconds { get; set; } = 120;
        /// <summary>How far down the chain of goods the search goes.</summary>
        public int ChainSteps { get; set; } = 6;
        /// <summary>Share of a base's power in use above which it gets another generator first.</summary>
        public float PowerShare { get; set; } = 0.9f;
        /// <summary>Vehicles waiting in one plant at most.</summary>
        public int QueueAhead { get; set; } = 2;
        /// <summary>Goods every base keeps back from this minute on, and the buildings that may use them all the same.</summary>
        public float ReserveFromMinute { get; set; } = 5;
        public Dictionary<string, float> Reserve { get; set; } = new();
        public List<string> ReserveExempt { get; set; } = new();
    }

    /// <summary>How well it plays (AI_OPPONENT.md, section 12). Read from milestone 4 on.</summary>
    public sealed class DifficultyDef
    {
        /// <summary>Shortest and longest delay before it reacts to something new.</summary>
        public float[] ReactSeconds { get; set; } = Array.Empty<float>();
        /// <summary>How far off its judgment of enemy strength can be, as a share.</summary>
        public float StrengthError { get; set; }
        /// <summary>Operations at once, besides scouting and defense.</summary>
        public int Operations { get; set; } = 1;
        public float FirstRaidMinute { get; set; }
        public float FirstAssaultMinute { get; set; }
        public float AssaultGapMinutes { get; set; }
        /// <summary>Share of assaults that come with a feint.</summary>
        public float FeintShare { get; set; }
        /// <summary>Extra starting goods and supply from home, as a share.</summary>
        public float GoodsBonus { get; set; }
    }

    public sealed class OpeningDef
    {
        /// <summary>How likely it is to be drawn against the others. Zero: only when a setup names it.</summary>
        public float Weight { get; set; } = 1;
        public List<OpeningStep> Steps { get; set; } = new();
    }

    /// <summary>A building or a vehicle to have, and how many in all.</summary>
    public sealed class OpeningStep
    {
        public string? Building { get; set; }
        public string? Unit { get; set; }
        public int Count { get; set; } = 1;
    }

    public string DrawOpening(Rng rng)
    {
        // By name, so that the draw doesn't depend on how the dictionary is laid out.
        var names = Openings.Keys.Where(k => Openings[k].Weight > 0).Order(StringComparer.Ordinal).ToList();
        float at = rng.Range(0, names.Sum(k => Openings[k].Weight));
        foreach (string name in names)
            if ((at -= Openings[name].Weight) < 0) return name;
        return names[^1];
    }

    /// <summary>Called when the data is loaded, after everything the ids refer to.</summary>
    public void Validate(GameData data)
    {
        static void Need(bool ok, string what) { if (!ok) throw new InvalidDataException("ai.json: " + what); }
        Need(Math.Min(Math.Min(Rhythm.Strategist, Rhythm.Quartermaster), Math.Min(Rhythm.Scouts, Rhythm.Operations)) >= 1, "every rhythm needs at least a second");
        Need(Orders.Groups > 0 && Orders.WithinTicks > 0, "orders need room for at least one group");
        Need(Strength.ContactGoneSeconds > Strength.ContactFullSeconds, "contacts must be forgotten after they stop counting in full");
        Need(Economy.CollectSeconds > 0 && Economy.ChainSteps > 0 && Economy.PowerShare > 0 && Economy.QueueAhead > 0, "economy needs figures above zero");
        data.Amounts(Economy.Reserve);
        foreach (string id in Economy.ReserveExempt) data.Building(id);
        foreach (string level in new[] { "easy", "normal", "hard" })
        {
            Need(Difficulties.TryGetValue(level, out var d), $"no difficulty '{level}'");
            Need(d!.ReactSeconds.Length == 2 && d.ReactSeconds[0] <= d.ReactSeconds[1], $"difficulty '{level}' needs reactSeconds [shortest, longest]");
        }
        Need(Openings.Values.Any(o => o.Weight > 0), "no opening can be drawn");
        foreach (var (name, opening) in Openings)
        {
            Need(opening.Steps.Count > 0, $"opening '{name}' is empty");
            foreach (var step in opening.Steps)
            {
                Need(step.Building == null != (step.Unit == null) && step.Count > 0, $"a step of opening '{name}' needs a building or a unit, and a count above zero");
                if (step.Building != null) Need(data.Buildings[data.Building(step.Building)].Buildable, $"opening '{name}': {step.Building} can't be built");
                if (step.Unit != null) data.Unit(step.Unit);
            }
        }
    }
}
