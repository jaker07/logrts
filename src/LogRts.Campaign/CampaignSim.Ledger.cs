namespace LogRts.Campaign;

/// <summary>The figures whose changes are kept by cause.</summary>
public enum LedgerFigure { Money, Manpower, WarSupport }

/// <summary>
/// Why a figure changed. One list for all of them; a save keeps the number, so a new cause goes at the end.
/// </summary>
public enum LedgerCause
{
    HomeEconomy, Taxes, MarketSales, MarketPurchases, Deliveries, Imports, Arms, CrewPay, BattleSupplies, Events, Gifts,
    HomeRecruits, Recruits, Crews, ArmsCrews, CapturedVehicles, CrewsBack,
    Fighting, Territory, Aggression, Casualties, Shortages, Drift, Limit, UnpaidCrews, AllyCrews,
}

/// <summary>What one cause did to one figure of one nation in a turn.</summary>
public sealed class LedgerEntry
{
    public int Nation { get; set; }
    public LedgerFigure Figure { get; set; }
    public LedgerCause Cause { get; set; }
    /// <summary>The region it came from, where the cause goes by region; -1 otherwise.</summary>
    public int Region { get; set; } = -1;
    public float Amount { get; set; }
}

public sealed class LedgerTurn
{
    public int Turn { get; set; }
    public List<LedgerEntry> Entries { get; set; } = new();
}

public sealed partial class CampaignSim
{
    /// <summary>The turns of causes that are kept.</summary>
    public const int LedgerTurns = 30;

    /// <summary>Every change of a nation's money goes through here.</summary>
    internal void ChangeMoney(int nation, float amount, LedgerCause cause, int region = -1)
    {
        var state = State.Nations[nation];
        float before = state.Money;
        state.Money += amount;
        Note(nation, LedgerFigure.Money, cause, region, state.Money - before);
    }

    /// <summary>Every change of a nation's manpower goes through here.</summary>
    internal void ChangeManpower(int nation, float amount, LedgerCause cause, int region = -1)
    {
        var state = State.Nations[nation];
        float before = state.Manpower;
        state.Manpower += amount;
        Note(nation, LedgerFigure.Manpower, cause, region, state.Manpower - before);
    }

    /// <summary>War support changed at once, and kept between 0 and 100.</summary>
    internal void ChangeWarSupport(int nation, float amount, LedgerCause cause)
    {
        var state = State.Nations[nation];
        float before = state.WarSupport;
        state.WarSupport = Math.Clamp(before + amount, 0, 100);
        Note(nation, LedgerFigure.WarSupport, cause, -1, state.WarSupport - before);
    }

    /// <summary>War support that a fight changes, which counts when the turn's fights are over.</summary>
    internal void PendWarSupport(int nation, float amount, LedgerCause cause)
    {
        if (amount == 0) return;
        var state = State.Nations[nation];
        state.SupportChange += amount;
        state.SupportCauses.Add(new LedgerEntry { Nation = nation, Figure = LedgerFigure.WarSupport, Cause = cause, Amount = amount });
    }

    /// <summary>Only major nations keep accounts.</summary>
    void Note(int nation, LedgerFigure figure, LedgerCause cause, int region, float amount)
    {
        if (amount == 0 || !Data.Nations[nation].Def.Major) return;
        var turn = State.Ledger.Count > 0 ? State.Ledger[^1] : null;
        if (turn?.Turn != State.Turn)
        {
            State.Ledger.Add(turn = new LedgerTurn { Turn = State.Turn });
            while (State.Ledger.Count > LedgerTurns) State.Ledger.RemoveAt(0);
        }
        var entry = turn.Entries.Find(e => e.Nation == nation && e.Figure == figure && e.Cause == cause && e.Region == region);
        if (entry == null) turn.Entries.Add(entry = new LedgerEntry { Nation = nation, Figure = figure, Cause = cause, Region = region });
        entry.Amount += amount;
    }
}
