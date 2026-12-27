using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

/// <summary>What is ordered shows at once, with what it leaves to spend (UI_GUIDE.md, section 11).</summary>
public sealed partial class InputTest
{
    /// <summary>With home chosen and the bar in Economy; leaves no order behind.</summary>
    async Task WhatIsOrdered(CampaignScreen screen)
    {
        var sim = screen.Sim;
        var nation = sim.State.Nations[sim.State.PlayerNation];
        NationView Mine() => sim.View(sim.State.PlayerNation);
        Control? Found(string name) => screen.FindChildren(name, "", true, false).OfType<Control>().FirstOrDefault(c => c.IsVisibleInTree());
        string Says(string name) => (Found(name) as Label)?.Text ?? "";
        string Figure(string name) => Named(name)!.Text;
        int steel = sim.Data.Game.Good("steel"), parts = sim.Data.Game.Good("parts");
        float money = nation.Money, had = nation.Goods[steel];
        (nation.Money, nation.Goods[steel]) = (3000, 2000);

        await ClickNamed("CampaignMarket");
        await ClickNamed("Buy_parts");
        Check(Mine().MoneyFree < 3000 && Figure("CampaignMoney").StartsWith($"Money  {Mine().MoneyFree:N0}  –"), $"what is bought is taken off the money at the top ({Figure("CampaignMoney")})");
        Check(Says("MarketHere_parts").EndsWith("+500") && Figure("Stock_parts").EndsWith("+500"), $"and stands beside the stock ({Says("MarketHere_parts")})");
        await ClickNamed("Sell_steel");
        Check(Says("MarketHere_steel") == $"{1500:N0}  –500" && Figure("Stock_steel").EndsWith("–500"), $"what is sold is taken off the stock ({Says("MarketHere_steel")})");
        await Snap("campaign_ordered_market");

        // A purchase the money left doesn't reach to is refused, and the one it would replace stays.
        nation.Money = Mine().Cost(parts, 500) + 1;
        await ClickNamed("Buy_steel");
        Check(!Mine().WaitingFor<BuyGoods>().Any(o => o.Good == steel) && Mine().WaitingFor<BuyGoods>().Count() == 1, "more than what is left can't be spent");
        nation.Money = 3000;
        await Press(Key.Escape);
        Check(Found("TurnAlso")?.TooltipText.Contains("Selling 500 steel") == true, "This turn lists what is ordered");

        await ClickNamed("CampaignMoney");
        await Frames(5);
        await Snap("campaign_ordered_money");
        await ClickNamed("Ordered0");
        await Frames(5);
        Check(!Mine().WaitingFor<BuyGoods>().Any() && Figure("CampaignMoney") == $"Money  {3000:N0}", $"it is taken back from the money's dropdown ({Figure("CampaignMoney")})");
        await Press(Key.Escape);

        // A level ordered shows as one coming, and a shipment is off the stock where it leaves.
        await ClickNamed("CampaignBuild");
        var build = screen.FindChildren("Build_*", "Button", true, false).OfType<Button>().First(b => !b.Disabled && b.IsVisibleInTree());
        string id = build.Name.ToString()["Build_".Length..];
        await ClickNamed($"Build_{id}");
        Check(Says($"Level_{id}").Contains('→'), $"a level that is ordered shows in its row ({Says($"Level_{id}")})");
        await Snap("campaign_ordered_build");
        await ClickNamed("Queued0");
        await Press(Key.Escape);
        await ClickNamed("CampaignSend");
        await ClickNamed("SendUp_steel");
        await ClickNamed("Send_steel");
        Check(Says("SendHere_steel") == $"{1400:N0}  –600", $"a shipment is off the stock here ({Says("SendHere_steel")})");
        await Snap("campaign_ordered_send");
        await Press(Key.Escape);

        foreach (var order in Mine().Waiting.Where(o => o is SellGoods or Send or BuyGoods or Build).ToList()) sim.Withdraw(sim.State.PlayerNation, order);
        (nation.Money, nation.Goods[steel]) = (money, had);
    }
}
