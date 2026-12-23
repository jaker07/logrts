using LogRts.Sim;

namespace LogRts.Campaign;

// What a fight wrecks in a region. A battle that was played goes by the same rules as one that is worked out, for now.
public sealed partial class CampaignSim
{
    /// <summary>Called once the rules have set the damage, the stock lost and the vehicles captured.</summary>
    /// <param name="played">What came of the battle; null when the fight was worked out.</param>
    void BattleDamage(OperationResult result, bool won, BattleResult? played)
    {
    }
}
