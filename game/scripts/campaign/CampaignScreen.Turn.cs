using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// Where the turn stops on its way: the screen before a battle, and what comes after it.
public partial class CampaignScreen
{
    Sheet _battle = null!;

    void BuildBattleWindow() => _battle = new Sheet(this, "BattleWindow", 700, BattleContent);

    /// <summary>What the turn has stopped for. It stays until the player has chosen how to go on.</summary>
    void BattleContent(VBoxContainer into)
    {
        if (Sim.BattleOperation is not { } op) return;
        bool ours = Sim.PlayerAttacks, raid = op.Kind == OperationKind.Raid;
        var rules = Data.Rules.Operations.Battle;
        // Which of the two it is has to be clear at a glance: amber for the player's own, red for the enemy's.
        bool key = Data.Theater.Regions[op.Target].Def.Key;
        var head = Banner(into, ours ? "attack_move" : "alert", $"{(ours ? raid ? "Your raid" : "Your attack" : raid ? "Defense against a raid" : "Defense")}{(key ? "  ·  key region" : "")}",
            ours ? $"{(raid ? "Raid on" : "Attack on")} {NameOf(op.Target)}" : $"The enemy {(raid ? "raids" : "attacks")} {NameOf(op.Target)} from {NameOf(op.Region)}", ours ? Ui.Accent : Ui.Alarm, "BattleTitle");
        Explain(head, into, _battle);

        var (attackers, defenders) = Sim.BattleForces();
        var mine = ours ? attackers : defenders;
        void Side(string who, Color color, Control what)
        {
            var row = Ui.Spaced(new HBoxContainer(), 14);
            into.AddChild(row);
            Cell(row, who, 130, color, 16);
            row.AddChild(what);
        }
        Side("You have", Palette.Player.Lightened(0.4f), mine.Sum() == 0 ? Ui.Text("None of your forces is there. You fight with what is lent to every headquarters.", 16) : Vehicles(mine, 20));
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

        var answers = Sim.Answers();
        if (answers != null) HelpRows(into, answers);

        // What is ordered already is set aside.
        BuyRow(into, op.Kind, Sim.BoughtForBattle, V.Own.Money + V.BoughtCost(Sim.BoughtForBattle), Sim.BuyForBattle);

        string goal = raid && !ours ? $"Keep {rules.Depots - rules.DepotsToDestroy + 1} of your {rules.Depots} forward operating bases for {rules.Raid:0} minutes, or destroy the raiding force."
            : raid ? $"Destroy {rules.DepotsToDestroy} of their {rules.Depots} forward operating bases within {rules.Raid:0} minutes, or their headquarters."
            : ours ? $"Destroy the enemy headquarters within {rules.Attack:0} minutes." : $"Hold your headquarters for {rules.Defense:0} minutes, or destroy theirs.";
        Side("To win", Ui.Dim, Ui.Text(goal, 16));
        Side("If you win", Ui.Dim, Ui.Text(raid ? ours ? "Their industry and roads there are damaged." : $"The industry and roads in {NameOf(op.Target)} aren't damaged." : ours ? $"{NameOf(op.Target)} is yours." : $"You keep {NameOf(op.Target)}.", 16));
        Side("If you lose", Ui.Dim, Ui.Text(LossOf(op), 16, ours ? null : Ui.Alarm));
        into.AddChild(Line("", "Vehicles you lose are lost to the campaign, and those that survive come back to it. You can retreat at any time.", Ui.Dim, 680, 14));

        var bottom = Ui.Spaced(new HBoxContainer(), 12);
        bottom.Alignment = BoxContainer.AlignmentMode.End;
        into.AddChild(bottom);
        if (answers != null)
        {
            var back = Act("BattleFallBack", raid ? "Let them through" : "Fall back", "flag", () => AskFallBack(answers), raid ? "No battle: the raiders do their damage and leave" : "No battle: the region goes to the enemy, and your forces there leave it whole", answers.FallBackRefusal);
            back.CustomMinimumSize = new Vector2(0, 48);
            bottom.AddChild(back);
        }
        var auto = Act("BattleAuto", "Let the computer decide it", "", () => AfterBattle(() => Sim.EndBattle(null)), "Worked out at once from strength, supply and ground, without a battle");
        auto.CustomMinimumSize = new Vector2(0, 48);
        bottom.AddChild(auto);
        var fight = Act("BattleFight", "Fight the battle", "attack_move", () => _main.StartBattle(Sim), "Lead your forces in real time");
        Main(fight, 48, 20);
        fight.CustomMinimumSize = new Vector2(220, 48);
        bottom.AddChild(fight);
    }

    /// <summary>What a lost battle costs, for its screen and for the question before a retreat.</summary>
    string LossOf(OperationStore op) => BattleStakes.IfLost(Sim, op);

