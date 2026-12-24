using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

// Electronic warfare: the enemy's transmitters that were located, and silent mode.
public partial class Hud
{
    /// <summary>In the ring around a located transmitter: what it is, or that something transmits there.</summary>
    void DrawSignalMarks()
    {
        var camera = _main.Rig.Camera;
        foreach (var s in _main.Signals.Shown)
        {
            var point = UnitsView.Ground(_sim.Map, s.Pos) + Vector3.Up * 2;
            if (camera.IsPositionBehind(point)) continue;
            var screen = camera.UnprojectPosition(point);
            var icon = !s.Exact ? Ui.Icon("signal", 18) : Ui.Icon(s.Building ? Ui.BuildingIcon(_sim.Data.Buildings[s.Type], _sim.Data) : Ui.UnitIcon(_sim.Data.Units[s.Type]), 16);
            var size = icon.GetSize() + new Vector2(10, 8);
            float strength = SignalsView.Strength(s);
            _overlay.DrawRect(new Rect2((screen - size / 2).Round(), size), Ui.Back with { A = 0.85f * strength });
            _overlay.DrawTexture(icon, (screen - icon.GetSize() / 2).Round(), Palette.Enemy.Lightened(0.35f) with { A = strength });
        }
    }

    /// <summary>The switch for silent mode among the orders, for vehicles that have one.</summary>
    System.Action? SilentSwitch(Container into, int size)
    {
        if (_input.Quietable().Count == 0) return null;
        var b = Ui.Glyph("Silent", "silent", size, _input.ToggleSilent, "", toggle: true, "M");
        into.AddChild(b);
        return () =>
        {
            bool silent = _input.AllSilent;
            b.SetPressedNoSignal(silent);
            b.TooltipText = (silent ? "Transmit again (M)" : "Silent mode (M)")
                + "\nSilent, a jammer or command post can't be located, but it doesn't jam or give network either";
        };
    }

    /// <summary>What the network does to a vehicle, as an icon, its color and a text for the tooltip; null if there is nothing to say.</summary>
    (string Icon, Color Color, string Text)? NetworkNote(Unit u) => Cut(u) ? ("jammed", Ui.Alarm, ": jammed, takes no orders")
        : _sim.IsOutOfNetwork(u) ? ("overlay_network", Ui.Alarm, ": out of network")
        : u.Silent && _sim.CanBeSilent(u) ? ("silent", Ui.Dim, ": silent") : null;

    /// <summary>A robot that an enemy jammer keeps from its orders.</summary>
    bool Cut(Unit u) => _sim.IsOutOfNetwork(u) && _sim.IsJammed(u);
}
