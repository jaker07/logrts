using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>The window the company card opens with nothing selected: a standard company out of the free vehicles, to adjust.</summary>
public partial class Hud
{
    ColorRect _suggestShade = null!;
    Label _suggestTitle = null!, _suggestSize = null!;
    GridContainer _suggestRows = null!;
    Button _suggestForm = null!;
    readonly List<Action<SuggestedLine>> _suggestUpdates = new();
    /// <summary>How many of each type the player wants, in the order listed.</summary>
    readonly Dictionary<int, int> _suggested = new();

    public bool SuggestOpen => _suggestShade.Visible;

    void BuildSuggestWindow(Control root)
    {
        _suggestShade = new ColorRect { Color = new Color(0, 0, 0, 0.35f), Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        root.AddChild(_suggestShade);
        _suggestShade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Back with { A = 0.9f }, 20, 16, new Color(1, 1, 1, 0.85f), Side.Left));
        Pin(panel, _suggestShade, 0.5f, 0.5f, 0, 0);
        var column = Ui.Spaced(new VBoxContainer(), 14);
        column.CustomMinimumSize = new Vector2(560, 0);
        panel.AddChild(column);

        var header = Ui.Spaced(new HBoxContainer(), 12);
        column.AddChild(header);
        _suggestTitle = Ui.Text("", 24);
        header.AddChild(_suggestTitle);
        _suggestSize = Ui.Text("", 17, Ui.Dim);
        _suggestSize.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        header.AddChild(_suggestSize);
        header.AddChild(Ui.Glyph("CloseSuggest", "close", 18, CloseSuggest, "Close (Esc)"));

        _suggestRows = Ui.Spaced(new GridContainer { Columns = 6 }, 4);
        _suggestRows.AddThemeConstantOverride("h_separation", 12);
        column.AddChild(_suggestRows);

        var foot = Ui.Spaced(new HBoxContainer(), 10);
        foot.Alignment = BoxContainer.AlignmentMode.End;
        column.AddChild(foot);
        var cancel = Ui.Button("Cancel", CloseSuggest, "Back to the battle (Esc)");
        cancel.Name = "SuggestCancel";
        cancel.CustomMinimumSize = new Vector2(110, 36);
        foot.AddChild(cancel);
        _suggestForm = Ui.Button("Form company", () =>
        {
            var counts = new Dictionary<int, int>(_suggested);
            CloseSuggest();
            _input.GatherCompany(counts);
        });
        _suggestForm.Name = "SuggestForm";
        _suggestForm.CustomMinimumSize = new Vector2(180, 40);
        _suggestForm.AddThemeStyleboxOverride("normal", Ui.Box(Ui.Accent with { A = 0.32f }, 14, 6, Ui.Accent));
        _suggestForm.AddThemeStyleboxOverride("hover", Ui.Box(Ui.Accent with { A = 0.55f }, 14, 6, Ui.Accent));
        foot.AddChild(_suggestForm);
    }

    public void ShowSuggest()
    {
        var lines = _sim.SuggestCompany(Owners.Player);
        _suggested.Clear();
        _suggestUpdates.Clear();
        Ui.Clear(_suggestRows);
        foreach (var line in lines)
        {
            _suggested[line.Type] = line.Count;
            SuggestRow(line.Type);
        }
        _suggestShade.Visible = true;
        UpdateSuggest();
    }

    public void CloseSuggest() => _suggestShade.Visible = false;

    void SuggestRow(int type)
    {
        var def = _sim.Data.Units[type];
        string what = def.Name.ToLowerInvariant();
        _suggestRows.AddChild(Ui.Picture(Ui.UnitIcon(def), 26));
        var name = Ui.Text(def.Name, 16);
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        name.TooltipText = UnitStatsText(type);
        name.MouseFilter = Control.MouseFilterEnum.Stop;
        _suggestRows.AddChild(name);
        var free = Ui.Text("", 15, Ui.Dim);
        free.CustomMinimumSize = new Vector2(80, 0);
        free.HorizontalAlignment = HorizontalAlignment.Right;
        _suggestRows.AddChild(free);

        void Step(int by) { _suggested[type] += by; UpdateSuggest(); }
        var fewer = Ui.Glyph($"SuggestDown_{def.Id}", "minus", 16, () => Step(-1), "");
        _suggestRows.AddChild(fewer);
        var count = Ui.Text("", 19);
        count.Name = $"SuggestCount_{def.Id}";
        count.CustomMinimumSize = new Vector2(34, 0);
        count.HorizontalAlignment = HorizontalAlignment.Center;
        _suggestRows.AddChild(count);
        var more = Ui.Glyph($"SuggestUp_{def.Id}", "plus", 16, () => Step(1), "");
        _suggestRows.AddChild(more);

        _suggestUpdates.Add(line =>
        {
            int n = _suggested[type];
            free.Text = $"{line.Free} free";
            count.Text = $"{n}";
            count.Modulate = n == 0 ? Ui.Faint : Colors.White;
            fewer.Disabled = n <= 0;
            fewer.TooltipText = fewer.Disabled ? "None to take out" : $"One {what} fewer";
            more.Disabled = n >= line.Most;
            more.TooltipText = !more.Disabled ? $"One {what} more"
                : n >= _sim.CompanyLimit(type) ? $"A company can have only {_sim.CompanyLimit(type)}" : $"No other {what} is free";
        });
    }

    /// <summary>Vehicles come and go behind the window: the free numbers follow, and what is asked for never exceeds them.</summary>
    void UpdateSuggest()
    {
        int number = _sim.FreeCompanyNumber(Owners.Player);
        if (number == 0) { CloseSuggest(); return; }
        var now = _sim.SuggestCompany(Owners.Player).ToDictionary(l => l.Type);
        int row = 0, total = 0;
        foreach (int type in _suggested.Keys.ToList())
        {
            var line = now.TryGetValue(type, out var found) ? found : new SuggestedLine(type, 0, 0, 0);
            _suggested[type] = Math.Clamp(_suggested[type], 0, line.Most);
            total += _suggested[type];
            _suggestUpdates[row++](line);
        }
        _suggestTitle.Text = $"New company {KeyName(number)}";
        _suggestSize.Text = $"{total} vehicle{(total == 1 ? "" : "s")}";
        _suggestForm.Disabled = total == 0;
        _suggestForm.TooltipText = total == 0 ? "Add a vehicle first" : "Then click where they gather";
    }
}
