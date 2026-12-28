using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace LogRts.Game;

// Strategic screen, U8: the way around it on the first turn, and the "?" of its windows. Played in the campaign section.
public sealed partial class InputTest
{
    /// <summary>A campaign started from a menu shows the way around the first time, and never again by itself.</summary>
    async Task FirstTurnTour()
    {
        DirAccess.RemoveAbsolute(_main.GuidePath);
        _main.NewCampaign("west", "normal", false);
        await Frames(20);
        var screen = _main.Campaign!;
        Control Part(string name) => (Control)screen.FindChild(name, true, false);
        Check(Named("TourNext") != null && Named("TourSkip") != null, "the first campaign opens with the way around the screen");
        await Snap("campaign_tour");
        int steps = 0, pointed = 0;
        for (; Named("TourNext") != null && steps < 12; steps++)
        {
            var (window, frame) = (Part("TourWindow").GetGlobalRect(), Part("TourFrame"));
            if (frame.Visible) pointed++;
            Check(screen.View.GetGlobalRect().Encloses(window) && !(frame.Visible && frame.GetGlobalRect().Intersects(window)), $"step {steps + 1} is on the screen and doesn't cover what it is about");
            if (steps == 5) await Snap("campaign_tour_turn");
            await ClickNamed("TourNext");
            await Frames(5);
        }
        Check(steps == 7 && pointed == 6, $"it has seven steps, six at a part of the screen ({steps}, {pointed})");

        _main.NewCampaign("west", "normal", false);
        await Frames(20);
        Check(Named("TourNext") == null, "it isn't shown again by itself");
        await Press(Key.Escape);
        await ClickNamed("MenuTour");
        await Frames(10);
        Check(Named("TourNext") != null, "but from the menu");
        await ClickNamed("TourSkip");
        await Frames(5);
        Check(Named("TourNext") == null, "and it can be skipped");

        screen = _main.Campaign!;
        var explained = screen.Sim.Data.Descriptions.Windows;
        Check(screen.FindChildren("*Window", "", true, false).Select(w => w.Name.ToString()).Where(n => n is not ("TourWindow" or "NewsWindow" or "SoundWindow" or "CampaignMenuWindow" or "CampaignStartWindow" or "CampaignEndWindow")).All(explained.ContainsKey),
            "every window that asks for a decision or lists something has an explanation");
        await ClickNamed("ModeEconomy");
        foreach (var (button, window) in new[] { ("CampaignBuild", "BuildWindow"), ("CampaignProduction", "ProductionWindow"), ("CampaignMarket", "MarketWindow"), ("CampaignDiplomacy", "DiplomacyWindow"), ("CampaignSupplies", "SuppliesWindow") })
        {
            await ClickNamed(button);
            await ClickNamed(window + "Help");
            await Frames(5);
            Check(screen.FindChildren("WindowHelp", "Label", true, false).OfType<Label>().Any(l => l.IsVisibleInTree() && l.Text.Length > 60), $"the question mark of {window} explains it");
            if (window == "MarketWindow") await Snap("campaign_window_help");
            await ClickNamed(window + "Help");
            await Press(Key.Escape);
        }
        await ClickNamed("ModeMilitary");
        await ClickNamed("CampaignSend");
        await ClickNamed("SendWindowHelp");
        await Frames(5);
        Check(screen.FindChildren("WindowHelp", "Label", true, false).OfType<Label>().Any(l => l.IsVisibleInTree() && l.Text.Length > 60), "the question mark of SendWindow explains it");
        await ClickNamed("SendWindowHelp");
        await Press(Key.Escape);
    }
}
