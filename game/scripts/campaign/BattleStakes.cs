using LogRts.Campaign;

namespace LogRts.Game;

/// <summary>What the player stands to lose in a battle of the campaign, in the same words on its screen, in the battle and before a retreat.</summary>
public static class BattleStakes
{
    public static string IfLost(CampaignSim war, OperationStore op)
    {
        string where = war.Data.Theater.Regions[op.Target].Def.Name;
        bool ours = war.PlayerAttacks;
        if (op.Kind == OperationKind.Raid) return ours ? $"Nothing in {where} is damaged." : $"The industry and roads in {where} are damaged. You keep the region.";
        return ours ? $"{where} stays with the enemy." : $"{where} falls to the enemy.";
    }
}
