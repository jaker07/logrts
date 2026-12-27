using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// The turn report by importance: battles and territory, decisions, problems, then the rest, as rows that lead to their place.
public partial class CampaignScreen
{
    Sheet _reports = null!;

    void BuildReports() => _reports = new Sheet(this, "ReportWindow", 820, ReportContent);

    void ReportContent(VBoxContainer into)
    {
        Title(into, "report", $"Turn {Sim.State.Turn + 1}  ·  {Sim.DateText}", _reports);
        var list = Ui.Spaced(new VBoxContainer(), 14);
        int rows = 0;

        // Every kind is told in one section only, and a section with nothing in it isn't there.
        void Section(string name, string heading, Action<VBoxContainer> fill)
        {
            var group = Group(list, heading);
            group.Name = name;
            fill(group);
            if (group.GetChildCount() > 1) return;
            list.RemoveChild(group);
            group.QueueFree();
        }
        Button Next(Container box, string icon, Color color, string text, Action pressed, string tooltip = "")
        {
            var row = Row($"Report{rows++}", icon, color, text, pressed, tooltip);
            box.AddChild(row);
            return row;
        }
        // A row with pictures and counts after its words.
        void Pictured(Container box, string icon, Color color, string text, Control pictures, Action pressed, string tooltip)
        {
            var line = Ui.Spaced(new HBoxContainer(), 10);
            box.AddChild(line);
            Next(line, icon, color, text, pressed, tooltip);
            line.AddChild(pictures);
        }
        void Tell(VBoxContainer box, IEnumerable<TurnReport> reports)
        {
            var seen = new HashSet<string>();
            foreach (var report in reports.OrderBy(r => Rank(r.Kind)))
            {
                if (Told(report) is not { } told || !seen.Add(told.Text)) continue;
                int region = report.Region;
                Next(box, told.Icon, told.Color, told.Text, region >= 0 ? () => GoTo(region) : () => Follow(report.Kind), region >= 0 ? "Show the place" : "");
            }
        }
        List<TurnReport> Of(int least, int most) => V.Reports.Where(r => r.Kind is not (ReportKind.Taken or ReportKind.Destroyed or ReportKind.Built or ReportKind.Delivered)
            && Rank(r.Kind) >= least && Rank(r.Kind) <= most).ToList();

        Section("ReportBattles", "Battles and territory", box =>
        {
            var battles = V.Results.Where(r => !r.Minor).ToList();
            // A region that changed hands in a battle is told there.
            var taken = V.Reports.Where(r => r.Kind == ReportKind.Taken && !battles.Any(b => b.Captured && b.Target == r.Region)).ToList();
            bool Gone(TurnReport r) => r.Item == Me && r.Nation != Me;

            foreach (var report in taken.Where(Gone))
                Next(box, "alert", Ui.Alarm, LostText(report.Region), () => GoTo(report.Region), "Show the place");
            foreach (var result in battles.OrderByDescending(LostTo)) Battle(box, result, Next);
            foreach (var report in taken.Where(r => !Gone(r)))
            {
                bool skirmish = V.Results.Any(r => r.Minor && r.Captured && r.Target == report.Region);
                if (report.Nation == Me)
                    Next(box, "flag", Ui.Health, $"You took {NameOf(report.Region)} {(skirmish ? "in a skirmish" : "without a battle")}", () => GoTo(report.Region), "Show the place");
                else Tell(box, new[] { report });
            }
            Tell(box, Of(0, 1));

            var lost = new int[Data.Game.Units.Count];
            foreach (var side in V.Results.Where(r => r.Minor).SelectMany(r => r.Defenders.Prepend(r.Attacker)).Where(s => s.Nation == Me))
                for (int u = 0; u < side.UnitsLost.Length; u++) lost[u] += side.UnitsLost[u];
            if (lost.Sum() > 0) Pictured(box, "attack_move", Ui.Warn, "Lost in skirmishes", Vehicles(lost), _results.Show, "Small fights along the front, without an order. Press for all of them");
        });
        Section("ReportDecisions", "Decisions", box =>
        {
            foreach (var pending in V.Events.ToList()) box.AddChild(EventBlock(pending));
        });
        Section("ReportProblems", "Problems", box => Tell(box, Of(2, 3)));
        Section("ReportNews", "Other news", box =>
        {
            var built = new int[Data.Game.Units.Count];
            foreach (var r in V.Reports.Where(r => r.Kind == ReportKind.Built)) built[r.Item] += (int)MathF.Round(r.Amount);
            if (built.Sum() > 0) Pictured(box, "plus", Ui.Health, "Finished, now in reserve", Vehicles(built), () => Follow(ReportKind.Built), "They wait at home until you send them to a force");
            var goods = new float[Data.Game.Goods.Count];
            foreach (var r in V.Reports.Where(r => r.Kind == ReportKind.Delivered)) goods[r.Good] += MathF.Round(r.Amount);
            if (goods.Sum() > 0) Pictured(box, "arrow", Colors.White, "Delivered under agreements", Goods(goods), () => Follow(ReportKind.Delivered), "Your trade agreements");
            Tell(box, Of(4, 9));
        });

        if (list.GetChildCount() > 0) { into.AddChild(Fitted(list, _root.Size.Y - 220)); return; }
        list.Free();
        into.AddChild(Ui.Text(Sim.State.Turn == 0 ? "The war has begun. Nothing to report yet." : "A quiet two weeks.", 16, Ui.Dim));
    }

