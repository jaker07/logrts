using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

public sealed partial class InputTest
{
    /// <summary>Placing a formation by dragging, with its markers, the wheel, the key, the buttons and the attack.</summary>
    async Task Formations()
    {
        for (int n = 1; n <= BattleSim.MaxCompanies; n++) Sim.Disband(n, Owners.Player);
        _main.Paused = true;
        var hq = Sim.Hubs[0];
        var spot = Sim.Map.Center(Sim.Map.Nearest(Sim.Map.CellAt(hq.Center + new System.Numerics.Vector2(190, -170)), 20, Sim.Map.Passable));
        string[] kinds = { "main_battle_tank", "main_battle_tank", "main_battle_tank", "armed_robot", "armed_robot", "recon_vehicle", "recon_vehicle", "mobile_command_post", "fuel_tanker", "supply_truck" };
        var ids = kinds.Select((kind, k) => Beside(Sim.Data.Unit(kind), spot + new System.Numerics.Vector2(-90 + k % 5 * 16, 70 + k / 5 * 16))).ToList();
        Sim.FormCompany(1, ids, Owners.Player);
        // The rest out of the way of the mouse.
        _main.Rig.LookAtPoint(new Vector2(spot.X, spot.Y));
        _main.Rig.Set(330, 0);
        await Press(Key.Key1);
        Check(_main.Input.Units.SetEquals(ids), "the company is selected");
        Unit It(int id) => Sim.State.Units[Sim.UnitIndex(id)];
        var from = OnScreen(spot);
        var to = OnScreen(spot + new System.Numerics.Vector2(90, 0));
        bool East(int id) => Mathf.Abs(Mathf.AngleDifference(It(id).Face, -Mathf.Pi / 2)) < 0.15f;

        // What is drawn follows the mouse, which made-up events don't move.
        async Task Hold(Vector2 at, MouseButtonMask held = 0) { _main.Input.TestMouse = at; await Move(at, held); }
        await Hold(from);
        await Button(from, MouseButton.Right, true);
        Check(It(ids[0]).Mode != UnitMode.Moving || It(ids[0]).March == 0 || !East(ids[0]), "a right press alone orders nothing");
        await Hold(to, MouseButtonMask.Right);
        Check(_main.Input.PlacesShown == ids.Count, $"dragging shows a place for each ({_main.Input.PlacesShown})");
        float zoom = _main.Rig.Distance;
        await Button(to, MouseButton.WheelDown, true);
        await Button(to, MouseButton.WheelDown, true);
        await Frames(20);
        Check(_main.Input.Shape == Formation.Line && Mathf.Abs(_main.Rig.Distance - zoom) < 0.1f, "the wheel changes the formation and doesn't zoom");
        Check(_main.Input.Hint.Contains("Defensive line"), $"the hint names it ('{_main.Input.Hint}')");
        await Snap("formation_line");
        await Press(Key.V);
        Check(_main.Input.Shape == Formation.Wedge && Sim.ShapeOf(ids) == Formation.Block, "V does the same, and nothing is ordered yet");
        await Snap("formation_wedge");
        await Button(to, MouseButton.Right, false);
        Check(ids.All(id => It(id).Shape == Formation.Wedge && It(id).Mode == UnitMode.Moving && East(id)), "letting go sends them there in it, facing the way of the drag");
        Check(ids.Average(id => It(id).Slot.X) is var x && Mathf.Abs(x - spot.X) < 25 && It(ids[0]).Spread > 1.2f, "around the place pressed, the farther dragged the wider");
        Check(_main.Input.PlacesShown == 0 && _main.Input.Hint == "", "and the markers are gone");

        await Frames(20);
        Check(Named("FormationWedge")?.ButtonPressed == true && Named("FormationBlock")?.ButtonPressed == false, "the bar shows its formation");
        BarFits("a company with its formations");
        await Snap("formation_bar");
        // As many kinds and orders as a company can have.
        int launcher = Beside(Sim.Data.Unit("drone_launcher"), spot + new System.Numerics.Vector2(-90, 110));
        Sim.JoinCompany(launcher, 1, Owners.Player);
        await Press(Key.Key1);
        await Frames(20);
        BarFits("a company with every order");
        Check(Named("Strike") != null && Named("Silent") != null && Named("Open") != null && Named("FormationLine") != null, "and all of them are there");
        await Snap("formation_bar_full");
        Sim.RemoveFromCompany(launcher, Owners.Player);
        await Press(Key.Key1);
        await ClickNamed("FormationColumn");
        Check(ids.All(id => It(id).Shape == Formation.Column && East(id)), "a button gives it another, facing as before");

        // Esc calls a drag off, and the release after it does nothing.
        await Button(from, MouseButton.Right, true);
        await Hold(OnScreen(spot + new System.Numerics.Vector2(0, 80)), MouseButtonMask.Right);
        await Snap("formation_column");
        await Press(Key.Escape);
        Check(_main.Input.PlacesShown == 0, "Esc calls the drag off");
        await Button(from, MouseButton.Right, false);
        Check(_main.Input.Units.Count == ids.Count && ids.All(East), "and keeps the selection and its orders");

        // An attack is placed the same way.
        await Press(Key.F);
        await Hold(from);
        await Button(from, MouseButton.Left, true);
        await Hold(OnScreen(spot + new System.Numerics.Vector2(0, -80)), MouseButtonMask.Left);
        Check(_main.Input.PlacesShown == ids.Count, "F and a left drag shows the places too");
        await Button(OnScreen(spot + new System.Numerics.Vector2(0, -80)), MouseButton.Left, false);
        Check(ids.All(id => It(id).Order == UnitOrder.AttackMove && Mathf.Abs(Mathf.AngleDifference(It(id).Face, 0)) < 0.15f) && _main.Input.Tool == Tool.None, "and sends them to attack, facing that way");
        // A plain click still just sends them.
        await Click(OnScreen(spot + new System.Numerics.Vector2(110, 40)), MouseButton.Right);
        Check(ids.All(id => It(id).Order == UnitOrder.None && It(id).Shape == Formation.Column), "a right click sends them on in the formation they have");
        if (Looking)
        {
            Sim.SetFormation(ids, Formation.Wedge, Owners.Player);
            _main.Paused = false;
            await Until(() => ids.All(id => It(id).Mode != UnitMode.Moving));
            _main.Paused = true;
            await Snap("formation_stands");
        }
        _main.Input.TestMouse = null;
        _main.Input.Select(0);
    }
}
