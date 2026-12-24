using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

public sealed partial class InputTest
{
    /// <summary>The diplomacy screen: opened beside the market and from a country's region, a gift and a treaty given and taken back.</summary>
    async Task DiplomacyScreen(CampaignScreen screen)
    {
        var sim = screen.Sim;
        int me = sim.State.PlayerNation, leon = sim.Data.Nation("local_c");
        NationView Mine() => sim.View(me);
        var relations = sim.State.Nations[me].Relations;
        int before = relations[leon];

        await ClickNamed("ModeEconomy");
        await ClickNamed("CampaignDiplomacy");
        Check(Named("Diplomacy_local_c") != null && Named("Diplomacy_east") != null, "the diplomacy button beside the market lists the other countries");
        await Press(Key.Escape);

        int valdoro = sim.Data.Theater.Region("valdoro");
        await Click(screen.View.OnScreen(valdoro));
        await ClickNamed("RegionDiplomacy");
        Check(((Label)screen.FindChild("DiplomacyName", true, false)).Text == sim.Data.Nations[leon].Def.Name, "from a country's region it opens at that country");
        Check(screen.FindChild("RelationsMeter", true, false) != null && Named("SignTreaty") is { Disabled: true }
            && screen.FindChild("TreatyRefusal", true, false) != null, "with its relations, and why no treaty can be signed yet");

        await ClickNamed("Gift1000");
        Check(Mine().WaitingFor<GiveGift>().Any(g => g.To == leon && g.Money == 1000), "a gift of money is ordered");
        await ClickNamed("WaitingGift0");
        Check(!Mine().WaitingFor<GiveGift>().Any(), "and taken back");

        // Warm enough to sign: the screen is opened again to show it.
        relations[leon] = 60;
        await Press(Key.Escape);
        await ClickNamed("RegionDiplomacy");
        await ClickNamed("SignTreaty");
        Check(Mine().WaitingFor<SignTreaty>().Any(o => o.Nation == leon), "a treaty is signed by order");
        await ClickNamed("WaitingTreaty");
        Check(!Mine().WaitingFor<SignTreaty>().Any(), "and taken back");

        // As it looks after a while.
        sim.State.Treaties.Add(new Treaty { Major = me, Local = leon, Level = TreatyLevel.Passage });
        sim.State.RelationLog.Add(new RelationChange { A = System.Math.Min(me, leon), B = System.Math.Max(me, leon), Turn = 0, Cause = RelationCause.Gift, Amount = 20 });
        sim.State.RelationLog.Add(new RelationChange { A = System.Math.Min(me, leon), B = System.Math.Max(me, leon), Turn = 0, Cause = RelationCause.Delivery, Amount = 3 });
        sim.State.Gifts.Add(new Gift { From = me, To = leon, Money = 1000, Points = 10 });
        await Press(Key.Escape);
        await ClickNamed("RegionDiplomacy");
        await Snap("campaign_diplomacy");

        sim.State.Treaties.Clear();
        sim.State.RelationLog.Clear();
        sim.State.Gifts.Clear();
        relations[leon] = before;
        await Press(Key.Escape);
        await ClickNamed("PlaceHome");
    }
}
