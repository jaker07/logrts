namespace LogRts.Campaign;

public sealed partial class CampaignSim
{
    /// <summary>Step 10: events, reports and the check for victory. Events and victory are built in C4.</summary>
    void Events()
    {
        Report(ReportKind.NewTurn);
    }
}
