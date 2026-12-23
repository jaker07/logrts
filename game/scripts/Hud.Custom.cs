using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>The window "Custom battle" opens from the menu: one battle in a region of the theater, with what each side brings.</summary>
public partial class Hud
{
    ColorRect _customShade = null!;
    VBoxContainer _customColumn = null!;
    CustomBattle _custom = new();

    public bool CustomOpen => _customShade.Visible;
    public CustomBattle CustomChoice => _custom;

    void BuildCustomWindow(Control root) => (_customShade, _customColumn) = Widgets.Window(root, "CustomWindow", 620);

    public void OpenCustomWindow()
    {
        _custom = _main.CustomChoice;
        FillCustom();
        _customShade.Visible = true;
        _customShade.MoveToFront();
    }

    /// <summary>Back to the menu it came from.</summary>
    public void CancelCustomWindow()
    {
        _customShade.Visible = false;
        _menu.Visible = true;
    }

    void FillCustom()
    {
        var data = _main.CampaignData;
        Ui.Clear(_customColumn);
        _customColumn.AddChild(Ui.Text("Custom battle", 24));
        var rows = Ui.Spaced(new GridContainer { Columns = 2 }, 10);
        _customColumn.AddChild(rows);
        void Name(string text) => rows.AddChild(Ui.Text(text, 16, Ui.Dim));

        Name("Region");
        var regions = new OptionButton { Name = "CustomRegion", FocusMode = Control.FocusModeEnum.None, TooltipText = "Where the battle is fought. Its ground, industry and fortification are the campaign's." };
        var places = CampaignSim.CustomRegions(data);
        foreach (var region in places)
        {
            regions.AddItem($"{region.Def.Name} ({TerrainName(region.Def.Terrain)}){(region.Def.Key ? ", key region" : "")}");
            if (region.Def.Id == _custom.Region) regions.Select(regions.ItemCount - 1);
        }
        regions.ItemSelected += i => Choose(_custom with { Region = places[(int)i].Def.Id });
        rows.AddChild(regions);

        void Choices<T>(string label, string id, T chosen, Func<T, CustomBattle> with, params (T Value, string Name, string Text, string Tip)[] options)
        {
            Name(label);
            var box = Ui.Spaced(new HBoxContainer(), 8);
            rows.AddChild(box);
            foreach (var (value, name, text, tip) in options)
            {
                var button = Ui.Button(text, () => Choose(with(value)), tip, toggle: true);
                button.Name = $"Custom{id}_{name}";
                button.CustomMinimumSize = new Vector2(100, 34);
                button.ButtonPressed = EqualityComparer<T>.Default.Equals(value, chosen);
                box.AddChild(button);
            }
        }
        Choices("Your nation", "Nation", _custom.Nation, v => _custom with { Nation = v },
            data.Nations.Where(n => n.Def.Major).Select(n => (n.Def.Id, n.Def.Id, n.Def.Name, $"Lead {n.Def.Name}, with its own traits")).ToArray());
        Choices("Operation", "Kind", _custom.Kind, v => _custom with { Kind = v },
            (OperationKind.Offensive, "offensive", "Offensive", "The attacker has to destroy the defender's headquarters in time"),
            (OperationKind.Raid, "raid", "Raid", "A small force goes after forward operating bases"));
        Choices("Your side", "Side", _custom.Attacking, v => _custom with { Attacking = v },
            (true, "attack", "Attack", "You bring the attack"), (false, "defend", "Defend", "The enemy attacks you"));

        var sizes = new[] { CustomSize.Small, CustomSize.Medium, CustomSize.Large }
            .Select(s => (s, s.ToString(), s.ToString(), ArmyWords(s))).ToArray();
        Choices("Your army", "Yours", _custom.Yours, v => _custom with { Yours = v }, sizes);
        Choices("Enemy army", "Enemy", _custom.Enemy, v => _custom with { Enemy = v }, sizes);
        var figures = data.Rules.Operations.Battle;
        Choices("Supply", "Supply", _custom.Supply, v => _custom with { Supply = v },
            (CustomSupply.Poor, "Poor", "Poor", $"Both sides get {figures.LeastSupply:0.##} times the usual goods"),
            (CustomSupply.Normal, "Normal", "Normal", "Both sides get the usual goods"),
            (CustomSupply.Rich, "Rich", "Rich", $"Both sides get {figures.MostSupply:0.##} times the usual goods"));
        Choices("Technology", "Tech", _custom.Tech, v => _custom with { Tech = v },
            (CustomTech.None, "None", "None", "Both sides have only their nation's traits"),
            (CustomTech.Tier1, "Tier1", "Tier 1", "Both sides have every technology of the first tier"),
            (CustomTech.All, "All", "All", "Both sides have every technology"));
        Choices("Enemy level", "Level", _custom.Level, v => _custom with { Level = v },
            data.Ai.Levels.Select(l => (l.Key, l.Key, char.ToUpperInvariant(l.Key[0]) + l.Key[1..], l.Value.Blurb)).ToArray());

        // What the campaign's rules make of the choice: a raid takes only part of each army.
        var sim = CampaignSim.ForCustomBattle(data, _custom);
        var (attackers, defenders) = sim.BattleForces();
        var setup = sim.BattleSetup();
        _customColumn.AddChild(Ui.Text($"{setup.Name}: {setup.Goal!.Minutes:0} minutes", 18));
        var armies = Ui.Spaced(new GridContainer { Columns = 2, Name = "CustomArmies" }, 8);
        _customColumn.AddChild(armies);
        foreach (var (side, units) in new[] { ("You bring", _custom.Attacking ? attackers : defenders), ("Against", _custom.Attacking ? defenders : attackers) })
        {
            armies.AddChild(Ui.Text(side, 16, Ui.Dim));
            var box = Ui.Spaced(new HBoxContainer { Name = side == "Against" ? "CustomAgainst" : "CustomBring" }, 14);
            armies.AddChild(box);
            for (int u = 0; u < units.Length; u++)
            {
                if (units[u] == 0) continue;
                var def = data.Game.Units[u];
                var cell = Ui.Spaced(new HBoxContainer { Name = def.Id, TooltipText = def.Name, MouseFilter = Control.MouseFilterEnum.Stop }, 4);
                cell.AddChild(Ui.Picture(Ui.UnitIcon(def), 20));
                cell.AddChild(Ui.Text(units[u].ToString()));
                box.AddChild(cell);
            }
        }
        var lent = Ui.Text("Each side is also lent supply and repair vehicles and engineers, as in the campaign.", 14, Ui.Dim);
        _customColumn.AddChild(lent);

        var foot = Ui.Spaced(new HBoxContainer(), 10);
        foot.Alignment = BoxContainer.AlignmentMode.End;
        _customColumn.AddChild(foot);
        var back = Ui.Button("Cancel", CancelCustomWindow, "Back to the menu (Esc)");
        back.Name = "CustomCancel";
        back.CustomMinimumSize = new Vector2(110, 36);
        foot.AddChild(back);
        var start = Ui.Button("Start the battle", () => { _customShade.Visible = false; _main.StartCustom(_custom); }, "Fight it now");
        start.Name = "CustomStart";
        start.CustomMinimumSize = new Vector2(200, 40);
        start.AddThemeStyleboxOverride("normal", Ui.Box(Ui.Accent with { A = 0.32f }, 14, 6, Ui.Accent));
        start.AddThemeStyleboxOverride("hover", Ui.Box(Ui.Accent with { A = 0.55f }, 14, 6, Ui.Accent));
        foot.AddChild(start);
    }

    void Choose(CustomBattle choice)
    {
        _custom = choice;
        _main.CustomChoice = choice;
        FillCustom();
    }

    static string TerrainName(string terrain) => terrain == "industrial_mixed" ? "industrial" : terrain;

    string ArmyWords(CustomSize size) => string.Join("\n", _main.CampaignData.Rules.Custom.Armies[size.ToString().ToLowerInvariant()]
        .Select(a => $"{a.Value} × {_sim.Data.Units[_sim.Data.Unit(a.Key)].Name}"));
}
