namespace LogRts.Campaign;

/// <summary>
/// The computer's side of a turn (CAMPAIGN.md, section 11). It knows a <see cref="NationView"/> and gives orders, like the
/// player; it remembers only what is in <see cref="AiMemory"/>. Figures are in campaign/ai.json, and it says why it does
/// things, for the log.
/// </summary>
public sealed partial class StrategicAi
{
    readonly NationView _view;
    readonly StrategicAiRules.LevelRules _level;
    readonly Func<CampaignOrder, string?> _give;
    readonly Action<string> _why;
    readonly StrategicAiRules _rules;

    /// <param name="give">Takes an order, and says why if it is refused.</param>
    /// <param name="why">Notes a reason in the log.</param>
    internal StrategicAi(NationView view, StrategicAiRules.LevelRules level, Func<CampaignOrder, string?> give, Action<string> why)
    {
        _view = view;
        _level = level;
        _give = give;
        _why = why;
        _rules = view.Data.Ai;
    }

    CampaignData Data => _view.Data;
    int Goods => Data.Game.Goods.Count;
    string Name(int region) => region == CampaignSim.Home ? "home" : Data.Theater.Regions[region].Def.Name;
    string GoodName(int good) => Data.Game.Goods[good].Name.ToLowerInvariant();
    static string Text(FormattableString text) => FormattableString.Invariant(text);

    bool Order(CampaignOrder order, string? why = null)
    {
        if (_give(order) != null) return false;
        if (why != null) _why(why);
        return true;
    }

    public void Think()
    {
        DecideEvents();
        RunEconomy();
        RunArmy();
    }

    /// <summary>The choice that is worth the most, by the prices of the goods in it and what the rest is worth to a war.</summary>
    void DecideEvents()
    {
        foreach (var pending in _view.Events.ToList())
        {
            var choices = Data.Events[pending.Event].Choices;
            int best = Enumerable.Range(0, choices.Count).Where(c => _view.CanAfford(choices[c])).DefaultIfEmpty(0).MaxBy(c => choices[c].Effects.Sum(Worth));
            Order(new ChooseEvent { Event = pending.Id, Choice = best }, $"{Data.Events[pending.Event].Title}: {choices[best].Text}");
        }
    }

    float Worth(EventEffectDef effect) => effect.Amount * effect.Does switch
    {
        EventEffectKind.Goods => Data.BasePrice[Data.Game.Good(effect.Good!)],
        EventEffectKind.Money => 1,
        // The nearer the end of its will, the more a point of it is worth.
        EventEffectKind.WarSupport => 20000 / Math.Max(10, _view.Own.WarSupport),
        EventEffectKind.Relation => 20,
        EventEffectKind.Join => 5000,
        EventEffectKind.Transit => 500,
        _ => 1000,
    };
}
