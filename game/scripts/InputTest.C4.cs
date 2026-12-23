using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.Game;

// Phase 5, C4: a custom battle from the menu, and back to it. Played in the controls section.
public sealed partial class InputTest
{
    async Task CustomBattles()
    {
        await Start("sandbox");
        _main.Hud.ToggleMenu();
        await ClickNamed("MenuCustom");
        Check(_main.Hud.CustomOpen && Named("CustomStart") != null, "the menu offers a custom battle");
        await Press(Key.Escape);
        Check(!_main.Hud.CustomOpen && Sim.State.Setup.Id == "sandbox", "Esc closes the window and starts nothing");
        await ClickNamed("MenuCustom");

        foreach (string choice in new[] { "CustomKind_raid", "CustomSide_defend", "CustomEnemy_Large", "CustomSupply_Rich", "CustomTech_All" })
            await ClickNamed(choice);
        var chosen = _main.Hud.CustomChoice;
        Check(chosen is { Kind: OperationKind.Raid, Attacking: false, Enemy: CustomSize.Large, Supply: CustomSupply.Rich, Tech: CustomTech.All }, $"the choices are taken ({chosen})");
        Check(_main.Hud.FindChild("CustomAgainst", true, false)?.GetChildCount() > 0, "the window shows what each side brings");
        await Snap("custom_window");
        await ClickNamed("CustomStart");
        await Frames(30);
        Check(_main.War == null && Sim.State.Setup is { Id: CampaignSim.CustomId, PlayerRaided: true } && _main.Hud.GoalText.Contains("forward operating bases"),
            $"it starts the battle chosen ({Sim.State.Setup.Name}: {_main.Hud.GoalText})");
        await Snap("custom_battle");

        Sim.Withdraw();
        await Frames(10);
        Check(_main.Hud.ResultShown && Named("ResultMenu") != null && Named("ResultCampaign") == null, "its result leads back to the menu");
        await Snap("custom_result");
        await ClickNamed("ResultAgain");
        await Frames(20);
        Check(!_main.Hud.ResultShown && Sim.State.Setup is { Id: CampaignSim.CustomId, PlayerRaided: true } && Sim.State.Outcome == BattleOutcome.None, "Play again starts the same battle");
        Sim.Withdraw();
        await Frames(10);
        await ClickNamed("ResultMenu");
        await ClickNamed("MenuCustom");
        Check(_main.Hud.CustomOpen && _main.Hud.CustomChoice == chosen, "the window opens on what was chosen last");
        await ClickNamed("CustomCancel");
    }
}
