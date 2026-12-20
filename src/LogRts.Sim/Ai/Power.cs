namespace LogRts.Sim.Ai;

/// <summary>A base's power if everything that belongs to it runs. With planned, what is still being built counts too.</summary>
public readonly struct Power
{
    public float BuiltIn { get; }
    /// <summary>From generators that burn something.</summary>
    public float Generated { get; }
    public float Use { get; }
    public float Supply => BuiltIn + Generated;

    public Power(SideView view, Building hub, bool planned = false)
    {
        BuiltIn = view.Stats.Buildings[hub.Type].PowerOutput;
        foreach (var b in view.OwnBuildings)
        {
            if (b == hub) continue;
            // Only a finished building knows its base for certain; one going up belongs to whichever reaches it.
            if (!b.Complete && !planned || (b.Hub ?? view.BaseCovering(b.Center)) != hub) continue;
            ref readonly var s = ref view.Stats.Buildings[b.Type];
            Use += s.PowerUse;
            if (s.PowerFuel < 0) BuiltIn += s.PowerOutput;
            else Generated += s.PowerOutput;
        }
    }
}
