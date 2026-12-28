using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

// Crossings and rail, C1: the ford on the ground and on the minimap.
public sealed partial class InputTest
{
    /// <summary>The ford is marked and refuses a building; pictures of it and of the river with its bridges, without fog.</summary>
    async Task Fords()
    {
        var map = Sim.Map;
        var ford = Enumerable.Range(0, map.GroundCells.Length).Where(c => map.GroundAt(c) == Ground.Ford).ToList();
        Check(ford.Count > 0 && _main.Hud.Minimap.FordsMarked == 1, $"the ford is marked on the minimap ({_main.Hud.Minimap.FordsMarked})");
        Check(Sim.State.Bridges.Count >= 3, $"the river has three bridges ({Sim.State.Bridges.Count})");
        if (!Looking) return;
        bool paused = _main.Paused;
        _main.Paused = true;
        var fogs = _main.FindChildren("*", "", true, false).OfType<FogView>().Where(f => f.Visible).ToList();
        foreach (var fog in fogs) fog.Visible = false;
        var middle = new Vector2(ford.Average(c => map.Center(c).X), ford.Average(c => map.Center(c).Y));
        _main.Rig.LookAtPoint(middle);
        foreach (int far in new[] { 260, 600 })
        {
            _main.Rig.Set(far, 0);
            await Frames(20);
            await Snap($"ford_{far}");
        }
        // The river along the width of the screen, whichever way it runs.
        var spans = Sim.State.Bridges.Select(b => map.Center(b.Cells[b.Cells.Count / 2])).Select(p => new Vector2(p.X, p.Y)).ToList();
        bool down = spans.Max(s => s.Y) - spans.Min(s => s.Y) > spans.Max(s => s.X) - spans.Min(s => s.X);
        _main.Rig.LookAtPoint((new Vector2(spans.Min(s => s.X), spans.Min(s => s.Y)) + new Vector2(spans.Max(s => s.X), spans.Max(s => s.Y))) / 2);
        _main.Rig.Set(1500, down ? 90 : 0);
        await Frames(20);
        await Snap("three_bridges");
        _main.Rig.Set(1500, 0);
        foreach (var fog in fogs) fog.Visible = true;
        _main.Paused = paused;
    }
}
