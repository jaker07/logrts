using System;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

/// <summary>The choice a new campaign starts with: the nation, then the level. Both layers' menus open it.</summary>
public static class CampaignStart
{
    /// <summary>Fills a window's column; <paramref name="start"/> gets the nation's id and the level.</summary>
    public static void Fill(VBoxContainer column, CampaignData data, Action<string, string> start, Action cancel)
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

        column.AddChild(Ui.Text("How strong should the enemy be?", 16, Ui.Dim));
        foreach (var (id, level) in data.Ai.Levels)
        {
            var row = Ui.Spaced(new HBoxContainer(), 14);
            string name = char.ToUpperInvariant(id[0]) + id[1..];
            var button = Ui.Button(name, () => start(buttons.First(b => b.button.ButtonPressed).Id, id), $"Start against the {name.ToLowerInvariant()} enemy.\n{level.Blurb}");
            button.Name = $"CampaignLevel_{id}";
            button.CustomMinimumSize = new Vector2(100, 40);
            row.AddChild(button);
            var blurb = Ui.Text(level.Blurb, 15);
            blurb.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            blurb.CustomMinimumSize = new Vector2(420, 0);
            row.AddChild(blurb);
            column.AddChild(row);
        }

        var foot = Ui.Spaced(new HBoxContainer(), 10);
        foot.Alignment = BoxContainer.AlignmentMode.End;
        column.AddChild(foot);
        var back = Ui.Button("Cancel", cancel, "Back to the menu (Esc)");
        back.Name = "StartCancel";
        back.CustomMinimumSize = new Vector2(110, 36);
        foot.AddChild(back);
    }
}
