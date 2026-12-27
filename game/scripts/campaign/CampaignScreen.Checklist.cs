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
        if (V.Planned is { } plan)
        {
            var row = Ui.Spaced(new HBoxContainer(), 6);
            _turn.AddChild(row);
            string text = plan.Kind == OperationKind.Buildup ? $"Speed up construction in {NameOf(plan.From)}" : $"{(plan.Kind == OperationKind.Raid ? "Raid" : "Attack")} {NameOf(plan.Target)} from {NameOf(plan.From)}";
            var line = Line(plan.Kind == OperationKind.Buildup ? "wrench" : "attack_move", text, Ui.Accent, TurnWidth - 64, 17);
            line.Name = "TurnPlan";
            line.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(line);
            row.AddChild(Ui.Glyph("OperationCancel", "close", 16, () => Withdraw<PlanOperation>(_ => true), "Call it off"));
        }
        else
        {
            var none = Line("attack_move", "No attack ordered", Ui.Dim, 0, 17);
            none.Name = "TurnPlan";
            _turn.AddChild(none);
        }
        var also = Also();
        if (also.Count > 0) _turn.AddChild(Line("", $"Also ordered: {string.Join(", ", also)}", Ui.Dim, TurnWidth, 14));

        bool fight = Attacking != null;
        var end = Act("CampaignEndTurn", fight ? "End turn and fight" : "End turn", fight ? "attack_move" : "clock", EndTurn,
            fight ? "Your other orders are carried out, then the battle begins (Enter)" : "Carry out this turn's orders and go on two weeks (Enter)", Sim.State.Over ? "The war is over" : null);
        Main(end, 52, 20);
        _turn.AddChild(end);
        _turn.AddChild(Line("", fight ? $"The battle for {NameOf(Attacking!.Target)} opens in real time." : "No battle of yours this turn, unless the enemy attacks.", Ui.Dim, TurnWidth, 13));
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
        Part(V.WaitingFor<BuyGoods>().Count() + V.WaitingFor<SellGoods>().Count() + V.WaitingFor<AcceptOffer>().Count(), "trade", "trades");
        return parts;
    }

    // ---- The turn ----

    /// <summary>Ends the turn, asking first if something would be lost by it (UI_GUIDE.md, section 9).</summary>
    public void EndTurn()
    {
        if (Sim.State.Over) return;
        CancelPick();
        CloseWindows();
        V = Sim.View(Me);
        var lost = new List<(string Icon, string Text)>();
        foreach (var pending in V.Unanswered)
        {
            var def = Data.Events[pending.Event];
            lost.Add(("alert", $"{def.Title}: unanswered, so \"{def.Choices[0].Text}\""));
        }
        if (V.ResearchIdle) lost.Add(("mode_research", "Nothing is being researched: this turn's points are lost"));
        foreach (var offer in V.Lapsing)
            lost.Add((UnitIcon(offer.Unit), $"The offer of {offer.Amount:0} {Data.Game.Units[offer.Unit].Name} lapses"));
        if (lost.Count == 0) { Carry(); return; }
        Ui.Clear(_question.Body);
        _question.Body.AddChild(Ui.Text("End the turn?", 20));
        foreach (var (icon, text) in lost) _question.Body.AddChild(Line(icon, text, Ui.Warn, 340));
        _question.Ask(Attacking != null ? "End turn and fight" : "End turn", "clock", Carry);
    }

    void Carry()
    {
        Sim.EndTurn();
        AudioDirector.Current?.Play("ui_confirm");
        ShowTurn();
    }
}
