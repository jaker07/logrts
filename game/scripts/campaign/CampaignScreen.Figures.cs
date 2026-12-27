using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// The dropdown under each figure of the top bar: what adds to it, what takes from it, and how it stood in past turns. A good's says
// where it is and why it is short. One is open at a time; it closes on Esc, on a second press and on a press elsewhere.
public partial class CampaignScreen
{
    /// <summary>The dropdown's inner width, under a figure and under a good.</summary>
    const float FigureWidth = 580, GoodWidth = 480;

    /// <summary>The name of the button whose dropdown is open.</summary>
    string _open = "";

    /// <summary>A figure of the top bar that opens its dropdown.</summary>
    Button FigureButton(Container into, string name, string icon, string text, string tooltip, Color? color = null)
    {
        var button = Ui.Button(text, () => Drop(name), tooltip, true);
        button.Name = name;
        button.ThemeTypeVariation = "Glyph";
        button.Icon = Ui.Icon(icon, 18);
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

    void Drop(string name)
    {
        if (_list.Open && _open == name) { _list.Close(); return; }
        _open = name;
        FillDrop();
        _list.Show();
    }

    Control? Anchor() => (_figures.FindChild(_open, true, false) ?? _stocks.FindChild(_open, true, false)) as Control;

    /// <summary>Each frame: the open dropdown stays under its figure, and the figure shows that it is open.</summary>
    void TendDrop()
    {
        if (_list.Open && (_question.Open || _sound.IsOpen || _sheets.Any(s => s.Open))) _list.Close();
        foreach (var button in _figures.FindChildren("*", "Button", true, false).Concat(_stocks.FindChildren("*", "Button", true, false)).OfType<Button>())
            if (button.ToggleMode) button.SetPressedNoSignal(_list.Open && button.Name == _open);
        // After the containers have laid out what was rebuilt.
        if (_list.Open) Callable.From(PlaceDrop).CallDeferred();
    }

    void PlaceDrop()
    {
        if (!_list.Open || Anchor() is not { } anchor) return;
        _list.Fit(_root.Size.Y - anchor.GetGlobalRect().End.Y - 80);
        _list.PlaceUnder(anchor);
    }

    public override void _Input(InputEvent e)
    {
        if (!_list.Open || e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right } click) return;
        // The press goes on to whatever is under it, so that the map stays usable.
        if (!_list.Contains(click.Position) && Anchor()?.GetGlobalRect().HasPoint(click.Position) != true) _list.Close();
    }

    void FillDrop()
    {
        Ui.Clear(_list.Rows);
        var into = Ui.Spaced(new VBoxContainer(), 6);
        _list.Rows.AddChild(into);
        if (_open.StartsWith("Stock_"))
        {
            GoodDrop(into, Data.Game.Good(_open["Stock_".Length..]));
            return;
        }
        var (icon, title, head, content) = _open switch
        {
            "CampaignMoney" => ("money", "Money", $"{V.Own.Money:N0} in the treasury" + (V.Own.Money - V.MoneyFree >= 0.5f ? $", {V.MoneyFree:N0} left to spend" : ""), (Action<VBoxContainer>)MoneyDrop),
            "CampaignManpower" => ("manpower", "Manpower", $"{V.ManpowerFree:N0} free to crew vehicles", ManpowerDrop),
            "CampaignSupport" => ("war_support", "War support", $"{V.Own.WarSupport:0} of 100", SupportDrop),
            "CampaignFuel" => ("power", "Power fuel", $"{V.FuelBurned().Sum(b => b.Amount):N0} burned a turn", FuelDrop),
            "CampaignKeys" => ("map_key", "Key regions", $"{V.KeyRegions} of {Sim.Victory.Keys}", KeyDrop),
            _ => ("reserves", "Reserves", $"{V.Reserves:N0} at home", ReservesDrop),
        };
        DropHead(icon, Colors.White, title, head, FigureWidth);
        content(into);
    }

    void DropHead(string icon, Color color, string title, string head, float width)
    {
        _list.SetWidth(width);
        _list.Icon.Texture = Ui.Icon(icon, 20);
        _list.Icon.Modulate = color;
        _list.Title.Text = title;
        _list.Head.Text = head;
    }

