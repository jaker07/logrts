using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// What the game opens with: the campaign saved last, or the choice of a new one. Played in the controls section.
public sealed partial class InputTest
{
    async Task HowItOpens()
    {
        void Forget(string path)
        {
            DirAccess.RemoveAbsolute(path);
            DirAccess.RemoveAbsolute(path + ".battle");
        }
        async Task Open()
        {
            _main.OpenFirst();
            await Frames(20);
        }
        Forget(_main.CampaignPath);
        Forget(_main.AutosavePath);
        await Open();
        Check(_main.Start != null && Named("CampaignLevel_normal") != null && Named("StartBattles") != null, "with nothing saved the game opens with the choice of a new campaign");
        await Snap("start");
        await ClickNamed("StartBattles");
        await Frames(20);
        Check(_main.Start == null && Named("MenuCampaign") != null && Named("MenuCustom") != null, "from there to the menu of single battles");
        await Press(Key.Escape);
        Check(Named("MenuCampaign") == null && _main.Hud.GoalText.Contains("no enemy"), $"the practice map behind it says that it has no enemy ({_main.Hud.GoalText})");
        await Snap("practice");

        await Open();
        await ClickNamed("CampaignLevel_easy");
        await Frames(20);
        Check(_main.Start == null && _main.Campaign is { Sim.State.Difficulty: "easy" }, "a level begins the campaign");

        // The newer of the two saves, told apart by the turn.
        var sim = _main.Campaign!.Sim;
        _main.Autosave();
        sim.State.Turn = 6;
        _main.SaveCampaign();
        await Open();
        Check(_main.Campaign?.Sim.State.Turn == 6, "the game opens the campaign saved last");
        await Snap("start_campaign");
        _main.Campaign!.Sim.State.Turn = 3;
        _main.Autosave();
        await Open();
        Check(_main.Campaign?.Sim.State.Turn == 3, "the autosave when that is newer");

        // In the middle of a battle.
        sim = _main.Campaign!.Sim;
        int me = sim.State.PlayerNation;
        var attack = sim.View(me).Attacks().First();
        string? refused = sim.Give(me, new PlanOperation { Kind = OperationKind.Offensive, From = attack.From, Target = attack.Target, Forces = sim.View(me).ForcesIn(attack.From).Select(f => f.Id).ToArray() });
        for (int i = 0; i < 3 && sim.State.Battle == null; i++) sim.EndTurn();
        Check(refused == null && sim.State.Battle != null, $"a battle waits ({refused})");
        _main.StartBattle(sim);
        await Frames(10);
        _main.SaveCampaign();
        _main.Paused = false;
        await Open();
        Check(_main.Campaign == null && _main.War != null && _main.Paused, "a battle saved halfway opens again, paused");
        await Snap("start_battle");
        _main.Paused = false;

        // A save that can't be read, and a war that is over.
        Forget(_main.AutosavePath);
        using (var file = Godot.FileAccess.Open(_main.CampaignPath, Godot.FileAccess.ModeFlags.Write)) file.StoreString("not a campaign");
        await Open();
        Check(_main.Start?.FindChild("StartNotice", true, false) is Label { Text: var why } && why.Contains("couldn't be opened"), "a save that can't be opened is told, and a new campaign offered");
        _main.StartCampaign(1);
        _main.Campaign!.Sim.State.Over = true;
        _main.SaveCampaign();
        await Open();
        Check(_main.Start?.FindChild("StartNotice", true, false) is Label { Text: var over } && over.Contains("is over"), "after a finished war it offers the next");
        await Snap("start_over");
        Forget(_main.CampaignPath);
    }
}
