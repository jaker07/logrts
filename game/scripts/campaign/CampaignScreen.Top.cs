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
        float spent = own.Money - V.MoneyFree;
        var lines = new List<string>
        {
            "Money: pays the crews, and buys goods, agreements and arms",
            spent >= 0.5f ? $"{V.MoneyFree:N0} left to spend: {own.Money:N0} in the treasury, {spent:N0} ordered this turn" : $"{own.Money:N0} to spend",
            $"Income next turn: +{outlook.Income:N0}",
        };
        if (System.MathF.Abs(outlook.Trade) >= 0.5f) lines.Add($"Agreements and orders: {(outlook.Trade > 0 ? "+" : "–")}{System.MathF.Abs(outlook.Trade):N0}");
        lines.Add($"Crew pay: –{outlook.Pay:N0} ({outlook.Vehicles:N0} vehicles at {Data.Rules.Money.CrewPay:0.#})");
        lines.Add($"Left next turn: {outlook.Left:N0}");
        if (own.CrewsUnpaid > 0) lines.Add($"Last turn {own.CrewsUnpaid:P0} of the pay was missing: the vehicle plants stand until all are paid");
        if (outlook.ShortIn > 0) lines.Add($"{(outlook.ShortIn == 1 ? "At the end of this turn" : "In two turns")} the crews can't all be paid: war support falls and the vehicle plants stop");

        Color? color = own.CrewsUnpaid > 0 || outlook.ShortIn == 1 ? Ui.Alarm : outlook.ShortIn == 2 ? Ui.Warn : spent >= 0.5f ? Ui.Accent : null;
        FigureButton(_figures, "CampaignMoney", "money", $"Money  {Left(V.MoneyFree, spent)}", string.Join("\n", lines), color);
    }

    void RefreshTop()
    {
        var own = V.Own;
        Ui.Clear(_figures);
        _figures.AddChild(Ui.Glyph("CampaignMenu", "menu", 18, () => _menu.Show(), "Menu (Esc)"));
        MoneyFigure(own);
        float crews = own.Manpower - V.ManpowerFree;
        FigureButton(_figures, "CampaignManpower", "manpower", $"Manpower  {Left(V.ManpowerFree, crews)}",
            "Manpower: people free to crew vehicles" + (crews > 0 ? $"\n{crews:N0} of {own.Manpower:N0} are to crew the vehicles you are buying" : ""), crews > 0 ? Ui.Accent : null);
        var support = Ui.Spaced(new HBoxContainer(), 6);
        _figures.AddChild(support);
        FigureButton(support, "CampaignSupport", "war_support", $"War support  {own.WarSupport:0}", "War support of 100: at 0 the war is lost. The enemy's is its own affair.");
        var meter = new Meter(Ui.Health, 90, 7);
        meter.Set(own.WarSupport / 100);
        meter.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        support.AddChild(meter);
        FigureButton(_figures, "CampaignFuel", "power", $"Power fuel  {V.PowerFuel():N0}", "Fuel your working facilities burn for power each turn");
        FigureButton(_figures, "CampaignKeys", "map_key", $"Key regions  {V.KeyRegions} / {Sim.Victory.Keys}", $"Key regions your side holds. Hold {Sim.Victory.Keys} for {Sim.Victory.Turns} turns to win.");
        int sent = own.Pool.Sum() - V.Reserves;
        FigureButton(_figures, "CampaignReserves", "reserves", $"Reserves  {Left(V.Reserves, sent)}",
            "Reserves: vehicles at home without a force" + (sent > 0 ? $"\n{sent:N0} more are ordered out this turn" : ""), sent > 0 ? Ui.Accent : null);
        _figures.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(40, 0) });
        var turn = Ui.Text($"Turn {Sim.State.Turn + 1}  ·  {Sim.DateText}", 18);
        turn.Name = "CampaignTurn";
        turn.CustomMinimumSize = new Vector2(240, 0); // so that the report's button stays put as the date changes
        _figures.AddChild(turn);
        _figures.AddChild(Ui.Glyph("CampaignReports", "report", 18, () => _reports.Show(), "Turn report: what happened and what needs a decision"));

        Ui.Clear(_stocks);
        float[] total = V.Total(), free = V.TotalFree();
        var (makes, takes) = V.Industry();
        var short_ = V.Shortages().Select(s => s.Good).ToHashSet();
        for (int g = 0; g < total.Length; g++)
        {
            var def = Data.Game.Goods[g];
            float taken = total[g] - free[g], coming = V.Incoming(g);
            bool ordered = taken >= 0.5f || coming >= 0.5f;
            var button = Ui.Button($"{def.Name}\n{Left(free[g], taken, coming)}", () => Drop($"Stock_{def.Id}"), $"{def.Name}: {total[g]:N0} in all your places.\n"
                + (taken >= 0.5f ? $"{taken:N0} of it is ordered away this turn, {free[g]:N0} is left.\n" : "") + (coming >= 0.5f ? $"{coming:N0} are bought and arrive when the turn ends.\n" : "")
                + $"Made {makes[g]:0} and used {takes[g]:0} a turn by your facilities.", true);
            button.Name = $"Stock_{def.Id}";
            button.ThemeTypeVariation = "Glyph";
            button.Icon = Ui.Icon("good_" + def.Id, 18);
            button.AddThemeFontSizeOverride("font_size", 14);
            button.CustomMinimumSize = new Vector2(80, 0);
            foreach (string state in new[] { "normal", "hover", "pressed" }) button.AddThemeColorOverride($"icon_{state}_color", Ui.GoodColor(def));
            if (short_.Contains(g) || ordered)
                foreach (string state in new[] { "", "_hover", "_pressed" }) button.AddThemeColorOverride($"font{state}_color", short_.Contains(g) ? Ui.Alarm : Ui.Accent);
            _stocks.AddChild(button);
        }
        RefreshWarnings();
        RefreshDue();
    }

    /// <summary>What "This turn" doesn't list: forces that are short. The rest is there (CampaignScreen.Checklist.cs).</summary>
    void RefreshWarnings()
    {
        Ui.Clear(_warnings);
        var warnings = new List<(string Icon, Color Color, string Text, System.Action Pressed)>();
        foreach (var force in V.Forces.Where(f => f.Fuel < 0.7f || f.Ammunition < 0.7f).Take(2))
        {
            int region = force.Region;
            warnings.Add(("unit_main_battle_tank", Ui.Warn, $"Force in {NameOf(region)} is short of {(force.Fuel < 0.7f ? "fuel" : "ammunition")}",
                () => { GoTo(region); SetMode(Mode.Military); }));
        }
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
            _due.AddChild(Row($"Due{_due.GetChildCount()}", GoodIcon(a.Good), GoodColor(a.Good), $"{a.Amount:0}  from {NationName(a.Seller)}  ·  {(V.WaitingFor<CancelAgreement>().Any(o => o.Agreement == a.Id) ? "ending" : $"{a.TurnsLeft} turns")}",
                () => _market.Show(), "Agreements are in the market"));
    }
}
