using System.Numerics;
using LogRts.Sim;

namespace LogRts.SimTests;

public static partial class Tests
{
    static List<int> Park(BattleSim sim, string type, int count, float x = 150, float z = 100)
    {
        var at = Hq(sim).Center;
        return Enumerable.Range(0, count).Select(k => Drop(sim, type, Owners.Player, at + new Vector2(x + k % 5 * 18, z + k / 5 * 18))).ToList();
    }

    static string Suggested(BattleSim sim) => string.Join(", ", sim.SuggestCompany(Owners.Player)
        .Where(l => l.Count > 0).Select(l => $"{l.Count} {Data.Units[l.Type].Id}"));

    public static void ASuggestedCompanyIsTheStandardOneWithinWhatACompanyMayHave()
    {
        var sim = Bare();
        Check(!sim.CanSuggestCompany(Owners.Player) && Suggested(sim) == "", "something is suggested with no vehicles");
        Park(sim, "mobile_command_post", 2);
        Park(sim, "fuel_tanker", 4, z: 140);
        Check(!sim.CanSuggestCompany(Owners.Player) && Suggested(sim) == "", $"support alone is no company ({Suggested(sim)})");
        Park(sim, "main_battle_tank", 8, z: 180);
        Park(sim, "armed_robot", 6, z: 220);
        Park(sim, "recon_vehicle", 4, z: 260);
        Park(sim, "supply_truck", 4, z: 300);
        Park(sim, "field_maintenance_vehicle", 3, z: 340);
        Check(sim.CanSuggestCompany(Owners.Player) && sim.FreeCompanyNumber(Owners.Player) == 1, "nothing to suggest with plenty of vehicles");
        Check(Suggested(sim) == "4 main_battle_tank, 3 armed_robot, 2 recon_vehicle, 1 mobile_command_post, 1 fuel_tanker, 1 supply_truck, 1 field_maintenance_vehicle",
            $"with plenty: {Suggested(sim)}");
        var lines = sim.SuggestCompany(Owners.Player).ToDictionary(l => Data.Units[l.Type].Id);
        Check(lines["main_battle_tank"] is { Free: 8, Most: 8 } && lines["mobile_command_post"] is { Free: 2, Most: 1 }
            && lines["fuel_tanker"] is { Free: 4, Most: 3 } && lines["field_maintenance_vehicle"] is { Free: 3, Most: 2 }, "the free numbers or the limits are wrong");
    }

    public static void ASuggestedCompanyMakesUpShortTanksAndGivesASmallForceLessSupport()
    {
        var sim = Bare();
        Park(sim, "mobile_command_post", 1);
        Park(sim, "fuel_tanker", 1, z: 130);
        Park(sim, "supply_truck", 1, z: 160);
        Park(sim, "field_maintenance_vehicle", 1, z: 190);
        Park(sim, "main_battle_tank", 2, z: 220);
        Check(Suggested(sim) == "2 main_battle_tank", $"two tanks: {Suggested(sim)}");
        Park(sim, "main_battle_tank", 1, x: 200, z: 220);
        Check(Suggested(sim) == "3 main_battle_tank, 1 fuel_tanker, 1 supply_truck", $"three tanks: {Suggested(sim)}");
        Park(sim, "armed_robot", 5, z: 260);
        Park(sim, "drone_launcher", 4, z: 300);
        // The missing tank comes from the spare robots; missing recon vehicles stay missing.
        Check(Suggested(sim) == "3 main_battle_tank, 4 armed_robot, 1 mobile_command_post, 1 fuel_tanker, 1 supply_truck, 1 field_maintenance_vehicle",
            $"short of a tank: {Suggested(sim)}");

        var other = Bare();
        Park(other, "main_battle_tank", 1);
        Park(other, "drone_launcher", 5, z: 140);
        Check(Suggested(other) == "1 main_battle_tank, 3 drone_launcher", $"short of tanks with nothing but launchers: {Suggested(other)}");
    }

