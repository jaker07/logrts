using System.Threading.Tasks;
using LogRts.Sim;

namespace LogRts.Game;

// Phase 5, A2: what a technology still keeps from the player, in the menus of the base section's battle.
public sealed partial class InputTest
{
    async Task LockedEntries(Building hq)
    {
        // No technology unlocks anything yet, so the battle is told that one does.
        var stats = Sim.StatsFor(Owners.Player);
        int warehouse = Sim.Data.Building("warehouse"), engineer = Sim.Data.Unit("engineering_vehicle");
        stats.BuildingNeeds[warehouse] = stats.UnitNeeds[engineer] = Sim.Data.Techs.Find(t => t.Id == "improved_trucks");
        await ClickNamed("Category_base");
        await Frames(15);
        Check(Named("Build_warehouse") is { Disabled: true } locked && locked.TooltipText.Contains("Improved trucks"), "a locked building is grayed, and its tooltip names the technology");
        Check(Named("Build_depot") is { Disabled: false }, "the others aren't");
        if (Looking && Named("Build_warehouse") is { } tile) await Move(tile.GetGlobalRect().GetCenter());
        await Snap("locked_building");
        _main.Input.Select(hq.Id);
        await Frames(15);
        Check(Named("Order_engineering_vehicle") is { Disabled: true } order && order.TooltipText.Contains("Improved trucks"), "nor can a locked vehicle be ordered");
        await Snap("locked_vehicle");
        stats.BuildingNeeds[warehouse] = stats.UnitNeeds[engineer] = null;
        _main.Input.Select(0);
        await Frames(15);
    }
}
