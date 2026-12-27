using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// STRATEGY_UI.md, U3: actions that explain themselves. In the campaign section.
public sealed partial class InputTest
{
    /// <summary>With a force of the player's chosen in the region it stands in. Leaves that as it found it, and nothing ordered.</summary>
    async Task ActionsExplained(CampaignScreen screen, Force force)
    {
        NationView Mine() => screen.Sim.View(screen.Sim.State.PlayerNation);
        var nation = screen.Sim.State.Nations[screen.Sim.State.PlayerNation];
        int me = screen.Sim.State.PlayerNation, at = force.Region;
        string Said() => screen.FindChildren("*", "Label", true, false).OfType<Label>().FirstOrDefault(l => l.Name.ToString().StartsWith("Intro") && l.IsVisibleInTree())?.Text ?? "";
        Control Found(string name) => screen.FindChildren(name, "Control", true, false).OfType<Control>().FirstOrDefault(c => c.IsVisibleInTree());

        var speedUp = Named("CampaignBuildup");
        Check(speedUp is { Disabled: true } && speedUp.TooltipText.StartsWith("Nothing is being built"), $"nothing to speed up, and the button says so ({speedUp?.TooltipText})");

        var build = new Build { Region = at, Kind = ProjectKind.Fortification };
        Check(screen.Sim.Give(me, build) == null, "a work is ordered there");
        await ClickNamed("ModeMilitary");
        await ClickNamed("CampaignBuildup");
        var rules = screen.Sim.Data.Rules.Operations;
        Check(Found("SpeedUpList") != null && Said().Contains($"{rules.Buildup.Speed} turns' work") && Said().Contains($"{rules.Buildup.Cost * 100:0}%"),
            $"the window says what speeding up does and lists the works ({Said()})");
        await Snap("campaign_speedup");
        await ClickNamed("KindOffensive");
        Check(Said().Contains("headquarters") && Said().Contains("end the turn"), "an attack says what it is and when it happens");
        await ClickNamed("KindRaid");
        Check(Said().Contains($"{rules.Raid.Vehicles} armed vehicles") && Said().Contains("no ground") && Found("RaidGoing") != null, "a raid says how many go and that no ground is taken");
        await Snap("campaign_raid_window");
        await Press(Key.Escape);
        screen.Sim.Withdraw(me, build);

        // With none in reserve the window still opens, and leads to where more come from.
        var pool = nation.Pool.ToArray();
        System.Array.Clear(nation.Pool);
        await ClickNamed("ModeMilitary");
        await ClickNamed("CampaignForm");
        Check(Found("NoReserves") != null && Named("UnitsProduction") != null && Named("UnitsMarket") != null && Named("UnitsConfirm") == null,
            "with no reserves New force says how to get some");
        await Snap("campaign_no_reserves");
        await ClickNamed("UnitsProduction");
        Check(Found("UnitsWindow") == null && Named("ProductionWindowClose") != null, "and leads to the production window");
        await Press(Key.Escape);

        nation.Pool[screen.Sim.Data.Game.Unit("main_battle_tank")] = 3;
        await ClickNamed("ModeMilitary");
        await Click(screen.View.OnScreen(at));
        if (Named("ForceReinforce") == null) await ClickNamed($"Force{force.Id}");
        await ClickNamed("ForceReinforce");
        Check(Said().Contains("reserves") && Said().Contains("before that turn's fights") && Named("UnitsConfirm") != null, $"Reinforce says where the vehicles come from and when they arrive ({Said()})");
        await Snap("campaign_reinforce");
        await Press(Key.Escape);
        pool.CopyTo(nation.Pool, 0);

        // Eight forces at home, one of them chosen: all on the screen, within the bar.
        var forces = screen.Sim.State.Forces;
        var added = new List<Force>();
        for (int i = forces.Count(f => f.Nation == me); i < 8; i++)
            added.Add(new Force { Id = ++screen.Sim.State.LastId, Nation = me, Region = at, Units = force.Units.ToArray() });
        forces.AddRange(added);
        await ClickNamed("PlaceHome");
        await ClickNamed("ModeMilitary");
        await ClickNamed($"Force{force.Id}");
        var bar = (Control)screen.FindChild("CampaignBar", true, false);
        var cards = screen.FindChildren("Force*", "Button", true, false).OfType<Button>().Where(b => b.IsVisibleInTree() && b.Name.ToString().Skip(5).All(char.IsAsciiDigit)).ToList();
        float right = cards.Max(c => c.GetGlobalRect().End.X);
        Check(cards.Count >= 8 && right <= bar.GetGlobalRect().End.X && bar.Size.Y <= 190, $"eight forces and the groups fit in the bar ({cards.Count} cards to {right:0}, bar {bar.GetGlobalRect()})");
        await Snap("campaign_eight_forces");
        forces.RemoveAll(added.Contains);
        await ClickNamed("ModeMilitary");
        await Click(screen.View.OnScreen(at));
        if (Named("ForceMove") == null) await ClickNamed($"Force{force.Id}");
    }
}
