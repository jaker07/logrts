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

        bool ranOut = _sim.SecondsLeft <= 0;
        var title = Ui.Text(_sim.State.Outcome switch
        {
            BattleOutcome.Victory when ranOut => "Victory: you held",
            BattleOutcome.Defeat when ranOut => "Defeat: time ran out",
            BattleOutcome.Victory when _sim.State.Setup.Goal is { Raid: > 0 } && _sim.RaidLeft == 0 => "Victory: the forward operating bases are destroyed",
            BattleOutcome.Withdrawn when _main.War != null => "You retreated",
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
        if (_main.War == null) Row("Region", result.RegionControl == "lost" ? "Lost" : "Held");
        if (result.Difficulty != "") Row("Enemy level", char.ToUpperInvariant(result.Difficulty[0]) + result.Difficulty[1..]);
        if (result.EnemyOutposts > 0) Row("Outposts cleared", $"{result.EnemyOutpostsDestroyed} of {result.EnemyOutposts}");
        int damaged = result.Survivors.Count(s => s.Health < 1);
        Row("Surviving units", Count(result.Survivors.GroupBy(s => s.Unit).ToDictionary(g => g.Key, g => g.Count()), Unit) + (damaged == 0 ? "" : $"\n{damaged} need repairs"));
        Row("Units lost", Count(result.UnitsLost, Unit));
        Row("Enemies destroyed", Count(result.EnemyUnitsDestroyed, Unit));
        Row("Buildings built", Count(result.BuildingsBuilt.GroupBy(b => b.Type).ToDictionary(g => g.Key, g => g.Count()), Building)
            + (result.RoadCellsBuilt == 0 ? "" : $"\n{result.RoadCellsBuilt * MapState.CellSize / 1000f:0.0} km of road"));
        Row("Buildings lost", Count(result.BuildingsLost, Building));
        Row("Goods left over", Count(result.LeftoverGoods, id => _sim.Data.Goods[_sim.Data.Good(id)].Name.ToLowerInvariant()));

        if (result.EnemyTimeline.Count > 0) column.AddChild(EnemyAccount(result));

        var path = Ui.Text($"Saved to {file}", color: Ui.Dim);
        path.AddThemeFontSizeOverride("font_size", 13);
        path.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(path);

        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 10);
        column.AddChild(buttons);
        if (_main.War != null)
        {
            var back = Ui.Button("Back to the campaign", _main.ReturnToCampaign, "The turn goes on with what came of this battle");
            back.Name = "ResultCampaign";
            back.CustomMinimumSize = new Vector2(240, 44);
            back.AddThemeStyleboxOverride("normal", Ui.Box(Ui.Accent with { A = 0.32f }, 14, 6, Ui.Accent));
            back.AddThemeStyleboxOverride("hover", Ui.Box(Ui.Accent with { A = 0.55f }, 14, 6, Ui.Accent));
            buttons.AddChild(back);
            return;
        }
        var again = Ui.Button("Play again", () => _main.StartSetup(_sim.State.Setup.Id, _sim.State.Setup.Region.Seed, EnemyLevel == "" ? null : EnemyLevel), "The same setup, map and level of enemy.");
        again.Name = "ResultAgain";
        buttons.AddChild(again);
        buttons.AddChild(Ui.Button("Look at the map", () => _result.Visible = false, "Esc opens the menu to start something else."));
        buttons.AddChild(Ui.Button("Quit", () => GetTree().Quit()));
    }

    /// <summary>What the computer's side did, as a short list with the minute of each move.</summary>
    Control EnemyAccount(BattleResult result)
    {
        var box = Ui.Spaced(new VBoxContainer(), 6);
        box.AddChild(new ColorRect { Color = new Color(1, 1, 1, 0.22f), CustomMinimumSize = new Vector2(0, 1), MouseFilter = Control.MouseFilterEnum.Ignore });
        box.AddChild(Ui.Text("What the enemy was doing", 18, Colors.White));
        var scroll = new ScrollContainer { Name = "EnemyAccount", CustomMinimumSize = new Vector2(0, 190), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        box.AddChild(scroll);
        var list = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("h_separation", 14);
        list.AddThemeConstantOverride("v_separation", 3);
        scroll.AddChild(list);
        foreach (var m in result.EnemyTimeline)
        {
            var at = Ui.Text($"{m.Seconds / 60}:{m.Seconds % 60:00}", 15, Ui.Dim);
            at.CustomMinimumSize = new Vector2(46, 0);
            list.AddChild(at);
            var what = Ui.Text(m.Text, 15, Colors.White);
            what.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            what.CustomMinimumSize = new Vector2(430, 0);
            list.AddChild(what);
        }
        if (result.EnemyRescues > 0)
        {
            var rescued = Ui.Text(result.EnemyRescues == 1 ? "It was given goods once to get out of a hole." : $"It was given goods {result.EnemyRescues} times to get out of a hole.", 14, Ui.Dim);
            rescued.TooltipText = "Rescue: when a stuck commander gets goods from home, so that it can carry on.";
            rescued.MouseFilter = Control.MouseFilterEnum.Stop;
            box.AddChild(rescued);
        }
        return box;
    }

    string Unit(string id) => _sim.Data.Units[_sim.Data.Unit(id)].Name.ToLowerInvariant();
    string Building(string id) => _sim.Data.Buildings[_sim.Data.Building(id)].Name.ToLowerInvariant();

    static string Count(Dictionary<string, int> counts, System.Func<string, string> name) =>
        counts.Count == 0 ? "none" : string.Join(", ", counts.Select(c => $"{c.Value} {name(c.Key)}"));
}
