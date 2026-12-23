using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>Rings on the ground around the enemy's transmitters that signals detection has found. The icons in them are the Hud's.</summary>
public partial class SignalsView : Node3D
{
    BattleSim _sim = null!;
    double _wait;
    string _drawn = "";

    /// <summary>The fixes that say something the map doesn't show anyway.</summary>
    public List<SignalContact> Shown { get; } = new();

    public SignalsView() { }
    public SignalsView(BattleSim sim) => _sim = sim;

    /// <summary>The radius a fix is marked with: it is somewhere in there.</summary>
    public static float Radius(in SignalContact s) => Mathf.Max(s.Error, 14);

    /// <summary>What was heard a while ago is fainter.</summary>
    public static float Strength(in SignalContact s) => s.Live ? 1 : 0.5f;

    bool InView(SignalContact s) => s.Exact && (s.Building ? _sim.State.Memories.Any(b => b.Id == s.Id)
        : _sim.UnitIndex(s.Id) is >= 0 and var i && _sim.IsVisible(_sim.State.Units[i]));

    public override void _Process(double delta)
    {
        if ((_wait -= delta) > 0) return;
        _wait = 0.2;
        Shown.Clear();
        Shown.AddRange(_sim.SignalsOf(Owners.Player).Where(s => !InView(s)));
        string key = string.Join(" ", Shown.Select(s => $"{s.Number}:{s.Pos.X:0},{s.Pos.Y:0},{s.Error:0},{s.Live}"));
        if (key == _drawn) return;
        _drawn = key;
        foreach (var c in GetChildren()) c.QueueFree();
        foreach (var s in Shown)
        {
            var color = Palette.Enemy.Lightened(0.3f) with { A = 0.8f * Strength(s) };
            AddChild(NetworkOverlay.Flat(LogisticsOverlay.Ring(_sim.Map, s.Pos, Radius(s)), color));
            if (!s.Exact) AddChild(NetworkOverlay.Flat(NetworkOverlay.Glow(_sim.Map, s.Pos, Radius(s)), color));
        }
    }
}
