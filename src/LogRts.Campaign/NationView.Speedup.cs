namespace LogRts.Campaign;

public sealed partial class NationView
{
    /// <summary>What speeding up construction in a region would do, project by project; empty where nothing is being built.</summary>
    public IReadOnlyList<Speedup> Speedups(int region) => _sim.BeingBuilt(Nation, region).Select(_sim.SpeedupOf).ToList();

    /// <summary>How many vehicles of some forces would go on an operation.</summary>
    public int Going(OperationKind kind, IEnumerable<Force> forces, float leave = 0) => _sim.Committed(kind, forces, leave).Sum();
}
