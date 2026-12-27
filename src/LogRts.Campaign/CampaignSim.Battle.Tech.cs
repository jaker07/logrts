using LogRts.Sim;

namespace LogRts.Campaign;

// The technologies each side fights with.
public sealed partial class CampaignSim
{
    /// <summary>Both nations bring what they have, their traits included. Several may defend a region together: then it is
    /// that of the strongest there.</summary>
    void BattleTech(BattleSetup setup)
    {
        var defenders = DefendersOf(BattleOperation!);
        int enemy = !PlayerAttacks ? State.Battle!.Nation
            : defenders.GroupBy(f => f.Nation).OrderByDescending(g => StrengthOf(g.ToList())).ThenBy(g => g.Key).FirstOrDefault()?.Key ?? FeederOf(false, defenders);
        List<string> Of(int nation) => State.Nations[nation].Techs.Select(t => Data.Game.Techs[t].Id).ToList();
        setup.Tech = Of(State.PlayerNation);
        setup.EnemyTech = Of(enemy);
    }
}