    /// <summary>A sentence in a dropdown, wrapped to its width.</summary>
    static Label Say(VBoxContainer into, string text, int size = 15, Color? color = null, string name = "", float width = FigureWidth)
    {
        var label = Ui.Text(text, size, color);
        if (name != "") label.Name = name;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(width, 0);
        into.AddChild(label);
        return label;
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

    void MoneyDrop(VBoxContainer into)
    {
        OrderedRows(into, V.MoneyOrdered().Select(o => (o.Order, -o.Amount)).ToList());
        Account(into, LedgerFigure.Money, "N0");
        var outlook = V.MoneyOutlook();
        string trade = MathF.Abs(outlook.Trade) < 0.5f ? "" : $", agreements and orders {Signed(outlook.Trade, "N0")}";
        Say(into, $"Next turn: income {Signed(outlook.Income, "N0")}{trade}, crew pay {Signed(-outlook.Pay, "N0")}. Left: {outlook.Left:N0}", 15,
            outlook.ShortIn == 1 ? Ui.Alarm : outlook.ShortIn == 2 ? Ui.Warn : Ui.Dim, "FigureForecast");
        PastLine(into, new[] { (Me, V.Past((h, n) => h.Money[n])) });
    }

    void ManpowerDrop(VBoxContainer into)
    {
        Account(into, LedgerFigure.Manpower, "N0");
        var recruits = V.Ledger(LedgerFigure.Manpower).Where(e => e.Cause is LedgerCause.Recruits or LedgerCause.HomeRecruits).Sum(e => e.Amount);
        if (recruits > 0) Say(into, $"Next turn: about {Signed(recruits, "N0")} recruits, less the crews of what is built", 15, Ui.Dim, "FigureForecast");
        PastLine(into, new[] { (Me, V.Past((h, n) => h.Manpower[n])) });
    }

    void SupportDrop(VBoxContainer into)
    {
        Say(into, "At 0 the war is lost. The enemy's is its own affair.", 15, V.Own.WarSupport < 20 ? Ui.Alarm : Ui.Dim);
        Account(into, LedgerFigure.WarSupport, "0.0");
        PastLine(into, new[] { (Me, V.Past((h, n) => h.WarSupport[n])) }, 100);
    }

    // ---- Fuel ----

    void FuelDrop(VBoxContainer into)
    {
        int fuel = Data.Game.Good("fuel");
        var burned = V.FuelBurned();
        float burn = burned.Sum(b => b.Amount);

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

    void KeyDrop(VBoxContainer into)
    {
        var victory = Sim.Victory;
        int held = V.KeyRegions, turns = V.Own.KeyTurns;
        string missing = held < victory.Keys ? $"{victory.Keys - held} more to take, then hold {victory.Keys} for {victory.Turns} turns."
            : $"Held for {turns} of {victory.Turns} turns: {Math.Max(0, victory.Turns - turns)} to go.";
        Say(into, $"You hold {held} of the {victory.Keys} needed. {missing}", 16, name: "FigureBalance");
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
                () => GoTo(at), "Show it"));
        }
        into.AddChild(list);
        PastLine(into, new[] { (Me, V.PastKeys(Me)), (V.Enemy, V.PastKeys(V.Enemy)) }, Math.Max(victory.Keys, keys.Count));
    }

    // ---- A good ----

    void GoodDrop(VBoxContainer into, int good)
    {
        var total = V.Total();
        float left = V.TotalFree()[good];
        DropHead(GoodIcon(good), GoodColor(good), GoodName(good), $"{total[good]:N0} in stock" + (total[good] - left >= 0.5f ? $", {left:N0} left" : ""), GoodWidth);
        OrderedRows(into, V.GoodsOrdered().Where(o => o.Order is not Send && o.Goods[good] >= 0.5f).Select(o => (o.Order, -o.Goods[good]))
            .Concat(V.WaitingFor<BuyGoods>().Where(o => o.Good == good).Select(o => ((CampaignOrder)o, o.Amount))).ToList());
        var (makes, takes) = V.Industry();
        var comes = new List<(string, float)>();
        var goes = new List<(string, float)>();
        void Add(List<(string, float)> to, string label, float amount) { if (amount >= 0.5f) to.Add((label, to == goes ? -amount : amount)); }
        Add(comes, "Made by your facilities", makes[good]);
        Add(comes, "Bought by agreement", V.Agreements.Where(a => a.Buyer == Me && a.Good == good).Sum(a => a.Amount));
        Add(comes, "Bought on the market this turn", V.WaitingFor<BuyGoods>().Where(o => o.Good == good).Sum(o => o.Amount));
        Add(goes, "Used by your facilities", takes[good]);
        Add(goes, "Used by forces", V.Forces.Sum(f => V.Upkeep(f.Units, f.Region)[good]));
        Add(goes, "Sold by agreement", V.Agreements.Where(a => a.Seller == Me && a.Good == good).Sum(a => a.Amount));
        Add(goes, "Sold on the market this turn", V.WaitingFor<SellGoods>().Where(o => o.Good == good).Sum(o => o.Amount));
        if (comes.Count + goes.Count == 0) into.AddChild(Ui.Text("Nothing makes or uses it.", 15, Ui.Dim));
        else Bars(into, "A turn", new[] { ("Made and bought", Ui.Health, comes), ("Used and sold", Ui.Alarm, goes) }, "N0", 190, 150);
        float balance = comes.Sum(c => c.Item2) + goes.Sum(g => g.Item2);
        var line = Ui.Text($"Balance a turn: {Signed(balance, "N0")}", 16, balance < 0 ? Ui.Alarm : null);
        line.Name = "FigureBalance";
        into.AddChild(line);

        var places = V.Places.Where(p => V.StockOf(p)[good] >= 0.5f).OrderByDescending(p => V.StockOf(p)[good]).ToList();
        into.AddChild(Ui.Text(places.Count == 0 ? "None anywhere." : "Where it is", 14, Ui.Dim));
        var list = Ui.Spaced(new VBoxContainer(), 0);
        into.AddChild(list);
        foreach (int place in places)
        {
            int at = place;
            float here = V.StockOf(place)[good], free = V.StockFree(place)[good];
            list.AddChild(Row($"Store{list.GetChildCount()}", place == CampaignSim.Home ? "bld_headquarters" : "bld_depot", Colors.White,
                $"{NameOf(place)}    {here:N0}{(here - free >= 0.5f ? $", {free:N0} after your orders" : "")}", () => GoTo(at), "Show it"));
        }

        var shortages = V.Shortages().Where(s => s.Good == good).ToList();
        if (shortages.Count == 0) return;
        into.AddChild(Ui.Text("Why it is short", 14, Ui.Dim));
        foreach (var s in shortages)
        {
            int at = s.Place;
            var row = Row($"Why{into.GetChildCount()}", "alert", Ui.Alarm, $"{NameOf(s.Place)}: {Percent(s.Got)} met", () => GoTo(at), "Show it");
            into.AddChild(row);
            Say(into, WhyShort(s), 14, width: GoodWidth);
        }
    }

    static string Percent(float share) => $"{share:P0}".Replace(" %", "%");

    string WhyShort(Shortage s) => s.Why switch
    {
        ShortWhy.Kept => "Kept back: what is left is reserved. Lower \"keep here\" in Send",
        ShortWhy.NoFacility => "No facility of yours makes it: build one, or buy it",
        ShortWhy.NoInput => $"No input: what makes it lacked {GoodName(s.Input).ToLowerInvariant()}",
        ShortWhy.NoWay => "No capacity on the way: you have it elsewhere. Send it, or raise road, rail or port",
        _ => "Too little is made: raise the facilities, or buy more",
    };

    // ---- Drawing ----

    /// <summary>Groups of labelled bars, all to one scale, each with its figure and sign.</summary>
    void Bars(VBoxContainer into, string when, IReadOnlyList<(string Name, Color Color, List<(string Label, float Amount)> Rows)> groups, string format,
        float label = 220, float bar = 250)
    {
        var shown = groups.Where(g => g.Rows.Count > 0).ToList();
        if (shown.Count == 0) return;
        float most = shown.Max(g => g.Rows.Max(r => MathF.Abs(r.Amount)));
        var list = Ui.Spaced(new VBoxContainer(), 2);
        into.AddChild(list);
        int count = 0;
        foreach (var group in shown)
        {
            float total = group.Rows.Sum(r => r.Amount);
            list.AddChild(Ui.Text($"{group.Name}  ·  {when.ToLowerInvariant()}: {Signed(total, format)}", 14, Ui.Dim));
            foreach (var (name, amount) in group.Rows.OrderByDescending(r => MathF.Abs(r.Amount)))
            {
                var row = Ui.Spaced(new HBoxContainer(), 10);
                row.Name = $"Bar{count++}";
                list.AddChild(row);
                Cell(row, name, label).TooltipText = name;
                var track = new Control { CustomMinimumSize = new Vector2(bar, 10), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
                track.AddChild(new ColorRect { Color = group.Color, Size = new Vector2(Math.Max(2, bar * MathF.Abs(amount) / most), 10), MouseFilter = Control.MouseFilterEnum.Ignore });
                row.AddChild(track);
                Cell(row, Signed(amount, format), 80, group.Color, 15, true);
            }
        }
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
        var chart = new Control { Name = "FigureLine", CustomMinimumSize = new Vector2(FigureWidth, 100), MouseFilter = Control.MouseFilterEnum.Ignore };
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
