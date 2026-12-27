using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// STRATEGY_UI.md, U4: the economy bar and the production window. Played in the campaign section, at home in economy mode.
public sealed partial class InputTest
{
    async Task ProductionAndBar(CampaignScreen screen)
    {
        int me = screen.Sim.State.PlayerNation;
        NationView Mine() => screen.Sim.View(me);
        var data = screen.Sim.Data;

        // At the size the interface is drawn for, then back as the test found the window.
        var mode = DisplayServer.WindowGetMode();
        var size = DisplayServer.WindowGetSize();
        DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        DisplayServer.WindowSetSize(new Vector2I(1920, 1080));
        await Frames(10);
        var bar = ((Control)screen.FindChild("CampaignBar", true, false)).GetGlobalRect();
        var scroll = (ScrollContainer)screen.FindChild("BarScroll", true, false);
        var content = (Control)scroll.GetChild(0);
        float room = scroll.Size.X, wanted = content.GetCombinedMinimumSize().X;
        var window = screen.GetViewport().GetVisibleRect();
        Check(wanted <= room && window.Size.X <= 1920 && window.Encloses(bar),
            $"all of home's economy fits in the bar at 1920 wide ({wanted:0} of {room:0}, bar {bar.Size.X:0} of {window.Size.X:0})");
        var names = screen.FindChildren("FacilityName", "Label", true, false).OfType<Label>().ToList();
        var cut = names.Where(l => l.GetThemeFont("font").GetStringSize(l.Text, fontSize: 12).X > l.Size.X).Select(l => l.Text).ToList();
        Check(names.Count == Mine().FacilitiesOf(CampaignSim.Home).Count(l => l > 0) && cut.Count == 0, $"every facility has its name in full ({string.Join(", ", cut)})");

        int tank = data.Game.Unit("main_battle_tank");
        float share = Mine().ShareOf(CampaignSim.Home, tank);
        await Snap("campaign_economy_1920");
        await ClickNamed("CampaignProduction");
        var rows = Mine().Production(CampaignSim.Home);
        Check(rows.All(r => Named($"LineUp_{data.Game.Units[r.Unit].Id}") != null) && screen.FindChild("ProductionNext_main_battle_tank", true, false) != null,
            $"the production window has a row for each vehicle home can make ({rows.Count})");
        await ClickNamed("LineUp_main_battle_tank");
        Check(Mine().ShareOf(CampaignSim.Home, tank) == share + 1, "a line can be given more of the plant");
        await Snap("campaign_production");
        await Press(Key.Escape);
        DisplayServer.WindowSetSize(size);
        DisplayServer.WindowSetMode(mode);
        await Frames(10);
    }
}
