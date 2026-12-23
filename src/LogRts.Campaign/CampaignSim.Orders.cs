namespace LogRts.Campaign;

public sealed partial class CampaignSim
{
    /// <summary>Step 1: the orders of the nations the computer plays. Local nations have none to give: they trade and hold their land.</summary>
    internal void GiveAiOrders()
    {
        for (int n = 0; n < State.Nations.Count; n++)
        {
            if (State.Nations[n].Level is not { } level) continue;
            int nation = n;
            new StrategicAi(new NationView(this, nation, _told), Data.Ai.Levels[level], order => Give(nation, order),
                why => Report(ReportKind.Reason, nation, note: why)).Think();
        }
    }
}
