using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// The turn report: decisions first, then fights, then the rest as rows that lead to their place.
public partial class CampaignScreen
{
    Sheet _reports = null!;

    void BuildReports() => _reports = new Sheet(this, "ReportWindow", 820, ReportContent);

    void ReportContent(VBoxContainer into)
    {
        Title(into, "report", $"Turn {Sim.State.Turn + 1}  ·  {Sim.DateText}", _reports);
        var list = Ui.Spaced(new VBoxContainer(), 2);
        float height = 0;

        foreach (var pending in V.Events.ToList())
        {
            list.AddChild(EventBlock(pending));
            height += 150;
        }
        foreach (var result in V.Results.Where(r => !r.Minor))
        {
            int target = result.Target;
            bool ours = result.Attacker.Nation == Me;
            list.AddChild(Row($"Report{list.GetChildCount()}", "attack_move", ours ? Palette.Player.Lightened(0.4f) : Palette.Enemy.Lightened(0.35f),
                Outcome(result, ours),
                () => _results.Show(), "See what was lost"));
            height += 30;
        }
        var seen = new HashSet<string>();
        // What was finished or lost is told once for each vehicle.
        var reports = V.Reports.Where(r => r.Kind is not (ReportKind.Destroyed or ReportKind.Built))
            .Concat(V.Reports.Where(r => r.Kind is ReportKind.Destroyed or ReportKind.Built).GroupBy(r => (r.Kind, r.Region, r.Item))
                .Select(g => new TurnReport { Kind = g.Key.Kind, Nation = Me, Region = g.Key.Region, Item = g.Key.Item, Amount = g.Sum(r => r.Amount) }));
        foreach (var report in reports.OrderBy(r => Rank(r.Kind)))
        {
            if (Told(report) is not { } told || !seen.Add(told.Text)) continue;
            int region = report.Region;
            var row = Row($"Report{list.GetChildCount()}", told.Icon, told.Color, told.Text,
                region >= 0 ? () => GoTo(region) : () => Follow(report.Kind), region >= 0 ? "Show the place" : report.Kind == ReportKind.Built ? "They wait at home until you send them to a force" : "");
            list.AddChild(row);
            height += 30;
        }
        if (list.GetChildCount() == 0) into.AddChild(Ui.Text(Sim.State.Turn == 0 ? "The war has begun. Nothing to report yet." : "A quiet two weeks.", 16, Ui.Dim));
        else into.AddChild(Scroll(list, Math.Min(height + 4, _root.Size.Y - 220)));
    }

    /// <summary>What came of an operation, in a sentence.</summary>
    string Outcome(OperationResult result, bool ours)
    {
        string who = ours ? "Your" : "The enemy's", where = NameOf(result.Target);
        bool won = result.Outcome is FightOutcome.Win or FightOutcome.DecisiveWin;
        string text = result.Kind == OperationKind.Raid ? $"{who} raid on {where} {(won ? "got through" : "was beaten off")}"
            : result.Captured ? $"{who} attack took {where}" : $"{who} attack on {where} failed";
        return text;
    }

    /// <summary>Where a report with no region of its own leads.</summary>
    void Follow(ReportKind kind)
    {
        if (kind == ReportKind.Researched) _tree.Show();
        else if (kind is ReportKind.CrewsUnpaid or ReportKind.Delivered or ReportKind.DeliveryShort or ReportKind.AgreementEnded or ReportKind.ArmsOffered or ReportKind.ArmsBought) _market.Show();
        else if (kind is ReportKind.Short or ReportKind.Lost or ReportKind.Unsupplied) _shortages.Show();
        else
        {
            GoTo(CampaignSim.Home);
            if (kind == ReportKind.Built) SetMode(Mode.Military);
        }
    }

