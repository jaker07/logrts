using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// What this turn holds and what is still open in it, and the button that ends it.
public partial class CampaignScreen
{
    const float TurnWidth = 300;

    VBoxContainer _turn = null!;

    void BuildTurn()
    {
        var panel = new PanelContainer { Name = "TurnPanel" };
        panel.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Back with { A = 0.85f }, 14, 12, new Color(1, 1, 1, 0.85f), Side.Left));
        Widgets.Pin(panel, _root, 1, 1, 12, Bottom + 12);
        _turn = Ui.Spaced(new VBoxContainer(), 8);
        _turn.CustomMinimumSize = new Vector2(TurnWidth, 0);
        panel.AddChild(_turn);
    }

    /// <summary>The attack of this turn that waits to be fought, if there is one.</summary>
    PlanOperation? Attacking => V.Planned is { Kind: not OperationKind.Buildup } plan ? plan : null;

    void RefreshTurn()
    {
        Ui.Clear(_turn);
        _turn.AddChild(Ui.Text("This turn", 14, Ui.Dim));
        var list = Ui.Spaced(new VBoxContainer(), 2);
        _turn.AddChild(list);
        OperationRow(list);
        ThreatRows(list);
        ReservesRow(list);
        ResearchRow(list);
        DecisionsRow(list);
        ShortagesRow(list);
        OffersRow(list);
        PayRow(list);
        var also = Also();
        if (also.Count > 0)
        {
            var line = Line("", $"Also ordered: {string.Join(", ", also)}", Ui.Accent, TurnWidth, 14);
            line.Name = "TurnAlso";
            line.MouseFilter = Control.MouseFilterEnum.Stop;
            line.TooltipText = "When the turn ends:\n" + string.Join("\n", V.Waiting.Where(o => o is not PlanOperation).Select(OrderText));
            _turn.AddChild(line);
        }

        bool fight = Attacking != null;
        var end = Act("CampaignEndTurn", EndText, fight ? "attack_move" : "clock", EndTurn,
            fight ? "Your other orders are carried out, then the attack (Enter)" : "Carry out this turn's orders and go on two weeks (Enter)", Sim.State.Over ? "The war is over" : null);
        Main(end, 52, 20);
        _turn.AddChild(end);
        // Room for two lines, so that the button stays where it is whatever this says.
        var after = Line("", !fight ? "No battle of yours this turn, unless the enemy attacks."
            : BattleSure ? $"The battle for {NameOf(Attacking!.Target)} opens in real time."
            : $"Nobody was seen in {NameOf(Attacking!.Target)}: there is a battle only if someone is there.", Ui.Dim, TurnWidth, 13);
        after.CustomMinimumSize = new Vector2(0, 38);
        _turn.AddChild(after);
    }

    /// <summary>Somebody was seen where the attack goes, so it will meet them.</summary>
    bool BattleSure => Attacking is { } plan && V.Seen(plan.Target) is { Turn: >= 0, Strength: > 0 };

    string EndText => Attacking is not { } plan ? "End turn" : BattleSure ? "End turn and fight" : plan.Kind == OperationKind.Raid ? "End turn and raid" : "End turn and attack";

    // ---- The checklist ----

    /// <summary>Something still open: its icon in its color, and pressing it goes where it is dealt with.</summary>
    Button Open(Container into, string name, string icon, Color color, string text, Action go, string tooltip)
    {
        var row = Row(name, icon, color, text, go, $"{text}\n{tooltip}");
        row.AddThemeFontSizeOverride("font_size", 14);
        row.ClipText = true;
        row.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        row.CustomMinimumSize = new Vector2(TurnWidth, 0);
        into.AddChild(row);
        return row;
    }

    /// <summary>Something settled: ticked and dim.</summary>
    static HBoxContainer Done(Container into, string name, string text)
    {
        var row = Line("check", text, Ui.Dim, 0, 14);
        row.Name = name;
        into.AddChild(row);
        return row;
    }

    void OperationRow(Container into)
    {
        if (V.Planned is { } plan)
        {
            var row = Ui.Spaced(new HBoxContainer(), 6);
            into.AddChild(row);
            string text = plan.Kind == OperationKind.Buildup ? $"Speed up construction in {NameOf(plan.From)}"
                : $"{(plan.Kind == OperationKind.Raid ? "Raid" : "Attack")} {NameOf(plan.Target)} from {NameOf(plan.From)}";
            var line = Line("check", text, Ui.Dim, TurnWidth - 64, 15);
            line.Name = "TurnPlan";
            line.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(line);
            row.AddChild(Ui.Glyph("OperationCancel", "close", 16, () => Withdraw<PlanOperation>(_ => true), "Call it off"));
        }
        else if (InReach().Any())
            Open(into, "TurnPlan", "attack_move", Ui.Accent, "No attack ordered", () => { SetMode(Mode.Military); AskAttack(CampaignSim.Home); },
                "One operation a turn. Press to see what can be attacked.");
        else Done(into, "TurnPlan", "Nothing within reach to attack");
    }

    void ThreatRows(Container into)
    {
        var open = V.Threats().Where(t => t.Level != ThreatLevel.None).ToList();
        if (open.Count == 0) { Done(into, "TurnThreats", "No region empty or outnumbered"); return; }
        // Many are summed up, so that the panel doesn't grow over the map.
        if (open.Count > 2)
        {
            int key = open.Count(t => t.Key);
            var names = string.Join("\n", open.Take(8).Select(ThreatText));
            Open(into, "TurnThreats", "alert", key > 0 ? Ui.Alarm : Ui.Warn, $"{open.Count} regions empty or outnumbered{(key > 0 ? $", {key} key" : "")}",
                () => ShowThreat(open[0].Region), $"{names}\nPress for the most pressing.");
            return;
        }
        for (int i = 0; i < open.Count; i++)
        {
            var t = open[i];
            Open(into, $"TurnThreat{i}", t.Level == ThreatLevel.Empty ? "close" : "alert", t.Level == ThreatLevel.Empty ? Ui.Alarm : Ui.Warn, ThreatText(t),
                () => ShowThreat(t.Region), $"{(t.Key ? "Key region. " : "")}Press to go there.");
        }
    }

    string ThreatText(Threat t) => (t.Level == ThreatLevel.Empty ? $"{NameOf(t.Region)} is empty, ≈{t.Enemy:0} next door" : $"{NameOf(t.Region)} outnumbered, {t.Own:0} to ≈{t.Enemy:0}")
        + (MoreComing(t.Region) ? " (more ordered there)" : "");

    /// <summary>Orders that wait would bring vehicles to a region.</summary>
    bool MoreComing(int region) => V.WaitingFor<MoveForce>().Any(o => o.To == region) || V.WaitingFor<FormForce>().Any(o => o.Region == region)
        || V.WaitingFor<ReinforceForce>().Any(o => V.ForcesIn(region).Any(f => f.Id == o.Force));

    void ShowThreat(int region)
    {
        GoTo(region);
        SetMode(Mode.Military);
    }

    void ReservesRow(Container into)
    {
        int armed = V.ArmedReserves;
        if (armed == 0) { Done(into, "TurnReserves", "No armed reserves waiting"); return; }
        Open(into, "TurnReserves", "unit_main_battle_tank", Ui.Warn, $"{armed} armed {(armed == 1 ? "vehicle" : "vehicles")} in reserve",
            () => Drop("CampaignReserves"), "At home, in no force. They do nothing until they are sent out.");
    }

    void ResearchRow(Container into)
    {
        int free = CampaignSim.ResearchSlots - V.Researching.Count;
        if (free > 0 && Enumerable.Range(0, Data.Game.Techs.Count).Any(t => V.Refusal(new StartResearch { Tech = t }) == null))
            Open(into, "TurnResearch", "mode_research", Ui.Warn, free == 1 ? "A research project is free" : $"{free} research projects free",
                () => _tree.Show(), V.ResearchIdle ? "Nothing is being researched." : "Choose what it works on.");
        else Done(into, "TurnResearch", V.Researching.Count == 0 ? "Nothing to research" : "Research is under way");
    }

    void DecisionsRow(Container into)
    {
        var waiting = V.Unanswered.ToList();
        if (waiting.Count == 0) { Done(into, "TurnDecisions", "No decision waiting"); return; }
        Open(into, "TurnDecisions", "alert", Ui.Accent, waiting.Count == 1 ? $"A decision waits: {Data.Events[waiting[0].Event].Title}" : $"{waiting.Count} decisions wait",
            () => _reports.Show(), string.Join("\n", waiting.Select(w => Data.Events[w.Event].Title)));
    }

    void ShortagesRow(Container into)
    {
        // Short in the turn to come, all places added up, and short last turn somewhere off the rail grid.
        var account = Accounts().Where(a => a.Short).ToList();
        var places = V.Shortages().Where(s => s.Place != CampaignSim.Home && !V.OnGrid(s.Place)).ToList();
        var goods = account.Select(a => a.Good).Union(places.Select(s => s.Good)).Order().ToList();
        if (goods.Count == 0) { Done(into, "TurnShortages", "Nothing is short"); return; }
        var lines = account.Select(a => $"{GoodName(a.Good)}: {a.Uses.Sum(u => u.Asks):N0} needed, {a.Used:N0} there is")
            .Concat(places.Select(s => $"{NameOf(s.Place)}: {Lower(s.Good)} {Percent(s.Got)} met last turn")).ToList();
        Open(into, "TurnShortages", GoodIcon(goods[0]), Ui.Alarm,
            goods.Count == 1 ? $"Short of {Lower(goods[0])}" : $"Short of {goods.Count} goods: {string.Join(", ", goods.Select(Lower))}",
            () => _goods.Show(), string.Join("\n", lines));
    }

    void OffersRow(Container into)
    {
        var lapsing = V.Lapsing.ToList();
        if (lapsing.Count == 0) { Done(into, "TurnOffers", "No offer lapses"); return; }
        Open(into, "TurnOffers", UnitIcon(lapsing[0].Unit), Ui.Warn,
            lapsing.Count == 1 ? $"An offer of {Data.Game.Units[lapsing[0].Unit].Name} lapses" : $"{lapsing.Count} offers lapse",
            () => _market.Show(), "Gone after this turn.");
    }

    void PayRow(Container into)
    {
        var outlook = V.MoneyOutlook();
        if (V.Own.CrewsUnpaid > 0) Open(into, "TurnPay", "money", Ui.Alarm, "Crews unpaid: the vehicle plants stand still", () => _market.Show(), "The market sells what you can spare.");
        else if (outlook.ShortIn > 0)
            Open(into, "TurnPay", "money", outlook.ShortIn == 1 ? Ui.Alarm : Ui.Warn, $"Money won't cover crew pay {(outlook.ShortIn == 1 ? "this turn" : "in two turns")}",
                () => _market.Show(), $"Crew pay {outlook.Pay:N0}. The market sells what you can spare.");
        else Done(into, "TurnPay", "Crew pay is covered");
    }

    /// <summary>Makes a button the one that leads on from a screen.</summary>
    static void Main(Button b, float height, int size)
    {
        b.CustomMinimumSize = new Vector2(0, height);
        b.AddThemeFontSizeOverride("font_size", size);
        b.AddThemeStyleboxOverride("normal", Ui.Box(Ui.Accent with { A = 0.32f }, 14, 6, Ui.Accent));
        b.AddThemeStyleboxOverride("hover", Ui.Box(Ui.Accent with { A = 0.55f }, 14, 6, Ui.Accent));
    }

    /// <summary>The other orders that wait, counted by what they are about.</summary>
    List<string> Also()
    {
        var parts = new List<string>();
        void Part(int n, string one, string more) { if (n > 0) parts.Add($"{n} {(n == 1 ? one : more)}"); }
        Part(V.WaitingFor<MoveForce>().Count(), "move", "moves");
        Part(V.WaitingFor<FormForce>().Sum(o => o.Units.Sum()) + V.WaitingFor<ReinforceForce>().Sum(o => o.Count) + V.WaitingFor<SendVehicles>().Sum(o => o.Count), "vehicle sent", "vehicles sent");
        Part(V.WaitingFor<Build>().Count(), "building", "buildings");
        Part(V.WaitingFor<CancelProject>().Count(), "work given up", "works given up");
        Part(V.WaitingFor<BuyGoods>().Count() + V.WaitingFor<SellGoods>().Count() + V.WaitingFor<AcceptOffer>().Count() + V.WaitingFor<CancelAgreement>().Count(), "trade", "trades");
        Part(V.WaitingFor<GiveGift>().Count(), "gift", "gifts");
        Part(V.WaitingFor<SignTreaty>().Count(), "treaty", "treaties");
        Part(V.WaitingFor<Embargo>().Count(), "change of embargo", "changes of embargo");
        Part(V.WaitingFor<StartResearch>().Count() + V.WaitingFor<StopResearch>().Count(), "change in research", "changes in research");
        Part(V.WaitingFor<SetLine>().Count(), "production share", "production shares");
        Part(V.WaitingFor<SetPriority>().Count(), "facility priority", "facility priorities");
        Part(V.WaitingFor<SetUseOrder>().Count() + V.WaitingFor<SetProjectPriority>().Count(), "priority change", "priority changes");
        Part(V.WaitingFor<ChooseEvent>().Count(), "decision", "decisions");
        return parts;
    }

    // ---- The turn ----

    /// <summary>Ends the turn, asking first about what is serious (UI_GUIDE.md, section 9). It can always be ended.</summary>
    public void EndTurn()
    {
        if (Sim.State.Over) return;
        CancelPick();
        CloseWindows();
        V = Sim.View(Me);
        var serious = Serious();
        if (serious.Count == 0) { Carry(); return; }
        Ui.Clear(_question.Body);
        _question.Body.AddChild(Ui.Text("Are you sure?", 20));
        for (int i = 0; i < serious.Count; i++)
        {
            var (icon, color, text, go) = serious[i];
            var row = Row($"Serious{i}", icon, color, text, () => { _question.Close(); go(); }, "Go there instead");
            row.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            row.CustomMinimumSize = new Vector2(380, 0);
            _question.Body.AddChild(row);
        }
        _question.Ask(EndText, "clock", Carry);
    }

    /// <summary>What ending the turn now would cost: nothing lesser is asked about.</summary>
    List<(string Icon, Color Color, string Text, Action Go)> Serious()
    {
        var list = new List<(string, Color, string, Action)>();
        void Capped<T>(List<T> all, int most, Func<T, (string, Color, string, Action)> row, Func<int, (string, Color, string, Action)> rest)
        {
            list.AddRange(all.Take(most).Select(row));
            if (all.Count > most) list.Add(rest(all.Count - most));
        }
        Capped(V.Threats().Where(t => t.Serious).ToList(), 4,
            t => (t.Level == ThreatLevel.Empty ? "close" : "alert", Ui.Alarm,
                (t.Level == ThreatLevel.Empty ? $"{NameOf(t.Region)}, a key region, is empty: about {t.Enemy:0} strength next door"
                    : $"{NameOf(t.Region)}, a key region, is outnumbered: {t.Own:0} against about {t.Enemy:0}") + (MoreComing(t.Region) ? ". More is ordered there" : ""),
                () => ShowThreat(t.Region)),
            n => ("alert", Ui.Alarm, $"{n} more key regions are empty or outnumbered", () => { }));
        Capped(V.Unanswered.ToList(), 3,
            p => ("alert", Ui.Warn, $"{Data.Events[p.Event].Title}: unanswered, so \"{Data.Events[p.Event].Choices[0].Text}\"", () => _reports.Show()),
            n => ("alert", Ui.Warn, $"{n} more decisions take their first choice", () => _reports.Show()));
        if (V.MoneyOutlook().ShortIn == 1)
            list.Add(("money", Ui.Alarm, "The crews can't all be paid: war support falls and the vehicle plants stand still", () => _market.Show()));
        if (V.ResearchIdle) list.Add(("mode_research", Ui.Warn, "Nothing is being researched: this turn's points are lost", () => _tree.Show()));
        Capped(V.Lapsing.ToList(), 3,
            o => (UnitIcon(o.Unit), Ui.Warn, $"The offer of {o.Amount:0} {Data.Game.Units[o.Unit].Name} lapses", () => _market.Show()),
            n => ("money", Ui.Warn, $"{n} more offers lapse", () => _market.Show()));
        return list;
    }

    void Carry()
    {
        Sim.EndTurn();
        AudioDirector.Current?.Play("ui_confirm");
        ShowTurn();
    }
}
