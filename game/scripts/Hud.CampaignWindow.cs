using Godot;
using FileAccess = Godot.FileAccess;

namespace LogRts.Game;

/// <summary>The window "Campaign" opens from the menu: take up the saved one, or start another.</summary>
public partial class Hud
{
    ColorRect _campaignShade = null!;
    VBoxContainer _campaignColumn = null!;

    public bool CampaignWindowOpen => _campaignShade.Visible;

    void BuildCampaignWindow(Control root) => (_campaignShade, _campaignColumn) = Widgets.Window(root, "CampaignWindow", 560);

    public void OpenCampaignWindow()
    {
        Ui.Clear(_campaignColumn);
        CampaignStart.Fill(_campaignColumn, _main.CampaignData, (nation, level) => _main.NewCampaign(nation, level), CancelCampaignWindow);
        foreach (var (name, text, path, autosave) in new[]
        {
            ("CampaignContinue", "Continue the saved campaign", _main.CampaignPath, false),
            ("CampaignContinueAuto", "Continue from the autosave", _main.AutosavePath, true),
        })
        {
            if (!FileAccess.FileExists(path)) continue;
            var button = Ui.Button(text, () => { _campaignShade.Visible = false; _main.LoadCampaign(autosave); });
            button.Name = name;
            _campaignColumn.AddChild(button);
        }
        _campaignShade.Visible = true;
        _campaignShade.MoveToFront();
    }

    /// <summary>Back to the menu it came from.</summary>
    public void CancelCampaignWindow()
    {
        _campaignShade.Visible = false;
        _menu.Visible = true;
    }
}
