using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

/// <summary>What the game opens with when there is no campaign to go on with: the choice of a new one, before the map of the theater.</summary>
public partial class StartScreen : CanvasLayer
{
    readonly Main _main;
    readonly string _notice;

    /// <param name="notice">Why the last campaign isn't on screen; empty when there is none.</param>
    public StartScreen(Main main, string notice) { _main = main; _notice = notice; }

    public override void _Ready()
    {
        var root = new Control { Theme = Ui.MakeTheme(), MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(root);
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        // Only a picture: the shade of the window takes every click.
        var map = new TheaterView(CampaignSim.New(_main.CampaignData, 1, "west", "normal"));
        root.AddChild(map);
        map.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var (shade, column) = Widgets.Window(root, "StartWindow", 560);
        shade.Color = new Color(0, 0, 0, 0.6f);
        if (_notice != "")
        {
            var notice = Ui.Text(_notice, 16, Ui.Warn);
            notice.Name = "StartNotice";
            notice.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            notice.CustomMinimumSize = new Vector2(560, 0);
            column.AddChild(notice);
        }
        CampaignStart.Fill(column, _main.CampaignData, _main.NewCampaign, null);
        var foot = Ui.Spaced(new HBoxContainer(), 10);
        foot.Alignment = BoxContainer.AlignmentMode.End;
        column.AddChild(foot);
        void Item(string name, string text, System.Action action, string tooltip)
        {
            var button = Ui.Button(text, action, tooltip);
            button.Name = name;
            button.CustomMinimumSize = new Vector2(110, 36);
            foot.AddChild(button);
        }
        Item("StartBattles", "Single battles", _main.OpenBattles, "Custom battle, base against base, or practice, outside a campaign");
        Item("StartQuit", "Quit", () => GetTree().Quit(), "Leave the game");
        shade.Visible = true;
    }
}
