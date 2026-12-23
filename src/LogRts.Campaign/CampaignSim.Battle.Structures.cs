using LogRts.Sim;

namespace LogRts.Campaign;

// Buildings that stay from one battle in a region to the next (CAMPAIGN.md, section 12). Nothing is kept yet: these are the
// places it comes in.
public sealed partial class CampaignSim
{
    /// <summary>Puts what was saved in a region into its battle.</summary>
    void BattleStructures(BattleSetup setup, int region)
    {
    }

    /// <summary>After an operation, whether it was fought as a battle or worked out.</summary>
    /// <param name="played">What came of the battle; null when it was worked out.</param>
    void KeepStructures(OperationResult result, BattleResult? played)
    {
    }

    /// <summary>A region has changed hands, by an operation or by a passing clash.</summary>
    void StructuresChangeHands(int region, int before, int now)
    {
    }
}