    /// <summary>Who could still come to a region under attack: pressed, they are on their way. They reach the battle some time after it has begun.</summary>
    void HelpRows(VBoxContainer into, BattleAnswers answers)
    {
        var box = Ui.Spaced(new VBoxContainer { Name = "BattleHelp" }, 5);
        into.AddChild(box);
        box.AddChild(Ui.Text("Send help", 18));
        Intro(box, $"Forces next door and your reserves can come. They arrive {answers.Minutes:0} minutes after the battle has begun, so what is there now has to hold until then.{(answers.Kind == OperationKind.Raid ? " Most raids are over before that." : "")}", 680);
        void Answer(IReadOnlyList<int> forces, int[] reserves)
        {
            if (Sim.Answer(forces, reserves) is { } refusal) Message(refusal);
            Changed();
        }
        Button Choice(string name, bool on, string tooltip, string? refusal, Action pressed)
        {
            var b = Act(name, on ? "Coming" : "Send", on ? "check" : "plus", pressed, tooltip, refusal);
            b.ToggleMode = true;
            b.SetPressedNoSignal(on);
            b.CustomMinimumSize = new Vector2(110, 0);
            return b;
        }
        foreach (var option in answers.Forces)
        {
            bool on = answers.SentForces.Contains(option.Force);
            var row = Ui.Spaced(new HBoxContainer(), 12);
            box.AddChild(row);
            row.AddChild(Choice($"Help{option.Force}", on, on ? "Press again to leave it where it is" : $"Send the force in {NameOf(option.Region)}. It stays in {NameOf(answers.Region)} if you hold it, and otherwise what is left goes back", option.Refusal,
                () => Answer(on ? answers.SentForces.Where(f => f != option.Force).ToList() : answers.SentForces.Append(option.Force).ToList(), answers.SentReserves)));
            Cell(row, NameOf(option.Region), 130, option.Refusal == null ? null : Ui.Dim, 15);
            row.AddChild(Vehicles(option.Units));
            row.AddChild(Ui.Text(option.Refusal ?? $"{option.Strength:0} strength", 14, Ui.Dim));
        }
        if (answers.Reserves.Sum() == 0 || answers.ReservesRefusal != null)
        {
            box.AddChild(Line("", answers.ReservesRefusal ?? "You have no reserves at home.", Ui.Dim, 0, 14));
        }
        else
        {
            bool all = answers.SentReserves.SequenceEqual(answers.Reserves);
            var row = Ui.Spaced(new HBoxContainer(), 12);
            box.AddChild(row);
            row.AddChild(Choice("HelpReserves", all, all ? "Press again to keep them at home" : "Send all your reserves", null, () => Answer(answers.SentForces, all ? new int[answers.Reserves.Length] : (int[])answers.Reserves.Clone())));
            Cell(row, "Reserves", 130);
            // One kind at a time, too.
            var kinds = Ui.Spaced(new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }, 4);
            row.AddChild(kinds);
            for (int u = 0; u < answers.Reserves.Length; u++)
            {
                if (answers.Reserves[u] == 0) continue;
                int unit = u;
                bool on = answers.SentReserves[u] > 0;
                var kind = Act($"HelpReserve_{Data.Game.Units[u].Id}", $"{answers.Reserves[u]}", UnitIcon(u), () =>
                {
                    var send = (int[])answers.SentReserves.Clone();
                    send[unit] = on ? 0 : answers.Reserves[unit];
                    Answer(answers.SentForces, send);
                }, $"{Data.Game.Units[u].Name}: {answers.Reserves[u]} in reserve{(on ? ", on their way" : "")}");
                kind.ToggleMode = true;
                kind.SetPressedNoSignal(on);
                kinds.AddChild(kind);
            }
        }
        float now = Sim.HoldChance(Array.Empty<int>(), new int[Data.Game.Units.Count]), then = Sim.HoldChance(answers.SentForces, answers.SentReserves);
        bool sent = answers.SentForces.Count > 0 || answers.SentReserves.Sum() > 0;
        var odds = Line("attack_move", $"Chance to hold if the computer decides it: {now * 100:0}%{(sent ? $", with this help {then * 100:0}%" : " without help")}", OddsColor(sent ? then : now), 680, 15);
        odds.Name = "HoldChance";
        box.AddChild(odds);
    }

    void AskFallBack(BattleAnswers answers)
    {
        bool raid = answers.Kind == OperationKind.Raid;
        string where = NameOf(answers.Region);
        Ui.Clear(_question.Body);
        _question.Body.AddChild(Ui.Text(raid ? "Let the raiders through?" : $"Give up {where}?", 20));
        _question.Body.AddChild(Line("alert", BattleStakes.IfLost(Sim, Sim.BattleOperation!), Ui.Warn, 340));
        if (!raid) _question.Body.AddChild(Line("arrow", answers.Refuge >= 0 ? $"Your forces there fall back to {NameOf(answers.Refuge)}, without losses." : "None of your forces is there to fall back.", null, 340));
        _question.Ask(raid ? "Let them through" : "Fall back", "flag", () => AfterBattle(() => { if (Sim.FallBack() is { } refusal) Message(refusal); }));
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
        if (Untold() != null) _news.Show();
        else if (Sim.State.Battle != null) _battle.Show();
        else if (Sim.State.Over) _end.Show();
        else _reports.Show();
    }
}