    /// <summary>An event with its choices; the one chosen stays lit until the turn ends.</summary>
    Control EventBlock(PendingEvent pending)
    {
        var def = Data.Events[pending.Event];
        var block = Ui.Spaced(new VBoxContainer(), 4);
        block.AddChild(Line("alert", def.Title, Ui.Accent, 0, 17));
        var text = Ui.Text(V.TextOf(pending), 14, Ui.Dim);
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        text.CustomMinimumSize = new Vector2(760, 0);
        block.AddChild(text);
        int chosen = V.WaitingFor<ChooseEvent>().LastOrDefault(o => o.Event == pending.Id)?.Choice ?? -1;
        for (int i = 0; i < def.Choices.Count; i++)
        {
            int choice = i, id = pending.Id;
            var c = def.Choices[i];
            var row = Ui.Spaced(new HBoxContainer(), 10);
            block.AddChild(row);
            var order = new ChooseEvent { Event = id, Choice = i };
            var button = Act($"Choice{id}_{i}", c.Text, "", () =>
            {
                Withdraw<ChooseEvent>(o => o.Event == id);
                Give(new ChooseEvent { Event = id, Choice = choice });
            }, i == 0 ? "This happens if you say nothing" : "", V.Refusal(order));
            button.ToggleMode = true;
            button.SetPressedNoSignal(chosen == i);
            button.CustomMinimumSize = new Vector2(300, 0);
            row.AddChild(button);
            foreach (var effect in c.Effects) row.AddChild(EffectChip(effect));
        }
        return block;
    }

    /// <summary>What a choice does, as an icon and a figure.</summary>
    Control EffectChip(EventEffectDef e)
    {
        string sign = e.Amount > 0 ? "+" : "−";
        float n = Math.Abs(e.Amount);
        var (icon, text, tip, color) = e.Kind.ToLowerInvariant() switch
        {
            "goods" => ("good_" + e.Good, $"{sign}{n:0}", GoodName(Data.Game.Good(e.Good!)) + " at home", GoodColor(Data.Game.Good(e.Good!))),
            "money" => ("money", $"{sign}{n:0}", "Money", Colors.White),
            "warsupport" => ("war_support", $"{sign}{n:0}", "War support", Colors.White),
            "relation" => ("flag", $"{sign}{n:0}", "Relations with them", Colors.White),
            "join" => ("plus", e.Amount > 0 ? "joins you" : "joins the enemy", "Which side they fight on", e.Amount > 0 ? Ui.Health : Ui.Alarm),
            "transit" => ("route", e.Amount > 0 ? "passage" : "closed", "Whether your goods may cross their land", e.Amount > 0 ? Ui.Health : Ui.Alarm),
            _ => ("money", e.Amount > 0 ? "trade" : "no trade", "Whether they trade with you", e.Amount > 0 ? Ui.Health : Ui.Alarm),
        };
        var box = Figure(new HBoxContainer(), icon, text, tip, color);
        box.GetParent().RemoveChild(box);
        return box;
    }

    static int Rank(ReportKind kind) => kind switch
    {
        ReportKind.WarOver => 0,
        ReportKind.Taken or ReportKind.ForceLost or ReportKind.Joined => 1,
        ReportKind.FacilityWrecked or ReportKind.BridgesWrecked or ReportKind.BunkersWrecked or ReportKind.StockBurned => 1,
        ReportKind.OrderDropped or ReportKind.ArmsOffered or ReportKind.CrewsUnpaid => 2,
        ReportKind.TreatyWarned or ReportKind.TreatyEnded or ReportKind.SentHome => 2,
        ReportKind.Short or ReportKind.Unsupplied or ReportKind.SentShort or ReportKind.ProjectWaits or ReportKind.NoCrews or ReportKind.DeliveryShort => 3,
        ReportKind.Researched or ReportKind.Completed or ReportKind.Built => 4,
        _ => 5,
    };

    static string Counted(string count, string one) => $"{count} {one}{(count == "1" ? "" : "s")}";

    string WreckedFacility(TurnReport r) => $"{Data.Game.Buildings[r.Item].Name.ToLowerInvariant()} damaged by {r.Amount * 100:0}%"
        + (r.Note == "0" ? "" : $", {Counted(r.Note!, "building")} destroyed");

