using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// The screen behind each figure of the top bar: what adds to it, what takes from it, and how it stood in past turns.
public partial class CampaignScreen
{
    enum Figures { Money, Manpower, WarSupport, Fuel, Keys }

    static readonly (Figures Figure, string Id, string Icon, string Name)[] FigureTabs =
    {
        (Figures.Money, "Money", "money", "Money"), (Figures.Manpower, "Manpower", "manpower", "Manpower"),
        (Figures.WarSupport, "Support", "war_support", "War support"), (Figures.Fuel, "Fuel", "power", "Power fuel"),
        (Figures.Keys, "Keys", "map_key", "Key regions"),
    };

    Sheet _figureWindow = null!;
    Figures _figure;

    /// <summary>A figure of the top bar that opens its screen.</summary>
    Button FigureButton(Container into, string name, Figures figure, string text, string tooltip, Color? color = null)
    {
        var button = Ui.Button(text, () => { _figure = figure; _figureWindow.Show(); }, tooltip + "\nPress for what adds to it and takes from it.");
        button.Name = name;
        button.ThemeTypeVariation = "Glyph";
        button.Icon = Ui.Icon(FigureTabs[(int)figure].Icon, 18);
        button.AddThemeFontSizeOverride("font_size", 17);
        button.AddThemeConstantOverride("h_separation", 6);
        if (color is { } tint)
            foreach (string state in new[] { "", "_hover", "_pressed" })
            {
                button.AddThemeColorOverride($"font{state}_color", tint);
                button.AddThemeColorOverride($"icon{(state == "" ? "_normal" : state)}_color", tint);
            }
        into.AddChild(button);
        return button;
    }

    void FiguresContent(VBoxContainer into)
    {
        var tab = FigureTabs[(int)_figure];
        Title(into, tab.Icon, tab.Name, _figureWindow);
        var tabs = Ui.Spaced(new HBoxContainer(), 6);
        into.AddChild(tabs);
        foreach (var (figure, id, icon, name) in FigureTabs)
        {
            var button = Ui.Button(name, () => { _figure = figure; _figureWindow.Rebuild(); }, $"Show {name.ToLowerInvariant()}", true);
            button.Name = "FigureTab" + id;
            button.Icon = Ui.Icon(icon, 16);
            button.ButtonPressed = figure == _figure;
            tabs.AddChild(button);
        }
        switch (_figure)
        {
            case Figures.Money: MoneyScreen(into); break;
            case Figures.Manpower: ManpowerScreen(into); break;
            case Figures.WarSupport: SupportScreen(into); break;
            case Figures.Fuel: FuelScreen(into); break;
            default: KeyScreen(into); break;
        }
    }

    // ---- The three figures with an account ----

    string CauseName(LedgerEntry e) => e.Cause switch
    {
        LedgerCause.HomeEconomy => "Home economy",
        LedgerCause.Taxes => $"Taxes: {NameOf(e.Region)}",
        LedgerCause.MarketSales => "Sold on the market",
        LedgerCause.MarketPurchases => "Bought on the market",
        LedgerCause.Deliveries => "Goods sold by agreement",
        LedgerCause.Imports => "Goods bought by agreement",
        LedgerCause.Arms => "Vehicles bought",
        LedgerCause.CrewPay => "Crew pay",
        LedgerCause.BattleSupplies => "Supplies for battles",
        LedgerCause.Events => "Events",
        LedgerCause.Gifts => "Gifts",
        LedgerCause.HomeRecruits => "Recruits from home",
        LedgerCause.Recruits => $"Recruits: {NameOf(e.Region)}",
        LedgerCause.Crews => "Crews for new vehicles",
        LedgerCause.ArmsCrews => "Crews for bought vehicles",
        LedgerCause.CapturedVehicles => "Crews for captured vehicles",
        LedgerCause.CrewsBack => "Crews back from wrecks",
        LedgerCause.Fighting => "Battles won and lost",
        LedgerCause.Territory => "Regions taken and lost",
        LedgerCause.Aggression => "Attacking a neutral",
        LedgerCause.Casualties => "Casualties",
        LedgerCause.Shortages => "Shortages at home",
        LedgerCause.Drift => "Drift to the middle",
        LedgerCause.Limit => "Kept between 0 and 100",
        LedgerCause.UnpaidCrews => "Unpaid crews",
        LedgerCause.AllyCrews => "Crews for an ally's vehicles",
        _ => e.Cause.ToString(),
    };

