using System.Numerics;
using LogRts.Sim;

namespace LogRts.SimTests;

// Rally points, vehicles that join their company by themselves, and what a new vehicle comes with.
public static partial class Tests
{
    /// <summary>A bare battle with a vehicle plant and plenty of everything.</summary>
    static (BattleSim Sim, Building Plant) Factory()
    {
        var sim = Bare("signal_discipline", "sensor_fusion", "hybrid_drives", "electric_drive");
        Fill(sim, 5000);
        return (sim, Damaged(sim, "vehicle_plant", 1, HqCell(sim) - 9));
    }

    /// <summary>Builds one vehicle and stops at the tick it comes out.</summary>
    static int Make(BattleSim sim, Building plant, string type)
    {
        Check(sim.QueueUnit(plant.Id, Data.Unit(type), Owners.Player) is null, $"couldn't order a {type}");
        int next = sim.State.UnitCount;
        for (int t = 0; t < 3000 && sim.State.UnitCount == next; t++) { Array.Fill(Hq(sim).Stock, 5000); sim.Tick(); }
        Check(sim.State.UnitCount == next + 1, $"the {type} was never built");
        return sim.State.Units[next].Id;
    }

    static void Until(BattleSim sim, Func<bool> done, float seconds, string what)
    {
        for (int t = 0; t < seconds / BattleSim.TickSeconds; t++) { if (done()) return; sim.Tick(); }
        Check(done(), what + string.Join("; ", Enumerable.Range(0, sim.State.UnitCount).Select(i => sim.State.Units[i]).Select(u => $" {u.Id} {u.Joining} {u.Mode} {u.Pos} to {u.Slot} company {u.Company}")));
    }

    static float Apart(BattleSim sim, int a, int b) => Vector2.Distance(Get(sim, a).Pos, Get(sim, b).Pos);

    public static void NewVehiclesComeFullySuppliedAndTakeNothingFromStock()
    {
        var (sim, plant) = Factory();
        foreach (string type in Data.Buildings[Data.Building("vehicle_plant")].Produces)
        {
            Check(sim.QueueUnit(plant.Id, Data.Unit(type), Owners.Player) == null, type);
            int next = sim.State.UnitCount;
            // Paid for already: with nothing left in the base it still comes out complete.
            for (int t = 0; t < 3000 && sim.State.UnitCount == next; t++)
            {
                foreach (string good in new[] { "fuel", "ammunition", "strike_drones" }) Hq(sim).Stock[Data.Good(good)] = 0;
                plant.Stock.AsSpan().Clear();
                sim.Tick();
            }
            Check(sim.State.UnitCount == next + 1, $"no {type}");
            var u = sim.State.Units[next];
            var s = sim.StatsOf(u);
            Check(u.Fuel >= s.FuelCapacity * 0.99f && u.Ammo == s.AmmoCapacity && u.Drones == s.DroneCapacity, $"{type}: fuel {u.Fuel} of {s.FuelCapacity}, ammunition {u.Ammo} of {s.AmmoCapacity}, drones {u.Drones} of {s.DroneCapacity}");
            // It starts to load only now, a little each tick.
            Check(Data.Units[u.Type].Tender is not { } t2 || u.Store < t2.Capacity * 0.1f, $"{type}: what it carries for others isn't free");
            Array.Fill(Hq(sim).Stock, 5000);
        }
    }

    public static void NewVehiclesDriveToTheRallyPointAndCargoTrucksStay()
    {
        var (sim, plant) = Factory();
        var at = FromHq(sim, 200, 0);
        Check(sim.SetRally(plant.Id, at, Owners.Player) == null && plant.Rally is { Unit: 0 }, "not set");
        int tank = Make(sim, plant, "main_battle_tank");
        // On its way it is saved with the battle, and so is the rally point.
        Run(sim, 1);
        sim = SaveGame.Read(SaveGame.Write(sim), Data);
        sim.FullCoverage = true;
        plant = sim.FindBuilding(plant.Id)!;
        Check(plant.Rally is { } r && r.At == at && Get(sim, tank).Joining == JoinPhase.OnTheWay, "lost in the save");
        int second = Make(sim, plant, "recon_vehicle"), tanker = Make(sim, plant, "fuel_tanker"), truck = Make(sim, plant, "cargo_truck");
        Until(sim, () => new[] { tank, second, tanker }.All(id => Get(sim, id) is { Joining: JoinPhase.None, Mode: UnitMode.Idle }), 90, "they didn't arrive");
        Check(new[] { tank, second, tanker }.All(id => Vector2.Distance(Get(sim, id).Pos, at) < 40 && Get(sim, id).Company == 0), "not at the rally point");
        Check(Apart(sim, tank, second) > 6, "they stand on top of each other");
        Check(Get(sim, tanker).Store > 100, "the tanker left without loading");
        Check(Get(sim, truck).Mode == UnitMode.Docked, "a cargo truck belongs in the base");
        // An order given on the way ends it; without a rally point they stay.
        int third = Make(sim, plant, "main_battle_tank");
        sim.StopUnits(new[] { third }, Owners.Player);
        sim.ClearRally(plant.Id, Owners.Player);
        int fourth = Make(sim, plant, "main_battle_tank");
        Run(sim, 5);
        Check(plant.Rally == null && Get(sim, third).Mode == UnitMode.Idle && Get(sim, fourth) is { Mode: UnitMode.Idle, Joining: JoinPhase.None }, "they went anyway");
    }

