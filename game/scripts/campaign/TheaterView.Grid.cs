using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// The rail grid on the map: its rails, the regions on it, those that waiting works would bring onto it, and fallen bridges.
public partial class TheaterView
{
    static readonly Color RailBed = new(0.93f, 0.9f, 0.8f, 0.9f);

    bool _gridMarks;
    /// <summary>Whether the regions on the player's rail grid have a mark; the economy mode turns it on.</summary>
    public bool GridMarks
    {
        get => _gridMarks;
        set { if (_gridMarks == value) return; _gridMarks = value; Redraw(); }
    }

    /// <summary>Regions that would come onto the grid, lit on the map: by a work ordered or under way, or by the rail offered in the build window.</summary>
    public IReadOnlyCollection<int> Joining { get; set; } = Array.Empty<int>();

    /// <summary>Where the marks of the player's regions with fallen bridges are on screen, as last drawn.</summary>
    public Dictionary<int, Rect2> BridgeBoxes { get; } = new();

    /// <summary>A click on the mark of a region whose bridges are down.</summary>
    public event Action<int>? BridgesPressed;

    /// <summary>Whether the click was on a fallen bridge's mark, which opens its window.</summary>
    bool PressBridges(Vector2 screen)
    {
        foreach (var (region, box) in BridgeBoxes)
        {
            if (!box.HasPoint(screen)) continue;
            Select(region);
            BridgesPressed?.Invoke(region);
            return true;
        }
        return false;
    }

    /// <summary>Rail between two neighbors: strong on a pale bed where the player's grid runs, dim anywhere else.</summary>
    void DrawRail(Control on, Vector2[] line, bool grid, float grow)
    {
        var color = Rail with { A = grid ? 1 : 0.4f };
        if (grid) on.DrawPolyline(line, RailBed, 6.5f * grow, true);
        on.DrawPolyline(line, color, (grid ? 2.6f : 1.3f) * grow, true);
        for (int i = 2; i < line.Length - 1; i += 2)
        {
            var across = (line[i + 1] - line[i - 1]).Normalized().Orthogonal() * (grid ? 4.5f : 3) * grow;
            on.DrawLine(line[i] - across, line[i] + across, color, (grid ? 2 : 1.1f) * grow, true);
        }
    }

    void DrawJoining(Control on)
    {
        foreach (int r in Joining)
        {
            on.DrawColoredPolygon(ToScreen(_outlines[r]), Ui.Accent with { A = 0.22f });
            Ring(on, r, Ui.Accent, 2);
        }
    }

    /// <summary>The mark of a region whose bridges are down, with the turns left once they are being rebuilt. Returns whether there is one.</summary>
    bool DrawBridges(Control on, NationView view, int region, Vector2 at)
    {
        if (view.Controller(region) != _sim.State.PlayerNation || !view.BridgesOut(region)) return false;
        var project = view.Projects.FirstOrDefault(p => p.Kind == ProjectKind.Bridges && p.Place == region);
        bool ordered = view.WaitingFor<Build>().Any(o => o.Kind == ProjectKind.Bridges && o.Region == region);
        var box = Chips(on, at, new[] { ("bridge_broken", project != null || ordered ? Ui.Accent : Ui.Warn, project != null ? $"{project.TurnsLeft}" : ordered ? "ordered" : "down") });
        on.DrawRect(box, project != null || ordered ? Ui.Accent : Ui.Warn, false, 2);
        BridgeBoxes[region] = box;
        return true;
    }

    IEnumerable<string> GridLines(NationView view, int region)
    {
        if (view.StandingOf(region) is not { } standing) yield break;
        if (standing.Way == SupplyWay.Grid) yield return "On the rail grid";
        else if (view.BridgesOut(region)) yield return "All its bridges are down: off the rail grid until they are rebuilt. Press the mark";
        else yield return "Off the rail grid";
    }
}
