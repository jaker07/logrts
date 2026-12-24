using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// The national figures, the turn and End turn at the top, the warnings under them and the agreements at the right.
public partial class CampaignScreen
{
    HBoxContainer _figures = null!, _stocks = null!;
    VBoxContainer _warnings = null!, _due = null!;
    PanelContainer _duePanel = null!;

    void BuildTop()
    {
        var panel = new PanelContainer { Name = "CampaignTop" };
        Widgets.Pin(panel, _root, 0.5f, 0, 0, 0);
        var column = Ui.Spaced(new VBoxContainer(), 6);
        panel.AddChild(column);
        _figures = Ui.Spaced(new HBoxContainer(), 18);
        column.AddChild(_figures);
        _stocks = Ui.Spaced(new HBoxContainer(), 14);
        _stocks.Alignment = BoxContainer.AlignmentMode.Center;
        column.AddChild(_stocks);

        var left = Ui.Spaced(new VBoxContainer(), 10);
        left.MouseFilter = Control.MouseFilterEnum.Ignore;
        Widgets.Pin(left, _root, 0, 0, 12, Top + 10);
        _warnings = Ui.Spaced(new VBoxContainer(), 2);
        _warnings.MouseFilter = Control.MouseFilterEnum.Ignore;
        left.AddChild(_warnings);
        BuildTurn();

        _duePanel = new PanelContainer { Name = "CampaignDue" };
        Widgets.Pin(_duePanel, _root, 1, 0, 0, Top + 10);
        _due = Ui.Spaced(new VBoxContainer(), 2);
        _duePanel.AddChild(_due);
    }

    /// <summary>An icon and a figure, with a tooltip.</summary>
    static HBoxContainer Figure(Container into, string icon, string text, string tooltip, Color? color = null)
    {
        var box = Ui.Spaced(new HBoxContainer(), 6);
        box.MouseFilter = Control.MouseFilterEnum.Stop;
        box.TooltipText = tooltip;
        box.AddChild(Ui.Picture(icon, 18, color));
        box.AddChild(Ui.Text(text, 17));
        into.AddChild(box);
        return box;
    }

    /// <summary>The treasury, with what the next turn brings and takes in its tooltip, and a warning when pay runs short.</summary>
    void MoneyFigure(NationState own)
    {
        var outlook = V.MoneyOutlook();
        var lines = new List<string>
        {
            "Money: pays the crews, and buys goods, agreements and arms",
            $"Income next turn: +{outlook.Income:N0}",
        };
        if (System.MathF.Abs(outlook.Trade) >= 0.5f) lines.Add($"Agreements and orders: {(outlook.Trade > 0 ? "+" : "–")}{System.MathF.Abs(outlook.Trade):N0}");
        lines.Add($"Crew pay: –{outlook.Pay:N0} ({outlook.Vehicles:N0} vehicles at {Data.Rules.Money.CrewPay:0.#})");
        lines.Add($"Left next turn: {outlook.Left:N0}");
        if (own.CrewsUnpaid > 0) lines.Add($"Last turn {own.CrewsUnpaid:P0} of the pay was missing: the vehicle plants stand until all are paid");
        if (outlook.ShortIn > 0) lines.Add($"{(outlook.ShortIn == 1 ? "At the end of this turn" : "In two turns")} the crews can't all be paid: war support falls and the vehicle plants stop");

        Color? color = own.CrewsUnpaid > 0 || outlook.ShortIn == 1 ? Ui.Alarm : outlook.ShortIn == 2 ? Ui.Warn : null;
        FigureButton(_figures, "CampaignMoney", Figures.Money, $"{own.Money:N0}", string.Join("\n", lines), color);
    }