    public static void RallyPointsAreRefusedWhereTheyMakeNoSense()
    {
        var (sim, plant) = Factory();
        var at = FromHq(sim, 150, 0);
        int foe = Add(sim, "recon_vehicle", Owners.Enemy, FarSpot(sim));
        Check(sim.SetRally(Damaged(sim, "warehouse", 1, HqCell(sim) + 9).Id, at, Owners.Player) != null, "a warehouse makes nothing");
        Check(sim.SetRally(plant.Id, at, Owners.Enemy) != null, "somebody else's building");
        Check(sim.SetRallyUnit(plant.Id, foe, Owners.Player) != null, "an enemy vehicle");
        // An island nobody can reach.
        int n = sim.Map.Size, c = sim.Map.CellAt(FromHq(sim, 400, 0));
        for (int z = -30; z <= 30; z++)
            for (int x = -30; x <= 30; x++)
                if (Math.Max(Math.Abs(x), Math.Abs(z)) > 3 && c + z * n + x is >= 0 and var i && i < n * n) sim.Map.Cost[i] = 0;
        Check(sim.SetRally(plant.Id, sim.Map.Center(c), Owners.Player) != null && plant.Rally == null, "no way there");
    }

    public static void ARallyPointOnAVehicleFollowsItAndItsCompany()
    {
        var (sim, plant) = Factory();
        var at = FromHq(sim, 200, 0);
        int lead = Put(sim, "main_battle_tank", at), mate = Put(sim, "recon_vehicle", at + new Vector2(0, 20));
        // Alone, it is just a place that moves.
        Check(sim.SetRallyUnit(plant.Id, lead, Owners.Player) == null, "refused");
        int alone = Make(sim, plant, "main_battle_tank");
        Check(Get(sim, alone) is { Company: 0, Joining: not JoinPhase.None }, "it should go there without a company");
        // Its company is whichever it is in when a vehicle comes out.
        sim.FormCompany(2, new[] { lead, mate }, Owners.Player);
        Run(sim, 0.5f);
        Check(plant.Rally!.Company == 2, "the rally point missed the new company");
        int joins = Make(sim, plant, "main_battle_tank");
        Check(Get(sim, joins).Company == 2, "not in the company");
        // The company moves on, and the new one goes after it.
        sim.MoveUnits(new[] { lead, mate }, FromHq(sim, 420, 0), Owners.Player);
        Until(sim, () => Get(sim, joins).Joining == JoinPhase.None && Get(sim, lead).Mode == UnitMode.Idle, 120, "it never caught up");
        Check(Apart(sim, joins, lead) < 60 && Vector2.Distance(plant.Rally.At, Get(sim, lead).Pos) < 2, $"{Apart(sim, joins, lead):0} m from the one it follows");
        // Full of a type: it still goes there, on its own.
        var tankers = Enumerable.Range(0, 3).Select(k => Put(sim, "fuel_tanker", Get(sim, lead).Pos - new Vector2(30, k * 14))).ToList();
        foreach (int id in tankers) sim.JoinCompany(id, 2, Owners.Player);
        Check(Get(sim, Make(sim, plant, "fuel_tanker")) is { Company: 0, Joining: not JoinPhase.None }, "a fourth tanker");
        // Lost, the nearest of its company takes its place.
        Ref(sim, lead).Health = 0;
        Run(sim, 1);
        Check(sim.UnitIndex(lead) < 0 && plant.Rally is { Company: 2 } next && sim.UnitIndex(next.Unit) >= 0, "nobody took its place");
        // With nobody left there is no rally point, and the player hears of it.
        foreach (int id in sim.CompanyMembers(2, Owners.Player)) Ref(sim, id).Health = 0;
        bool told = false;
        for (int t = 0; t < 20; t++) { sim.Events.Clear(); sim.Tick(); told |= sim.Events.Exists(e => e.Kind == BattleEventKind.RallyLost); }
        Check(plant.Rally == null && told, "still sending vehicles to where they died");
    }

