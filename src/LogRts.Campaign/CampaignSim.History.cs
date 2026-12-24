namespace LogRts.Campaign;

/// <summary>How the war stood when a turn began, by nation.</summary>
public sealed class TurnRecord
{
    public int Turn { get; set; }
    public float[] WarSupport { get; set; } = Array.Empty<float>();
    /// <summary>Regions held by the nation and its allies.</summary>
    public int[] Regions { get; set; } = Array.Empty<int>();
    public float[] Money { get; set; } = Array.Empty<float>();
    public float[] Manpower { get; set; } = Array.Empty<float>();
    /// <summary>Fuel the nation's working facilities burn for power in a turn.</summary>
    public float[] PowerFuel { get; set; } = Array.Empty<float>();
    /// <summary>Key regions held by the nation and its allies.</summary>
    public int[] Keys { get; set; } = Array.Empty<int>();
}

public sealed partial class CampaignSim
{
    float PowerFuelOf(int nation) => Held(nation).Prepend(Home).Sum(place => Plans(nation, place).Sum(plan => plan.Fuel));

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
            Money = State.Nations.Select(n => n.Money).ToArray(),
            Manpower = State.Nations.Select(n => n.Manpower).ToArray(),
            PowerFuel = Enumerable.Range(0, State.Nations.Count).Select(n => Data.Nations[n].Def.Major ? PowerFuelOf(n) : 0).ToArray(),
            Keys = Enumerable.Range(0, State.Nations.Count).Select(KeyRegions).ToArray(),
        });
        State.Moves.AddRange(State.Reports.Where(r => r.Kind is ReportKind.Operation or ReportKind.Taken or ReportKind.Joined or ReportKind.ForceLost or ReportKind.WarOver));
    }
}