    void RefreshTop()
    {
        var own = V.Own;
        Ui.Clear(_figures);
        _figures.AddChild(Ui.Glyph("CampaignMenu", "menu", 18, () => _menu.Show(), "Menu (Esc)"));
        MoneyFigure(own);
        FigureButton(_figures, "CampaignManpower", Figures.Manpower, $"{own.Manpower:N0}", "Manpower: people free to crew vehicles");
        var support = Ui.Spaced(new HBoxContainer(), 6);
        _figures.AddChild(support);
        FigureButton(support, "CampaignSupport", Figures.WarSupport, $"{own.WarSupport:0}", "War support of 100: at 0 the war is lost. The enemy's is its own affair.");
        var meter = new Meter(Ui.Health, 90, 7);
        meter.Set(own.WarSupport / 100);
        meter.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        support.AddChild(meter);
        FigureButton(_figures, "CampaignFuel", Figures.Fuel, $"{V.PowerFuel():0}", "Fuel your working facilities burn for power each turn");
        FigureButton(_figures, "CampaignKeys", Figures.Keys, $"{V.KeyRegions} / {Sim.Victory.Keys}", $"Key regions your side holds. Hold {Sim.Victory.Keys} for {Sim.Victory.Turns} turns to win.");
        _figures.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(40, 0) });
        var turn = Ui.Text($"Turn {Sim.State.Turn + 1}  ·  {Sim.DateText}", 18);
        turn.Name = "CampaignTurn";
        turn.CustomMinimumSize = new Vector2(240, 0); // so that the report's button stays put as the date changes
        _figures.AddChild(turn);
        _figures.AddChild(Ui.Glyph("CampaignReports", "report", 18, () => _reports.Show(), "Turn report: what happened and what needs a decision"));

        Ui.Clear(_stocks);
        var total = V.Total();
        var (makes, takes) = V.Industry();
        var short_ = V.Shortages().Select(s => s.Good).ToHashSet();
        for (int g = 0; g < total.Length; g++)
        {
            int good = g;
            var def = Data.Game.Goods[g];
            var button = Ui.Button($"{total[g]:N0}", () => { }, $"{def.Name}: {total[g]:N0} in all your places.\n"
                + $"Made {makes[g]:0} and used {takes[g]:0} a turn by your facilities.\nPress for where it is.");
            button.Name = $"Stock_{def.Id}";
            button.ThemeTypeVariation = "Glyph";
            button.Icon = Ui.Icon("good_" + def.Id, 18);
            button.CustomMinimumSize = new Vector2(80, 0);
            foreach (string state in new[] { "normal", "hover", "pressed" }) button.AddThemeColorOverride($"icon_{state}_color", Ui.GoodColor(def));
            if (short_.Contains(g)) button.AddThemeColorOverride("font_color", Ui.Alarm);
            button.Pressed += () => ListStores(good, button);
            _stocks.AddChild(button);
        }
        RefreshWarnings();
        RefreshDue();
    }

    /// <summary>The places that hold a good, most first; pressing one goes there.</summary>
    void ListStores(int good, Control under)
    {
        var places = V.Places.Where(p => V.StockOf(p)[good] >= 0.5f).OrderByDescending(p => V.StockOf(p)[good]).ToList();
        _list.Icon.Texture = Ui.Icon(GoodIcon(good), 20);
        _list.Icon.Modulate = GoodColor(good);
        _list.Title.Text = places.Count == 0 ? $"{GoodName(good)}: none anywhere" : GoodName(good);
        _list.Head.Text = "in stock";
        Ui.Clear(_list.Rows);
        foreach (int place in places)
        {
            int at = place;
            _list.Rows.AddChild(Row($"Store{_list.Rows.GetChildCount()}", place == CampaignSim.Home ? "bld_headquarters" : "bld_depot", Colors.White,
                $"{NameOf(place)}    {V.StockOf(place)[good]:N0}", () => GoTo(at), "Show it"));
        }
        _list.SetCount(places.Count);
        _list.Show();
        _list.PlaceUnder(under);
    }

    void RefreshWarnings()
    {
        Ui.Clear(_warnings);
        var warnings = new List<(string Icon, Color Color, string Text, System.Action Pressed)>();
        foreach (var pending in V.Unanswered)
            warnings.Add(("alert", Ui.Accent, $"A decision waits: {Data.Events[pending.Event].Title}", () => _reports.Show()));
        var outlook = V.MoneyOutlook();
        if (V.Own.CrewsUnpaid > 0) warnings.Add(("money", Ui.Alarm, "Crews unpaid: the vehicle plants stand still", () => _market.Show()));
        else if (outlook.ShortIn > 0)
            warnings.Add(("money", outlook.ShortIn == 1 ? Ui.Alarm : Ui.Warn, $"The money won't cover crew pay {(outlook.ShortIn == 1 ? "this turn" : "in two turns")}", () => _market.Show()));
        if (V.ResearchIdle) warnings.Add(("mode_research", Ui.Warn, "Nothing is being researched", () => _tree.Show()));
        foreach (var group in V.Shortages().GroupBy(s => s.Good).Take(4))
        {
            var where = group.Select(s => NameOf(s.Place)).ToList();
            warnings.Add((GoodIcon(group.Key), Ui.Alarm, $"Short of {GoodName(group.Key).ToLowerInvariant()}: {string.Join(", ", where.Take(2))}{(where.Count > 2 ? $" +{where.Count - 2}" : "")}",
                () => _shortages.Show()));
        }
        foreach (var force in V.Forces.Where(f => f.Fuel < 0.7f || f.Ammunition < 0.7f).Take(2))
        {
            int region = force.Region;
            warnings.Add(("unit_main_battle_tank", Ui.Warn, $"Force in {NameOf(region)} is short of {(force.Fuel < 0.7f ? "fuel" : "ammunition")}",
                () => { GoTo(region); SetMode(Mode.Military); }));
        }
        foreach (var offer in V.Lapsing.Take(2))
            warnings.Add((UnitIcon(offer.Unit), Ui.Warn, $"An offer of {Data.Game.Units[offer.Unit].Name} lapses this turn", () => _market.Show()));
        for (int i = 0; i < warnings.Count; i++)
        {
            var w = warnings[i];
            var row = Row($"Warning{i}", w.Icon, w.Color, w.Text, w.Pressed);
            row.ThemeTypeVariation = "";
            row.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            row.AddThemeStyleboxOverride("normal", Ui.Box(Ui.Back, 10, 4, w.Color, Side.Left));
            row.AddThemeStyleboxOverride("hover", Ui.Box(Ui.Back with { A = 0.9f }, 10, 4, w.Color, Side.Left));
            _warnings.AddChild(row);
        }
    }

    /// <summary>Goods arriving this turn under agreements.</summary>
    void RefreshDue()
    {
        Ui.Clear(_due);
        var agreements = V.Agreements.Where(a => a.Buyer == Me).ToList();
        _duePanel.Visible = agreements.Count > 0;
        foreach (var a in agreements.Take(6))
            _due.AddChild(Row($"Due{_due.GetChildCount()}", GoodIcon(a.Good), GoodColor(a.Good), $"{a.Amount:0}  from {NationName(a.Seller)}  ·  {a.TurnsLeft} turns",
                () => _market.Show(), "Agreements are in the market"));
    }
}
