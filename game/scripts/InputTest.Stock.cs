using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>The stock panel beside the bar: a base's goods, what its stopped factories lack, and a factory's inputs.</summary>
public sealed partial class InputTest
{
    async Task StockPanel(Building hq, Building outpost)
    {
        string Said(string name) => _main.Hud.FindChildren(name, "Label", true, false).OfType<Label>().FirstOrDefault(l => l.IsVisibleInTree())?.Text ?? "";
        var panel = (Control)_main.Hud.FindChild("StockPanel", true, false);
        void Fits(string showing)
        {
            var (at, bar, screen) = (panel.GetGlobalRect(), ((Control)_main.Hud.FindChild("Bar", true, false)).GetGlobalRect(), _main.Hud.GetViewport().GetVisibleRect());
            // On a narrow window they can't stand side by side; the game is made for 1920.
            Check(at.Position.Y >= 60 && at.End.Y <= screen.Size.Y && (screen.Size.X < 1900 || at.End.X <= bar.Position.X), $"the stock panel fits with {showing} ({at}, bar from {bar.Position.X})");
        }
        _main.Paused = true;
        var kept = (float[])hq.Stock.Clone();
        bool built = outpost.Complete;
        int copper = Sim.Data.Good("copper"), rare = Sim.Data.Good("rare_earths"), type = Sim.Data.Building("electronics_plant"), size = Sim.Map.Size;
        int spot = Sim.Map.Nearest(Sim.Map.CellAt(hq.Center), 40, i => Sim.CheckPlacement(type, i % size, i / size, Owners.Player) == null);
        for (int g = 0; g < hq.Stock.Length; g++) hq.Stock[g] = 300 + g;
        Check(Sim.PlaceBuilding(type, spot % size, spot / size, Owners.Player) == null, "an electronics plant can be put up");
        var plant = Sim.State.Buildings[^1];
        (plant.Complete, plant.Progress) = (true, 1);
        hq.Stock[copper] = 0;
        hq.Stock[rare] = 5;
        _main.Input.Select(0);
        await Frames(20);
        Check(!panel.Visible, "no stock panel with nothing selected");

        _main.Paused = false;
        await Until(() => plant.Status == BuildingStatus.MissingInputs && plant.Stock[rare] >= 1);
        _main.Paused = true;
        _main.Input.Select(plant.Id);
        await Frames(20);
        Check(Said("StockHeadline") == "Stopped: no copper", $"a factory says which good it lacks ({Said("StockHeadline")})");
        Check(Said("Input_copper") == "0 / 3" && Said("Source_copper").Trim() == "Headquarters has no copper" && Said("Source_rare_earths").Contains("in stock"),
            $"with what it has, what it needs, and why none comes ({Said("Input_copper")}; {Said("Source_copper")}; {Said("Source_rare_earths")})");
        Fits("a factory");
        BarFits("a stopped factory");
        await Snap("stock_factory_stopped");

        _main.Input.Select(hq.Id);
        await Frames(20);
        Check(Said("Stock_steel") == $"{StockMath.Shown(hq.Stock[Sim.Data.Good("steel")]):0}" && Sim.Data.Goods.All(g => Said($"Stock_{g.Id}") != ""), $"a base shows the amount of every good (steel {Said("Stock_steel")})");
        Check(Said($"StoppedBy{plant.Id}") == "No copper", $"and which building stands still for want of what ({Said($"StoppedBy{plant.Id}")})");
        Fits("a base");
        await Snap("stock_headquarters");
        await ClickNamed($"Stopped{plant.Id}");
        Check(_main.Input.BuildingId == plant.Id, "a press on it selects that building");

        hq.Stock[copper] = 200;
        _main.Paused = false;
        await Until(() => plant.Working);
        _main.Paused = true;
        await Frames(20);
        Check(Said("StockHeadline") is var says && !says.StartsWith("Stopped"), $"with copper it works again ({Said("StockHeadline")})");
        await Snap("stock_factory_working");

        outpost.Complete = true;
        _main.Input.Select(outpost.Id);
        await Frames(20);
        Check(Said("Stock_steel") == $"{StockMath.Shown(outpost.Stock[Sim.Data.Good("steel")]):0}", "a forward operating base shows its own stock");
        await Snap("stock_outpost");
        outpost.Complete = built;

        await Press(Key.Tab);
        await Frames(20);
        Check(!panel.Visible, "it goes away in fight mode");
        await Press(Key.Tab);
        _main.Input.Select(0);
        Sim.Demolish(plant.Id, Owners.Player);
        kept.CopyTo(hq.Stock, 0);
        _main.Paused = false;
    }
}
