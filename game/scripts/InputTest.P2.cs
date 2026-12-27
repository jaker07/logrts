using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

public sealed partial class InputTest
{
    /// <summary>The build window of a region has a research lab (PLAYTEST_FIXES.md, P2).</summary>
    async Task LabInARegion(CampaignScreen screen)
    {
        var view = screen.Sim.View(screen.Sim.State.PlayerNation);
        int region = view.Regions.First();
        await ClickNamed("ModeMilitary");
        await Click(screen.View.OnScreen(region));
        await ClickNamed("ModeEconomy");
        await ClickNamed("CampaignBuild");
        await Frames(5);
        var lab = Named("Build_lab");
        Check(lab != null && ((Control)lab.GetParent()).TooltipText.Contains("research points"), "a region's build window has the research lab, and says what it does");
        var scroll = lab?.GetParent().GetParent().GetParent() as ScrollContainer;
        if (scroll != null) scroll.ScrollVertical = 10000;
        await Frames(5);
        await Snap("campaign_build_lab");
        await Press(Key.Escape);
    }
}