    static string WreckedBridges(TurnReport r) => (r.Note == "0" ? "bridges damaged" : $"{Counted(r.Note!, "bridge")} down")
        + $", roads {r.Amount * 100:0}% damaged";

    static string WreckedBunkers(TurnReport r) => $"{Counted($"{r.Amount:0}", "bunker")} destroyed"
        + (r.Note == "0" ? "" : $", fortification down by {r.Note}");

    /// <summary>What last turn's battles were seen to wreck in a place, as figures for its panel.</summary>
    void SeenToBurn(Container into)
    {
        var wrecked = V.Reports.Where(r => r.Region == Place && r.Nation == Me
            && r.Kind is ReportKind.FacilityWrecked or ReportKind.BridgesWrecked or ReportKind.BunkersWrecked or ReportKind.StockBurned).ToList();
        if (wrecked.Count == 0) return;
        var row = Ui.Spaced(new HBoxContainer { Name = "SeenToBurn" }, 10);
        into.AddChild(row);
        var label = Ui.Text("Wrecked", 14, Ui.Dim);
        label.MouseFilter = Control.MouseFilterEnum.Stop;
        label.TooltipText = "What last turn's battle was seen to destroy here";
        row.AddChild(label);
        foreach (var r in wrecked)
        {
            var (icon, _, text) = Told(r)!.Value;
            string figure = r.Kind == ReportKind.BunkersWrecked ? $"{r.Amount:0}" : $"{r.Amount * 100:0}%";
            Figure(row, icon, figure, text, Ui.Warn);
        }
    }

