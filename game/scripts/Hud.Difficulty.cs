using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>The window "Base against base" opens from the menu: how strong the enemy should be, in one line for each level.</summary>
public partial class Hud
{
    ColorRect _levelShade = null!;

    public bool LevelsOpen => _levelShade.Visible;

    void BuildLevelWindow(Control root)
    {
        _levelShade = new ColorRect { Color = new Color(0, 0, 0, 0.35f), Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        root.AddChild(_levelShade);
        _levelShade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Back with { A = 0.9f }, 20, 16, new Color(1, 1, 1, 0.85f), Side.Left));
        Pin(panel, _levelShade, 0.5f, 0.5f, 0, 0);
        var column = Ui.Spaced(new VBoxContainer(), 14);
        column.CustomMinimumSize = new Vector2(560, 0);
        panel.AddChild(column);
        column.AddChild(Ui.Text("Base against base", 20, Colors.White));
        column.AddChild(Ui.Text("How strong should the enemy be?", 16, Ui.Dim));

        // From the one that gives you the most room to the one that gives you the least.
        foreach (var (id, level) in _sim.Data.AiRules.Difficulties.Where(d => d.Value.Menu).OrderBy(d => d.Value.Operations))
        {
            var row = Ui.Spaced(new HBoxContainer(), 14);
            string name = char.ToUpperInvariant(id[0]) + id[1..];
            var button = Ui.Button(name, () => { CloseLevels(); _main.StartSetup("base_vs_base", null, id); }, $"Start a battle against the {name.ToLowerInvariant()} enemy.\n{level.Blurb}");
            button.Name = $"Level{name}";
            button.CustomMinimumSize = new Vector2(100, 40);
            button.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            row.AddChild(button);
            var blurb = Ui.Text(level.Blurb, 15, Colors.White);
            blurb.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            blurb.CustomMinimumSize = new Vector2(420, 0);
            blurb.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(blurb);
            column.AddChild(row);
        }

        var buttons = Ui.Spaced(new HBoxContainer(), 10);
        buttons.Alignment = BoxContainer.AlignmentMode.End;
        column.AddChild(buttons);
        var cancel = Ui.Button("Cancel", () => { CloseLevels(); _menu.Visible = true; }, "Back to the menu (Esc)");
        cancel.Name = "LevelCancel";
        cancel.CustomMinimumSize = new Vector2(110, 36);
        buttons.AddChild(cancel);
    }

    public void OpenLevels() => _levelShade.Visible = true;

    public void CloseLevels() => _levelShade.Visible = false;

    /// <summary>Esc: back to the menu it came from.</summary>
    public void CancelLevels()
    {
        CloseLevels();
        _menu.Visible = true;
    }

    /// <summary>The level the enemy commander is playing at, so that a new battle can keep it.</summary>
    string EnemyLevel => _sim.State.Commanders.Find(c => c.Owner == Owners.Enemy)?.Difficulty ?? "";
}
