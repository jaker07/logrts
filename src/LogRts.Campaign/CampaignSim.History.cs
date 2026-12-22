namespace LogRts.Campaign;

/// <summary>How the war stood when a turn began, by nation.</summary>
public sealed class TurnRecord
{
    public int Turn { get; set; }
    public float[] WarSupport { get; set; } = Array.Empty<float>();
    /// <summary>Regions held by the nation and its allies.</summary>
    public int[] Regions { get; set; } = Array.Empty<int>();
}

public sealed partial class CampaignSim
{
    /// <summary>Takes back an order that hasn't been carried out yet.</summary>
    public void Withdraw(int nation, CampaignOrder order) => State.Orders.RemoveAll(p => p.Nation == nation && ReferenceEquals(p.Order, order));

    /// <summary>Notes how the war stands, and keeps the turn's main moves for the account at its end.</summary>
    void Record()
    {
        State.History.Add(new TurnRecord
        {
            Turn = State.Turn,
            WarSupport = State.Nations.Select(n => n.WarSupport).ToArray(),
            Regions = Enumerable.Range(0, State.Nations.Count).Select(n => State.Regions.Count(r => Friendly(r.Controller, n))).ToArray(),
        });
        State.Moves.AddRange(State.Reports.Where(r => r.Kind is ReportKind.Operation or ReportKind.Taken or ReportKind.Joined or ReportKind.ForceLost or ReportKind.WarOver));
    }
}