    void Account(VBoxContainer into, LedgerFigure figure, string format)
    {
        var entries = V.Ledger(figure).Where(e => MathF.Abs(e.Amount) >= 0.05f).ToList();
        if (entries.Count == 0)
        {
            into.AddChild(Ui.Text(Sim.State.Turn == 0 ? "Nothing yet: the account starts when the first turn ends." : "Nothing changed it last turn.", 15, Ui.Dim));
            return;
        }
        Bars(into, "Last turn", new[]
        {
            ("Adds", Ui.Health, entries.Where(e => e.Amount > 0).Select(e => (CauseName(e), e.Amount)).ToList()),
            ("Takes", Ui.Alarm, entries.Where(e => e.Amount < 0).Select(e => (CauseName(e), e.Amount)).ToList()),
        }, format);
        float balance = entries.Sum(e => e.Amount);
        var line = Ui.Text($"Balance of last turn: {Signed(balance, format)}", 16, balance < 0 ? Ui.Alarm : null);
        line.Name = "FigureBalance";
        into.AddChild(line);
    }

    static string Signed(float amount, string format) => (amount < 0 ? "–" : "+") + MathF.Abs(amount).ToString(format);

    void MoneyScreen(VBoxContainer into)
    {
        into.AddChild(Ui.Text($"In the treasury: {V.Own.Money:N0}", 18));
        Account(into, LedgerFigure.Money, "N0");
        var outlook = V.MoneyOutlook();
        string trade = MathF.Abs(outlook.Trade) < 0.5f ? "" : $", agreements and orders {Signed(outlook.Trade, "N0")}";
        var next = Ui.Text($"Next turn: income {Signed(outlook.Income, "N0")}{trade}, crew pay {Signed(-outlook.Pay, "N0")}. Left: {outlook.Left:N0}", 15,
            outlook.ShortIn == 1 ? Ui.Alarm : outlook.ShortIn == 2 ? Ui.Warn : Ui.Dim);
        next.Name = "FigureForecast";
        into.AddChild(next);
        PastLine(into, new[] { (Me, V.Past((h, n) => h.Money[n])) });
    }

    void ManpowerScreen(VBoxContainer into)
    {
        into.AddChild(Ui.Text($"Free to crew vehicles: {V.Own.Manpower:N0}", 18));
        Account(into, LedgerFigure.Manpower, "N0");
        var recruits = V.Ledger(LedgerFigure.Manpower).Where(e => e.Cause is LedgerCause.Recruits or LedgerCause.HomeRecruits).Sum(e => e.Amount);
        if (recruits > 0)
        {
            var next = Ui.Text($"Next turn: about {Signed(recruits, "N0")} recruits, less the crews of what is built", 15, Ui.Dim);
            next.Name = "FigureForecast";
            into.AddChild(next);
        }
        PastLine(into, new[] { (Me, V.Past((h, n) => h.Manpower[n])) });
    }

    void SupportScreen(VBoxContainer into)
    {
        into.AddChild(Ui.Text($"War support: {V.Own.WarSupport:0} of 100. At 0 the war is lost.", 18, V.Own.WarSupport < 20 ? Ui.Alarm : null));
        Account(into, LedgerFigure.WarSupport, "0.0");
        PastLine(into, new[] { (Me, V.Past((h, n) => h.WarSupport[n])) }, 100);
    }

    // ---- Fuel ----

