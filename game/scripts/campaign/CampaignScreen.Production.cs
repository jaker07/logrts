using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// The production window: every vehicle a place can make, with its share, cost, what is finished next and what holds it up.
public partial class CampaignScreen
{
    Sheet _production = null!;
    int _productionPlace = CampaignSim.Home;

    /// <summary>Opens production of a place.</summary>
    public void ShowProduction(int place)
    {
        _productionPlace = place;
        _production.Show();
    }

    void SetShare(int place, int unit, float share)
    {
        Withdraw<SetLine>(o => o.Region == place && o.Unit == unit);
        Give(new SetLine { Region = place, Unit = unit, Share = share });
    }

    /// <summary>What a hold says in the production list and the bar.</summary>
    string HoldText(ProductionHold hold) => hold.Kind switch
    {
        HoldKind.Goods => $"short of {GoodName(hold.Good).ToLowerInvariant()} ({hold.Got:P0} met)".Replace(" %", "%"),
        HoldKind.Power => $"short of power fuel ({hold.Got:P0} met)".Replace(" %", "%"),
        HoldKind.Crews => "not enough manpower for crews",
        HoldKind.UnpaidCrews => "crews unpaid: all plants stand still",
        _ => "the plant is switched off",
    };

    /// <summary>The bar's short account: what the plants finish when the turn ends.</summary>
    void ProductionSummary(Container into)
    {
        var rows = V.Production(Place);
        if (rows.Count == 0) return;
        var group = Group(into, "Next turn", "Vehicles the plants finish when the turn ends. Open Production to change it.");
        group.Name = "ProductionSummary";
        var grid = Ui.Spaced(new GridContainer { Columns = 3 }, 6);
        group.AddChild(grid);
        foreach (var row in rows.Where(r => r.Made > 0))
        {
            var box = Ui.Spaced(new HBoxContainer(), 2);
            box.MouseFilter = Control.MouseFilterEnum.Stop;
            box.TooltipText = $"{row.Made} × {Data.Game.Units[row.Unit].Name}";
            box.AddChild(Ui.Picture(UnitIcon(row.Unit), 18));
            box.AddChild(Ui.Text($"{row.Made}", 14));
            grid.AddChild(box);
        }
        if (grid.GetChildCount() == 0) group.AddChild(Ui.Text(rows.Any(r => r.Share > 0) ? "None finished" : "Nothing ordered", 14, Ui.Faint));
        var held = rows.Where(r => r.Holds.Count > 0).ToList();
        if (held.Count == 0) return;
        var warning = Line("alert", $"{held.Count} held up", Ui.Warn, 0, 14);
        warning.MouseFilter = Control.MouseFilterEnum.Stop;
        warning.TooltipText = string.Join("\n", held.Select(r => $"{Data.Game.Units[r.Unit].Name}: {string.Join(", ", r.Holds.Select(HoldText))}"));
        group.AddChild(warning);
    }

    void ProductionContent(VBoxContainer into)
    {
        int place = _productionPlace;
        Title(into, "bld_factory", $"Production in {NameOf(place)}", _production);
        Intro(into, "The vehicle plants share their time by the figures below. Each vehicle takes goods from this place's stock and crews from your manpower; "
            + "goods kept back in Send aren't used. A new share counts when the turn ends. Finished vehicles go into the reserves at home: "
            + "send them to a region from Send, or put them in a force from Military.", 1150);
        var rows = V.Production(place);
        if (!Mine(place) || rows.Count == 0) { into.AddChild(Ui.Text("No vehicle plant here", 15, Ui.Dim)); return; }

        var table = Ui.Spaced(new VBoxContainer(), 4);
        var heading = Ui.Spaced(new HBoxContainer(), 10);
        into.AddChild(heading);
        Cell(heading, "", 230);
        Cell(heading, "share of plant", 120, Ui.Dim, 13).HorizontalAlignment = HorizontalAlignment.Center;
        Cell(heading, "one costs", 280, Ui.Dim, 13);
        Cell(heading, "next turn", 90, Ui.Dim, 13);
        Cell(heading, "in reserve", 80, Ui.Dim, 13, true);
        Cell(heading, "held up by", 300, Ui.Dim, 13);

        foreach (var plant in rows.GroupBy(r => r.Plant))
        {
            var def = Data.Game.Buildings[plant.Key];
            table.AddChild(Ui.Text($"{def.Name}, level {V.FacilitiesOf(place)[plant.Key]}", 14, Ui.Dim));
            foreach (var r in plant) table.AddChild(ProductionLineRow(place, r));
        }
        into.AddChild(Scroll(table, Math.Min(500, rows.Count * 34 + rows.GroupBy(r => r.Plant).Count() * 22)));

        var foot = Ui.Spaced(new HBoxContainer(), 14);
        into.AddChild(foot);
        var places = V.Regions.ToList();
        foot.AddChild(Act("ProductionSend", "Send reserves to a region", "arrow", () =>
        {
            _to = place == CampaignSim.Home ? places[0] : place;
            GoTo(CampaignSim.Home);
            _send.Show();
        }, "Opens Send with the vehicles in reserve", places.Count == 0 ? "You hold no region" : V.Reserves == 0 ? "Nothing is in reserve" : null));
        foot.AddChild(Ui.Text($"Manpower {Left(V.ManpowerFree, V.Own.Manpower - V.ManpowerFree)}", 14, Ui.Dim));
    }

