using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>The companies section and its steps. How the test works is in InputTest.cs.</summary>
public sealed partial class InputTest
{
    /// <summary>The company out in the field with its convoy on the way to it, to be photographed.</summary>
    async Task CompanyRun(ConvoyRoute line)
    {
        var home = Sim.FindBuilding(line.From)!.Center;
        var members = Sim.CompanyMembers(line.Company, Owners.Player).Select(Sim.UnitIndex).Where(i => Sim.State.Units[i].Route == 0).ToList();
        for (int k = 0; k < members.Count; k++)
        {
            ref var u = ref Sim.State.Units[members[k]];
            var at = Sim.Map.Center(Sim.Map.Nearest(Sim.Map.CellAt(home + new System.Numerics.Vector2(250 + k % 4 * 20, 110 + k / 4 * 20)), 20, Sim.Map.Passable));
            u.Pos = u.PrevPos = at;
            u.Mode = UnitMode.Idle;
            u.Fuel *= 0.3f;
        }
        _main.Paused = false;
        await Until(() => line.Convoys[0].Phase == ConvoyPhase.Out);
        await Frames(240);
        _main.Rig.LookAtPoint(new Vector2(home.X + 140, home.Y + 60));
        _main.Rig.Set(560, 0);
        await Frames(10);
        await Snap("company_line");
        _main.Paused = true;
    }

