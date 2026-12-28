using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// Where goods come from and who gets them: the Supplies window, what a place's supply is, and when a work will be finished
// (CROSSINGS_AND_RAIL.md, R4).
public partial class CampaignScreen
{
    Sheet _goods = null!;
    IReadOnlyList<GoodAccount> _account = null!;
    NationView? _accountOf;

    /// <summary>The turn to come, good by good: asked once for each view, as it plays a copy of the turn.</summary>
    IReadOnlyList<GoodAccount> Accounts()
    {
        if (_accountOf != V) (_account, _accountOf) = (V.Account(), V);
        return _account;
    }

    static string UseName(SupplyUse use) => use switch
    {
        SupplyUse.Operation => "Next operation",
        SupplyUse.Forces => "Forces",
        SupplyUse.Repairs => "Repairs",
        SupplyUse.Factories => "Factories",
        SupplyUse.Construction => "Construction",
        _ => "Vehicle plants",
    };

    // ---- The window ----

    void SuppliesContent(VBoxContainer into)
    {
        Title(into, "bld_depot", "Supplies", _goods);
        Intro(into, "Goods go by themselves to where they are wanted. When there isn't enough of one, its uses are served from the top; "
            + "the arrows change that for a good. These are the figures of the turn to come, with your orders.", 1100);
        var account = Accounts();
        var shorts = account.Where(a => a.Short).ToList();
        if (shorts.Count == 0)
        {
            var none = Ui.Text("Nothing is short.", 16, Ui.Health);
            none.Name = "SuppliesNothingShort";
            into.AddChild(none);
        }
        else
        {
            var blocks = Ui.Spaced(new GridContainer { Columns = 2 }, 14);
            foreach (var good in shorts) blocks.AddChild(ShortBlock(good));
            into.AddChild(Scroll(blocks, Math.Min(440, (shorts.Count + 1) / 2 * 224)));
        }

        var rest = account.Where(a => !a.Short).ToList();
        if (rest.Count > 0)
        {
            into.AddChild(Ui.Text(shorts.Count > 0 ? "Enough of the others" : "Every turn", 14, Ui.Dim));
            var grid = Ui.Spaced(new GridContainer { Columns = 2 }, 6);
            into.AddChild(grid);
            foreach (var good in rest) grid.AddChild(QuietLine(good));
        }
        ShortPlaces(into);
    }

    /// <summary>A short good: what is made and needed, and who gets how much, in the order they are served.</summary>
    Control ShortBlock(GoodAccount a)
    {
        int good = a.Good;
        string id = Data.Game.Goods[good].Id;
        float need = a.Uses.Sum(u => u.Asks);
        var block = Ui.Spaced(new VBoxContainer(), 2);
        block.Name = $"Short_{id}";
        block.CustomMinimumSize = new Vector2(540, 0);

        var head = Ui.Spaced(new HBoxContainer(), 8);
        block.AddChild(head);
        head.AddChild(Widgets.GoodPicture(Data.Game.Goods[good], 18));
        var title = Ui.Text($"{GoodName(good)}: you make {a.Made:N0}" + (a.Bought >= 0.5f ? $", buy {a.Bought:N0}" : "") + $" and need {need:N0} a turn", 16, Ui.Alarm);
        title.Name = $"ShortTitle_{id}";
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(title);

        var under = Ui.Spaced(new HBoxContainer(), 8);
        block.AddChild(under);
        bool waiting = V.WaitingFor<SetUseOrder>().Any(o => o.Good == good);
        var stock = Ui.Text($"{a.Stock:N0} in stock" + (waiting ? "  ·  new order at the end of the turn" : ""), 14, waiting ? Ui.Accent : Ui.Dim);
        stock.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        under.AddChild(stock);
        if (!V.UseOrderOf(good).SequenceEqual(CampaignSim.DefaultUseOrder)) under.AddChild(UsualOrder(good));

        for (int i = 0; i < a.Uses.Count; i++)
        {
            var share = a.Uses[i];
            int at = i;
            var row = Ui.Spaced(new HBoxContainer(), 8);
            row.Name = $"Use_{id}_{share.Use}";
            block.AddChild(row);
            Cell(row, $"{i + 1}", 16, Ui.Dim, 14);
            bool asks = share.Asks >= 0.5f, less = share.Gets < share.Asks - 0.5f;
            Cell(row, UseName(share.Use), 140, asks ? null : Ui.Faint, 14);
            Cell(row, asks ? $"asks {share.Asks:N0}" : "—", 100, asks ? Ui.Dim : Ui.Faint, 14, true);
            var gets = Cell(row, asks ? $"gets {share.Gets:N0}" : "", 100, share.Lacks ? Ui.Alarm : less ? Ui.Warn : null, 14, true);
            if (less && !share.Lacks)
            {
                gets.MouseFilter = Control.MouseFilterEnum.Stop;
                gets.TooltipText = "Held back by another good it needs, not by this one";
            }
            row.AddChild(MoveUse($"Up_{id}_{share.Use}", "↑", good, at, -1, i == 0 ? "It is served first already" : null,
                $"Serve {UseName(share.Use).ToLowerInvariant()} before the one above"));
            row.AddChild(MoveUse($"Down_{id}_{share.Use}", "↓", good, at, 1, i == a.Uses.Count - 1 ? "It is served last already" : null,
                $"Serve {UseName(share.Use).ToLowerInvariant()} after the one below"));
        }
        return block;
    }

