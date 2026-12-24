using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

public sealed partial class InputTest
{
    /// <summary>
    /// Each figure of the top bar opens its screen, which fits and shows the account of the last turn (PLAYTEST_FIXES.md, P2),
    /// and the build window has a research lab.
    /// </summary>
    async Task FigureScreens(CampaignScreen screen)
    {
        Control? Found(string name) => screen.FindChildren(name, "", true, false).OfType<Control>().FirstOrDefault(c => c.IsVisibleInTree());
        bool Fits()
        {
            var window = Found("CampaignFiguresWindow");
            var panel = window?.GetChild<Control>(0).GetGlobalRect() ?? default;
            return window != null && panel.Size.X <= 1920 && panel.Size.Y <= 1080 && window.GetGlobalRect().Encloses(panel);
        }
        foreach (var (button, tab) in new[] { ("CampaignMoney", "Money"), ("CampaignManpower", "Manpower"), ("CampaignSupport", "Support"), ("CampaignFuel", "Fuel"), ("CampaignKeys", "Keys") })
        {
            await ClickNamed(button);
            await Frames(5);
            Check(Named("FigureTab" + tab)?.ButtonPressed == true && Fits(), $"the top bar's {tab.ToLowerInvariant()} figure opens its screen");
            bool account = tab is "Money" or "Manpower" or "Support";
            if (account) Check(Found("Bar0") != null && Found("FigureBalance") != null && Found("FigureLine") != null, "with what changed it, the balance and past turns");
            else if (tab == "Fuel") Check(Found("Bar0") != null && Found("FigureBalance") != null, "with who burns the fuel and where it comes from");
            else Check(Found("Key0") != null && Found("FigureBalance") != null, "with each key region and what is missing");
            await Snap("campaign_figure_" + tab.ToLowerInvariant());
            await Press(Key.Escape);
        }
        await ClickNamed("CampaignMoney");
        await ClickNamed("FigureTabFuel");
        await Frames(5);
        Check(Named("FigureTabFuel")?.ButtonPressed == true, "a tab leads to another figure");
        await Press(Key.Escape);
        Check(Found("CampaignFiguresWindow") == null, "Esc closes it");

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
