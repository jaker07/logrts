using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

/// <summary>The dropdowns under the top bar's figures and goods, and the reserves (STRATEGY_UI.md, U2).</summary>
public sealed partial class InputTest
{
    async Task Dropdowns(CampaignScreen screen)
    {
        var sim = screen.Sim;
        var nation = sim.State.Nations[sim.State.PlayerNation];
        NationView Mine() => sim.View(sim.State.PlayerNation);
        Control? Found(string name) => screen.FindChildren(name, "", true, false).OfType<Control>().FirstOrDefault(c => c.IsVisibleInTree());
        Control? Drop() => Found("FigureDrop");
        bool Says(string text) => Drop()?.FindChildren("*", "Label", true, false).OfType<Label>().Any(l => l.Text.Contains(text)) == true;
        // Under its figure and reaching across it, on the screen, and nothing dimmed behind it.
        bool Attached(string name)
        {
            if (Drop() is not { } drop || Named(name) is not { } button) return false;
            var panel = drop.GetGlobalRect();
            var figure = button.GetGlobalRect();
            var screenRect = new Rect2(Vector2.Zero, screen.View.Size);
            return panel.Position.Y >= figure.End.Y && panel.Position.Y < figure.End.Y + 20 && panel.Position.X <= figure.GetCenter().X
                && panel.End.X >= figure.GetCenter().X && screenRect.Encloses(panel) && button.ButtonPressed;
        }
        async Task Open(string name)
        {
            await ClickNamed(name);
            await Frames(5);
        }
        // A key that builds the screen again without closing anything.
        async Task Rebuild()
        {
            await Press(Key.Tab);
            await Frames(5);
        }

        foreach (var (figure, title) in new[] { ("CampaignMoney", "Money"), ("CampaignManpower", "Manpower"), ("CampaignSupport", "War support"),
            ("CampaignFuel", "Power fuel"), ("CampaignKeys", "Key regions"), ("CampaignReserves", "Reserves") })
        {
            await Open(figure);
            Check(Attached(figure) && Says(title), $"{title.ToLowerInvariant()} opens its dropdown under its figure");
            Check(Named(figure)!.Text.StartsWith(title), $"and the figure has its name ({Named(figure)!.Text})");
            if (figure is "CampaignMoney" or "CampaignManpower" or "CampaignSupport")
                Check(Found("Bar0") != null && Found("FigureBalance") != null && Found("FigureLine") != null, "with what changed it, the balance and past turns");
            else if (figure == "CampaignFuel") Check(Found("Bar0") != null && Found("FigureBalance") != null, "with who burns the fuel and where it comes from");
            else if (figure == "CampaignKeys") Check(Found("Key0") != null && Found("FigureBalance") != null, "with each key region and what is missing");
            else Check(Found("Next0") != null && Found("SourcePlants") != null && Found("SourceMarket") != null && Found("SourceAllies") != null
                && Found("SourceCaptured") != null, "with what is finished next turn and where vehicles come from");
            await Snap("campaign_figure_" + title.ToLowerInvariant().Replace(' ', '_'));
            // The next press is on another figure while this one is open: its own takes its place.
        }
        Check(!Named("CampaignMoney")!.ButtonPressed, "only one is open at a time");

        await Open("CampaignReserves");
        Check(Drop() == null && !Named("CampaignReserves")!.ButtonPressed, "a second press closes it");
        await Open("CampaignMoney");
        await Press(Key.Escape);
        Check(Drop() == null && Found("MenuSave") == null, "Esc closes it and nothing else");
        await Open("CampaignMoney");
        var covered = Drop()!.GetGlobalRect();
        int region = Mine().Regions.First(r => !covered.HasPoint(screen.View.OnScreen(r)));
        await Click(screen.View.OnScreen(region));
        await Frames(5);
        Check(Drop() == null && screen.View.Selected == region, "a press on the map closes it and still selects the region");

        float money = nation.Money;
        await Open("CampaignMoney");
        nation.Money = 12345;
        await Rebuild();
        Check(Attached("CampaignMoney") && Says($"{12345:N0} in the treasury"), "an open dropdown follows what changes");
        nation.Money = money;
        await Press(Key.Escape);

        int steel = sim.Data.Game.Good("steel");
        float had = nation.Goods[steel];
        await Open("Stock_steel");
        Check(Attached("Stock_steel") && Found("FigureBalance") != null && Found("Store0") != null, "a good says its balance and where it is");
        Check(Named("Stock_steel")!.Text.StartsWith("Steel"), "and has its name");
        nation.Goods[steel] = 123456;
        await Rebuild();
        Check(Says($"{Mine().Total()[steel]:N0} in stock"), "and follows what changes");
        await Snap("campaign_figure_steel");
        await ClickNamed("Store0");
        await Frames(5);
        Check(Drop() == null && screen.View.Selected < 0, "pressing a place goes there and closes it");
        nation.Goods[steel] = had;

        // The reserves: what is there, and the ways from there.
        var pool = (int[])nation.Pool.Clone();
        int tank = sim.Data.Game.Unit("main_battle_tank");
        System.Array.Clear(nation.Pool);
        await Rebuild();
        await Open("CampaignReserves");
        Check(Found("ReservesNone") != null && Named("ReservesForce")!.Disabled && Named("ReservesReinforce")!.Disabled, "with none in reserve it says how to get some");
        await Snap("campaign_figure_reserves_none");
        nation.Pool[tank] = 7;
        await Rebuild();
        Check(Found("ReservesNone") == null && Found("ReserveKind0") != null && Says($"{sim.Data.Game.Units[tank].Name}  7"), "and lists the kinds with their counts");
        await ClickNamed("ReservesMarket");
        Check(Found("MarketWindow") != null && Drop() == null, "from there to the market");
        await Press(Key.Escape);
        await Open("CampaignReserves");
        await ClickNamed("ReservesProduction");
        await Frames(5);
        Check(Named("ProductionWindowClose") != null && Named("LineUp_main_battle_tank") != null && Drop() == null, "to production at home");
        await Press(Key.Escape);
        await ClickNamed("TurnReserves");
        await Frames(5);
        Check(Drop() != null && Found("ReserveKind0") != null, "the row of This turn opens the same dropdown");
        await Press(Key.Escape);
        await Open("CampaignReserves");
        await ClickNamed("ReservesForce");
        await Frames(5);
        Check(Drop() == null && screen.View.Targets.Count > 0, "a new force asks where, with the regions lit");
        await Click(screen.View.OnScreen(screen.View.Targets.First()));
        await Frames(5);
        Check(Found("UnitsWindow") != null, "and opens the window there");
        await Press(Key.Escape);
        await Open("CampaignReserves");
        await ClickNamed("ReservesReinforce");
        await Frames(5);
        if (Found("UnitsWindow") == null) await Click(screen.View.OnScreen(screen.View.Targets.First()));
        await Frames(5);
        Check(Found("UnitsWindow") != null, "reinforcing opens its window for a force");
        await Press(Key.Escape);

        // Both rows with the longest figures, on the screen and clear of what is at its sides.
        var goods = (float[])nation.Goods.Clone();
        int manpower = (int)nation.Manpower;
        nation.Money = 999999;
        nation.Manpower = 999999;
        System.Array.Fill(nation.Goods, 999999f);
        nation.Pool[tank] = 999999;
        await Rebuild();
        var top = Found("CampaignTop")!.GetGlobalRect();
        var due = Found("CampaignDue")?.GetGlobalRect();
        var warning = Found("Warning0")?.GetGlobalRect();
        // At 1920 wide too: it is in the middle, and the warnings and deliveries start below it.
        Check(top.Size.X <= 1920 - 24 && new Rect2(Vector2.Zero, screen.View.Size).Encloses(top) && (due == null || !top.Intersects(due.Value)) && (warning == null || !top.Intersects(warning.Value)),
            $"the two rows fit with the longest figures ({top.Size.X:0} × {top.Size.Y:0})");
        await Snap("campaign_top_long");
        nation.Money = money;
        nation.Manpower = manpower;
        goods.CopyTo(nation.Goods, 0);
        pool.CopyTo(nation.Pool, 0);
        await Rebuild();
    }
}
