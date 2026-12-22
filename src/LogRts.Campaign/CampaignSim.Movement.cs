namespace LogRts.Campaign;

public sealed partial class CampaignSim
{
    /// <summary>Step 7: the orders to move have been carried out by now; what is left is to tidy up after them.</summary>
    void Move()
    {
        State.Forces.RemoveAll(f => f.Units.All(u => u == 0));
    }

    internal void March(Force force, int to)
    {
        force.Region = to;
        force.Moved = true;
        Report(ReportKind.Moved, force.Nation, to, amount: force.Units.Sum());
    }
}
