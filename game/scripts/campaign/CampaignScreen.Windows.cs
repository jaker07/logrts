using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// The menu, a new campaign, and the account at the end of the war.
public partial class CampaignScreen
{
    Sheet _menu = null!, _new = null!, _end = null!;

    void BuildSystemWindows()
    {
        _menu = new Sheet(this, "CampaignMenuWindow", 280, MenuContent);
        _new = new Sheet(this, "CampaignStartWindow", 560, c => CampaignStart.Fill(c, Data, _main.NewCampaign, () => _menu.Show()));
        _end = new Sheet(this, "CampaignEndWindow", 900, EndContent);
    }

    void MenuContent(VBoxContainer into)
    {
        into.AddThemeConstantOverride("separation", 4);
        void Item(string name, string text, Action action, string tooltip = "", bool keep = false)
        {
            var button = Ui.Button(text, () => { if (!keep) _menu.Close(); action(); }, tooltip);
            button.Name = name;
            into.AddChild(button);
        }
        Item("MenuResume", "Resume", () => { }, "Esc");
        Item("MenuTour", "Show me around", StartTour, "A few steps through this screen");
        Item("MenuGuide", "How to play", () => _guide.Show(), "The goal, battles, forces and turns");
        Item("MenuSave", "Save (F5)", () => _main.SaveCampaign());
        Item("MenuLoad", "Load (F9)", () => _main.LoadCampaign());
        Item("MenuAutosave", "Load the autosave", () => _main.LoadCampaign(autosave: true), "The campaign as it stood when the last turn ended, or before its battle");
        Item("MenuNew", "New campaign", () => _new.Show());
        Item("MenuSandbox", "Back to battles", () => _main.StartSetup("sandbox"), "Leave the campaign for the sandbox; save first to come back to it");
        Item("MenuSound", "Sound", () => _sound.Open(), "Volume of music, voices and effects");
        Item("MenuQuit", "Quit", () => GetTree().Quit());
    }

    void EndContent(VBoxContainer into)
    {
        var state = Sim.State;
        string title = state.Winner == Me ? "Victory" : state.Winner < 0 ? "No victor" : "Defeat";
        var head = Ui.Text(title, 34, state.Winner == Me ? Ui.Health : state.Winner < 0 ? Ui.Warn : Ui.Alarm);
        head.Name = "CampaignOutcome";
        into.AddChild(head);
        string winner = state.Winner < 0 ? "Neither side" : NationName(state.Winner);
        into.AddChild(Ui.Text(state.End switch
        {
            WarEnd.KeyRegions => $"{winner} held the key regions.",
            WarEnd.WarSupport => $"{winner} outlasted the other side's will to fight.",
            WarEnd.Armistice => $"An armistice after {state.Turn} turns. {winner} came out ahead.",
            _ => "",
        }, 16));

        var history = V.History;
        var majors = Enumerable.Range(0, Data.Nations.Count).Where(n => Data.Nations[n].Def.Major).ToList();
        var charts = Ui.Spaced(new HBoxContainer(), 24);
        into.AddChild(charts);
        charts.AddChild(Chart("War support", history.Count, majors.Select(n => (n, history.Select(h => h.WarSupport[n]).ToArray())).ToList(), 100));
        charts.AddChild(Chart("Regions held", history.Count, majors.Select(n => (n, history.Select(h => (float)h.Regions[n]).ToArray())).ToList(), Data.Theater.Regions.Count));

        into.AddChild(Ui.Text("The main moves", 14, Ui.Dim));
        var list = Ui.Spaced(new VBoxContainer(), 0);
        var seen = new HashSet<string>();
        foreach (var move in V.Moves)
        {
            string place = move.Region >= 0 ? NameOf(move.Region) : "";
            string? text = move.Kind switch
            {
                ReportKind.Operation => $"{NationName(move.Nation)} attacked {place}",
                ReportKind.Taken => $"{NationName(move.Nation)} took {place}",
                ReportKind.Joined => $"{NationName(move.Nation)} joined the side of {move.Note}",
                ReportKind.ForceLost => $"{NationName(move.Nation)} lost a force in {place}",
                _ => null,
            };
            if (text == null || !seen.Add(text = $"Turn {move.Turn + 1}: {text}")) continue;
            bool mine = move.Nation == Me;
            list.AddChild(Line(move.Kind == ReportKind.Operation ? "attack_move" : "flag", text, mine ? Palette.Player.Lightened(0.4f) : Palette.Enemy.Lightened(0.35f), 0, 14));
        }
        into.AddChild(Scroll(list, 180));

        var buttons = Ui.Spaced(new HBoxContainer(), 10);
        buttons.Alignment = BoxContainer.AlignmentMode.End;
        into.AddChild(buttons);
        buttons.AddChild(Act("EndMap", "See the map", "", _end.Close, "Close this and look around"));
        buttons.AddChild(Act("EndNew", "New campaign", "", () => _new.Show(), "Start again"));
        buttons.AddChild(Act("EndSandbox", "Back to battles", "", () => _main.StartSetup("sandbox"), "Leave the campaign for the sandbox"));
    }

    /// <summary>A line for each major nation over the turns, in the colors of the map.</summary>
    Control Chart(string name, int turns, List<(int Nation, float[] Values)> lines, float most)
    {
        var column = Ui.Spaced(new VBoxContainer(), 4);
        var head = Ui.Spaced(new HBoxContainer(), 12);
        column.AddChild(head);
        head.AddChild(Ui.Text(name, 14, Ui.Dim));
        Color Of(int n) => n == Me ? Palette.Player.Lightened(0.3f) : Palette.Enemy.Lightened(0.2f);
        foreach (var (n, values) in lines)
            head.AddChild(Ui.Text($"{NationName(n)} {(values.Length > 0 ? values[^1] : 0):0}", 13, Of(n)));
        var chart = new Control { CustomMinimumSize = new Vector2(438, 180), MouseFilter = Control.MouseFilterEnum.Ignore };
        chart.Draw += () =>
        {
            var size = chart.Size;
            chart.DrawRect(new Rect2(Vector2.Zero, size), new Color(0, 0, 0, 0.3f));
            var font = chart.GetThemeDefaultFont();
            foreach (float share in new[] { 0.5f, 1 })
            {
                float y = size.Y - (size.Y - 14) * share;
                chart.DrawLine(new Vector2(0, y), new Vector2(size.X, y), new Color(1, 1, 1, 0.15f), 1);
                chart.DrawString(font, new Vector2(4, y + 12), $"{most * share:0}", HorizontalAlignment.Left, -1, 11, Ui.Faint);
            }
            foreach (var (n, values) in lines)
            {
                if (values.Length < 2) continue;
                chart.DrawPolyline(values.Select((v, i) => new Vector2(i * size.X / (values.Length - 1), size.Y - (size.Y - 14) * Math.Min(1, v / most))).ToArray(), Of(n), 2, true);
            }
        };
        column.AddChild(chart);
        column.AddChild(Ui.Text($"turn 1 to {turns}", 12, Ui.Faint));
        return column;
    }
}
