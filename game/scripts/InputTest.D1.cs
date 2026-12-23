using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// Phase 5, D1: local nations buy. Played in the campaign section.
public sealed partial class InputTest
{
    /// <summary>The market shows what is bought and what is sold apart, and a local nation's offer can be taken up there.</summary>
    async Task MarketSales(CampaignScreen screen)
    {
        int me = screen.Sim.State.PlayerNation;
        NationView Mine() => screen.Sim.View(me);
        await ClickNamed("ModeEconomy");
        await ClickNamed("CampaignMarket");
        Check(screen.FindChild("MarketBuying", true, false) != null && screen.FindChild("MarketSelling", true, false) != null, "the market has buying and selling apart");
        var sale = Mine().Offers.FirstOrDefault(o => CampaignSim.IsSale(o, me) && Mine().Refusal(new AcceptOffer { Offer = o.Id }) == null);
        Check(sale != null, "a local nation offers to buy");
        await Snap("campaign_market_sales");
        if (sale != null)
        {
            await ClickNamed($"Accept{sale.Id}");
            Check(Mine().WaitingFor<AcceptOffer>().Any(o => o.Offer == sale.Id), "the sale is agreed");
            await Snap("campaign_market_agreed");
            await ClickNamed("WaitingSell0");
            Check(!Mine().WaitingFor<AcceptOffer>().Any(), "and can be taken back");
        }
        await Press(Key.Escape);
        await ClickNamed("ModeMilitary");
    }
}