    void FuelScreen(VBoxContainer into)
    {
        int fuel = Data.Game.Good("fuel");
        var burned = V.FuelBurned();
        float burn = burned.Sum(b => b.Amount);
        into.AddChild(Ui.Text($"Burned for power: {burn:N0} a turn", 18));

        var from = V.FuelMade().GroupBy(m => m.Place).Select(g => (g.Key == CampaignSim.Home ? "Made at home" : $"Made in {NameOf(g.Key)}", g.Sum(m => m.Amount))).ToList();
        from.AddRange(V.Agreements.Where(a => a.Buyer == Me && a.Good == fuel).Select(a => ($"Bought from {NationName(a.Seller)}", a.Amount)));
        float market = V.WaitingFor<BuyGoods>().Where(o => o.Good == fuel).Sum(o => o.Amount);
        if (market > 0) from.Add(("Bought on the market this turn", market));

        var other = new List<(string, float)>();
        float recipes = V.Industry().Takes[fuel] - burn;
        if (recipes > 0.5f) other.Add(("Taken by industry", -recipes));
        float forces = V.Forces.Sum(f => V.Upkeep(f.Units, f.Region)[fuel]);
        if (forces > 0.5f) other.Add(("Used by forces", -forces));

        Bars(into, "A turn", new[]
        {
            ("Where it comes from", Ui.Health, from),
            ("Burned for power, by facility", Ui.Alarm, burned.GroupBy(b => b.Building).Select(g => (Data.Game.Buildings[g.Key].Name, -g.Sum(b => b.Amount))).ToList()),
            ("Burned for power, by place", Ui.Alarm, burned.GroupBy(b => b.Place).Select(g => (NameOf(g.Key), -g.Sum(b => b.Amount))).ToList()),
            ("Other use", Ui.Alarm, other),
        }, "N0");
        float balance = from.Sum(f => f.Item2) - burn + other.Sum(o => o.Item2);
        var line = Ui.Text($"Balance a turn: {Signed(balance, "N0")}  ·  in stock: {V.Total()[fuel]:N0}", 16, balance < 0 ? Ui.Alarm : null);
        line.Name = "FigureBalance";
        into.AddChild(line);
        PastLine(into, new[] { (Me, V.Past((h, n) => h.PowerFuel[n])) });
    }

    // ---- Key regions ----

    void KeyScreen(VBoxContainer into)
    {
        var victory = Sim.Victory;
        int held = V.KeyRegions, turns = V.Own.KeyTurns;
        string missing = held < victory.Keys ? $"{victory.Keys - held} more to take, then hold {victory.Keys} for {victory.Turns} turns."
            : $"Held for {turns} of {victory.Turns} turns: {Math.Max(0, victory.Turns - turns)} to go.";
        var head = Ui.Text($"You hold {held} of the {victory.Keys} needed. {missing}", 18);
        head.Name = "FigureBalance";
        into.AddChild(head);
        into.AddChild(Ui.Text($"{NationName(V.Enemy)} holds {V.KeyRegionsOf(V.Enemy)}.", 15, Ui.Dim));

        var list = Ui.Spaced(new VBoxContainer(), 0);
        var keys = Enumerable.Range(0, Data.Theater.Regions.Count).Where(r => Data.Theater.Regions[r].Def.Key)
            .OrderByDescending(V.IsFriendly).ThenByDescending(V.IsEnemy).ToList();
        foreach (int region in keys)
        {
            int at = region, controller = V.Controller(region);
            string holder = V.IsFriendly(region) ? "yours" : V.IsEnemy(region) ? "enemy's" : "neutral";
            string since = V.HeldSince(region) == 0 ? "since the start" : $"for {Math.Max(0, Sim.State.Turn - V.HeldSince(region))} turns";
            var color = V.IsFriendly(region) ? Palette.Player.Lightened(0.4f) : V.IsEnemy(region) ? Palette.Enemy.Lightened(0.35f) : Colors.White;
            list.AddChild(Row($"Key{list.GetChildCount()}", "map_key", color, $"{NameOf(region)}    {holder} ({NationName(controller)}), {since}",
                () => { _figureWindow.Close(); GoTo(at); }, "Show it"));
        }
        into.AddChild(Scroll(list, Math.Min(9, keys.Count) * 30));
        PastLine(into, new[] { (Me, V.PastKeys(Me)), (V.Enemy, V.PastKeys(V.Enemy)) }, Math.Max(victory.Keys, keys.Count));
    }