    public static void ASuggestedCompanyTakesOnlyFreeVehiclesAndCountsVariantsUnderTheirType()
    {
        var sim = Bare();
        var tanks = Park(sim, "main_battle_tank", 5);
        int hybrid = Park(sim, "main_battle_tank_hybrid", 1, z: 140)[0];
        SuggestedLine Tanks() => sim.SuggestCompany(Owners.Player)[0];
        Check(Tanks() is { Free: 6, Count: 4 }, $"a variant doesn't count as its type ({Tanks().Free})");

        Unit Of(int id) => sim.State.Units[sim.UnitIndex(id)];
        sim.FormCompany(1, new[] { tanks[0] }, Owners.Player);
        sim.State.Units[sim.UnitIndex(tanks[1])].Route = 1; // on a supply line
        sim.State.Units[sim.UnitIndex(tanks[2])].RepairAt = Hq(sim).Id;
        sim.State.Units[sim.UnitIndex(tanks[3])].Resupplying = true;
        sim.State.Units[sim.UnitIndex(tanks[4])].BuildJob = -1;
        Check(Tanks() is { Free: 1, Count: 1 } && sim.IsFree(Of(hybrid), Owners.Player), $"one at work is free ({Tanks().Free})");
        Check(sim.FreeCompanyNumber(Owners.Player) == 2, "the number in use is offered");

        var (number, error) = sim.FormCompanyAt(new Dictionary<int, int> { [Data.Unit("main_battle_tank")] = 4 }, Hq(sim).Center + new Vector2(200, 200), Owners.Player);
        Check(error == null && number == 2 && sim.CompanyMembers(2, Owners.Player).SequenceEqual(new[] { hybrid }), $"the variant isn't taken ({error})");

        var out_ = Bare();
        out_.FullCoverage = false;
        int far = Add(out_, "armed_robot", Owners.Player, FarSpot(out_));
        Run(out_, 1);
        var robot = out_.State.Units[out_.UnitIndex(far)];
        Check(out_.IsOutOfNetwork(robot) && !out_.IsFree(robot, Owners.Player) && !out_.CanSuggestCompany(Owners.Player), "a robot out of the network is free");
    }

    public static void ACompanyFormedAtAPointTakesTheNearestFreeVehiclesAndSendsThemThereAsOne()
    {
        var sim = Bare();
        int tank = Data.Unit("main_battle_tank"), post = Data.Unit("mobile_command_post");
        var near = Park(sim, "main_battle_tank", 3, x: 150);
        var far = Park(sim, "main_battle_tank", 3, x: 400);
        var posts = Park(sim, "mobile_command_post", 2, z: 140);
        var goal = Open(sim, Hq(sim).Center + new Vector2(120, 220));
        var counts = new Dictionary<int, int> { [tank] = 4, [post] = 2 };
        sim.FormCompany(5, new[] { near[0] }, Owners.Player); // taken since it was suggested: another takes its place
        var (number, error) = sim.FormCompanyAt(counts, goal, Owners.Player);
        var members = sim.CompanyMembers(number, Owners.Player);
        Check(error == null && number == 1 && members.Count == 5, $"company {number} of {members.Count} ({error})");
        Check(near.Skip(1).All(members.Contains) && far.Count(members.Contains) == 2 && posts.Count(members.Contains) == 1,
            "not the nearest ones, or more command posts than a company may have");
        var units = members.Select(id => sim.State.Units[sim.UnitIndex(id)]).ToList();
        Check(units.All(u => u.Mode == UnitMode.Moving && u.March != 0 && u.March == units[0].March && u.Joining == JoinPhase.None
            && Vector2.Distance(u.Slot, goal) < 80), "they aren't all on one march to the point");

        // What is left, fewer than asked for, gathers where nothing can stand: beside it.
        var (second, no) = sim.FormCompanyAt(counts, Hq(sim).Center, Owners.Player);
        var rest = sim.CompanyMembers(second, Owners.Player);
        Check(no == null && second == 2 && rest.Count == 2, $"company {second} of {rest.Count} ({no})");
        Check(rest.All(id => sim.State.Units[sim.UnitIndex(id)] is var u && sim.Map.PassableAt(u.Slot) && Vector2.Distance(u.Slot, Hq(sim).Center) < 150), "not sent beside it");
        Check(sim.FormCompanyAt(counts, goal, Owners.Player) is { Number: 0, Error: not null }, "a company of nobody");

        sim.Disband(1, Owners.Player);
        var spot = sim.GatheringBesideBase(counts, Owners.Player);
        int cell = sim.Map.CellAt(spot);
        Check(sim.Map.Passable(cell) && sim.Map.RoadCells[cell] == 0 && sim.Map.Occupant[cell] == 0 && Vector2.Distance(spot, Hq(sim).Center) < 150,
            $"the gathering place without a pick is {Vector2.Distance(spot, Hq(sim).Center):0} m from the base");
    }
}
