namespace LogRts.Campaign;

public enum EventConditionKind { Turn, WarSupport, Relation, Money, HomeStock, Manpower, KeyRegions, Neutral, Attacked }

public enum EventEffectKind { Goods, Money, Relation, WarSupport, Join, Transit, Trade }

/// <summary>Something that can happen to a major nation: campaign/events.json.</summary>
public sealed class EventDef
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>{local} stands for the name of the local nation it is about.</summary>
    public string Text { get; set; } = "";
    /// <summary>How likely it is against the others that could happen.</summary>
    public float Weight { get; set; }
    /// <summary>It comes to a nation only once in a campaign.</summary>
    public bool Once { get; set; }
    public List<EventConditionDef> Conditions { get; set; } = new();
    /// <summary>One to three. The first is what happens when none is made.</summary>
    public List<EventChoiceDef> Choices { get; set; } = new();

    /// <summary>Whether it is about a local nation as well.</summary>
    public bool NeedsLocal =>
        Conditions.Any(c => c.Is is EventConditionKind.Relation or EventConditionKind.Neutral or EventConditionKind.Attacked)
        || Choices.Any(c => c.Effects.Any(e => e.Does is EventEffectKind.Relation or EventEffectKind.Join or EventEffectKind.Transit or EventEffectKind.Trade));

    /// <returns>What is wrong with it, or null.</returns>
    internal string? Mistake(LogRts.Sim.GameData game)
    {
        if (string.IsNullOrWhiteSpace(Title) || string.IsNullOrWhiteSpace(Text)) return "needs a title and a text";
        if (!(Weight > 0)) return "needs a weight above zero";
        if (Choices.Count is < 1 or > 3) return "needs one to three choices";
        foreach (var c in Conditions)
        {
            if (!Known<EventConditionKind>(c.Kind, out var kind)) return $"unknown condition '{c.Kind}'";
            c.Is = kind;
            if ((kind == EventConditionKind.HomeStock) != (c.Good != null)) return $"condition '{c.Kind}': only homeStock names a good, and it must";
            if (c.Good != null && !game.Goods.Any(g => g.Id == c.Good)) return $"unknown good '{c.Good}'";
            if (c.AtLeast > c.AtMost) return $"condition '{c.Kind}' can never hold";
        }
        foreach (var choice in Choices)
        {
            if (string.IsNullOrWhiteSpace(choice.Text)) return "a choice needs a text";
            foreach (var e in choice.Effects)
            {
                if (!Known<EventEffectKind>(e.Kind, out var kind)) return $"unknown effect '{e.Kind}'";
                e.Does = kind;
                if ((kind == EventEffectKind.Goods) != (e.Good != null)) return $"effect '{e.Kind}': only goods names a good, and it must";
                if (e.Good != null && !game.Goods.Any(g => g.Id == e.Good)) return $"unknown good '{e.Good}'";
                if (!float.IsFinite(e.Amount) || e.Amount == 0) return $"effect '{e.Kind}' needs an amount";
                if (kind is EventEffectKind.Join or EventEffectKind.Transit or EventEffectKind.Trade && e.Amount is not (1 or -1)) return $"effect '{e.Kind}' is 1 or -1";
            }
        }
        return null;
    }

    static bool Known<T>(string name, out T kind) where T : struct, Enum =>
        Enum.TryParse(name, true, out kind) && Enum.GetNames<T>().Contains(name, StringComparer.OrdinalIgnoreCase);
}

public sealed class EventConditionDef
{
    public string Kind { get; set; } = "";
    public string? Good { get; set; }
    public float AtLeast { get; set; } = float.MinValue;
    public float AtMost { get; set; } = float.MaxValue;
    internal EventConditionKind Is { get; set; }
}

public sealed class EventChoiceDef
{
    public string Text { get; set; } = "";
    public List<EventEffectDef> Effects { get; set; } = new();
}

public sealed class EventEffectDef
{
    public string Kind { get; set; } = "";
    public string? Good { get; set; }
    public float Amount { get; set; }
    internal EventEffectKind Does { get; set; }
}
