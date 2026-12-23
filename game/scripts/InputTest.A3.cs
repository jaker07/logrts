using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// Phase 5, A3: the window before a battle shows what both sides are supplied with, and their technologies. In the campaign section.
public sealed partial class InputTest
{
    async Task BattleSupplyRows(CampaignScreen screen)
    {
        var view = screen.Sim.View(screen.Sim.State.PlayerNation);
        Control Row(string name) => (Control)screen.FindChild(name, true, false);
        string[] Tips(string name) => Row(name).GetChildren().OfType<HBoxContainer>().Select(c => c.TooltipText).ToArray();

        var own = view.OwnSupply();
        int steel = screen.Sim.Data.Game.Good("steel");
        string way = own.Entries[own.By[steel]].Kind is var kind && kind == "port" ? "sea" : kind;
        Check(Tips("BattleSupplyOwn").Contains($"Steel: {own.Rate[steel]:0} a minute by {way}"), $"the window before a battle shows what arrives and how ({string.Join("; ", Tips("BattleSupplyOwn"))})");
        Check(Tips("BattleSupplyEnemy") is { Length: > 0 } theirs && theirs.All(t => t.Contains("at most")), "of the enemy only what the map can tell");
        Check(((Label)Row("BattleTechOwn")).Text.Contains("Precision optics") && ((Label)Row("BattleTechEnemy")).Text.Contains("Swarm drones"), "and the technologies that count in it");
        var window = (Control)screen.FindChild("BattleWindow", true, false);
        var rows = new[] { "BattleSupplyOwn", "BattleSupplyEnemy", "BattleTechOwn", "BattleTechEnemy" }.Select(Row).ToList();
        Check(rows.All(r => r.GetGlobalRect().End.X <= window.GetGlobalRect().End.X), "the rows fit into the window");

        var steelBox = Row("BattleSupplyOwn").GetChildren().OfType<HBoxContainer>().First(c => c.TooltipText.StartsWith("Steel"));
        if (!Looking) return;
        await Move(steelBox.GetGlobalRect().GetCenter());
        await Frames(60); // the tooltip waits a moment
        await Snap("campaign_battle_supply");
        await Move(screen.View.Size / 2);
    }
}