    /// <summary>A report as an icon and a line, or null for what is told elsewhere or not at all.</summary>
    (string Icon, Color Color, string Text)? Told(TurnReport r)
    {
        string place = r.Region >= 0 ? NameOf(r.Region) : "Home";
        string Good() => GoodName(r.Good).ToLowerInvariant();
        string Unit() => Data.Game.Units[r.Item].Name.ToLowerInvariant();
        string Work() => Enum.TryParse(r.Note, out ProjectKind kind) ? WorkName(kind, r.Item).ToLowerInvariant() : "work";
        return r.Kind switch
        {
            ReportKind.WarOver => ("flag", Ui.Accent, "The war is over"),
            ReportKind.GiftSent => ("flag", Colors.White, $"Your gift reached {r.Note}"),
            ReportKind.TreatySigned => ("flag", Ui.Health, $"{TreatyNames[r.Item]} signed with {r.Note}"),
            ReportKind.TreatyWarned => ("alert", Ui.Warn, $"{TreatyNames[r.Item]} with {r.Note}: relations too low, it lapses next turn"),
            ReportKind.TreatyEnded => ("close", Ui.Warn, $"{TreatyNames[r.Item]} ended. {r.Note}"),
            ReportKind.AllyVehicles => (UnitIcon(r.Item), Ui.Health, $"{r.Note} sent {r.Amount:0} × {Unit()} to the reserves"),
            ReportKind.SentHome => ("arrow", Ui.Warn, r.Region < 0 ? $"A force of {r.Amount:0} is back in reserve" : $"{place}: a force of {r.Amount:0} marched back"),
            ReportKind.Taken => ("flag", r.Nation == Me ? Ui.Health : Ui.Warn, $"{place}: taken by {NationName(r.Nation)}"),
            ReportKind.Joined => ("flag", Ui.Accent, $"{NationName(r.Nation)} joins the side of {r.Note}"),
            ReportKind.ForceLost => ("alert", Ui.Alarm, $"{place}: a force with {r.Amount:0} vehicles is lost, with nowhere to fall back to"),
            ReportKind.Destroyed => (UnitIcon(r.Item), Ui.Warn, $"Lost in the fighting: {r.Amount:0} × {Unit()}"),
            ReportKind.OrderDropped => ("close", Ui.Warn, $"Order not carried out: {r.Note}"),
            ReportKind.ArmsOffered => (UnitIcon(r.Item), Ui.Accent, $"For sale: {r.Amount:0} × {Unit()}"),
            ReportKind.ArmsBought => (UnitIcon(r.Item), Colors.White, $"Bought: {r.Amount:0} × {Unit()}"),
            ReportKind.Short => (GoodIcon(r.Good), Ui.Alarm, $"{place}: short of {Good()}, {(r.Item >= 0 ? Data.Game.Buildings[r.Item].Name.ToLowerInvariant() : "work")} at {r.Amount * 100:0}%"),
            ReportKind.Unsupplied => (GoodIcon(r.Good), Ui.Alarm, $"{place}: forces got {r.Amount * 100:0}% of their {Good()}"),
            ReportKind.Lost => (GoodIcon(r.Good), Ui.Warn, $"No room for {r.Amount:0} {Good()}"),
            ReportKind.SentShort => (GoodIcon(r.Good), Ui.Warn, $"{place}: only {r.Amount:0} {Good()} arrived"),
            ReportKind.VehiclesSent => (UnitIcon(r.Item), Colors.White, $"{place}: {r.Amount:0} × {Unit()} arrived"),
            ReportKind.VehiclesLeft => (UnitIcon(r.Item), Ui.Warn, $"{place}: no room on the way for {r.Amount:0} × {Unit()}"),
            ReportKind.Built => (UnitIcon(r.Item), Ui.Health, $"{place}: {r.Amount:0.#} × {Unit()} finished"),
            ReportKind.NoCrews => ("manpower", Ui.Warn, $"{place}: no crews for more {Unit()}"),
            ReportKind.CrewsUnpaid => ("money", Ui.Alarm,
                $"Crews went unpaid: {r.Amount * 100:0}% of their pay was missing. War support fell and the vehicle plants stand"),
            ReportKind.Researched => ("mode_research", Ui.Health, $"Researched: {Data.Game.Techs[r.Item].Name}"),
            ReportKind.Delivered => (GoodIcon(r.Good), Colors.White, $"Delivered: {r.Amount:0} {Good()}"),
            ReportKind.DeliveryShort => (GoodIcon(r.Good), Ui.Warn, $"Delivery short: {r.Amount:0} {Good()} ({r.Note})"),
            ReportKind.AgreementEnded => (GoodIcon(r.Good), Ui.Dim, $"The agreement for {Good()} has ended"),
            ReportKind.ProjectWaits => (GoodIcon(r.Good), Ui.Warn, $"{place}: the {Work()} waits for {Good()}"),
            ReportKind.Completed => ("wrench", Ui.Health, $"{place}: {Work()} finished"),
            ReportKind.Moved => ("arrow", Colors.White, $"{place}: a force of {r.Amount:0} arrived"),
            ReportKind.Buildup => ("wrench", Colors.White, $"{place}: construction sped up"),
            ReportKind.WarSupport => ("war_support", Ui.Dim, $"War support {r.Amount:0}{(string.IsNullOrEmpty(r.Note) ? "" : $" ({r.Note})")}"),
            ReportKind.FacilityWrecked => (Ui.BuildingIcon(Data.Game.Buildings[r.Item], Data.Game), Ui.Warn, $"{place}: {WreckedFacility(r)}"),
            ReportKind.BridgesWrecked => ("road", Ui.Warn, $"{place}: {WreckedBridges(r)}"),
            ReportKind.LabWrecked => ("lab", Ui.Warn, $"{place}: research lab {r.Amount:P0} wrecked"),
            ReportKind.BunkersWrecked => ("fort", Ui.Warn, $"{place}: {WreckedBunkers(r)}"),
            ReportKind.StockBurned => ("alert", Ui.Warn, $"{place}: {r.Amount * 100:0}% of the stock burned"),
            ReportKind.SuppliesPaid => ("money", Colors.White, $"{place}: {r.Amount:N0} money paid for the supplies that reached the battle"),
            ReportKind.EventChoice => ("alert", Ui.Dim, $"{Data.Events[r.Item].Title}: {r.Note}"),
            _ => null,
        };
    }
}
