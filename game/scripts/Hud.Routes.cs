using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

// The panel for a supply line: what one convoy is made of, and how many convoys run.
public partial class Hud
{
    string PlaceName(int buildingId)
    {
        var b = _sim.FindBuilding(buildingId)!;
        if (b.EntryPoint == null) return _sim.Def(b).Name;
        var place = b.EntryPoint.Replace('_', ' ');
        return char.ToUpperInvariant(place[0]) + place[1..];
    }

    string GoodNames(ConvoyRoute r) => string.Join(" and ", r.Goods.Select((g, i) => i == 0 ? _sim.Data.Goods[g].Name : _sim.Data.Goods[g].Name.ToLowerInvariant()));

    string WaitText((int Good, float Have, float Want) w) => $"Waiting for {_sim.Data.Goods[w.Good].Name.ToLowerInvariant()}: {w.Have:0} of {w.Want:0}";

    static string CompanyRunText(ConvoyRoute r) => string.Join(", ", r.Convoys.Select(c => c.Phase switch
    {
        ConvoyPhase.Out => "on the way out",
        ConvoyPhase.Delivering => "supplying",
        ConvoyPhase.Back => "heading back",
        _ => "loading or waiting at base",
    }).GroupBy(s => s).Select(g => r.Convoys.Count == 1 ? g.Key : $"{g.Count()} {g.Key}")) is var text && text.Length > 0
        ? char.ToUpperInvariant(text[0]) + text[1..] : "";

    Action ShowRoute(Container into, ConvoyRoute r)
    {
        var updates = new List<Action>();
        bool company = r.Company > 0;
        var main = Ui.Spaced(new VBoxContainer(), 7);
        main.CustomMinimumSize = new Vector2(236, 0);
        main.Alignment = BoxContainer.AlignmentMode.Center;
        into.AddChild(main);
        var head = Ui.Spaced(new HBoxContainer(), 8);
        main.AddChild(head);
        foreach (int good in company ? new[] { _sim.Data.Good("fuel"), _sim.Data.Good("ammunition") } : r.Goods.ToArray()) head.AddChild(GoodPicture(good, 26));
        head.AddChild(Ui.Text(company ? $"Company {KeyName(r.Company)} supply" : r.Goods.Count > 2 ? "Supply line" : $"{GoodNames(r)} line", 19));
        var ends = Ui.Spaced(new HBoxContainer(), 6);
        main.AddChild(ends);
        var from = Ui.Text("", 15);
        ends.AddChild(from);
        ends.AddChild(Ui.Picture("arrow", 16, Ui.Dim));
        if (r.TwoWay) head.TooltipText = $"Brings back {string.Join(" and ", r.Goods.Where(r.IsBack).Select(g => _sim.Data.Goods[g].Name.ToLowerInvariant()))}";
        ends.AddChild(Ui.Text(company ? $"Company {KeyName(r.Company)}" : PlaceName(r.To), 15));
        // A company's line may move to another base.
        updates.Add(() => from.Text = PlaceName(r.From));
        var status = Ui.Text("", 14, Ui.Dim);
        status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        main.AddChild(status);
        updates.Add(() =>
        {
            status.Text = r.Short ? $"SHORT: {_sim.FullConvoys(r)} of {r.Convoys.Count} convoys operating"
                : company && r.Design.Count == 0 ? "Vehicles refill on their own until a convoy is designed"
                : r.Design.Count > 0 && r.Convoys.Count == 0 ? "No convoys on this line yet"
                : company ? CompanyRunText(r)
                : _sim.WaitingFor(r) is { } w ? WaitText(w)
                : r.Status switch
                {
                    RouteStatus.NoTrucks => "No idle trucks",
                    RouteStatus.NoRoad => "No road",
                    RouteStatus.OriginEmpty => "Nothing to load",
                    RouteStatus.DestinationFull => "Destination full",
                    RouteStatus.AtMaximum => "Destination at its maximum: loads wait outside",
                    _ => $"{r.Delivered:0} delivered",
                };
            if (r.Convoys.Any(c => c.Threatened)) status.Text += ". Under attack!";
            status.Modulate = r.Short || r.Convoys.Any(c => c.Threatened) ? Ui.Alarm : Ui.Dim;
        });
        if (!company)
        {
            var limit = Ui.Spaced(new HBoxContainer(), 4);
            limit.Alignment = BoxContainer.AlignmentMode.Center;
            main.AddChild(limit);
            var label = Ui.Text("Max", 14, Ui.Dim);
            limit.AddChild(label);
            var edit = AmountControls(limit, "Max{0}" + r.Id, $"Deliveries stop while {PlaceName(r.To).ToLowerInvariant()} holds this much {_sim.Data.Goods[r.Good].Name.ToLowerInvariant()}. Loaded vehicles wait outside and deliver as soon as it falls below. 0 means no limit",
                () => r.Max, v => _sim.SetRouteMax(r.Id, v, Owners.Player));
            updates.Add(() => { if (!edit.HasFocus()) edit.Text = $"{r.Max:0}"; });
        }
        // A company's line is run from its company.
        if (!company)
        {
            var actions = Ui.Spaced(new HBoxContainer(), 6);
            main.AddChild(actions);
            var change = Ui.Button("Change destination", () => _input.ChangeDestination(r.Id), "Then click the base it is to deliver to");
            change.Name = "ChangeDestination";
            var remove = Ui.Button("Delete line", () => _input.DeleteLine(r.Id), "Delete this supply line (Delete)");
            remove.Name = "DeleteLine";
            remove.Modulate = Ui.Alarm;
            foreach (var b in new[] { change, remove })
            {
                b.AddThemeFontSizeOverride("font_size", 13);
                actions.AddChild(b);
            }
        }
        into.AddChild(Ui.Rule());

        // What one convoy is made of: a place for each kind of vehicle, with the number of them.
        var types = _sim.ConvoyTypes(r).ToList();
        var grid = Ui.Spaced(new GridContainer { Columns = types.Count > 5 ? (types.Count + 1) / 2 : Math.Max(1, types.Count) }, 8);
        grid.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        into.AddChild(grid);
        foreach (int type in types)
        {
            int t = type, count = r.Design.Count(x => x == type);
            var def = _sim.Data.Units[type];
            bool carries = _sim.Carries(r, type);
            var cell = Ui.Spaced(new VBoxContainer(), types.Count > 5 ? 0 : 4);
            cell.CustomMinimumSize = new Vector2(100, 0);
            cell.MouseFilter = Control.MouseFilterEnum.Stop;
            grid.AddChild(cell);
            var top = Ui.Spaced(new HBoxContainer(), 4);
            top.Alignment = BoxContainer.AlignmentMode.Center;
            cell.AddChild(top);
            top.AddChild(Ui.Picture(Ui.UnitIcon(def), 28, count > 0 ? Colors.White : Ui.Dim));
            // A load to carry, or a gun to guard it.
            top.AddChild(carries ? GoodPicture(company ? _sim.Data.Good(def.Tender!.Good) : r.Good, 15) : Ui.Picture("mode_fight", 15, Ui.Dim));
            var row = Ui.Spaced(new HBoxContainer(), 4);
            row.Alignment = BoxContainer.AlignmentMode.Center;
            cell.AddChild(row);
            var less = Ui.Glyph($"Less{def.Id}", "minus", 14, () => Change(t, count - 1), "One fewer in each convoy");
            less.Disabled = count == 0;
            row.AddChild(less);
            row.AddChild(Ui.Text($"{count}", 18, count > 0 ? Ui.Accent : Ui.Dim));
            var more = Ui.Glyph($"More{def.Id}", "plus", 14, () => Change(t, count + 1), "One more in each convoy");
            more.Disabled = r.Design.Count >= BattleSim.ConvoyLimit || (!carries && !r.Design.Any(x => _sim.Carries(r, x)));
            if (more.Disabled) more.TooltipText = r.Design.Count >= BattleSim.ConvoyLimit ? "The convoy is full" : "Add a vehicle that carries the load first";
            row.AddChild(more);
            var free = Ui.Text("", 13, Ui.Dim);
            free.HorizontalAlignment = HorizontalAlignment.Center;
            cell.AddChild(free);
            updates.Add(() =>
            {
                free.Text = $"{_sim.FreeCount(r, t)} free";
                cell.TooltipText = $"{def.Name} ({(carries ? "carries the load" : "escort")})\n{_sim.FreeCount(r, t)} {(company ? "to spare in the company" : "free at a base")}";
            });
        }
        return () => { foreach (var u in updates) u(); };

        void Change(int type, int count)
        {
            if (_sim.SetDesign(r.Id, type, count, Owners.Player) is { } error) Message(error);
            _nextUpdate = 0; // show the change at once
        }
    }

