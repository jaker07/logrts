namespace LogRts.Campaign;

public sealed partial class CampaignSim
{
    /// <summary>Step 9: the fights have changed regions, facilities and forces; here is what the turn did to each nation at home.</summary>
    void Control()
    {
        var rules = Data.Rules.WarSupport;
        foreach (var region in State.Regions)
            if (region.Unsettled > 0) region.Unsettled--;
        for (int n = 0; n < State.Nations.Count; n++)
        {
            var nation = State.Nations[n];
            if (Data.Nations[n].Def.Major)
            {
                float before = nation.WarSupport;
                float losses = nation.TurnCasualties / 100 * rules.Casualties;
                float shortage = rules.Goods.Count(g => nation.Goods[Data.Game.Good(g)] < 1) * rules.Shortage;
                float drift = Math.Clamp(rules.Middle - before, -rules.Drift, rules.Drift);
                nation.WarSupport = Math.Clamp(before + nation.SupportChange + losses + shortage + drift, 0, 100);
                foreach (var cause in nation.SupportCauses) Note(n, LedgerFigure.WarSupport, cause.Cause, -1, cause.Amount);
                Note(n, LedgerFigure.WarSupport, LedgerCause.Casualties, -1, losses);
                Note(n, LedgerFigure.WarSupport, LedgerCause.Shortages, -1, shortage);
                Note(n, LedgerFigure.WarSupport, LedgerCause.Drift, -1, drift);
                Note(n, LedgerFigure.WarSupport, LedgerCause.Limit, -1, nation.WarSupport - before - (nation.SupportChange + losses + shortage + drift));
                Report(ReportKind.WarSupport, n, amount: nation.WarSupport,
                    note: FormattableString.Invariant($"fighting {nation.SupportChange:+0.0;-0.0;0}, casualties {losses:+0.0;-0.0;0} ({nation.TurnCasualties:0}), shortages {shortage:+0.0;-0.0;0}"));
            }
            nation.SupportChange = 0;
            nation.SupportCauses.Clear();
            nation.TurnCasualties = 0;
        }
    }

    /// <summary>What an operation's outcome does to war support on both sides.</summary>
    void ChangeSupport(OperationResult result)
    {
        var rules = Data.Rules.WarSupport;
        float For(FightOutcome outcome) => outcome switch
        {
            FightOutcome.DecisiveWin => rules.DecisiveWin,
            FightOutcome.Win => rules.Win,
            FightOutcome.Loss => rules.Loss,
            FightOutcome.DecisiveLoss => rules.DecisiveLoss,
            _ => 0,
        };
        // Walking into a region nobody defends is no victory.
        if (result.Defenders.Count == 0 || result.Undefended && result.Captured) return;
        PendWarSupport(result.Attacker.Nation, For(result.Outcome), LedgerCause.Fighting);
        foreach (var side in result.Defenders) PendWarSupport(side.Nation, For(FightOutcome.DecisiveLoss - (int)result.Outcome), LedgerCause.Fighting);
    }

    /// <summary>A region that changes hands counts for the major nation on each side.</summary>
    void CountRegion(int region, int before, int now)
    {
        var rules = Data.Rules.WarSupport;
        bool key = Data.Theater.Regions[region].Def.Key;
        if (SideOf(before) >= 0) PendWarSupport(SideOf(before), key ? rules.KeyLost : rules.RegionLost, LedgerCause.Territory);
        if (SideOf(now) >= 0) PendWarSupport(SideOf(now), key ? rules.KeyTaken : rules.RegionTaken, LedgerCause.Territory);
    }

    /// <summary>Key regions held by a major nation and its allies.</summary>
    public int KeyRegions(int major) =>
        Enumerable.Range(0, State.Regions.Count).Count(r => Data.Theater.Regions[r].Def.Key && Friendly(State.Regions[r].Controller, major));

    /// <summary>What wins this war: the figures of the length that was chosen.</summary>
    public VictoryRules Victory
    {
        get
        {
            var rules = Data.Rules.Victory;
            return State.ShortWar ? new VictoryRules { Keys = rules.Keys, Turns = rules.Short.Turns, LastTurn = rules.Short.LastTurn, Short = rules.Short } : rules;
        }
    }

    /// <summary>The end of the turn: has somebody won, or has it gone on too long?</summary>
    void CheckVictory()
    {
        var rules = Victory;
        var majors = Enumerable.Range(0, State.Nations.Count).Where(n => Data.Nations[n].Def.Major).ToList();
        foreach (int n in majors)
            State.Nations[n].KeyTurns = KeyRegions(n) >= rules.Keys ? State.Nations[n].KeyTurns + 1 : 0;

        // Both can reach the end of their will in one turn: then the ground they hold decides.
        int Better(Func<int, float> by) => by(majors[0]) == by(majors[1]) ? -1 : by(majors[0]) > by(majors[1]) ? majors[0] : majors[1];
        var spent = majors.Where(n => State.Nations[n].WarSupport <= 0).ToList();
        var holders = majors.Where(n => State.Nations[n].KeyTurns >= rules.Turns).ToList();
        if (holders.Count > 0) Finish(holders[0], WarEnd.KeyRegions); // there aren't key regions enough for two
        else if (spent.Count == 1) Finish(EnemyOf(spent[0]), WarEnd.WarSupport);
        else if (spent.Count == 2) Finish(Better(n => KeyRegions(n)), WarEnd.WarSupport);
        else if (State.Turn + 1 >= rules.LastTurn) Finish(Better(n => KeyRegions(n)), WarEnd.Armistice);
    }

    void Finish(int winner, WarEnd end)
    {
        State.Over = true;
        State.Winner = winner;
        State.End = end;
        Report(ReportKind.WarOver, winner, note: end.ToString());
    }
}
