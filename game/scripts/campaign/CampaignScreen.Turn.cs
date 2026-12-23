using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// What this turn holds and the button that ends it, the screen before a battle, and the window that explains the war.
public partial class CampaignScreen
{
    const float TurnWidth = 300;

    VBoxContainer _turn = null!;
    Sheet _battle = null!, _guide = null!;

    void BuildTurn()
    {
        var panel = new PanelContainer { Name = "TurnPanel" };
        panel.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Back with { A = 0.85f }, 14, 12, new Color(1, 1, 1, 0.85f), Side.Left));
        Widgets.Pin(panel, _root, 1, 1, 12, Bottom + 12);
        _turn = Ui.Spaced(new VBoxContainer(), 8);
        _turn.CustomMinimumSize = new Vector2(TurnWidth, 0);
        panel.AddChild(_turn);
        _battle = new Sheet(this, "BattleWindow", 700, BattleContent);
        _guide = new Sheet(this, "GuideWindow", 640, GuideContent);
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
            string text = plan.Kind == OperationKind.Buildup ? $"Build up {NameOf(plan.From)}" : $"{(plan.Kind == OperationKind.Raid ? "Raid" : "Attack")} {NameOf(plan.Target)} from {NameOf(plan.From)}";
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

    // ---- Before a battle ----

    /// <summary>What the turn has stopped for. It stays until the player has chosen how to go on.</summary>
    void BattleContent(VBoxContainer into)
    {
        if (Sim.BattleOperation is not { } op) return;
        bool ours = Sim.PlayerAttacks, raid = op.Kind == OperationKind.Raid;
        var rules = Data.Rules.Operations.Battle;
        var title = Line("attack_move", ours ? $"{(raid ? "Raid on" : "Attack on")} {NameOf(op.Target)}" : $"The enemy {(raid ? "raids" : "attacks")} {NameOf(op.Target)}", ours ? Ui.Accent : Ui.Alarm, 0, 26);
        title.Name = "BattleTitle";
        into.AddChild(title);

        var (attackers, defenders) = Sim.BattleForces();
        var mine = ours ? attackers : defenders;
        void Side(string who, Color color, Control what)
        {
            var row = Ui.Spaced(new HBoxContainer(), 14);
            into.AddChild(row);
            Cell(row, who, 130, color, 16);
            row.AddChild(what);
        }
        Side("You have", Palette.Player.Lightened(0.4f), Vehicles(mine, 20));
        int there = ours ? op.Target : op.Region;
        float seen = V.Seen(there).Strength;
        Side("They have", Palette.Enemy.Lightened(0.35f), Ui.Text(raid && !ours ? $"A raiding force of up to {Data.Rules.Operations.Raid.Vehicles} armed vehicles"
            : V.Seen(there).Turn < 0 || seen <= 0 ? "Nobody has seen how much" : raid ? "Part of the garrison, about " + $"{seen * Data.Rules.Operations.Raid.Met:0} strength"
            : $"About {seen:0} strength, against your {mine.Select((n, u) => n * V.StrengthOf(u)).Sum():0}", 16));

        var theirs = V.EnemySupply();
        Side("Your supply", Ui.Dim, SupplyRow(V.OwnSupply(), "BattleSupplyOwn", false));
        Side("Their supply", Ui.Dim, SupplyRow(theirs, "BattleSupplyEnemy", true));
        Side("Your technology", Ui.Dim, TechRow(V.BattleTechs(), "BattleTechOwn"));
        Side("Their technology", Ui.Dim, TechRow(V.KnownTechs(theirs.Nation), "BattleTechEnemy"));

        // What is ordered already is set aside.
        BuyRow(into, op.Kind, Sim.BoughtForBattle, V.Own.Money + V.BoughtCost(Sim.BoughtForBattle), Sim.BuyForBattle);

        string goal = raid && !ours ? $"Keep {rules.Depots - rules.DepotsToDestroy + 1} of your {rules.Depots} forward operating bases for {rules.Raid:0} minutes, or destroy the raiding force."
            : raid ? $"Destroy {rules.DepotsToDestroy} of their {rules.Depots} forward operating bases within {rules.Raid:0} minutes, or their headquarters."
            : ours ? $"Destroy the enemy headquarters within {rules.Attack:0} minutes." : $"Hold your headquarters for {rules.Defense:0} minutes, or destroy theirs.";
        Side("To win", Ui.Dim, Ui.Text(goal, 16));
        Side("If you win", Ui.Dim, Ui.Text(raid ? ours ? "Their industry and roads there are damaged." : $"The industry and roads in {NameOf(op.Target)} aren't damaged." : ours ? $"{NameOf(op.Target)} is yours." : $"You keep {NameOf(op.Target)}.", 16));
        into.AddChild(Line("", "Vehicles you lose are lost to the campaign, and those that survive come back to it. You can retreat at any time.", Ui.Dim, 680, 14));

        var bottom = Ui.Spaced(new HBoxContainer(), 12);
        bottom.Alignment = BoxContainer.AlignmentMode.End;
        into.AddChild(bottom);
        var auto = Act("BattleAuto", "Let the computer decide it", "", () => AfterBattle(() => Sim.EndBattle(null)), "Worked out at once from strength, supply and ground, without a battle");
        auto.CustomMinimumSize = new Vector2(0, 48);
        bottom.AddChild(auto);
        var fight = Act("BattleFight", "Fight the battle", "attack_move", () => _main.StartBattle(Sim), "Lead your forces in real time");
        Main(fight, 48, 20);
        fight.CustomMinimumSize = new Vector2(220, 48);
        bottom.AddChild(fight);
    }

    /// <summary>What arrives in a minute, by the way it comes. Each good's tooltip says it in words.</summary>
    /// <param name="atMost">Only what the map says could come.</param>
    Control SupplyRow(BattleSupply supply, string name, bool atMost)
    {
        var row = Ui.Spaced(new HBoxContainer(), 5);
        row.Name = name;
        if (atMost) row.AddChild(Ui.Text("At most", 15, Ui.Dim));
        for (int e = 0; e < supply.Entries.Count; e++)
        {
            string kind = supply.Entries[e].Kind, way = kind == "port" ? "by sea" : "by " + kind;
            var picture = Ui.Picture(kind == "port" ? "map_port" : kind, 18, Ui.Dim);
            picture.MouseFilter = Control.MouseFilterEnum.Stop;
            picture.TooltipText = $"What comes {way}, a minute";
            row.AddChild(picture);
            foreach (int g in Enumerable.Range(0, supply.Rate.Length).Where(g => supply.Rate[g] > 0 && supply.By[g] == e).OrderByDescending(g => supply.Rate[g]))
            {
                var good = Ui.Spaced(new HBoxContainer(), 3);
                good.MouseFilter = Control.MouseFilterEnum.Stop;
                good.TooltipText = $"{GoodName(g)}: {(atMost ? "at most " : "")}{supply.Rate[g]:0} a minute {way}"
                    + (atMost ? "\nFrom their roads, rail and ports on the map. What they have in stock isn't known." : "");
                good.AddChild(Ui.Picture(GoodIcon(g), 16));
                good.AddChild(Ui.Text($"{supply.Rate[g]:0} ", 15));
                row.AddChild(good);
            }
        }
        if (!atMost) row.AddChild(Ui.Text("a minute", 15, Ui.Dim));
        return row;
    }

    /// <summary>The technologies that count in the battle, by name.</summary>
    Control TechRow(IEnumerable<int> techs, string name)
    {
        var list = techs.Select(t => Data.Game.Techs[t]).ToList();
        var label = Ui.Text(list.Count == 0 ? "None that is known" : string.Join(", ", list.Select(t => t.Name)), 15);
        label.Name = name;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(550, 0);
        label.MouseFilter = Control.MouseFilterEnum.Stop;
        label.TooltipText = string.Join("\n", list.Select(t => $"{t.Name}: {t.Text}"));
        return label;
    }

    /// <summary>Goes on with the turn once a battle is decided, and shows what comes next: another battle, or how the turn went.</summary>
    void AfterBattle(Action decide)
    {
        decide();
        ShowTurn();
    }

    /// <summary>Shows where the turn has got to: a battle, the end of the war or the turn report.</summary>
    public void ShowTurn()
    {
        CloseWindows();
        V = Sim.View(Me);
        _main.Autosave();
        Refresh();
        if (Sim.State.Battle != null) _battle.Show();
        else if (Sim.State.Over) _end.Show();
        else _reports.Show();
    }

    // ---- How it is played ----

    void GuideContent(VBoxContainer into)
    {
        Title(into, "help", "How the war is played", _guide);
        var victory = Sim.Victory;
        void Part(string icon, string heading, string text)
        {
            var row = Ui.Spaced(new HBoxContainer(), 14);
            into.AddChild(row);
            var picture = Ui.Picture(icon, 26, Ui.Accent);
            picture.CustomMinimumSize = new Vector2(56, 0);
            row.AddChild(picture);
            var column = Ui.Spaced(new VBoxContainer(), 1);
            row.AddChild(column);
            column.AddChild(Ui.Text(heading, 17));
            var label = Ui.Text(text, 15, Ui.Dim);
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.CustomMinimumSize = new Vector2(560, 0);
            column.AddChild(label);
        }
        Part("map_key", "The goal", $"Hold {victory.Keys} of the regions marked with a star for {victory.Turns} turns in a row. You lose if the enemy does it first, or if your war support falls to 0. After turn {victory.LastTurn} an armistice gives the war to whoever holds more of them.");
        Part("attack_move", "Battles", "Right-click an enemy region next to your forces to attack it. When you end the turn, the battle opens and you fight it in real time. If the enemy attacks you, you defend the same way. You can leave any battle to the computer.");
        Part("unit_main_battle_tank", "Forces", "The forces you send are the ones you command in the battle. New vehicles wait at home until you send them to a region of yours.");
        Part("mode_economy", "Economy", "Battles burn fuel and ammunition, and plants need steel and electronics. Buy what runs short at the market, and build up your industry.");
        Part("clock", "Turns", "A turn is two weeks. Your orders are carried out when you end it; until then you can take them back.");
    }
}