    async Task Companies()
    {
        await Start("sandbox");
        List<int> Of(string type) => Enumerable.Range(0, Sim.State.UnitCount)
            .Where(i => Sim.State.Units[i].Owner == Owners.Player && Sim.State.Units[i].Type == Sim.Data.Unit(type)).Select(i => Sim.State.Units[i].Id).ToList();
        List<int> Members(int n) => Sim.CompanyMembers(n, Owners.Player);
        var tanks = Of("main_battle_tank");
        var scouts = Of("recon_vehicle");
        var first = tanks.Take(3).Concat(scouts.Take(2)).ToList();
        var middle = first.Aggregate(System.Numerics.Vector2.Zero, (sum, id) => sum + Sim.State.Units[Sim.UnitIndex(id)].Pos) / first.Count;
        _main.Rig.LookAtPoint(new Vector2(middle.X, middle.Y));
        _main.Rig.Set(260, 0);

        _main.Input.Select(0);
        _main.Input.Units.UnionWith(first);
        await Press(Key.Key1, ctrl: true);
        Check(Members(1).Count == 5, "Ctrl+1 makes the selection a company");
        _main.Input.Select(0);
        _main.Input.Units.UnionWith(Of("armed_robot").Take(3));
        _main.Hud.Mode = HudMode.Fight;
        await ClickNamed("NewCompany");
        Check(Members(2).Count == 3, "the open place beside the companies makes the selection the next one");
        await Press(Key.Escape);
        await Press(Key.Key1);
        Check(_main.Input.Units.SetEquals(first), "pressing 1 selects company 1 again");
        await Frames(20);
        Button? Card(int n) => Named($"Company{n}");
        Check(Card(1) != null && Card(2) != null, "each company has a card");
        await ClickNamed("Company2");
        Check(_main.Input.Units.SetEquals(Members(2)), "clicking a card selects its company");
        await Frames(20);
        Check(Named("AddTo1") == null, "no + while a whole company is selected");
        // Into a company that exists, and out of it again, by selection.
        _main.Input.Select(0);
        _main.Input.Units.Add(tanks[3]);
        await Press(Key.Key1, shift: true);
        Check(Members(1).Count == 6 && Members(1).Contains(tanks[3]), "Shift+1 adds the selection to company 1");
        await Frames(20);
        Check(Named("AddTo1") == null && Named("AddTo2") != null, "a card has a + only while the selection could join");
        await Snap("company_add");
        await ClickNamed("AddTo2");
        Check(Members(2).Contains(tanks[3]) && Members(1).Count == 5, "the + on a card moves the selection to that company");
        Check(_main.Input.Units.SetEquals(new[] { tanks[3] }), "and leaves the selection as it was");
        await ClickNamed("LeaveCompany");
        await Frames(20);
        Check(Members(2).Count == 3 && Named("LeaveCompany") == null, "the selection can leave its company");

        _main.Paused = true; // or the headquarters fills them up again
        // Three field maintenance vehicles to spare beside the company, one more than it may have.
        int kit = Sim.Data.Unit("field_maintenance_vehicle");
        var kits = Enumerable.Range(0, 3).Select(k => Beside(kit, middle + new System.Numerics.Vector2(k * 16, 40))).ToList();
        Sim.State.Units[Sim.UnitIndex(tanks[0])].Fuel *= 0.2f;
        Sim.State.Units[Sim.UnitIndex(tanks[1])].Ammo = 0;
        await Frames(30);
        await Snap("cards");

        await ClickNamed("Company1");
        await ClickNamed("Open");
        await Frames(20);
        Check(_main.Hud.OpenCompany == 1, "a selected company's details can be opened");
        await Snap("company");
        int robot = Sim.Data.Unit("armed_robot");
        await ClickNamed($"Add{robot}");
        await Frames(20);
        Check(Members(1).Count == 6 && Members(1).Any(id => Sim.State.Units[Sim.UnitIndex(id)].Type == robot), "a type the company had none of can be added");
        await ClickNamed($"Remove{Members(1).First(id => Sim.State.Units[Sim.UnitIndex(id)].Type == robot)}");
        string add = $"Add{Sim.Data.Unit("main_battle_tank")}";
        await ClickNamed(add);
        Check(Members(1).Count == 6, "+ adds a tank to the company");
        await Frames(20);
        await ClickNamed(add);
        await ClickNamed(add);
        await ClickNamed(add);
        await ClickNamed(add);
        await Frames(20);
        Check(Named(add)?.Disabled == true, "+ is disabled once no tank is left");
        // Support vehicles go in through their cards at the top of the panel.
        int post = Sim.Data.Unit("mobile_command_post"), tanker = Sim.Data.Unit("fuel_tanker"), supply = Sim.Data.Unit("supply_truck");
        await ClickNamed($"Slot{post}_0");
        await ClickNamed($"Slot{tanker}_0");
        await ClickNamed($"Slot{supply}_0");
        await ClickNamed($"Slot{supply}_1");
        Check(Members(1).Count(id => Sim.State.Units[Sim.UnitIndex(id)].Type == supply) == 2 && Members(1).Any(id => Sim.State.Units[Sim.UnitIndex(id)].Type == post)
            && Members(1).Any(id => Sim.State.Units[Sim.UnitIndex(id)].Type == tanker), "the support cards add a command post, a tanker and supply trucks");
        await ClickNamed($"Slot{kit}_0");
        await ClickNamed($"Slot{kit}_1");
        await Frames(15);
        Check(Members(1).Count(kits.Contains) == 2 && Named($"Slot{kit}_2") == null, "two field maintenance vehicles have places in the company");
        await Snap("support");
        await WarfareSlots(middle);

        // The company's own supply line, opened from its panel.
        await ClickNamed("CompanyLine");
        await Frames(20);
        var line = Sim.CompanyLine(1)!;
        Check(line != null && _main.Input.RouteId == line.Id && _main.Hud.OpenCompany == 0, "the panel's button opens the company's supply line");
        await ClickNamed("AddVehicle");
        Check(Named("Morefield_maintenance_vehicle") == null && Named("Support") == null, "it stays off the company's line");
        await ClickNamed("Morefuel_tanker");
        await ClickNamed("AddVehicle");
        await ClickNamed("Moresupply_truck");
        await ClickNamed("MoreConvoys");
        Check(line!.Convoys.Count == 1 && Sim.ConvoyMembers(line, line.Convoys[0]).Count == 2, $"a convoy is made of the company's tanker and supply truck (design {line.Design.Count}, convoys {line.Convoys.Count}, {Sim.ConvoyShortfall(line)})");
        BarFits("a company's line");
        await Snap("company_convoy");
        if (Looking) await CompanyRun(line);
        await Press(Key.Key1); // back to fight mode, with the company selected
        await ClickNamed("Open");
        int before = Members(1).Count;
        await ClickNamed($"Remove{scouts[0]}");
        Check(Members(1).Count == before - 1 && !Members(1).Contains(scouts[0]), "its cross takes one vehicle out");
        await ClickNamed("Disband");
        await Frames(20);
        Check(Members(1).Count == 0 && _main.Hud.OpenCompany == 0, "Disband removes the company");
        await Maintenance(kit, kits[0], tanks[1]);
        await Suggestion();
        await Formations();

        if (!Looking) return;

        // A mixed company driving off and drawing up.
        var all = tanks.Take(3).Concat(scouts.Take(3)).Concat(Of("fuel_tanker")).Concat(Of("supply_truck")).Concat(Of("mobile_command_post")).ToList();
        Sim.FormCompany(1, all, Owners.Player);
        _main.Paused = false;
        _main.Speed = 3;
        var goal = Sim.Hubs[0].Center + new System.Numerics.Vector2(150, 60);
        Sim.MoveUnits(all, goal, Owners.Player);
        _main.Rig.LookAtPoint(new Vector2(goal.X - 40, goal.Y));
        _main.Rig.Set(300, 0);
        await Frames(120);
        await Snap("marching");
        await Until(() => all.All(id => Sim.State.Units[Sim.UnitIndex(id)].Mode == UnitMode.Idle));
        var halted = all.Aggregate(System.Numerics.Vector2.Zero, (sum, id) => sum + Sim.State.Units[Sim.UnitIndex(id)].Pos) / all.Count;
        _main.Rig.LookAtPoint(new Vector2(halted.X, halted.Y));
        _main.Rig.Set(200, 0);
        await Frames(40);
        await Snap("formation");
    }

