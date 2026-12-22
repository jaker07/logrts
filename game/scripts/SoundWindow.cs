using System.Collections.Generic;
using Godot;

namespace LogRts.Game;

/// <summary>The Sound window, opened from a menu: master, music, voices and effects volume.</summary>
public sealed class SoundWindow
{
    static readonly (string Bus, string Label, string Tip)[] VolumeRows =
    {
        (SoundSettings.Master, "Master", "Everything at once"),
        (SoundSettings.Music, "Music", "The background score"),
        (SoundSettings.Voices, "Voices", "Unit replies and the base announcer"),
        (SoundSettings.Effects, "Effects", "Engines, weapons, explosions, buildings and the interface"),
    };

    readonly ColorRect _shade;
    readonly Dictionary<string, (HSlider Slider, Label Value)> _volumes = new();
    readonly System.Action _closed;

    public bool IsOpen => _shade.Visible;

    /// <param name="closed">Where to go back to: the menu it came from.</param>
    public SoundWindow(Control root, System.Action closed)
    {
        _closed = closed;
        SoundSettings.Ensure();
        var (shade, column) = Widgets.Window(root, "SoundWindow", 420);
        _shade = shade;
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
        var done = Ui.Button("Done", Close, "Back to the menu (Esc)");
        done.Name = "SoundDone";
        done.CustomMinimumSize = new Vector2(110, 36);
        buttons.AddChild(done);
    }

    public void Open()
    {
        foreach (var (bus, (slider, value)) in _volumes)
        {
            slider.SetValueNoSignal(Mathf.Round(SoundSettings.Get(bus) * 100));
            value.Text = $"{slider.Value:0}";
        }
        _shade.Visible = true;
        _shade.MoveToFront();
    }

    public void Close()
    {
        _shade.Visible = false;
        _closed();
    }
}
