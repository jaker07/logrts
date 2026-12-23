namespace LogRts.Campaign;

public sealed partial class CampaignSim
{
    /// <summary>Step 1: the orders of the nations the computer plays. Local nations have none to give: they trade and hold their land.</summary>
    internal void GiveAiOrders()
    {
        for (int i = 0; i < State.Nations.Count; i++)
        {
            // They take turns at going first, as who does has the pick of the market and of what local nations offer.
            int nation = State.Turn % 2 == 0 ? i : State.Nations.Count - 1 - i;
            if (State.Nations[nation].Level is not { } level) continue;
            new StrategicAi(new NationView(this, nation, _told), Data.Ai.Levels[level], order => Give(nation, order),
                why => Report(ReportKind.Reason, nation, note: why)).Think();
        }
    }
}
