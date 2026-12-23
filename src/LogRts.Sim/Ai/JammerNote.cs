namespace LogRts.Sim.Ai;

/// <summary>What it has decided for one of its jammers: until when it transmits, and until when it keeps silent because of drones.</summary>
public sealed class JammerNote
{
    public int Id { get; set; }
    public long OnUntil { get; set; }
    public long QuietUntil { get; set; }
}
