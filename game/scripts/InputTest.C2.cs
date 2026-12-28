using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.Game;

// Phase 5, C2: the turn stops for an enemy raid. Played in the campaign section.
public sealed partial class InputTest
{
    /// <summary>Stops the turn for an enemy raid on a region where the player has forces.</summary>
    /// <returns>The region raided.</returns>
    async Task<int> RaidUs()
    {
        var sim = _main.Campaign!.Sim;
        int me = sim.State.PlayerNation, them = Enumerable.Range(0, sim.State.Nations.Count).First(n => n != me && sim.Data.Nations[n].Def.Major);
        int target = sim.State.Forces.First(f => f.Nation == me && sim.State.Regions[f.Region].Controller == me).Region;
        var raiders = sim.State.Forces.Where(f => f.Nation == them).OrderByDescending(f => f.Units[sim.Data.Game.Unit("main_battle_tank")]).First();
        sim.State.Nations[them].Operation = new OperationStore { Kind = OperationKind.Raid, Region = raiders.Region, Target = target, Forces = { raiders.Id }, Goods = new float[sim.Data.Game.Goods.Count] };
        sim.State.Battle = new BattlePause { Nation = them };
        _main.Campaign.ShowTurn();
        await Frames(10);
        await PassNews();
        return target;
    }

    async Task EnemyRaid()
    {
        // Left to the computer
        await RaidUs();
        Check(Named("BattleFight") != null && _main.Campaign!.FindChild("BattleTitle", true, false) != null, "the turn stops for an enemy raid");
        await Snap("campaign_raid");
        await BuyForADefense(_main.Campaign!);
        int turn = _main.Campaign!.Sim.State.Turn;
        await ClickNamed("BattleAuto");
        await Frames(10);
        await PassNews();
        Check(_main.Campaign.Sim.State.Battle == null && _main.Campaign.Sim.State.Turn == turn + 1, "left to the computer, the turn goes on");
        await Press(Key.Escape);

        // And fought, saved in the middle
        int target = await RaidUs();
        await ClickNamed("BattleFight");
        await Frames(30);
        string Goal() => _main.Hud.GoalText;
        Check(_main.War != null && Goal().Contains("Keep 2") && Goal().Contains("4 of 4"), $"the goal bar shows the bases to keep ({Goal()})");
        await Snap("raid_goal");
        Building First() => Sim.State.Buildings.First(b => b.Owner == Owners.Player && Sim.Def(b).Id == "depot");
        First().Health = 0;
        await Until(() => Sim.RaidTargetsLeft == 3);
        await Frames(15);
        Check(Goal().Contains("3 of 4"), $"and counts one that is lost ({Goal()})");
        Check(_main.Hud.GoalOther == "", $"with nothing else lost ({_main.Hud.GoalOther})");
        // A base that doesn't count
        Sim.State.BuildingsLost.Add(First().Type);
        await Frames(15);
        Check(Goal().Contains("3 of 4") && _main.Hud.GoalOther.Contains("1 base that isn't a raid target"), $"a lost base that doesn't count is named apart ({_main.Hud.GoalOther})");
        await Snap("raid_other_base");
        long saved = Sim.State.Tick;
        await Press(Key.F5);
        await Until(() => Sim.State.Tick > saved + 20);
        await Press(Key.F9);
        await Frames(20);
        Check(_main.War != null && Sim.State.Tick < saved + 20 && Sim.RaidTargetsLeft == 3 && Goal().Contains("3 of 4"), $"saved and loaded, it is the same raid ({Goal()})");
        First().Health = 0;
        await Until(() => Sim.RaidTargetsLeft == 2);
        await Frames(15);
        await Snap("raid_last");
        First().Health = 0;
        await Until(() => _main.Hud.ResultShown);
        Check(Sim.State.Outcome == BattleOutcome.Defeat, "losing three loses the raid");
        await Frames(5);
        await Snap("raid_result");
        await ClickNamed("ResultCampaign");
        await Frames(20);
        await PassNews();
        var told = _main.Campaign!.Sim.State.Results.Last(r => r.Played);
        Check(told.Kind == OperationKind.Raid && told.Target == target && !told.Captured && told.StockLost > 0, "the campaign takes the damage, but the region stays");
        await Press(Key.Escape);
    }
}