    /// <summary>A battle: who attacked where and how it ended, and under it what each side lost.</summary>
    void Battle(VBoxContainer box, OperationResult result, Func<Container, string, Color, string, Action, string, Button> next)
    {
        bool ours = result.Attacker.Nation == Me, attackerWon = result.Outcome is FightOutcome.Win or FightOutcome.DecisiveWin;
        bool lost = LostTo(result), well = ours ? attackerWon : !attackerWon;
        var block = Ui.Spaced(new VBoxContainer(), 2);
        box.AddChild(block);
        next(block, lost ? "alert" : well ? "flag" : "attack_move", lost ? Ui.Alarm : well ? Ui.Health : Ui.Warn, Outcome(result, ours), _results.Show, "The fights of the last turn in full");
        foreach (var side in result.Defenders.Prepend(result.Attacker))
        {
            var row = Ui.Spaced(new HBoxContainer { Name = "BattleLosses" }, 12);
            block.AddChild(row);
            row.AddChild(new Control { CustomMinimumSize = new Vector2(20, 0) });
            Cell(row, NationName(side.Nation), 210, side.Nation == Me ? Palette.Player.Lightened(0.4f) : Palette.Enemy.Lightened(0.35f), 14);
            Cell(row, "lost", 36, Ui.Dim, 13);
            row.AddChild(side.UnitsLost.Sum() == 0 ? Ui.Text("no vehicles", 14, Ui.Dim) : Vehicles(side.UnitsLost));
        }
    }

    /// <summary>The player lost a region in it.</summary>
    bool LostTo(OperationResult result) => result.Captured && result.Attacker.Nation != Me
        && V.Reports.Any(r => r.Kind == ReportKind.Taken && r.Region == result.Target && r.Item == Me);

    string LostText(int region) => $"You lost {NameOf(region)}{(Data.Theater.Regions[region].Def.Key ? ", a key region" : "")}";

    /// <summary>A list as tall as what is in it, up to a height from which it scrolls. Text that wraps knows its height only once it is laid out.</summary>
    static ScrollContainer Fitted(Control content, float most)
    {
        var scroll = Scroll(content, 0);
        void Fit() => scroll.CustomMinimumSize = new Vector2(0, Math.Min(content.GetCombinedMinimumSize().Y, most));
        content.MinimumSizeChanged += Fit;
        Fit();
        return scroll;
    }

    /// <summary>What came of an operation, in a sentence.</summary>
    string Outcome(OperationResult result, bool ours)
    {
        string who = ours ? "Your" : "The enemy's", where = NameOf(result.Target);
        if (result.Kind == OperationKind.Raid) return $"{who} raid on {where} {(result.Outcome is FightOutcome.Win or FightOutcome.DecisiveWin ? "got through" : "was beaten off")}";
        if (LostTo(result)) return $"{LostText(result.Target)}: the enemy attacked and took it";
        if (ours && result.Captured && result.Defenders.Count == 0) return $"You took {where}. Nobody defended it";
        return result.Captured ? $"{(ours ? "You" : "The enemy")} attacked {where} and took it" : $"{who} attack on {where} was beaten off";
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

    /// <summary>0 and 1 belong to battles and territory, 2 and 3 to problems, the rest is other news.</summary>
    static int Rank(ReportKind kind) => kind switch
    {
        ReportKind.WarOver => 0,
        ReportKind.Taken or ReportKind.ForceLost or ReportKind.Joined => 1,
        ReportKind.FacilityWrecked or ReportKind.BridgesWrecked or ReportKind.BunkersWrecked or ReportKind.StockBurned or ReportKind.LabWrecked => 1,
        ReportKind.OrderDropped or ReportKind.CrewsUnpaid => 2,
        ReportKind.TreatyWarned or ReportKind.TreatyEnded or ReportKind.SentHome => 2,
        ReportKind.Short or ReportKind.Unsupplied or ReportKind.SentShort or ReportKind.ProjectWaits or ReportKind.NoCrews or ReportKind.DeliveryShort or ReportKind.Lost or ReportKind.VehiclesLeft => 3,
        ReportKind.Researched or ReportKind.Completed or ReportKind.ArmsOffered or ReportKind.AllyVehicles => 4,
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