    int Beside(int type, System.Numerics.Vector2 at)
    {
        int i = Sim.AddUnit(type, Owners.Player, Sim.Map.Center(Sim.Map.Nearest(Sim.Map.CellAt(at), 20, Sim.Map.Passable)), 0);
        return Sim.State.Units[i].Id;
    }

    /// <summary>A field maintenance vehicle's panel while it works on a tank, and one in an ordinary line's convoy.</summary>
    async Task Maintenance(int kit, int repairer, int tank)
    {
        var hq = Sim.Hubs[0];
        var spot = hq.Center + new System.Numerics.Vector2(170, 90);
        void Stand(int id, System.Numerics.Vector2 at)
        {
            ref var u = ref Sim.State.Units[Sim.UnitIndex(id)];
            u.Pos = u.PrevPos = Sim.Map.Center(Sim.Map.Nearest(Sim.Map.CellAt(at), 20, Sim.Map.Passable));
            u.Mode = UnitMode.Idle;
            (u.SupplyNeed, u.SupplyFrom, u.SupplyDeclined) = (SupplyNeed.None, 0, false); // not back to where it was before
        }
        Stand(repairer, spot);
        Stand(tank, spot + new System.Numerics.Vector2(18, 4));
        Sim.State.Units[Sim.UnitIndex(tank)].Health = 0.3f;
        _main.Paused = false;
        await Until(() => Sim.State.Units[Sim.UnitIndex(repairer)].Serving);
        await Frames(120);
        _main.Paused = true;
        _main.Input.Select(0);
        _main.Input.Units.Add(repairer);
        _main.Hud.Mode = HudMode.Fight;
        _main.Rig.LookAtPoint(new Vector2(spot.X, spot.Y));
        _main.Rig.Set(120, 0);
        await Frames(30);
        var note = _main.Hud.FindChildren("RepairingNote", "Label", true, false).OfType<Label>().FirstOrDefault(l => l.IsVisibleInTree());
        Check(note?.Text == "Repairing main battle tank", $"its panel says what it is repairing: {note?.Text}");
        BarFits("a field maintenance vehicle");
        await Snap("maintenance_vehicle");

        // In a company with it, a damaged vehicle standing out of its reach goes there by itself, and says so.
        Sim.FormCompany(1, new[] { repairer, tank }, Owners.Player);
        Stand(tank, spot + new System.Numerics.Vector2(75, 4));
        Sim.State.Units[Sim.UnitIndex(tank)].Health = 0.3f;
        _main.Input.Select(0);
        _main.Input.Units.Add(tank);
        _main.Paused = false;
        await Until(() => Sim.State.Units[Sim.UnitIndex(tank)].SupplyNeed == SupplyNeed.Repair);
        await Frames(30);
        Check(_main.Hud.FindChildren("*", "Label", true, false).OfType<Label>().Any(l => l.IsVisibleInTree() && l.Text == "1 for repair"), "a vehicle off to be repaired says so");
        BarFits("a vehicle off to be repaired");
        await Snap("fetching_repair");
        _main.Hud.ShowCompany(1);
        await Frames(20);
        BarFits("a company with a vehicle off to be repaired");
        await Snap("fetching_company");
        _main.Paused = true;
        await ClickNamed("Disband");

        // In a convoy it has the support place.
        int fob = Sim.Data.Building("depot"), copper = Sim.Data.Good("copper");
        var map = Sim.Map;
        foreach (string good in new[] { "steel", "parts" }) hq.Stock[Sim.Data.Good(good)] = 400;
        int cell = map.Nearest(map.CellAt(hq.Center + new System.Numerics.Vector2(150, -60)), 40, i => Sim.CheckPlacement(fob, i % map.Size, i / map.Size, Owners.Player) == null);
        Check(Sim.PlaceBuilding(fob, cell % map.Size, cell / map.Size, Owners.Player) == null, "a second base for a line");
        var far = Sim.State.Buildings[^1];
        far.Complete = true;
        await Frames(5);
        Check(Sim.CreateRoute(hq.Id, far.Id, copper, 2, Owners.Player) == null, "a line to it");
        var line = Sim.State.Routes[^1];
        _main.Input.SelectRoute(line.Id);
        _main.Hud.Mode = HudMode.Build;
        await ClickNamed("Support");
        await ClickNamed("Supportfield_maintenance_vehicle");
        await Frames(15);
        Check(line.Places.Count == 3 && line.Places[2].Type == kit, "a convoy takes one as its support vehicle");
        BarFits("a convoy with a field maintenance vehicle");
        await Snap("maintenance_convoy");
        if (!Looking) return;
        _main.Input.Select(hq.Id);
        await Frames(20);
        await Frames(20);
        await Snap("maintenance_hq");
        if (Named("Order_field_maintenance_vehicle") is { } order) await Move(order.GetGlobalRect().GetCenter());
        await Frames(60);
        BarFits("the headquarters' vehicles");
        await Snap("maintenance_build");
    }
}
