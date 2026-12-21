using System.Collections.Generic;
using Godot;

namespace LogRts.Game;

/// <summary>The Sound window, opened from the menu: master, music, voices and effects volume.</summary>
public partial class Hud
{
    ColorRect _soundShade = null!;
    readonly Dictionary<string, (HSlider Slider, Label Value)> _volumes = new();

    public bool SoundOpen => _soundShade.Visible;

    static readonly (string Bus, string Label, string Tip)[] VolumeRows =
    {
        (SoundSettings.Master, "Master", "Everything at once"),
        (SoundSettings.Music, "Music", "The background score"),
        (SoundSettings.Voices, "Voices", "Unit replies and the base announcer"),
        (SoundSettings.Effects, "Effects", "Engines, weapons, explosions, buildings and the interface"),
    };

    void BuildSoundWindow(Control root)
    {
        SoundSettings.Ensure();
        _soundShade = new ColorRect { Color = new Color(0, 0, 0, 0.35f), Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        root.AddChild(_soundShade);
        _soundShade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Back with { A = 0.9f }, 20, 16, new Color(1, 1, 1, 0.85f), Side.Left));
        Pin(panel, _soundShade, 0.5f, 0.5f, 0, 0);
        var column = Ui.Spaced(new VBoxContainer(), 14);
        column.CustomMinimumSize = new Vector2(420, 0);
        panel.AddChild(column);
        column.AddChild(Ui.Text("Sound", 20, Colors.White));

        foreach (var (bus, label, tip) in VolumeRows)
        {
            var row = Ui.Spaced(new HBoxContainer(), 12);
            row.TooltipText = $"{label} volume: {tip}";
            var name = Ui.Text(label, 16, Colors.White);
            name.CustomMinimumSize = new Vector2(90, 0);
            row.AddChild(name);
            var slider = new HSlider
            {
                Name = $"Volume{bus}", MinValue = 0, MaxValue = 100, Step = 5, Value = 100,
                CustomMinimumSize = new Vector2(220, 24), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, FocusMode = Control.FocusModeEnum.None,
                TooltipText = $"{label} volume: {tip}",
            };
            slider.AddThemeStyleboxOverride("slider", new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.22f), ContentMarginTop = 3, ContentMarginBottom = 3 });
            slider.AddThemeStyleboxOverride("grabber_area", new StyleBoxFlat { BgColor = Ui.Accent, ContentMarginTop = 3, ContentMarginBottom = 3 });
            slider.AddThemeStyleboxOverride("grabber_area_highlight", new StyleBoxFlat { BgColor = Ui.Accent, ContentMarginTop = 3, ContentMarginBottom = 3 });
            var value = Ui.Text("100", 16, Ui.Dim);
            value.CustomMinimumSize = new Vector2(40, 0);
            value.HorizontalAlignment = HorizontalAlignment.Right;
            slider.ValueChanged += v =>
            {
                value.Text = $"{v:0}";
                SoundSettings.Set(bus, (float)v / 100);
            };
            // Let go of it and hear what it sounds like.
            slider.DragEnded += _ => AudioDirector.Current?.Preview(bus);
            row.AddChild(slider);
            row.AddChild(value);
            column.AddChild(row);
            _volumes[bus] = (slider, value);
        }

        var buttons = Ui.Spaced(new HBoxContainer(), 10);
        buttons.Alignment = BoxContainer.AlignmentMode.End;
        column.AddChild(buttons);
        var done = Ui.Button("Done", CloseSound, "Back to the menu (Esc)");
        done.Name = "SoundDone";
        done.CustomMinimumSize = new Vector2(110, 36);
        buttons.AddChild(done);
    }

    public void OpenSound()
    {
        foreach (var (bus, (slider, value)) in _volumes)
        {
            slider.SetValueNoSignal(Mathf.Round(SoundSettings.Get(bus) * 100));
            value.Text = $"{slider.Value:0}";
        }
        _soundShade.Visible = true;
    }

    /// <summary>Closes the window and goes back to the menu it came from.</summary>
    public void CloseSound()
    {
        _soundShade.Visible = false;
        _menu.Visible = true;
    }
}
