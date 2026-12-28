using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Vec2 = System.Numerics.Vector2;

namespace LogRts.Game;

// Below the warnings: the latest news for a few seconds, and a row for each fight out of sight.
public partial class Hud
{
    static readonly string[] Compass = { "east", "south-east", "south", "south-west", "west", "north-west", "north", "north-east" };

    readonly (Control Place, Button Button)[] _fightRows = new (Control, Button)[Alerts.Rows];
    /// <summary>The last place J went to: a fight's row, or -1.</summary>
    int _jumped = -1;

    void BuildFightRows(Container column)
    {
        var list = Ui.Spaced(new VBoxContainer(), 3);
        column.AddChild(list);
        for (int row = 0; row < Alerts.Rows; row++)
        {
            int at = row;
            // The place stays when its row hides, so that the rows below don't move.
            var place = new Control { CustomMinimumSize = new Vector2(460, 30), MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
            list.AddChild(place);
            var button = Ui.Button("", () => JumpTo(at), "Go there (J)");
            button.Name = $"Fight{row}";
            button.AddThemeFontSizeOverride("font_size", 15);
            button.AddThemeStyleboxOverride("normal", Ui.Box(Ui.Back, 12, 4, Colors.White));
            place.AddChild(button);
            button.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            _fightRows[row] = (place, button);
        }
    }

    /// <summary>Whether a point of the map is in the picture, clear of the bar.</summary>
    bool OnScreen(Vec2 at)
    {
        var camera = _main.Rig.Camera;
        var world = UnitsView.Ground(_sim.Map, at);
        if (camera.IsPositionBehind(world)) return false;
        var size = GetViewport().GetVisibleRect().Size;
        return new Rect2(0, 0, size.X, size.Y - BarHeight - Margin).HasPoint(camera.UnprojectPosition(world));
    }

    void UpdateAlert()
    {
        var alerts = _main.Alerts;
        while (alerts.Sounds.TryDequeue(out var voice)) AudioDirector.Current?.Alert(voice);
        bool fresh = alerts.Last != null && NewsIsFresh;
        _alert.Text = !fresh ? "" : alerts.Placed && alerts.Last is { } spot ? $"{alerts.Text}, {Where(spot)}" : alerts.Text;
        _alert.Visible = fresh;
        // A factory that can't grow to its next level for want of room: it waits, and says where.
        var room = _sim.State.Alerts.Where(a => a.Kind == "upgrade-no-room" && a.Owner == LogRts.Sim.Owners.Player).ToList();
        _room.Visible = room.Count > 0;
        if (room.Count > 0 && _sim.FindBuilding(room[0].Building) is { } waiting)
        {
            _roomAt = new Vector2(waiting.Center.X, waiting.Center.Y);
            _room.Text = room.Count == 1 ? $"The {_sim.Def(waiting).Name.ToLowerInvariant()} has no room to grow: clear the ground to the {new[] { "south", "west", "north", "east" }[waiting.Turn & 3]}"
                : $"{room.Count} factories have no room to grow";
        }

        var shown = alerts.Fights.Where(f => f.Row >= 0 && !OnScreen(f.At)).ToDictionary(f => f.Row);
        int rows = shown.Count == 0 ? 0 : shown.Keys.Max() + 1;
        for (int row = 0; row < Alerts.Rows; row++)
        {
            var (place, button) = _fightRows[row];
            place.Visible = row < rows;
            button.Visible = shown.TryGetValue(row, out var fight);
            if (fight == null) continue;
            button.Icon = Ui.Icon(fight.Icon, fight.Icon.StartsWith("unit_") ? 16 : 20);
            button.Text = $"{fight.What} {(fight.Hit ? "under attack" : "firing")}, {Where(fight.At)}";
            button.Modulate = fight.Hit ? Ui.Alarm : Ui.Warn;
        }
    }

    bool NewsIsFresh => (_sim.State.Tick - _main.Alerts.Tick) * LogRts.Sim.BattleSim.TickSeconds < 10;

    /// <summary>A place in words, from the player's nearest base or entry point.</summary>
    string Where(Vec2 at)
    {
        var hub = _sim.Hubs.Where(h => h.Owner == LogRts.Sim.Owners.Player).MinBy(h => Vec2.DistanceSquared(h.Center, at));
        if (hub == null) return "far afield";
        var away = at - hub.Center;
        // An entry point is called after what comes in by it: "the west road" alone would read as a road.
        string name = PlaceName(hub.Id).ToLowerInvariant() + (hub.EntryPoint != null ? " entry" : "");
        if (away.Length() < 100) return $"at the {name}";
        // North is up on the minimap, which is toward smaller Y.
        int way = Mathf.PosMod(Mathf.RoundToInt(MathF.Atan2(away.Y, away.X) / (MathF.Tau / 8)), 8);
        return $"{MathF.Round(away.Length() / 10) * 10:0} m {Compass[way]} of the {name}";
    }

    void JumpTo(int row)
    {
        if (_main.Alerts.Fights.FirstOrDefault(f => f.Row == row) is not { } fight) return;
        _jumped = row;
        _main.Rig.LookAtPoint(new Vector2(fight.At.X, fight.At.Y));
        _nextUpdate = 0;
    }

    /// <summary>J: the next fight out of sight after the one last gone to, then the latest news, and round again.</summary>
    public void NextAlert()
    {
        var alerts = _main.Alerts;
        var stops = alerts.Fights.Where(f => f.Row >= 0 && !OnScreen(f.At)).Select(f => f.Row).OrderBy(row => row).ToList();
        bool news = alerts.Last != null && (NewsIsFresh || stops.Count == 0);
        if (news) stops.Add(Alerts.Rows);
        if (stops.Count == 0) return;
        int next = stops.FirstOrDefault(row => row > _jumped, stops[0]);
        if (next < Alerts.Rows) { JumpTo(next); return; }
        _jumped = -1;
        _main.Rig.LookAtPoint(new Vector2(alerts.Last!.Value.X, alerts.Last.Value.Y));
    }
}
