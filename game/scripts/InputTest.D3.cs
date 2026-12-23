using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// Phase 5, D3: goods bought for a battle, in the operation window and in the one before a battle. In the campaign section.
public sealed partial class InputTest
{
    /// <summary>With the operation window open. Leaves it closed and nothing ordered.</summary>
    async Task BuyForAnOperation(CampaignScreen screen)
    {
        NationView Mine() => screen.Sim.View(screen.Sim.State.PlayerNation);
        Label Cost() => screen.FindChild("BuyCost", true, false).GetChildren().OfType<Label>().First();
        int steel = screen.Sim.Data.Game.Good("steel"), parts = screen.Sim.Data.Game.Good("parts");
        var most = Mine().BoughtLimit(OperationKind.Offensive);
        Check(Cost().Text.StartsWith("0 of"), $"nothing is bought unless it is asked for ({Cost().Text})");
        for (int i = 0; i < 2; i++) await ClickNamed("BuyUp_steel");
        await ClickNamed("BuyUp_parts");
        var amounts = new float[most.Length];
        (amounts[steel], amounts[parts]) = (200, 100);
        Check(Cost().Text.StartsWith($"{Mine().BoughtCost(amounts):N0} of"), $"the price of what is bought stands beside it ({Cost().Text})");
        var window = (Control)screen.FindChild("OperationWindow", true, false);
        var row = (Control)screen.FindChild("BuyForBattle", true, false);
        Check(window == null || row.GetGlobalRect().End.X <= window.GetGlobalRect().End.X, "the row fits into the window");
        await Snap("campaign_operation_buy");
        await ClickNamed("OperationConfirm");
        var plan = Mine().WaitingFor<PlanOperation>().FirstOrDefault();
        Check(plan?.Supplies?[steel] == 200 && plan.Supplies[parts] == 100, "the order takes them along");
        await ClickNamed("OperationCancel");
        Check(Mine().Planned == null, "and it can be called off");
    }

    /// <summary>In the window before a battle that the enemy has started.</summary>
    async Task BuyForADefense(CampaignScreen screen)
    {
        var nation = screen.Sim.State.Nations[screen.Sim.State.PlayerNation];
        nation.Money += 5000;
        float before = nation.Money;
        await ClickNamed("BuyUp_steel");
        var bought = screen.Sim.BoughtForBattle;
        Check(bought.Sum() == 100 && Mathf.Abs(before - nation.Money - screen.Sim.BoughtCost(bought)) < 0.5f, $"supplies can be bought before a battle the enemy starts ({before - nation.Money:0} money set aside)");
        await Snap("campaign_battle_buy");
        await ClickNamed("BuyDown_steel");
        Check(Mathf.Abs(before - nation.Money) < 0.5f, "and given up again");
    }
}
