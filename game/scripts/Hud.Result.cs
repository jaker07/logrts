using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;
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
        CloseSuggest();
        _result?.QueueFree();
        _result = new PanelContainer();
        // As opaque as a window: the names in the world would read through it.
        _result.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Back with { A = 0.93f }, 20, 16, new Color(1, 1, 1, 0.85f), Side.Left));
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
            BattleOutcome.Victory when _sim.State.Setup is { PlayerRaided: true, Goal.Raid: > 0 } && _sim.RaidersLeft == 0 => "Victory: the raiding force is destroyed",
            BattleOutcome.Defeat when _sim.State.Setup is { PlayerRaided: true, Goal.Raid: > 0 } && _sim.RaidLeft == 0 => "Defeat: your forward operating bases are destroyed",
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
        void Row(string name, Control value)
        {
            rows.AddChild(Ui.Text(name, color: Ui.Dim));
            rows.AddChild(value);
        }
        Control Words(string text) => Ui.Text(text);
        // Icons with counts; the name is in the tooltip. The cells are named for the in-game test.
        Control Counts(string row, IEnumerable<(string Id, string Name, Control Picture, string Count)> cells)
        {
            var box = new HFlowContainer { Name = "Result" + row, CustomMinimumSize = new Vector2(380, 0) };
            box.AddThemeConstantOverride("h_separation", 16);
            box.AddThemeConstantOverride("v_separation", 4);
            foreach (var c in cells)
            {
                var cell = Ui.Spaced(new HBoxContainer { Name = c.Id, TooltipText = c.Name, MouseFilter = Control.MouseFilterEnum.Stop }, 4);
                cell.AddChild(c.Picture);
                cell.AddChild(Ui.Text(c.Count));
                box.AddChild(cell);
            }
            if (box.GetChildCount() == 0) box.AddChild(Ui.Text("none", color: Ui.Dim));
            return box;
        }
        IEnumerable<(string, string, Control, string)> Units(IEnumerable<KeyValuePair<string, int>> counts) => counts.Select(c =>
        {
            var def = _sim.Data.Units[_sim.Data.Unit(c.Key)];
            return (c.Key, def.Name, (Control)Ui.Picture(Ui.UnitIcon(def), 20), c.Value.ToString());
        });
        IEnumerable<(string, string, Control, string)> Buildings(IEnumerable<KeyValuePair<string, int>> counts) => counts.Select(c =>
        {
            var def = _sim.Data.Buildings[_sim.Data.Building(c.Key)];
            // The product in the corner of a shared icon reaches past it.
            var holder = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            holder.AddThemeConstantOverride("margin_right", def.Recipe == null ? 0 : 10);
            holder.AddChild(BuildingPicture(def, 22));
            return (c.Key, def.Name, (Control)holder, c.Value.ToString());
        });

        Row("Time", Words($"{result.Seconds / 60}:{result.Seconds % 60:00}"));
        if (_main.War == null) Row("Region", Words(result.RegionControl == "lost" ? "Lost" : "Held"));
        if (result.Difficulty != "") Row("Enemy level", Words(char.ToUpperInvariant(result.Difficulty[0]) + result.Difficulty[1..]));
        if (result.EnemyOutposts > 0) Row("Outposts cleared", Words($"{result.EnemyOutpostsDestroyed} of {result.EnemyOutposts}"));
        var survivors = Units(result.Survivors.GroupBy(s => s.Unit).ToDictionary(g => g.Key, g => g.Count()));
        int damaged = result.Survivors.Count(s => s.Health < 1);
        if (damaged > 0) survivors = survivors.Append(("Damaged", "Damaged: they need repairs", Ui.Picture("wrench", 18, Ui.Warn), damaged.ToString()));
        Row("Surviving units", Counts("Survivors", survivors));
        Row("Units lost", Counts("Lost", Units(result.UnitsLost)));
        Row("Enemies destroyed", Counts("Destroyed", Units(result.EnemyUnitsDestroyed)));
        var built = Buildings(result.BuildingsBuilt.GroupBy(b => b.Type).ToDictionary(g => g.Key, g => g.Count()));
        if (result.RoadCellsBuilt > 0) built = built.Append(("Road", "Road", Ui.Picture("road", 20), $"{result.RoadCellsBuilt * MapState.CellSize / 1000f:0.0} km"));
        Row("Buildings built", Counts("Built", built));
        Row("Buildings lost", Counts("BuildingsLost", Buildings(result.BuildingsLost)));
        Row("Goods left over", Counts("Goods", result.LeftoverGoods.Select(c =>
        {
            int good = _sim.Data.Good(c.Key);
            return (c.Key, _sim.Data.Goods[good].Name, (Control)GoodPicture(good, 20), c.Value.ToString());
        })));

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
        if (_sim.State.Setup.Id == CampaignSim.CustomId)
        {
            var replay = Ui.Button("Play again", _main.ReplayCustom, "The same battle, from its start.");
            replay.Name = "ResultAgain";
            buttons.AddChild(replay);
            buttons.AddChild(Ui.Button("Look at the map", () => _result.Visible = false, "Esc opens the menu."));
            var menu = Ui.Button("Back to the menu", () => { _result.Visible = false; _menu.Visible = true; }, "Start another battle or a campaign");
            menu.Name = "ResultMenu";
            buttons.AddChild(menu);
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

}
