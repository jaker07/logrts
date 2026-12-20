namespace LogRts.Sim.Ai;

/// <summary>Goods given to a commander whose economy had locked up (AI_OPPONENT.md, section 7). Task 3.7 fills these in.</summary>
public sealed class Rescue
{
    public long Tick { get; set; }
    public string Good { get; set; } = "";
    public float Amount { get; set; }
    public string Why { get; set; } = "";
}
