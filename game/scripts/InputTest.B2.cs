using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.Game;

// Phase 5, B2: what a played battle wrecked is named in the report and on the region's panel. Played in the campaign section,
// in its attack, before the retreat.
public sealed partial class InputTest
{
    /// <summary>Before the battle starts: not every region has industry, and this one gets a mill to lose.</summary>
    void GiveThemAMill()
    {
        var sim = _main.Campaign!.Sim;
        sim.State.Regions[sim.BattleOperation!.Target].Facilities[sim.Data.Game.Building("steel_mill")] = 1;
    }

    /// <summary>Destroys one of a side's facility buildings, and its bunkers where the region has some.</summary>
    async Task WreckIndustry(int owner = Owners.Enemy)
    {
        var stands = Sim.State.Setup.Structures.Zip(Sim.State.Structures).Where(s => s.First.Owner == owner).ToList();
        var works = stands.Where(s => s.First.Tag.StartsWith("facility:")).Take(1).ToList();
        Check(works.Count > 0, "the holder's industry stands on the map");
        var wrecked = works.Concat(stands.Where(s => s.First.Tag == "fortification")).Select(s => s.Second.Id).ToList();
        foreach (int id in wrecked) Sim.FindBuilding(id)!.Health = 0;
        await Until(() => wrecked.All(id => Sim.FindBuilding(id) == null));
    }

    /// <summary>A region with buildings of the player's own and something wrecked has the most in its panel.</summary>
    async Task BothPanelRowsFit(CampaignScreen screen, int target)
    {
        await Click(screen.View.OnScreen(target));
        await Frames(5);
        var bar = ((Control)screen.FindChild("CampaignBar", true, false)).GetGlobalRect();
        var rows = new[] { "RegionBuilt", "SeenToBurn" }.Select(n => screen.FindChild(n, true, false) as Control).ToList();
        Check(rows.All(r => r != null && bar.Encloses(r.GetGlobalRect())) && bar.Size.Y <= 200, $"what was built and what was wrecked both fit in the bar ({bar.Size})");
        await Snap("region_built_and_wrecked");
    }

    /// <summary>With the turn report open: it names what was destroyed, and so does the panel of the region.</summary>
    async Task WreckageRows()
    {
        var screen = _main.Campaign!;
        int target = screen.Sim.State.Results.First(r => r.Played).Target;
        var row = screen.FindChildren("Report*", "Button", true, false).OfType<Button>().FirstOrDefault(b => b.Text.Contains("building destroyed"));
        Check(row != null && row.Text.Contains("damaged by"), $"the turn report names what was destroyed ({row?.Text})");
        await Snap("campaign_wreckage");
        if (row == null) return;
        await ClickNamed(row.Name);
        await Frames(10);
        var panel = screen.FindChild("SeenToBurn", true, false) as Control;
        Check(screen.Place == target && panel?.IsVisibleInTree() == true && !screen.Sim.View(screen.Sim.State.PlayerNation).IsFriendly(target),
            "and the panel of the enemy's region shows what was seen to burn");
        await Snap("campaign_wreckage_panel");
        await ClickNamed("CampaignReports");
    }
}