    public static void AVehiclePutInACompanyDrivesToItByEveryRoute()
    {
        var sim = Bare();
        var at = FromHq(sim, 350, 0);
        var core = Enumerable.Range(0, 3).Select(k => Put(sim, "main_battle_tank", at + new Vector2(0, k * 14))).ToList();
        sim.FormCompany(1, core, Owners.Player);
        var far = Enumerable.Range(0, 4).Select(k => Put(sim, "recon_vehicle", FromHq(sim, 80, k * 14 - 30))).ToList();
        int beside = Put(sim, "recon_vehicle", at + new Vector2(15, 7));
        Check(core.All(id => Get(sim, id).Joining == JoinPhase.None), "a company that stands together went somewhere");
        // One by one, several at once, the nearest free one, and by replacing the company with a larger selection.
        Check(sim.JoinCompany(far[0], 1, Owners.Player) == null && sim.AddToCompany(1, new[] { far[1], beside }, Owners.Player) == null, "refused");
        Check(sim.Reinforce(1, Data.Unit("recon_vehicle"), Owners.Player) == null, "nobody to reinforce with");
        sim.FormCompany(1, sim.CompanyMembers(1, Owners.Player).Concat(far).Distinct().ToList(), Owners.Player);
        Check(far.All(id => Get(sim, id) is { Joining: JoinPhase.OnTheWay, Mode: UnitMode.Moving, Company: 1 }), "not all of them set off");
        Check(Get(sim, beside).Mode == UnitMode.Idle && core.All(id => Get(sim, id).Mode == UnitMode.Idle), "somebody who is there already moved");
        Until(sim, () => far.All(id => Get(sim, id).Joining == JoinPhase.None), 60, "they never got there");
        Check(far.All(id => core.Min(c => Apart(sim, id, c)) < 45), "too far from the company");
        // Of a new company, those apart come to where most of them are.
        int one = Put(sim, "recon_vehicle", FromHq(sim, 100, 0));
        var two = Enumerable.Range(0, 2).Select(k => Put(sim, "recon_vehicle", FromHq(sim, 300, 60 + k * 14))).ToList();
        sim.FormCompany(2, two.Append(one).ToList(), Owners.Player);
        Check(Get(sim, one).Joining == JoinPhase.OnTheWay && two.All(id => Get(sim, id).Mode == UnitMode.Idle), "the wrong ones went");
        // Taken out of the company on the way, it stops.
        sim.RemoveFromCompany(one, Owners.Player);
        Check(Get(sim, one) is { Joining: JoinPhase.None, Mode: UnitMode.Idle }, "it drove on");
    }

    public static void AnOrderToAJoiningVehicleComesBeforeJoining()
    {
        var sim = Bare();
        var at = FromHq(sim, 500, 0);
        var core = Enumerable.Range(0, 2).Select(k => Put(sim, "main_battle_tank", at + new Vector2(0, k * 14))).ToList();
        sim.FormCompany(1, core, Owners.Player);
        int[] late = Enumerable.Range(0, 3).Select(k => Put(sim, "recon_vehicle", FromHq(sim, 60, k * 14))).ToArray();
        sim.AddToCompany(1, late, Owners.Player);
        // By itself, or with only some of the others, it does as it is told and stays there.
        var spot = FromHq(sim, 90, -60);
        sim.MoveUnits(new[] { late[0] }, spot, Owners.Player);
        sim.StopUnits(new[] { late[1] }, Owners.Player);
        Check(Get(sim, late[0]).Joining == JoinPhase.None && Get(sim, late[1]) is { Joining: JoinPhase.None, Mode: UnitMode.Idle }, "still joining");
        Run(sim, 15);
        Check(Vector2.Distance(Get(sim, late[0]).Pos, spot) < 15, "it didn't stay where it was sent");
        // The whole company marches off: whoever is far behind doesn't hold it up, and goes to where it is headed.
        for (int k = 0; k < 2; k++) sim.RemoveFromCompany(late[k], Owners.Player);
        Ref(sim, late[2]).Pos = FromHq(sim, 60, 0);
        sim.JoinCompany(late[2], 1, Owners.Player);
        var goal = FromHq(sim, 420, 60);
        sim.AttackMove(sim.CompanyMembers(1, Owners.Player), goal, Owners.Player);
        Check(Get(sim, late[2]) is { Joining: JoinPhase.OnTheWay, Order: UnitOrder.None } && core.All(id => Get(sim, id).Order == UnitOrder.AttackMove), "the march should leave it out");
        Until(sim, () => Get(sim, late[2]).Joining == JoinPhase.None && core.All(id => Get(sim, id).Mode == UnitMode.Idle), 240, "it never caught up");
        Check(core.Min(id => Apart(sim, id, late[2])) < 60, "it went to the old place");
    }

    public static void AVehicleAtWorkFinishesItBeforeJoiningItsCompany()
    {
        var sim = Bare();
        Fill(sim);
        int tank = Put(sim, "main_battle_tank", FromHq(sim, 300, 0)), engineer = Put(sim, "engineering_vehicle", FromHq(sim, 40, 30));
        sim.FormCompany(1, new[] { tank }, Owners.Player);
        var site = Site(sim, "machine_shop", HqCell(sim) - 9);
        Check(sim.AssignBuild(new[] { engineer }, site.Id, Owners.Player) == null, "couldn't assign it");
        sim.JoinCompany(engineer, 1, Owners.Player);
        Run(sim, 3);
        Check(Get(sim, engineer) is { Joining: JoinPhase.Waiting, BuildJob: not 0 }, "it left its work");
        Until(sim, () => site.Complete, 180, "never built");
        Until(sim, () => Get(sim, engineer).Joining == JoinPhase.None, 60, "it never joined");
        Check(Apart(sim, engineer, tank) < 60, $"{Apart(sim, engineer, tank):0} m away");
    }
}
