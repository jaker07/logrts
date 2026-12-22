using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

/// <summary>The campaign on screen: the theater map, and above it the turn and the button that ends it (PHASE4.md, A5).</summary>
public partial class CampaignScreen : CanvasLayer
{
    /// <summary>Height kept clear of the map for the panel at the top.</summary>
    public const float Top = 56;

    public CampaignSim Sim { get; }
    public TheaterView View { get; private set; } = null!;
    Label _turn = null!;

    public CampaignScreen(CampaignSim sim) => Sim = sim;

    public override void _Ready()
    {
        var root = new Control { Theme = Ui.MakeTheme(), MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(root);
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        View = new TheaterView(Sim);
        root.AddChild(View);
        View.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var panel = new PanelContainer { Name = "CampaignTop" };
        root.AddChild(panel);
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
        panel.GrowHorizontal = Control.GrowDirection.Both;
        var row = Ui.Spaced(new HBoxContainer(), 16);
        panel.AddChild(row);
        _turn = Ui.Text("", 18);
        _turn.Name = "CampaignTurn";
        _turn.CustomMinimumSize = new Vector2(230, 0); // so that the button stays put as the date changes
        row.AddChild(_turn);
        var end = Ui.Button("End turn", EndTurn, "Carry out this turn's orders and go on two weeks");
        end.Name = "CampaignEndTurn";
        row.AddChild(end);
        Refresh();
    }

    void EndTurn()
    {
        Sim.EndTurn();
        Refresh();
    }

    void Refresh()
    {
        _turn.Text = $"Turn {Sim.State.Turn + 1}  ·  {Sim.DateText}";
        View.Redraw();
    }
}
