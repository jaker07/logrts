using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

// The screen shown when a battle ends.
public partial class Hud
{
    PanelContainer? _result;

    public bool ResultShown => _result is { Visible: true };

    public void ShowResult(BattleResult result, string file)
    {
        _menu.Visible = false;
        CloseCompany();
        _result?.QueueFree();
        _result = new PanelContainer();
        Pin(_result, _root, 0.5f, 0.5f, 0, 0);
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(520, 0) };
        column.AddThemeConstantOverride("separation", 8);
        _result.AddChild(column);

        var title = Ui.Text(_sim.State.Outcome switch
        {
            BattleOutcome.Victory => _sim.State.EnemyHeadquarters ? "Victory: the enemy headquarters fell" : "Victory: every outpost cleared",
            BattleOutcome.Defeat => _sim.State.EnemyHeadquarters ? "Defeat: your headquarters fell" : "Defeat: the headquarters is lost",
            _ => "Battle ended",
        });
        title.AddThemeFontSizeOverride("font_size", 26);
        column.AddChild(title);

        var rows = new GridContainer { Columns = 2 };
        rows.AddThemeConstantOverride("h_separation", 24);
        column.AddChild(rows);
        void Row(string name, string value)
        {
            rows.AddChild(Ui.Text(name, color: Ui.Dim));
            var v = Ui.Text(value);
            v.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            v.CustomMinimumSize = new Vector2(320, 0);
            rows.AddChild(v);
        }

        Row("Time", $"{result.Seconds / 60}:{result.Seconds % 60:00}");
        Row("Region", result.RegionControl == "lost" ? "Lost" : "Held");
        if (result.EnemyOutposts > 0) Row("Outposts cleared", $"{result.EnemyOutpostsDestroyed} of {result.EnemyOutposts}");
        int damaged = result.Survivors.Count(s => s.Health < 1);
        Row("Surviving units", Count(result.Survivors.GroupBy(s => s.Unit).ToDictionary(g => g.Key, g => g.Count()), Unit) + (damaged == 0 ? "" : $"\n{damaged} need repairs"));
        Row("Units lost", Count(result.UnitsLost, Unit));
        Row("Enemies destroyed", Count(result.EnemyUnitsDestroyed, Unit));
        Row("Buildings built", Count(result.BuildingsBuilt.GroupBy(b => b.Type).ToDictionary(g => g.Key, g => g.Count()), Building)
            + (result.RoadCellsBuilt == 0 ? "" : $"\n{result.RoadCellsBuilt * MapState.CellSize / 1000f:0.0} km of road"));
        Row("Buildings lost", Count(result.BuildingsLost, Building));
        Row("Goods left over", Count(result.LeftoverGoods, id => _sim.Data.Goods[_sim.Data.Good(id)].Name.ToLowerInvariant()));

        var path = Ui.Text($"Saved to {file}", color: Ui.Dim);
        path.AddThemeFontSizeOverride("font_size", 13);
        path.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(path);

        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 10);
        column.AddChild(buttons);
        buttons.AddChild(Ui.Button("Play again", () => _main.StartSetup(_sim.State.Setup.Id, _sim.State.Setup.Region.Seed), "The same setup and map."));
        buttons.AddChild(Ui.Button("Look at the map", () => _result.Visible = false, "Esc opens the menu to start something else."));
        buttons.AddChild(Ui.Button("Quit", () => GetTree().Quit()));
    }

    string Unit(string id) => _sim.Data.Units[_sim.Data.Unit(id)].Name.ToLowerInvariant();
    string Building(string id) => _sim.Data.Buildings[_sim.Data.Building(id)].Name.ToLowerInvariant();

    static string Count(Dictionary<string, int> counts, System.Func<string, string> name) =>
        counts.Count == 0 ? "none" : string.Join(", ", counts.Select(c => $"{c.Value} {name(c.Key)}"));
}