    /// <summary>How many convoys run on a line.</summary>
    Action ShowRouteCount(Container into, ConvoyRoute r)
    {
        var updates = new List<Action>();
        bool company = r.Company > 0;
        var side = Ui.Spaced(new VBoxContainer(), 2);
        side.Alignment = BoxContainer.AlignmentMode.Center;
        side.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        into.AddChild(side);
        var note = Ui.Text("", 14, Ui.Dim);
        note.HorizontalAlignment = HorizontalAlignment.Center;
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        // The whole reason is in the button's tooltip.
        note.MaxLinesVisible = 3;
        note.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        if (r.Design.Count == 0) note.Text = company ? "Add a tanker or a supply truck to start a convoy" : "Add a vehicle that carries the load";
        else
        {
            var amount = Ui.Spaced(new HBoxContainer(), 8);
            amount.Alignment = BoxContainer.AlignmentMode.Center;
            side.AddChild(amount);
            var fewer = Ui.Glyph("FewerConvoys", "minus", 18, () =>
            {
                _sim.RemoveConvoy(r.Id, Owners.Player);
                _nextUpdate = 0;
            }, "Stand a convoy down");
            var number = Ui.Text("", 24);
            var another = Ui.Glyph("MoreConvoys", "plus", 18, () =>
            {
                if (_sim.AddConvoy(r.Id, Owners.Player) is { } error) Message(error);
                _nextUpdate = 0;
            }, "Another convoy");
            foreach (var c in new Control[] { fewer, number, another }) amount.AddChild(c);
            updates.Add(() =>
            {
                number.Text = $"{r.Convoys.Count}";
                fewer.Disabled = r.Convoys.Count == 0;
                var reason = _sim.ConvoyShortfall(r);
                another.Disabled = reason != null;
                another.TooltipText = reason ?? "Put another convoy of this design on the line";
                note.Text = (r.Convoys.Count == 1 ? "convoy" : "convoys") + $" of {r.Design.Count}" + (reason == null ? "" : "\nAnother " + char.ToLowerInvariant(reason[0]) + reason[1..]);
                note.Modulate = reason == null ? Ui.Dim : Ui.Warn;
            });
        }
        side.AddChild(note);
        return () => { foreach (var u in updates) u(); };
    }
}
