using Godot;

namespace LogRts.Game;

/// <summary>The Sound window, opened from the menu.</summary>
public partial class Hud
{
    SoundWindow _sound = null!;

    public bool SoundOpen => _sound.IsOpen;
    void BuildSoundWindow(Control root) => _sound = new SoundWindow(root, () => _menu.Visible = true);
    public void OpenSound() => _sound.Open();
    /// <summary>Closes the window and goes back to the menu it came from.</summary>
    public void CloseSound() => _sound.Close();
}
