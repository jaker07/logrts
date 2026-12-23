using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Sim;
using Vec2 = System.Numerics.Vector2;

namespace LogRts.Game;

/// <summary>Phase 5, E2: electronic warfare on screen, in the combat section.</summary>
public sealed partial class InputTest
{
    /// <summary>In the skirmish the fight rows were tried in. Leaves nothing selected.</summary>
    async Task WarfareOnScreen()
    {
        _main.Paused = true;
        Sim.NoDeaths = true;
        var home = Sim.Hubs[0].Center;
        var inward = Vec2.Normalize(new Vec2(Sim.Map.WorldSize / 2) - home);
        var aside = new Vec2(-inward.Y, inward.X);
        int Put(string type, Vec2 at, int owner = Owners.Player)
        {
            int i = Sim.AddUnit(Sim.Data.Unit(type), owner, Sim.Map.Center(Sim.Map.Nearest(Sim.Map.CellAt(at), 20, Sim.Map.Passable)), 0);
            return Sim.State.Units[i].Id;
        }
        void Run(int ticks)
        {
            for (int t = 0; t < ticks; t++) { Sim.Tick(); _main.Alerts.Take(Array.Empty<BattleEvent>()); }
        }
        ref Unit Of(int id) => ref Sim.State.Units[Sim.UnitIndex(id)];

        // Silent mode, by key and by button.
        int jammer = Put("jammer_vehicle", home + inward * 60);
        Run(10);
        _main.Input.Select(0);
        _main.Input.Units.Add(jammer);
        _main.Hud.Mode = HudMode.Fight;
        await Press(Key.M);
        Check(Of(jammer).Silent, "M silences the selected jammer");
        await Frames(15);
        Check(Named("Silent")?.ButtonPressed == true, "and its button shows it");
        await ClickNamed("Silent");
        Check(!Of(jammer).Silent, "the button lets it transmit again");
        Run(10);
        Check(_main.Network.Visible && Sim.Jamming(Owners.Player).Count == 1, "a selected jammer shows the ground it jams");
        _main.Rig.LookAtPoint(new Vector2(home.X, home.Y));
        _main.Rig.Set(700, 0);
        await Snap("warfare_own");

        // A company of robots that an enemy jammer comes upon, and transmitters farther off.
        var post = home + inward * 260;
        var robots = Enumerable.Range(0, 3).Select(k => Put("armed_robot", post + aside * (k - 1) * 14)).ToList();
        Put("signals_vehicle", post - inward * 60);
        Put("mobile_command_post", post + inward * 520 + aside * 150, Owners.Enemy);
        _main.Input.Select(0);
        _main.Input.Units.UnionWith(robots);
        _main.Input.FormCompany(9);
        Run(10);
        int theirs = Put("jammer_vehicle", post + inward * 130, Owners.Enemy);
        Run(10);
        Check(robots.All(id => Sim.IsJammed(Of(id)) && Sim.IsOutOfNetwork(Of(id))), "an enemy jammer cuts the robots off");
        Check(_main.Alerts.Text.StartsWith("Company 9 is jammed"), $"which is news ('{_main.Alerts.Text}')");
        long told = _main.Alerts.Tick;
        Run(60);
        Check(_main.Alerts.Tick == told, "told once");
        _main.Input.Select(0);
        _main.Input.Units.UnionWith(robots);
        await Frames(20);
        Check(_main.Network.Visible && _main.Hud.FuelWarning.Contains("3 jammed"), $"the warning says that they are jammed ('{_main.Hud.FuelWarning}')");
        Check(_main.Signals.Shown.Any(s => !s.Exact), "a transmitter out of sight is marked where it is about");
        Put("signals_vehicle", post - inward * 60 + aside * 60);
        Run(10);
        await Frames(20);
        var seen = Of(theirs).Pos;
        Check(_main.Signals.Shown.All(s => s.Exact) && Sim.KnownEnemyJamming(Owners.Player).Any(j => j.At == seen), "with a second detector exactly, and the overlay shows what it jams");
        _main.Rig.LookAtPoint(new Vector2(post.X + inward.X * 150, post.Y + inward.Y * 150));
        _main.Rig.Set(750, 0);
        await Snap("warfare_jammed");
        _main.Rig.LookAtPoint(new Vector2(post.X, post.Y));
        _main.Rig.Set(170, 0);
        await Snap("warfare_badges");
        _main.Input.Select(0);
        _main.Hud.Mode = HudMode.Build;
        _main.Paused = false;
    }
}