    Button MoveUse(string name, string arrow, int good, int at, int by, string? refusal, string tooltip)
    {
        var button = Act(name, arrow, "", () =>
        {
            var order = V.UseOrderOf(good).ToArray();
            (order[at], order[at + by]) = (order[at + by], order[at]);
            SetOrder(good, order);
        }, tooltip, refusal);
        button.CustomMinimumSize = new Vector2(30, 0);
        return button;
    }

    Button UsualOrder(int good) => Act($"Usual_{Data.Game.Goods[good].Id}", "Usual order", "", () => SetOrder(good, CampaignSim.DefaultUseOrder.ToArray()),
        "Back to " + string.Join(", ", CampaignSim.DefaultUseOrder.Select(u => UseName(u).ToLowerInvariant())));

    /// <summary>Orders who comes first for a good. An order that only takes back the waiting one leaves none waiting.</summary>
    void SetOrder(int good, SupplyUse[] order)
    {
        Withdraw<SetUseOrder>(o => o.Good == good);
        V = Sim.View(Me);
        if (order.SequenceEqual(V.UseOrderOf(good))) return;
        Give(new SetUseOrder { Good = good, Order = order.SequenceEqual(CampaignSim.DefaultUseOrder) ? null : order });
    }

    Control QuietLine(GoodAccount a)
    {
        int good = a.Good;
        var row = Ui.Spaced(new HBoxContainer(), 8);
        row.Name = $"Quiet_{Data.Game.Goods[good].Id}";
        row.CustomMinimumSize = new Vector2(540, 0);
        row.AddChild(Widgets.GoodPicture(Data.Game.Goods[good], 15));
        Cell(row, GoodName(good), 110, null, 14);
        float need = a.Uses.Sum(u => u.Asks);
        Cell(row, $"make {a.Made:N0}" + (a.Bought >= 0.5f ? $", buy {a.Bought:N0}" : "") + $", need {need:N0}, {a.Stock:N0} in stock", 280, Ui.Dim, 14);
        if (!V.UseOrderOf(good).SequenceEqual(CampaignSim.DefaultUseOrder)) row.AddChild(UsualOrder(good));
        return row;
    }