    // ---- Drawing ----

    /// <summary>Groups of labelled bars, all to one scale, each with its figure and sign.</summary>
    void Bars(VBoxContainer into, string when, IReadOnlyList<(string Name, Color Color, List<(string Label, float Amount)> Rows)> groups, string format)
    {
        var shown = groups.Where(g => g.Rows.Count > 0).ToList();
        if (shown.Count == 0) return;
        float most = shown.Max(g => g.Rows.Max(r => MathF.Abs(r.Amount)));
        var list = Ui.Spaced(new VBoxContainer(), 2);
        int count = 0;
        foreach (var group in shown)
        {
            float total = group.Rows.Sum(r => r.Amount);
            list.AddChild(Ui.Text($"{group.Name}  ·  {when.ToLowerInvariant()}: {Signed(total, format)}", 14, Ui.Dim));
            foreach (var (label, amount) in group.Rows.OrderByDescending(r => MathF.Abs(r.Amount)))
            {
                var row = Ui.Spaced(new HBoxContainer(), 10);
                row.Name = $"Bar{count++}";
                list.AddChild(row);
                Cell(row, label, 280);
                var track = new Control { CustomMinimumSize = new Vector2(340, 10), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
                track.AddChild(new ColorRect { Color = group.Color, Size = new Vector2(Math.Max(2, 340 * MathF.Abs(amount) / most), 10), MouseFilter = Control.MouseFilterEnum.Ignore });
                row.AddChild(track);
                Cell(row, Signed(amount, format), 90, group.Color, 15, true);
            }
        }
        into.AddChild(Scroll(list, Math.Min(360, count * 19 + shown.Count * 19)));
    }

    /// <summary>A figure at the start of each of the last turns, and now.</summary>
    void PastLine(VBoxContainer into, IReadOnlyList<(int Nation, float[] Values)> lines, float most = 0)
    {
        int count = lines.Max(l => l.Values.Length);
        if (count < 2) return;
        float top = most > 0 ? most : Math.Max(1, lines.Max(l => l.Values.Max()) * 1.1f);
        var head = Ui.Spaced(new HBoxContainer(), 14);
        into.AddChild(head);
        head.AddChild(Ui.Text($"Past turns: {Sim.State.Turn + 2 - count} to {Sim.State.Turn + 1}", 14, Ui.Dim));
        Color Of(int n) => lines.Count == 1 ? Colors.White : n == Me ? Palette.Player.Lightened(0.3f) : Palette.Enemy.Lightened(0.2f);
        if (lines.Count > 1)
            foreach (var (n, values) in lines) head.AddChild(Ui.Text($"{NationName(n)} {values[^1]:0}{(n == Me ? " (thick)" : "")}", 13, Of(n)));
        var chart = new Control { Name = "FigureLine", CustomMinimumSize = new Vector2(730, 130), MouseFilter = Control.MouseFilterEnum.Ignore };
        chart.Draw += () =>
        {
            var size = chart.Size;
            chart.DrawRect(new Rect2(Vector2.Zero, size), new Color(0, 0, 0, 0.3f));
            var font = chart.GetThemeDefaultFont();
            foreach (float share in new[] { 0.5f, 1 })
            {
                float y = size.Y - (size.Y - 14) * share;
                chart.DrawLine(new Vector2(0, y), new Vector2(size.X, y), new Color(1, 1, 1, 0.15f), 1);
                chart.DrawString(font, new Vector2(4, y + 12), (top * share).ToString(top < 20 ? "0.#" : "N0"), HorizontalAlignment.Left, -1, 11, Ui.Dim);
            }
            foreach (var (n, values) in lines)
                if (values.Length > 1)
                    chart.DrawPolyline(values.Select((v, i) => new Vector2(i * size.X / (values.Length - 1), size.Y - (size.Y - 14) * Math.Clamp(v / top, 0, 1))).ToArray(),
                        Of(n), n == Me && lines.Count > 1 ? 4 : 2, true);
        };
        into.AddChild(chart);
    }
}
