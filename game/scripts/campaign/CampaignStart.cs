using System;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

/// <summary>The choice a new campaign starts with: the nation, then the level. The game can open with it, and both layers' menus lead to it.</summary>
public static class CampaignStart
{
    /// <summary>Fills a window's column; <paramref name="start"/> gets the nation's id, the level and whether the war is short. Without <paramref name="cancel"/> there is no way back.</summary>
    public static void Fill(VBoxContainer column, CampaignData data, Action<string, string, bool> start, Action? cancel)
    {
        column.AddChild(Ui.Text("New campaign", 20));
        column.AddChild(Ui.Text("Whose side do you lead?", 16, Ui.Dim));
        var sides = Ui.Spaced(new HBoxContainer(), 10);
        column.AddChild(sides);
        var buttons = data.Nations.Where(n => n.Def.Major).Select((nation, i) =>
        {
            var button = Ui.Button(nation.Def.Name, () => { }, $"Lead {nation.Def.Name}", toggle: true);
            button.Name = $"Nation_{nation.Def.Id}";
            button.CustomMinimumSize = new Vector2(230, 40);
            button.ButtonPressed = i == 0;
            sides.AddChild(button);
            return (button, nation.Def.Id);
        }).ToList();
        var group = new ButtonGroup();
        foreach (var (button, _) in buttons) button.ButtonGroup = group;

        column.AddChild(Ui.Text("How long a war?", 16, Ui.Dim));
        var lengths = Ui.Spaced(new HBoxContainer(), 10);
        column.AddChild(lengths);
        var victory = data.Rules.Victory;
        var length = new ButtonGroup();
        Button Length(string name, string text, int turns, int last)
        {
            var button = Ui.Button(text, () => { }, $"Hold {victory.Keys} key regions for {turns} turns to win.\nAn armistice after turn {last}.", toggle: true);
            button.Name = name;
            button.ButtonGroup = length;
            button.CustomMinimumSize = new Vector2(230, 36);
            lengths.AddChild(button);
            return button;
        }
        Length("WarNormal", "Normal war", victory.Turns, victory.LastTurn).ButtonPressed = true;
        var shortWar = Length("WarShort", "Short war", victory.Short.Turns, victory.Short.LastTurn);

        column.AddChild(Ui.Text("How strong should the enemy be?", 16, Ui.Dim));
        foreach (var (id, level) in data.Ai.Levels)
        {
            var row = Ui.Spaced(new HBoxContainer(), 14);
            string name = char.ToUpperInvariant(id[0]) + id[1..];
            var button = Ui.Button(name, () => start(buttons.First(b => b.button.ButtonPressed).Id, id, shortWar.ButtonPressed), $"Start against the {name.ToLowerInvariant()} enemy.\n{level.Blurb}");
            button.Name = $"CampaignLevel_{id}";
            button.CustomMinimumSize = new Vector2(100, 40);
            row.AddChild(button);
            var blurb = Ui.Text(level.Blurb, 15);
            blurb.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            blurb.CustomMinimumSize = new Vector2(420, 0);
            row.AddChild(blurb);
            column.AddChild(row);
        }

        if (cancel == null) return;
        var foot = Ui.Spaced(new HBoxContainer(), 10);
        foot.Alignment = BoxContainer.AlignmentMode.End;
        column.AddChild(foot);
        var back = Ui.Button("Cancel", cancel, "Back to the menu (Esc)");
        back.Name = "StartCancel";
        back.CustomMinimumSize = new Vector2(110, 36);
        foot.AddChild(back);
    }
}