    /// <summary>Places off the rail grid that went short last turn: the account above is of all places added up.</summary>
    void ShortPlaces(VBoxContainer into)
    {
        var shorts = V.Shortages().Where(s => s.Place != CampaignSim.Home && !V.OnGrid(s.Place)).OrderBy(s => s.Place).ThenBy(s => s.Good).ToList();
        if (shorts.Count == 0) return;
        into.AddChild(Ui.Text("Short last turn off the rail grid", 14, Ui.Dim));
        var list = Ui.Spaced(new VBoxContainer(), 0);
        foreach (var s in shorts)
        {
            int place = s.Place;
            var row = Row($"ShortAt{list.GetChildCount()}", GoodIcon(s.Good), GoodColor(s.Good),
                $"{NameOf(place)}: {GoodName(s.Good).ToLowerInvariant()} {Percent(s.Got)} met  ·  {SupplyStatus(place)}", () => GoTo(place), $"{WhyShort(s)}\nPress to see it.");
            list.AddChild(row);
        }
        into.AddChild(Scroll(list, Math.Min(4, shorts.Count) * 30));
    }

    // ---- How a place is supplied ----

    /// <summary>How a place gets its goods, in a line. The links of the grid carry anything, and no figure is given for them.</summary>
    string SupplyStatus(int place)
    {
        if (place == CampaignSim.Home) return "The stock of home and the rail grid";
        if (V.StandingOf(place) is not { } s) return "";
        return s.Way switch
        {
            SupplyWay.Grid => "On the rail grid",
            SupplyWay.Road => $"{(s.BySea ? "By sea" : "By road")}: up to {s.Room:N0} a turn, one turn on the way",
            _ => "Cut off: " + (s.Cut == Severed.Land ? "no land open to you leads there" : "a road, port or rail on the way is missing or wrecked"),
        };
    }

    string SupplyDetail(int place) => V.StandingOf(place) is not { } s ? "" : s.Way == SupplyWay.Grid
        ? "It shares one stock with home: goods are there at once, without limit."
        : "Not on the rail grid: " + s.Off switch
        {
            OffGrid.NoRail => "it has no rail.",
            OffGrid.Bridges => "its bridges are down.",
            _ => "its rail doesn't lead home.",
        } + " It has a stock of its own.";

    /// <summary>Where a work's goods come from.</summary>
    string GoodsFrom(int place) => place == CampaignSim.Home || V.OnGrid(place)
        ? "Goods come from the stock of home and the rail grid, as they are needed."
        : V.StandingOf(place) is { Way: SupplyWay.Road } road
            ? $"Goods come {(road.BySea ? "by sea" : "by road")} from the stock, up to {road.Room:N0} a turn, one turn on the way."
            : $"{SupplyStatus(place)}. Only what is there can be used.";

    // ---- Works ----

    static string Ready(WorkOutlook? o) => o == null ? "" : o.Turns > 0 ? $"ready in {Turns(o.Turns)}" : $"not ready in {NationView.Horizon} turns";

    /// <summary>What a work waits for and who has it instead, or "" when nothing holds it up.</summary>
    string HeldUp(WorkOutlook? o, int place)
    {
        if (o == null) return "";
        if (o.Waits >= 0) return $"Waits for {Lower(o.Waits)}: {WhoHasIt(o.Waits, place)}";
        return o.Later >= 0 ? $"Goes on now, and later waits for {Lower(o.Later)}" : "";
    }

    string WhoHasIt(int good, int place)
    {
        if (place != CampaignSim.Home && !V.OnGrid(place))
            return V.StandingOf(place) is { Way: SupplyWay.CutOff } ? "nothing gets through"
                : V.Total()[good] >= 0.5f ? "it isn't there yet, and comes a turn after it is sent" : "there is none in stock";
        var uses = Accounts()[good].Uses;
        var first = uses.TakeWhile(u => u.Use != SupplyUse.Construction).Where(u => u.Gets >= 0.5f)
            .Select(u => $"{UseName(u.Use).ToLowerInvariant()} ({u.Gets:N0})").ToList();
        if (uses.First(u => u.Use == SupplyUse.Construction).Gets >= 0.5f) return "other works get what is left first";
        if (first.Count > 0) return $"served before it: {string.Join(", ", first)}";
        return $"there isn't enough: {Accounts()[good].Made:N0} made a turn";
    }

