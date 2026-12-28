namespace LogRts.Campaign;

public sealed partial class CampaignSim
{
    /// <summary>Step 10: events, what each nation sees, and the check for victory.</summary>
    void Events()
    {
        // Whoever made no choice gets the first one.
        foreach (var pending in State.Events.ToList()) Choose(pending, 0);
        for (int n = 0; n < State.Nations.Count; n++)
            if (Data.Nations[n].Def.Major && State.Rng.Chance(Data.Rules.Events.Chance)) DrawEvent(n);
        Treaties();
        Look();
        CheckVictory();
        Report(ReportKind.NewTurn);
    }

    void DrawEvent(int nation)
    {
        var could = new List<(int Event, int Local, float Weight)>();
        for (int e = 0; e < Data.Events.Count; e++)
        {
            var def = Data.Events[e];
            int last = State.Nations[nation].EventTurns[e];
            if (last >= 0 && (def.Once || State.Turn - last < Data.Rules.Events.Again)) continue;
            var locals = def.NeedsLocal
                ? Enumerable.Range(0, State.Nations.Count).Where(l => !Data.Nations[l].Def.Major && Held(l).Any() && Fits(def, nation, l)).ToList()
                : Fits(def, nation, -1) ? new List<int> { -1 } : new List<int>();
            foreach (int local in locals) could.Add((e, local, def.Weight / locals.Count));
        }
        if (could.Count == 0) return;
        float at = State.Rng.Float() * could.Sum(c => c.Weight);
        int pick = 0;
        while (pick < could.Count - 1 && (at -= could[pick].Weight) > 0) pick++;
        Happen(could[pick].Event, nation, could[pick].Local);
    }

    internal PendingEvent Happen(int e, int nation, int local)
    {
        var pending = new PendingEvent { Id = ++State.LastId, Event = e, Nation = nation, Local = local, Turn = State.Turn };
        State.Events.Add(pending);
        State.Nations[nation].EventTurns[e] = State.Turn;
        Report(ReportKind.Event, nation, item: e, note: Data.Events[e].Title);
        return pending;
    }

    /// <summary>The text of an event as the player reads it.</summary>
    public string TextOf(PendingEvent pending) =>
        Data.Events[pending.Event].Text.Replace("{local}", pending.Local < 0 ? "" : Data.Nations[pending.Local].Def.Name);

    /// <summary>Whether an event's conditions hold for a nation, and for the local one it would be about.</summary>
    internal bool Fits(EventDef def, int nation, int local)
    {
        var state = State.Nations[nation];
        return def.Conditions.All(c =>
        {
            bool Between(float value) => value >= c.AtLeast && value <= c.AtMost;
            return c.Is switch
            {
                EventConditionKind.Turn => Between(State.Turn + 1),
                EventConditionKind.WarSupport => Between(state.WarSupport),
                EventConditionKind.Relation => Between(state.Relations[local]),
                EventConditionKind.Money => Between(state.Money),
                EventConditionKind.HomeStock => Between(state.Goods[Data.Game.Good(c.Good!)]),
                EventConditionKind.Manpower => Between(state.Manpower),
                EventConditionKind.KeyRegions => Between(KeyRegions(nation)),
                EventConditionKind.Neutral => SideOf(local) < 0,
                EventConditionKind.Attacked => State.Nations[local].AttackedBy[EnemyOf(nation)],
                _ => throw new InvalidOperationException($"Condition {c.Is} isn't handled"),
            };
        });
    }

    /// <summary>Whether a nation has the goods and money a choice takes.</summary>
    public bool CanAfford(int nation, EventChoiceDef choice) => choice.Effects.All(e => e.Amount >= 0 || e.Does switch
    {
        EventEffectKind.Goods => State.Nations[nation].Goods[Data.Game.Good(e.Good!)] >= -e.Amount,
        EventEffectKind.Money => State.Nations[nation].Money >= -e.Amount,
        _ => true,
    });

    internal void Choose(PendingEvent pending, int choice)
    {
        State.Events.Remove(pending);
        var made = Data.Events[pending.Event].Choices[choice];
        foreach (var effect in made.Effects) Affect(pending.Nation, pending.Local, effect);
        Report(ReportKind.EventChoice, pending.Nation, item: pending.Event, note: made.Text);
    }

    /// <summary>The fixed list of what an event can do.</summary>
    internal void Affect(int nation, int local, EventEffectDef effect)
    {
        var state = State.Nations[nation];
        switch (effect.Does)
        {
            case EventEffectKind.Goods:
                int good = Data.Game.Good(effect.Good!);
                state.Goods[good] = Math.Clamp(state.Goods[good] + effect.Amount, 0, Storage(nation, Home));
                break;
            case EventEffectKind.Money:
                ChangeMoney(nation, Math.Max(0, state.Money + effect.Amount) - state.Money, LedgerCause.Events);
                break;
            case EventEffectKind.WarSupport:
                ChangeWarSupport(nation, effect.Amount, LedgerCause.Events);
                break;
            case EventEffectKind.Relation:
                ChangeRelations(nation, local, (int)effect.Amount, RelationCause.Event);
                break;
            case EventEffectKind.Transit:
                State.Nations[local].Transit[nation] = (int)effect.Amount;
                break;
            case EventEffectKind.Trade:
                State.Nations[local].Embargoes[nation] = effect.Amount < 0;
                if (effect.Amount >= 0) break;
                EndAgreements(a => Between(a, nation, local), "they stopped trading");
                EndTreaties(nation, local, "they stopped trading with you");
                break;
            case EventEffectKind.Join:
                Join(local, effect.Amount > 0 ? nation : EnemyOf(nation));
                break;
            default:
                throw new InvalidOperationException($"Effect {effect.Does} isn't handled");
        }
    }

    /// <summary>
    /// A local nation takes a side for the rest of the war. Its land is open to that side and its forces defend it, but they
    /// never leave it.
    /// </summary>
    internal void Join(int local, int major)
    {
        if (SideOf(local) >= 0) return;
        int enemy = EnemyOf(major);
        var state = State.Nations[local];
        state.Side = major;
        ChangeRelations(local, major, 200, RelationCause.Joined);
        ChangeRelations(local, enemy, -200, RelationCause.Joined);
        Array.Clear(state.Transit);
        state.Embargoes[major] = false;
        EndAgreements(a => Between(a, local, enemy), "they joined the other side");
        EndTreaties(enemy, local, "they joined the other side");
        Report(ReportKind.Joined, local, note: Data.Nations[major].Def.Name);
    }
}
