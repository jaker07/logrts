using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// The first turn: a few steps, each beside the part of the screen it is about. It takes no clicks from anything else, so the game can be played on meanwhile.
public partial class CampaignScreen
{
    const float TourWidth = 380;
    PanelContainer _tour = null!;
    VBoxContainer _tourColumn = null!;
    Panel _tourFrame = null!;
    int _tourStep = -1;

    /// <param name="Target">The control it is about, by name; empty for the map.</param>
    readonly record struct TourStep(string Target, string Icon, string Heading, string Text);

    TourStep[] Tour() => new TourStep[]
    {
        new("CampaignKeys", "map_key", "The goal", $"Hold {Sim.Victory.Keys} of the regions with a star for {Sim.Victory.Turns} turns in a row. Press any figure up here to see what is behind it."),
        new("", "alert", "The front", "Your regions beside the enemy show your strength against what was seen next door. A warning sign means outnumbered, a cross means that nobody is there."),
        new("CampaignReserves", "reserves", "Reserves", "New vehicles wait here, at home, until you send them to a region. Press it to see what waits, what comes next turn and how to get more."),
        new("CampaignOperation", "attack_move", "One operation a turn", "Each turn you can attack a region, raid one, or speed up construction. Every window says first what it does and what it costs. You can also right-click an enemy region."),
        new("ModeEconomy", "mode_economy", "Economy and research", "Economy is where you build, lay rail, choose what your plants make, trade, and see in Supplies what runs short. In Research you choose new technologies."),
        new("TurnPanel", "report", "This turn", "What is still open this turn. Press a row to go to its place. A tick means that it is settled."),
        new("CampaignEndTurn", "clock", "End turn", "Your orders are carried out and two weeks pass. If something serious is open you are asked first. If the enemy attacks, the turn stops and you decide how to answer."),
    };

    void BuildTour()
    {
        _tourFrame = new Panel { Name = "TourFrame", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        var box = Ui.Box(Colors.Transparent, 0, 0);
        box.BorderColor = Ui.Accent;
        box.SetBorderWidthAll(3);
        _tourFrame.AddThemeStyleboxOverride("panel", box);
        _root.AddChild(_tourFrame);
        _tour = new PanelContainer { Name = "TourWindow", Visible = false };
        _tour.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Back with { A = 0.96f }, 16, 14, Ui.Accent, Side.Left));
        _root.AddChild(_tour);
        _tourColumn = Ui.Spaced(new VBoxContainer(), 10);
        _tourColumn.CustomMinimumSize = new Vector2(TourWidth, 0);
        _tour.AddChild(_tourColumn);
    }

    /// <summary>Shows the way around the screen, from the first step.</summary>
    public void StartTour()
    {
        CloseWindows();
        SetMode(Mode.Military);
        ShowTourStep(0);
    }

    void ShowTourStep(int step)
    {
        var steps = Tour();
        _tourStep = step >= steps.Length ? -1 : step;
        Ui.Clear(_tourColumn);
        if (_tourStep < 0) return;
        var now = steps[step];
        _tourColumn.AddChild(Line(now.Icon, now.Heading, Ui.Accent, 0, 19));
        var text = Ui.Text(now.Text, 16);
        text.Name = "TourText";
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        text.CustomMinimumSize = new Vector2(TourWidth, 0);
        _tourColumn.AddChild(text);
        var row = Ui.Spaced(new HBoxContainer(), 8);
        _tourColumn.AddChild(row);
        var count = Ui.Text($"{step + 1} of {steps.Length}", 14, Ui.Dim);
        count.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(count);
        bool last = step == steps.Length - 1;
        if (!last) row.AddChild(Act("TourSkip", "Skip", "", () => ShowTourStep(int.MaxValue), "Leave the tour. It is in the menu (Esc) under Show me around"));
        if (step > 0) row.AddChild(Act("TourBack", "Back", "", () => ShowTourStep(step - 1), "The step before"));
        var next = Act("TourNext", last ? "Done" : "Next", "", () => ShowTourStep(step + 1), last ? "Begin the war" : "The next step");
        Main(next, 34, 15);
        next.CustomMinimumSize = new Vector2(90, 34);
        row.AddChild(next);
        _tour.ResetSize();
    }

    /// <summary>Keeps the step beside what it is about, which can move or be rebuilt; a window or dropdown in front hides it for that long.</summary>
    void PlaceTour()
    {
        bool show = _tourStep >= 0 && !_sheets.Any(s => s.Open) && !_question.Open && !_sound.IsOpen && !_list.Open;
        _tour.Visible = show;
        _tourFrame.Visible = false;
        if (!show) return;
        _tour.MoveToFront();
        string name = Tour()[_tourStep].Target;
        var target = name == "" ? null : _root.FindChildren(name, "Control", true, false).OfType<Control>().FirstOrDefault(c => c.IsVisibleInTree());
        var room = _root.Size - _tour.Size;
        if (target == null)
        {
            _tour.Position = new Vector2(room.X / 2, 130);
            return;
        }
        var at = target.GetGlobalRect().Grow(5);
        (_tourFrame.Visible, _tourFrame.Position, _tourFrame.Size) = (true, at.Position, at.Size);
        _tourFrame.MoveToFront();
        // Below what is at the top of the screen, above what is at its foot.
        float y = at.GetCenter().Y < _root.Size.Y / 2 ? Mathf.Max(at.End.Y, _stocks.GetGlobalRect().End.Y) + 14 : at.Position.Y - 12 - _tour.Size.Y;
        _tour.Position = new Vector2(Mathf.Clamp(at.GetCenter().X - _tour.Size.X / 2, 12, room.X - 12), Mathf.Clamp(y, 12, room.Y - 12));
    }

    // ---- What a window is for, at length ----

    /// <summary>The windows whose explanation is open.</summary>
    readonly HashSet<string> _explained = new();

    /// <summary>The "?" of a window, which opens a few sentences about it under its heading.</summary>
    void Explain(Container head, VBoxContainer into, Sheet sheet)
    {
        if (!Data.Descriptions.Windows.TryGetValue(sheet.Name, out string? text)) return;
        bool open = _explained.Contains(sheet.Name);
        var help = Ui.Glyph(sheet.Name + "Help", "help", 18, () =>
        {
            if (!_explained.Remove(sheet.Name)) _explained.Add(sheet.Name);
            Changed();
        }, open ? "Hide the explanation" : "What is this?", true);
        help.SetPressedNoSignal(open);
        head.AddChild(help);
        if (!open) return;
        var label = Ui.Text(text, 15);
        label.Name = "WindowHelp";
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(440, 0);
        var box = new PanelContainer();
        box.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Accent with { A = 0.12f }, 12, 8, Ui.Accent, Side.Left));
        box.AddChild(label);
        into.AddChild(box);
    }
}