    /// <summary>The works ordered and under way here: when each is finished, what holds it up, and its place among the others.</summary>
    void UnderWay(VBoxContainer into)
    {
        var outlooks = V.WorkOutlooks(Place);
        var queued = Ui.Spaced(new VBoxContainer(), 4);
        var real = V.Projects.Where(p => p.Place == Place).ToList();
        var ordered = outlooks.Where(o => real.All(p => p.Id != o.Id)).OrderBy(o => o.Level).ToList();
        int lines = 0;
        foreach (var order in V.WaitingFor<Build>().Where(o => o.Region == Place).ToList())
        {
            var outlook = ordered.FirstOrDefault(o => o.Kind == order.Kind && (order.Kind != ProjectKind.Facility || o.Building == order.Building));
            if (outlook != null) ordered.Remove(outlook);
            string name = $"Queued{queued.GetChildCount()}";
            var box = Ui.Spaced(new VBoxContainer(), 0);
            box.AddChild(Row(name, "close", Ui.Accent, $"{WorkName(order.Kind, order.Building)}: starts at the end of the turn, {Ready(outlook)}",
                () => { Sim.Withdraw(Me, order); Changed(); }, "Take this order back"));
            lines += 1 + Note(box, outlook, Place);
            queued.AddChild(box);
        }
        foreach (var project in real)
        {
            int id = project.Id;
            string work = $"{WorkName(project.Kind, project.Building)}";
            if (V.GivenUp(id))
            {
                queued.AddChild(Row($"GivenUp{queued.GetChildCount()}", "close", Ui.Accent, $"{work}: given up at the end of the turn",
                    () => Withdraw<CancelProject>(o => o.Project == id), "Go on with it"));
                lines++;
                continue;
            }
            var outlook = outlooks.FirstOrDefault(o => o.Id == id);
            int n = queued.GetChildCount();
            var box = Ui.Spaced(new VBoxContainer(), 0);
            var row = Ui.Spaced(new HBoxContainer(), 8);
            box.AddChild(row);
            var cancel = Row($"Project{n}", "close", Colors.White, $"{work}: {Ready(outlook)}",
                () => Give(new CancelProject { Project = id }), "Give it up; what has gone into it is lost");
            cancel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(cancel);
            var priority = V.ProjectPriority(id);
            bool changed = V.WaitingFor<SetProjectPriority>().Any(o => o.Project == id);
            foreach (var (mark, text, tooltip) in new[]
            {
                (Priority.High, "First", "Served before the other works that want the same goods"),
                (Priority.Low, "Last", "Served after the other works that want the same goods"),
            })
            {
                bool on = priority == mark;
                var button = Act($"Work{text}{n}", text, "", () => MarkWork(id, on ? Priority.Normal : mark),
                    tooltip + (on ? ". Press to make it usual again" : ""));
                button.ToggleMode = true;
                button.SetPressedNoSignal(on);
                if (on && changed) button.AddThemeColorOverride("font_pressed_color", Ui.Accent);
                row.AddChild(button);
            }
            lines += 1 + Note(box, outlook, Place);
            queued.AddChild(box);
        }
        if (queued.GetChildCount() == 0) return;
        into.AddChild(Ui.Text("Under way (press a work to cancel it)", 14, Ui.Dim));
        into.AddChild(Scroll(queued, Math.Min(6, lines) * 30 + 4));
    }

    /// <summary>A line under a work that is held up; 1 if there is one.</summary>
    int Note(VBoxContainer box, WorkOutlook? outlook, int place)
    {
        string held = HeldUp(outlook, place);
        if (held == "") return 0;
        var label = Ui.Text(held, 14, outlook!.Waits >= 0 ? Ui.Warn : Ui.Dim);
        label.Name = "WorkHeld";
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(700, 0);
        box.AddChild(label);
        return 1;
    }

    void MarkWork(int project, Priority priority)
    {
        Withdraw<SetProjectPriority>(o => o.Project == project);
        V = Sim.View(Me);
        if (priority != V.ProjectPriority(project)) Give(new SetProjectPriority { Project = project, Priority = priority });
    }
}
