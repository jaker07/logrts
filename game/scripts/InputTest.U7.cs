using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.Game;

// Strategic screen, U7: what happens is told in order, and an enemy attack can be answered. Played in the campaign section.
public sealed partial class InputTest
{
    /// <summary>Goes past everything that is told before the next battle or the turn report.</summary>
    async Task PassNews()
    {
        for (int k = 0; k < 12 && Named("NewsNext") != null; k++) { await ClickNamed("NewsNext"); await Frames(5); }
    }

    /// <summary>Stops the turn for an enemy offensive on a key region of the player's, with ten tanks in reserve.</summary>
    async Task<int> AttackUs()
    {
        var sim = _main.Campaign!.Sim;
        int me = sim.State.PlayerNation, them = Enumerable.Range(0, sim.State.Nations.Count).First(n => n != me && sim.Data.Nations[n].Def.Major);
        var regions = sim.Data.Theater.Regions;
        int target = Enumerable.Range(0, regions.Count).First(r => regions[r].Def.Key && sim.State.Regions[r].Controller == me && sim.State.Forces.Any(f => f.Nation == me && f.Region == r));
        var force = sim.State.Forces.Where(f => f.Nation == them).OrderByDescending(f => f.Units[sim.Data.Game.Unit("main_battle_tank")]).First();
        sim.State.Nations[me].Pool[sim.Data.Game.Unit("main_battle_tank")] = 10;
        foreach (var own in sim.State.Forces.Where(f => f.Nation == me)) own.Moved = own.Fought = false;
        sim.State.Nations[them].Operation = new OperationStore { Kind = OperationKind.Offensive, Region = force.Region, Target = target, Forces = { force.Id }, Goods = new float[sim.Data.Game.Goods.Count] };
        sim.State.Battle = new BattlePause { Nation = them };
        _main.Campaign.ShowTurn();
        await Frames(10);
        await PassNews();
        return target;
    }

    string TextOf(string name)
    {
        var part = (_main.Campaign as Node ?? _main).FindChild(name, true, false);
        return part switch { null => "", Label label => label.Text, _ => string.Join(" ", part.FindChildren("*", "Label", true, false).OfType<Label>().Select(l => l.Text)) };
    }

    async Task AnswerAnAttack()
    {
        // What is lost here comes back by loading.
        _main.SaveCampaign();
        int target = await AttackUs();
        var sim = _main.Campaign!.Sim;
        string where = sim.Data.Theater.Regions[target].Def.Name;
        Check(TextOf("BattleTitle").Contains($"The enemy attacks {where}") && Named("BattleFallBack") != null, $"an enemy attack is announced as one ({TextOf("BattleTitle")})");
        Check(TextOf("HoldChance").Contains("without help"), "with the chance to hold as things stand");
        await Snap("campaign_defense");
        await ClickNamed("HelpReserves");
        await Frames(5);
        Check(sim.Answers()!.SentReserves.Sum() == sim.Answers()!.Reserves.Sum() && TextOf("HoldChance").Contains("with this help"), $"reserves are sent by a press ({TextOf("HoldChance")})");
        await ClickNamed("HelpReserve_main_battle_tank");
        await Frames(5);
        Check(sim.Answers()!.SentReserves[sim.Data.Game.Unit("main_battle_tank")] == 0, "and one kind kept at home by another");
        await ClickNamed("HelpReserve_main_battle_tank");
        if (sim.Answers()!.Forces.FirstOrDefault(f => f.Refusal == null) is { } near)
        {
            await ClickNamed($"Help{near.Force}");
            await Frames(5);
            Check(sim.Answers()!.SentForces.Contains(near.Force), "a force next door is sent, too");
        }
        await Snap("campaign_defense_help");
        int coming = sim.Answers()!.SentReserves.Sum() + sim.Answers()!.Forces.Where(f => sim.Answers()!.SentForces.Contains(f.Force)).Sum(f => f.Units.Sum());
        await ClickNamed("BattleFight");
        await Frames(30);
        Check((TextOf("BattleHelpTime").StartsWith("Help arrives in 15:00") || TextOf("BattleHelpTime").StartsWith("Help arrives in 14:")) && TextOf("BattleHelpTime").Contains($"{coming} vehicle"), $"the battle counts down to the help ({TextOf("BattleHelpTime")})");
        Check(TextOf("BattleStake").Contains($"{where} falls to the enemy") && TextOf("BattleGoalTitle").StartsWith("Defense of"), "and says that it is a defense, and what is at stake");
        await Snap("defense_battle");
        await ClickNamed("Retreat");
        Check(TextOf("RetreatText").Contains($"{where} falls to the enemy"), $"a retreat says what it costs ({TextOf("RetreatText")})");
        await Snap("defense_retreat");
        await ClickNamed("RetreatConfirm");
        await Until(() => _main.Hud.ResultShown);
        await ClickNamed("ResultCampaign");
        await Frames(20);
        Check(TextOf("NewsTitle") == $"You lost {where}", $"the loss is told before anything else ({TextOf("NewsTitle")})");
        await Snap("campaign_news_lost");
        await PassNews();

        _main.LoadCampaign();
        await Frames(20);
        target = await AttackUs();
        await ClickNamed("BattleFallBack");
        await Frames(5);
        Check(Named("CampaignConfirm") != null, "falling back asks first");
        await Snap("campaign_fall_back");
        await ClickNamed("CampaignConfirm");
        await Frames(10);
        sim = _main.Campaign!.Sim;
        Check(TextOf("NewsTitle") == $"You gave up {where}" && sim.State.Regions[target].Controller != sim.State.PlayerNation && sim.State.Battle == null, "and gives the region up without a battle");
        await PassNews();
        Check(Named("ReportWindowClose") != null, "then comes the turn report");

        _main.LoadCampaign();
        await Frames(20);
    }
}