    Control ProductionLineRow(int place, ProductionRow r)
    {
        int unit = r.Unit;
        var def = Data.Game.Units[unit];
        float share = V.ShareOf(place, unit);
        bool changed = V.WaitingFor<SetLine>().Any(o => o.Region == place && o.Unit == unit);
        var row = Ui.Spaced(new HBoxContainer(), 10);

        var name = Ui.Button(def.Name, () => SetShare(place, unit, share > 0 ? 0 : 1), $"Press to {(share > 0 ? "stop making it" : "start making it")}.", toggle: true);
        name.Name = $"Line_{def.Id}";
        name.ButtonPressed = share > 0;
        name.Icon = Ui.Icon(UnitIcon(unit), 20);
        name.Alignment = HorizontalAlignment.Left;
        name.ClipText = true;
        name.CustomMinimumSize = new Vector2(230, 0);
        name.AddThemeFontSizeOverride("font_size", 15);
        row.AddChild(name);

        var steps = Ui.Spaced(new HBoxContainer(), 2);
        steps.CustomMinimumSize = new Vector2(120, 0);
        steps.Alignment = BoxContainer.AlignmentMode.Center;
        steps.AddChild(Ui.Glyph($"LineDown_{def.Id}", "minus", 16, () => SetShare(place, unit, Math.Max(0, share - 1)), "A smaller share"));
        var part = Cell(steps, share > 0 ? $"{r.Share:P0}".Replace(" %", "%") : "off", 50, changed ? Ui.Accent : share > 0 ? null : Ui.Faint, 15);
        part.MouseFilter = Control.MouseFilterEnum.Stop;
        part.TooltipText = changed ? "Changed this turn: counts when the turn ends" : "";
        part.HorizontalAlignment = HorizontalAlignment.Center;
        steps.AddChild(Ui.Glyph($"LineUp_{def.Id}", "plus", 16, () => SetShare(place, unit, share + 1), "A larger share"));
        row.AddChild(steps);

        var cost = Ui.Spaced(new HBoxContainer(), 4);
        cost.CustomMinimumSize = new Vector2(280, 0);
        var stock = V.StockOf(place);
        cost.AddChild(Goods(r.Cost, g => stock[g] < r.Cost[g], 14));
        if (r.Crew > 0)
        {
            var crew = Ui.Spaced(new HBoxContainer(), 2);
            crew.MouseFilter = Control.MouseFilterEnum.Stop;
            crew.TooltipText = $"Crew of {r.Crew}, taken from manpower";
            crew.AddChild(Ui.Picture("manpower", 16));
            crew.AddChild(Ui.Text($"{r.Crew}", 14));
            cost.AddChild(crew);
        }
        row.AddChild(cost);

        var next = Ui.Spaced(new VBoxContainer(), 1);
        next.Name = $"ProductionNext_{def.Id}";
        next.CustomMinimumSize = new Vector2(90, 0);
        next.MouseFilter = Control.MouseFilterEnum.Stop;
        next.TooltipText = $"{r.Made} finished when the turn ends, at these shares and with what is here and on its way.\n"
            + $"Then {r.Toward:P0} of the next one is done.".Replace(" %", "%");
        next.AddChild(Ui.Text(r.Made > 0 ? $"+{r.Made}" : share > 0 ? "not yet" : "–", 15, r.Made > 0 ? Ui.Health : Ui.Faint));
        var meter = new Meter(Ui.Accent, 70, 4);
        meter.Set(r.Toward);
        next.AddChild(meter);
        row.AddChild(next);

        Cell(row, $"{r.Reserve}", 80, null, 15, true);
        var holds = string.Join(", ", r.Holds.Select(HoldText));
        var held = Cell(row, holds, 300, Ui.Warn, 13);
        held.MouseFilter = Control.MouseFilterEnum.Stop;
        held.TooltipText = holds;
        return row;
    }
}
