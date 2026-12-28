using System;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

// What a battle is about; in one of the campaign also how long is left, and the way out of it.
public partial class Hud
{
    Label? _goalText, _goalTime, _goalHelp, _goalOther;
    Question _retreat = null!;

    public bool RetreatAsked => _retreat.Open;
    public string GoalText => _goalText?.Text ?? "";
    /// <summary>What the goal says of lost bases that don't count; empty when there are none.</summary>
    public string GoalOther => _goalOther is { Visible: true } ? _goalOther.Text : "";
    public void CloseRetreat() => _retreat.Close();
    public void ConfirmRetreat() => _retreat.Accept();

    /// <summary>What a battle outside the campaign is about; nothing for the stress test.</summary>
    string AloneGoal => _sim.State.Setup.Commanders.Count > 0 ? "Destroy the enemy headquarters and keep yours"
        : _sim.State.Outposts > 0 ? "Destroy the enemy outposts"
        : _sim.State.Setup.Operation == "stress_test" ? "" : "Practice: there is no enemy and nothing to win.\nCampaign and battles are in the menu (Esc).";

    void BuildGoal(Control root)
    {
        _retreat = new Question(root, "Retreat");
        if (_sim.State.Setup.Goal == null && AloneGoal == "") return;
        var panel = new PanelContainer { Name = "BattleGoal" };
        Pin(panel, root, 0, 0, Margin, 0);
        var column = Ui.Spaced(new VBoxContainer(), 4);
        panel.AddChild(column);
        // The player's own attack is amber and an enemy's is red, as on the screen before the battle.
        bool defending = _main.War is { PlayerAttacks: false };
        if (defending) panel.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Back with { A = 0.85f }, 12, 8, Ui.Alarm, Side.Left));
        var title = Ui.Text(_sim.State.Setup.Name, 17, defending ? Ui.Alarm : Ui.Accent);
        title.Name = "BattleGoalTitle";
        column.AddChild(title);
        _goalText = Ui.Text("", 15);
        column.AddChild(_goalText);
        if (_sim.State.Setup.Goal == null)
        {
            _goalText.Text = AloneGoal;
            return;
        }
        _goalOther = Ui.Text("", 14, Ui.Dim);
        _goalOther.Visible = false;
        column.AddChild(_goalOther);
        var row = Ui.Spaced(new HBoxContainer(), 8);
        column.AddChild(row);
        row.AddChild(Ui.Picture("clock", 16, Ui.Dim));
        _goalTime = Ui.Text("", 15);
        _goalTime.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(_goalTime);
        if (_main.War is not { } war) return;
        if (defending && war.BattleOperation is { } op)
        {
            var stake = Ui.Text($"If you lose: {BattleStakes.IfLost(war, op)}", 14, Ui.Dim);
            stake.Name = "BattleStake";
            column.AddChild(stake);
        }
        _goalHelp = Ui.Text("", 15, Ui.Health);
        _goalHelp.Name = "BattleHelpTime";
        _goalHelp.Visible = false;
        column.AddChild(_goalHelp);
        var retreat = Ui.Button("Retreat", AskRetreat, "End the battle: it is lost, and what is left of your forces goes back to the campaign");
        retreat.Name = "Retreat";
        retreat.AddThemeFontSizeOverride("font_size", 14);
        row.AddChild(retreat);
    }

    void UpdateGoal()
    {
        if (_goalText == null || _goalTime == null || _sim.State.Setup.Goal is not { } goal) return;
        bool attacking = goal.Attacker == Owners.Player;
        bool raided = goal.Raid > 0 && _sim.State.Setup.PlayerRaided;
        int bases = raided ? _sim.RaidTargetsLeft : 0, keep = _sim.State.RaidTargets - goal.Raid + 1;
        _goalText.Modulate = raided && bases <= keep ? Ui.Warn : Colors.White;
        _goalText.Text = raided ? $"Keep {keep} of your raid targets (forward operating bases): {bases} of {_sim.State.RaidTargets} left"
            : goal.Raid > 0 ? $"Destroy {_sim.RaidLeft} more raid target{(_sim.RaidLeft == 1 ? "" : "s")} (enemy forward operating bases)"
            : attacking ? "Destroy the enemy headquarters" : "Hold your headquarters, or destroy theirs";
        if (_goalOther != null)
        {
            int others = _sim.OtherBasesLost;
            _goalOther.Visible = others > 0;
            _goalOther.Text = $"Also {(raided ? "lost" : "destroyed")}: {others} base{(others == 1 ? " that isn't a raid target" : "s that aren't raid targets")}";
        }
        if (_goalHelp != null)
        {
            var help = _sim.HelpComing(Owners.Player);
            _goalHelp.Visible = help != null;
            if (help != null)
            {
                int until = (int)MathF.Ceiling(help.SecondsLeft);
                _goalHelp.Text = $"Help arrives in {until / 60}:{until % 60:00}: {help.Count} vehicle{(help.Count == 1 ? "" : "s")}";
            }
        }
        if (_sim.SecondsLeft is not { } left) return;
        int seconds = (int)MathF.Ceiling(left);
        _goalTime.Text = $"{seconds / 60}:{seconds % 60:00} {(attacking ? "left" : "to hold")}";
        _goalTime.Modulate = attacking && left < 300 ? Ui.Alarm : attacking && left < 900 ? Ui.Warn : Colors.White;
    }

    void AskRetreat()
    {
        if (_sim.State.Outcome != BattleOutcome.None) return;
        Ui.Clear(_retreat.Body);
        _retreat.Body.AddChild(Ui.Text("Retreat from this battle?", 20));
        string cost = _main.War is { BattleOperation: { } op } war ? BattleStakes.IfLost(war, op) + " " : "";
        var text = Ui.Text($"The battle is lost. {cost}What is left of your forces goes back to the campaign.", 15, Ui.Warn);
        text.Name = "RetreatText";
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        text.CustomMinimumSize = new Vector2(360, 0);
        _retreat.Body.AddChild(text);
        _retreat.Ask("Retreat", "flag", _sim.Withdraw);
    }
}
