using System.Numerics;
using LogRts.Sim;
using LogRts.Sim.Ai;

namespace LogRts.SimTests;

public static partial class Tests
{
    // ---- Equal sides ----

    /// <summary>An empty, open map on which the enemy follows the same rules as the player.</summary>
    static BattleSim Equal()
    {
        var sim = Bare();
        sim.State.Setup.EqualSides = true;
        return sim;
    }

    /// <summary>For Clash.cs: open ground, both sides under full rules, and a vehicle put down on it.</summary>
    internal static BattleSim OpenGround() => Equal();
    internal static int Drop(BattleSim sim, string type, int owner, Vector2 at) => Add(sim, type, owner, Open(sim, at));

    /// <summary>A finished enemy depot near a cell. Put up before it could be asked to pay, and filled.</summary>
    static Building EnemyDepot(BattleSim sim, int nearCell, float stock = 200)
    {
        Survey(sim);
        int type = Data.Building("depot"), n = sim.Map.Size;
        int spot = sim.Map.Nearest(nearCell, 40, i => sim.CheckPlacement(type, i % n, i / n, Owners.Player) == null);
        Check(spot >= 0, "no spot for an enemy depot");
        bool equal = sim.State.Setup.EqualSides;
        sim.State.Setup.EqualSides = false;
        Check(sim.PlaceBuilding(type, spot % n, spot / n, Owners.Enemy) == null, "couldn't put up the enemy depot");
        sim.State.Setup.EqualSides = equal;
        var depot = sim.State.Buildings[^1];
        (depot.Complete, depot.Progress) = (true, 1);
        Array.Fill(depot.Stock, stock);
        return depot;
    }

    static int Spot(BattleSim sim, string type, Building near, int owner)
    {
        int t = Data.Building(type), n = sim.Map.Size;
        int spot = sim.Map.Nearest(sim.Map.CellAt(near.Center), 12, i => sim.CheckPlacement(t, i % n, i / n, owner) == null);
        Check(spot >= 0, $"no spot for a {type}");
        return spot;
    }

    static string? PlaceAt(BattleSim sim, string type, int cell, int owner) =>
        sim.PlaceBuilding(Data.Building(type), cell % sim.Map.Size, cell / sim.Map.Size, owner);

    static void Lay(BattleSim sim, int from, int to)
    {
        var road = sim.PlanRoad(from, to);
        Check(road != null, "no way for a road");
        foreach (int c in road!) sim.Map.SetRoad(c, RoadKind.Built);
    }

    static int Gate(BattleSim sim, Building b) => sim.Map.Index(b.X + 1, b.Z + b.H);

    static (BattleSim Sim, Building Depot) SetupDepot(bool equal)
    {
        var setup = Setup("sandbox");
        setup.Forces.Clear();
        setup.EqualSides = equal;
        setup.Buildings.Add(new BuildingSpec { Owner = Owners.Enemy, Type = "depot", At = 0.7f });
        var sim = BattleSim.New(Data, setup);
        var depot = sim.Hubs.Single(h => h.Owner == Owners.Enemy);
        depot.Stock[Data.Good("steel")] = depot.Stock[Data.Good("parts")] = 100;
        return (sim, depot);
    }

    public static void AFullEnemyPaysForItsBuildings()
    {
        var (sim, depot) = SetupDepot(true);
        int steel = Data.Good("steel"), cell = Spot(sim, "warehouse", depot, Owners.Enemy);
        Check(PlaceAt(sim, "warehouse", cell, Owners.Enemy) == null, "refused");
        Near(depot.Stock[steel], 70, 0.01f, "steel once marked out");
        var site = sim.State.Buildings[^1];
        Check(sim.Demolish(site.Id, Owners.Enemy) == null, "couldn't call it off");
        Near(depot.Stock[steel], 100, 0.01f, "steel after calling it off");
        depot.Stock[steel] = 10;
        Check(PlaceAt(sim, "warehouse", cell, Owners.Enemy) != null, "built without the steel");
        Near(depot.Stock[steel], 10, 0.01f, "steel after the refusal");
    }

    public static void AnEnemyWithoutEqualSidesStillPaysNothing()
    {
        var (sim, depot) = SetupDepot(false);
        Check(PlaceAt(sim, "warehouse", Spot(sim, "warehouse", depot, Owners.Enemy), Owners.Enemy) == null, "refused");
        Near(depot.Stock[Data.Good("steel")], 100, 0.01f, "steel");
    }

    public static void AFreeEnemyEngineerBuildsItsOwnSite()
    {
        var sim = Equal();
        var depot = EnemyDepot(sim, HqCell(sim) + 30);
        Check(PlaceAt(sim, "warehouse", Spot(sim, "warehouse", depot, Owners.Enemy), Owners.Enemy) == null, "refused");
        var site = sim.State.Buildings[^1];
        var mine = Add(sim, "engineering_vehicle", Owners.Player, Beside(sim, site));
        Add(sim, "engineering_vehicle", Owners.Enemy, Open(sim, site.Center + new Vector2(0, 60)));
        var stood = Get(sim, mine).Pos;
        Run(sim, 40);
        Check(site.Complete, "not built");
        Check(Vector2.Distance(Get(sim, mine).Pos, stood) < 1 && Get(sim, mine).BuildJob == 0, "the player's engineer went to work");
    }

    public static void EachSidePaysForTheBridgeItRepairs()
    {
        var (sim, bridge, x, z) = River();
        sim.State.Setup.EqualSides = true;
        var depot = EnemyDepot(sim, sim.Map.Index(x + 24, z), 500);
        Shell(sim, bridge, Owners.Player);
        int steel = Data.Good("steel");
        float before = Hq(sim).Stock[steel], cost = sim.RepairCost(bridge);
        int engineer = Add(sim, "engineering_vehicle", Owners.Enemy, sim.Map.Center(sim.Map.Index(x + 4, z)));
        Check(sim.AssignBuild(new[] { engineer }, bridge.Id, Owners.Enemy) == null, "couldn't send an engineer");
        Run(sim, 40);
        Check(!bridge.Down && bridge.Health == 1, "not repaired");
        Near(depot.Stock[steel], 500 - cost, 0.01f, "the enemy's steel");
        Near(Hq(sim).Stock[steel], before, 0.01f, "the player's steel");
    }

    // ---- Roads ----

    public static void EachSideLaysAndPaysForItsOwnRoads()
    {
        var sim = Equal();
        var depot = EnemyDepot(sim, HqCell(sim) + 40);
        var hq = Hq(sim);
        int steel = Data.Good("steel"), mine = Gate(sim, hq) + sim.Map.Size, theirs = Gate(sim, depot);
        Check(sim.BuildRoad(mine, mine - 6, Owners.Player) == null && sim.BuildRoad(theirs, theirs + 6, Owners.Enemy) == null, "couldn't plan");
        Add(sim, "engineering_vehicle", Owners.Player, sim.Map.Center(mine));
        Add(sim, "engineering_vehicle", Owners.Enemy, sim.Map.Center(theirs));
        float ours = hq.Stock[steel], enemys = depot.Stock[steel];
        Run(sim, 2);
        Check(hq.Stock[steel] < ours && depot.Stock[steel] < enemys, "a side didn't pay for its road");
        int left = sim.PlannedRoad(Owners.Enemy).Count;
        Check(left > 0, "too short a road to cancel");
        sim.CancelRoads(Owners.Enemy);
        Check(sim.PlannedRoad(Owners.Player).Count > 0 && sim.PlannedRoad(Owners.Enemy).Count == 0, "canceled the wrong queue");
        float after = depot.Stock[steel];
        Run(sim, 30);
        Check(sim.PlannedRoad(Owners.Player).Count == 0, "the player's road stopped too");
        Near(depot.Stock[steel], after, 0.01f, "the enemy's steel after canceling");
    }

    public static void TheResultCountsTheRoadThePlayerBuilt()
    {
        var sim = Equal();
        int from = Gate(sim, Hq(sim)) + sim.Map.Size;
        Check(sim.BuildRoad(from, from + 4, Owners.Player) == null, "couldn't plan");
        int cells = sim.PlannedRoad(Owners.Player).Count;
        Add(sim, "engineering_vehicle", Owners.Player, sim.Map.Center(from));
        Run(sim, 30);
        Check(cells > 0 && sim.Result().RoadCellsBuilt == cells, $"{sim.Result().RoadCellsBuilt} of {cells} cells counted");
    }

    public static void APlannedRoadGoesRoundWhatIsBuiltOnIt()
    {
        var sim = Equal();
        int n = sim.Map.Size, from = Gate(sim, Hq(sim)) + n, to = from + 14 * n + 12;
        EnemyDepot(sim, HqCell(sim) + 60);
        Check(sim.BuildRoad(from, to, Owners.Player) == null, "couldn't plan");
        // The enemy doesn't know of the plan, and builds across it.
        var plan = sim.Roads(Owners.Player).Single().Queue;
        int across = plan[plan.Count / 2];
        Check(PlaceAt(sim, "depot", across, Owners.Enemy) is var refused && refused == null, $"couldn't build on the plan: {refused}");
        Check(sim.PlannedRoad(Owners.Player).Any(c => sim.Map.Occupant[c] != 0), "nothing is in the way of the road");
        Add(sim, "engineering_vehicle", Owners.Player, sim.Map.Center(from));
        Run(sim, 60);
        Check(sim.PlannedRoad(Owners.Player).Count == 0, "not finished");
        var seen = new HashSet<int> { from };
        var next = new Queue<int>(seen);
        while (next.TryDequeue(out int c))
            foreach (int step in new[] { 1, -1, n, -n, n + 1, n - 1, 1 - n, -n - 1 })
                if (sim.Map.RoadCells[c + step] != 0 && seen.Add(c + step)) next.Enqueue(c + step);
        Check(seen.Contains(to), "the road has a gap in it");
    }

    // ---- What each side knows ----

    /// <summary>Two headquarters on open ground and nothing else that looks or fights.</summary>
    static BattleSim Fogged()
    {
        var sim = Equal();
        sim.FullCoverage = false;
        return sim;
    }

    static Building PlayerDepot(BattleSim sim, Vector2 near)
    {
        var depot = Place(sim, "depot", sim.Map.CellAt(near));
        (depot.Complete, depot.Progress) = (true, 1);
        return depot;
    }

    public static void EachSideRemembersOnlyWhatItSaw()
    {
        var sim = Fogged();
        var home = FarAfield(sim);
        var depot = PlayerDepot(sim, FromHq(sim, 300, 0));
        Run(sim, 0.6f);
        var theirs = sim.State.Memory(Owners.Enemy);
        Check(theirs.Memories.Count == 0 && !depot.Seen, "the enemy knows of it from the start");
        int scout = Add(sim, "engineering_vehicle", Owners.Enemy, Open(sim, depot.Center + new Vector2(60, 0)));
        Run(sim, 0.6f);
        Check(theirs.Memories.Any(m => m.Id == depot.Id) && depot.Seen, "the enemy's scout saw nothing");
        Check(sim.State.Memories.Count == 0, "the player remembers their own depot");
        long seen = theirs.Memories.First(m => m.Id == depot.Id).SeenAt;
        MoveTo(sim, scout, home);
        Check(!sim.InSight(depot, Owners.Enemy), "the scout still sees it");
        long gone = theirs.Memories.First(m => m.Id == depot.Id).SeenAt;
        Check(gone >= seen && gone < sim.State.Tick, "the tick it was last seen is wrong");
        depot.Health = 0.5f;
        Run(sim, 0.6f);
        Check(theirs.Memories.First(m => m.Id == depot.Id).Health == 1, "damage out of sight is known");
        int cell = sim.Map.CellAt(home);
        Check(sim.CellExplored(cell, Owners.Enemy) && !sim.CellExplored(cell), "the sides share what they have explored");
        var loaded = SaveGame.Read(SaveGame.Write(sim), Data);
        Check(loaded.State.Memory(Owners.Enemy).Memories.Count == theirs.Memories.Count && loaded.CellInSight(cell, Owners.Enemy), "the save forgets");
    }

    public static void AFullEnemysRobotsNeedTheNetwork()
    {
        var sim = Fogged();
        sim.NoDeaths = true;
        var far = FarAfield(sim);
        int robot = Add(sim, "armed_robot", Owners.Enemy, far);
        int victim = Add(sim, "engineering_vehicle", Owners.Player, Open(sim, far + new Vector2(0, 80)));
        float Damage()
        {
            sim.State.Units[sim.UnitIndex(victim)].Health = 1;
            // Aim is luck, so over many shots.
            float lost = 0;
            for (int t = 0; t < 1200; t++)
            {
                float before = Get(sim, victim).Health;
                sim.Tick();
                lost += MathF.Max(0, before - Get(sim, victim).Health);
                sim.State.Units[sim.UnitIndex(victim)].Health = 1;
                sim.State.Units[sim.UnitIndex(robot)].Ammo = 100;
            }
            return lost;
        }
        Run(sim, 0.6f);
        Check(sim.IsOutOfNetwork(Get(sim, robot)), "linked with no network");
        sim.MoveUnits(new[] { robot }, far + new Vector2(60, 0), Owners.Enemy);
        Check(Get(sim, robot).Mode == UnitMode.Idle, "it took an order");
        float alone = Damage();
        Add(sim, "mobile_command_post", Owners.Enemy, Open(sim, far + new Vector2(0, -60)));
        Run(sim, 0.6f);
        Check(!sim.IsOutOfNetwork(Get(sim, robot)), "a command post doesn't link it");
        float linked = Damage();
        Check(alone > 0 && linked > alone * 1.15f, $"damage {alone} alone and {linked} linked");
        sim.MoveUnits(new[] { robot }, far + new Vector2(60, 0), Owners.Enemy);
        Check(Get(sim, robot).Mode != UnitMode.Idle, "it takes no order when linked");
    }

    public static void AFullEnemyCantTargetWhatItHasntSeen()
    {
        var sim = Fogged();
        sim.NoDeaths = true;
        var far = FarAfield(sim);
        var depot = PlayerDepot(sim, FromHq(sim, 250, 0));
        int tank = Add(sim, "main_battle_tank", Owners.Enemy, far);
        int truck = Add(sim, "engineering_vehicle", Owners.Player, FromHq(sim, 120, 0));
        Run(sim, 0.6f);
        Check(sim.Attack(new[] { tank }, truck, Owners.Enemy) != null, "ordered against an unseen vehicle");
        Check(sim.Attack(new[] { tank }, depot.Id, Owners.Enemy) != null, "ordered against an unseen building");
        // In reach of the gun but out of sight: between the two, where only a scout would see it.
        int launcher = Add(sim, "drone_launcher", Owners.Enemy, far);
        depot.Seen = false;
        var rack = Data.Units[Data.Unit("drone_launcher")].Drones!;
        var drone = new Drone { Id = sim.State.NextId++, Launcher = Get(sim, launcher).Type, Owner = Owners.Enemy, Area = depot.Center };
        drone.Pos = drone.PrevPos = depot.Center + new Vector2(rack.Sight + 60, 0);
        sim.State.Drones.Add(drone);
        sim.Tick();
        Check(drone.Target != depot.Id, "a drone hunts a building nobody has seen");
        sim.State.Drones.Clear();

        MoveTo(sim, tank, Open(sim, depot.Center + new Vector2(100, 0)));
        Check(depot.Seen && sim.Attack(new[] { tank }, depot.Id, Owners.Enemy) == null, "can't attack what it sees");
    }

    public static void EnemyRoadsStayHiddenUntilSeen()
    {
        var sim = Fogged();
        int n = sim.Map.Size, from = sim.Map.CellAt(FarAfield(sim));
        Check(Enumerable.Range(0, n * n).All(i => sim.KnownRoad(i) == (sim.Map.RoadCells[i] != 0)), "a road that stood at the start isn't known");
        Run(sim, 0.6f);
        int version = sim.KnownVersion;
        var depot = EnemyDepot(sim, from);
        int a = Gate(sim, depot), b = a + 8 * n;
        Check(sim.BuildRoad(a, b, Owners.Enemy) == null, "couldn't plan");
        var planned = sim.PlannedRoad(Owners.Enemy).ToArray();
        Add(sim, "engineering_vehicle", Owners.Enemy, sim.Map.Center(a));
        Run(sim, 30);
        Check(planned.Length > 0 && planned.All(c => sim.Map.RoadCells[c] != 0 && sim.KnownRoad(c, Owners.Enemy)), "not laid, or its builder doesn't know of it");
        Check(!planned.Any(c => sim.KnownRoad(c)) && sim.KnownVersion == version, "the player knows of it unseen");
        Check(sim.RoadCost(planned).Sum() > 0 && sim.RoadCost(planned, Owners.Enemy).Sum() == 0, "a plan counts on a road nobody has seen");
        sim = SaveGame.Read(SaveGame.Write(sim), Data);
        Check(!planned.Any(c => sim.KnownRoad(c)), "loading gives it away");

        int scout = Add(sim, "recon_vehicle", Owners.Player, Open(sim, sim.Map.Center(b)));
        Run(sim, 0.6f);
        Check(planned.All(c => sim.KnownRoad(c)) && sim.KnownVersion != version, "seen, and still not known");
        MoveTo(sim, scout, FromHq(sim, 60, 0));
        sim = SaveGame.Read(SaveGame.Write(sim), Data);
        Check(planned.All(c => sim.KnownRoad(c)), "forgotten");
    }

    // ---- Trucks and convoys ----

    static void Dock(BattleSim sim, Building hub)
    {
        int id = Add(sim, "cargo_truck", hub.Owner, hub.Center);
        int i = sim.UnitIndex(id);
        (sim.State.Units[i].Mode, sim.State.Units[i].Dock) = (UnitMode.Docked, hub.Id);
    }

    public static void AFullEnemyHaulsBetweenItsHubs()
    {
        var sim = Equal();
        var from = EnemyDepot(sim, HqCell(sim) + 14);
        var to = EnemyDepot(sim, HqCell(sim) + 40, 0);
        Lay(sim, Gate(sim, from), Gate(sim, to));
        int steel = Data.Good("steel");
        Check(sim.CreateRoute(from.Id, to.Id, steel, 2, Owners.Enemy) == null, "no route");
        Dock(sim, from);
        Dock(sim, from);
        Run(sim, 90);
        Check(to.Stock[steel] >= 20, $"delivered {to.Stock[steel]}, {sim.State.Routes[0].Status}");
    }

    public static void AFullEnemyCollectsFromItsRemoteMine()
    {
        var sim = Equal();
        var depot = EnemyDepot(sim, HqCell(sim) + 20);
        int ore = Data.Good("iron_ore");
        depot.Stock[ore] = 0;
        var mine = RemoteSite(sim, "iron_mine", Owners.Enemy, depot);
        Dock(sim, depot);
        Run(sim, 240);
        var route = sim.CollectionRoute(mine);
        Check(route != null && route.Owner == Owners.Enemy && route.To == depot.Id, "no route to its depot");
        Check(depot.Stock[ore] >= 10, $"delivered {depot.Stock[ore]}, {route!.Status}, {mine.Stock[ore]} on site");
    }

    // ---- Fuel, ammunition and companies ----

    public static void AFullEnemyRunsDryAndRefillsAtItsDepot()
    {
        var sim = Equal();
        var depot = EnemyDepot(sim, HqCell(sim) + 30, 0);
        int tank = Add(sim, "main_battle_tank", Owners.Enemy, Open(sim, depot.Center + new Vector2(0, 200)));
        sim.State.Units[sim.UnitIndex(tank)].Fuel = 0.001f;
        sim.State.Units[sim.UnitIndex(tank)].Ammo = 0;
        Run(sim, 2);
        Check(sim.IsOutOfFuel(Get(sim, tank)) && !sim.CanFire(Get(sim, tank)), "still supplied");
        Array.Fill(depot.Stock, 100);
        var at = Open(sim, depot.Center + new Vector2(0, 30));
        int i = sim.UnitIndex(tank);
        sim.State.Units[i].Pos = sim.State.Units[i].PrevPos = at;
        Run(sim, 20);
        Check(sim.FuelShare(Get(sim, tank)) > 0.9f && sim.AmmoShare(Get(sim, tank)) > 0.9f, "not refilled");
        Check(depot.Stock[Data.Good("fuel")] < 100 && depot.Stock[Data.Good("ammunition")] < 100, "from nowhere");
    }

    public static void BothSidesCanHaveACompanyOfTheSameNumber()
    {
        var sim = Equal();
        var depot = EnemyDepot(sim, HqCell(sim) + 40);
        int tank = Add(sim, "main_battle_tank", Owners.Player, Open(sim, Hq(sim).Center + new Vector2(0, 60)));
        int theirs = Add(sim, "main_battle_tank", Owners.Enemy, Open(sim, depot.Center + new Vector2(0, 40)));
        Check(sim.FormCompany(1, new[] { tank }, Owners.Player) && sim.FormCompany(1, new[] { theirs }, Owners.Enemy), "no company");
        Run(sim, 2);
        Check(sim.CompanyLine(1)?.From == Hq(sim).Id && sim.CompanyLine(1, Owners.Enemy)?.From == depot.Id, "each needs a line from its own base");
        // Well away from every base and from each other's guns: a vehicle of one side running low, a tanker of the other beside it.
        var far = FarAfield(sim);
        int low = Add(sim, "engineering_vehicle", Owners.Player, far);
        int tanker = Add(sim, "fuel_tanker", Owners.Enemy, Open(sim, far + new Vector2(20, 0)));
        Check(sim.FormCompany(1, new[] { low }, Owners.Player) && sim.FormCompany(1, new[] { tanker }, Owners.Enemy), "no company");
        sim.State.Units[sim.UnitIndex(low)].Fuel = 2;
        float carried = Get(sim, tanker).Store;
        Run(sim, 5);
        Check(Get(sim, low).Fuel <= 2 && Get(sim, tanker).Store == carried, "filled from the other side's tanker");
    }

    public static void ScriptedEnemiesStillNeedNoSupply()
    {
        var sim = Bare();
        sim.NoDeaths = true;
        var home = FarAfield(sim);
        int tank = Add(sim, "main_battle_tank", Owners.Enemy, home);
        Add(sim, "main_battle_tank", Owners.Player, Open(sim, home + new Vector2(0, 100))); // a target that stays where it is
        float driven = 0;
        int shots = 0;
        var away = Open(sim, home + new Vector2(150, 0));
        for (int t = 0; t < 4000 && (driven < 2000 || shots < 30); t++)
        {
            var u = Get(sim, tank);
            if (u.Mode == UnitMode.Idle) sim.MoveUnits(new[] { tank }, Vector2.Distance(u.Pos, home) < 60 ? away : home, Owners.Enemy);
            sim.Tick();
            driven += Vector2.Distance(Get(sim, tank).Pos, u.Pos);
            shots += sim.Events.Count(e => e.Kind == BattleEventKind.Shot && e.Owner == Owners.Enemy);
        }
        Check(driven >= 2000 && shots >= 30, $"only {driven:0} m and {shots} shots");
        Check(sim.FuelShare(Get(sim, tank)) == 1 && sim.AmmoShare(Get(sim, tank)) == 1 && Get(sim, tank).Fuel == sim.StatsOf(Get(sim, tank)).FuelCapacity, "used supply");
    }

    // ---- Even maps ----

    static string MapHash(int seed)
    {
        var region = Setup("sandbox").Region;
        region.Seed = seed;
        region.ExactDeposits = true;
        var map = MapGenerator.Generate(region, Data);
        var bytes = new byte[map.Heights.Length * sizeof(float)];
        Buffer.BlockCopy(map.Heights, 0, bytes, 0, bytes.Length);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes.Concat(map.RoadCells).Concat(map.DepositGood).ToArray()))[..16];
    }

    /// <summary>A map made by hand, with its deposits as listed, stays the map it was.</summary>
    public static void FrontierMapsAreUnchanged()
    {
        string[] expected =
        {
            "176E26514DA63574", "5121E28E6D66D13C", "CF591C90E98F986C", "95B5DA00199D45B5", "11920E82D1684B01",
            "C62E0965F4457BCB", "9B64039BDE583728", "B4208F8352CF4ED8", "1F4E9A00B57A23AE", "80F7C94D8289966D",
        };
        var got = Enumerable.Range(1, 10).Select(MapHash).ToArray();
        Check(got.SequenceEqual(expected), string.Join(", ", got.Select(h => $"\"{h}\"")));
    }

    /// <summary>Neither side has much farther to drive than the other, to its entry points or to any deposit.</summary>
    static void CheckFair(MapState map, string name, System.Collections.Concurrent.ConcurrentBag<string> bad)
    {
        var fields = new[] { new FlowField(), new FlowField() };
        var homes = new[] { map.Index(map.StartX, map.StartZ), map.Index(map.EnemyX, map.EnemyZ) };
        for (int side = 0; side < 2; side++) fields[side].Build(map, homes[side]);
        void Level(string what, int cell, int otherCell)
        {
            float a = fields[0].Meters(map, cell), b = fields[1].Meters(map, otherCell);
            if (!fields[0].Reaches(cell) || !fields[1].Reaches(otherCell) || MathF.Max(a, b) > MathF.Min(a, b) * 4 / 3)
                bad.Add($"{name}: {what} {a:0} m against {b:0} m");
        }
        foreach (string kind in new[] { "road", "rail" })
        {
            var entries = map.EntryPoints.Where(e => e.Kind == kind).OrderBy(e => e.Owner).ToList();
            Level(kind, map.Index(entries[0].X, entries[0].Z), map.Index(entries[1].X, entries[1].Z));
        }
        // Each deposit is one patch: take the patches of a good and match them by which start they are nearer.
        foreach (string id in new[] { "crude_oil", "iron_ore", "copper", "rare_earths" })
        {
            var patches = Patches(map, Data.Good(id));
            float Far(int patch, int side) => Vector2.Distance(map.Center(patch), map.Center(homes[side]));
            var lists = new[] { 0, 1 }.Select(side => patches.Where(p => Far(p, side) < Far(p, 1 - side) - 14.5f * MapState.CellSize)
                .OrderBy(p => Far(p, side)).ToList()).ToArray();
            if (lists[0].Count != lists[1].Count) { bad.Add($"{name}: {id} {lists[0].Count} against {lists[1].Count}"); continue; }
            for (int k = 0; k < lists[0].Count; k++) Level(id, lists[0][k], lists[1][k]);
            foreach (int middle in patches.Except(lists[0]).Except(lists[1])) Level($"middle {id}", middle, middle);
            if (id is "crude_oil" or "iron_ore")
                foreach (int side in new[] { 0, 1 })
                    if (lists[side].Count == 0 || Far(lists[side][0], side) > 128) bad.Add($"{name}: no {id} near side {side + 1}");
        }
    }

    [Long]
    public static void EvenMapsAreFairOnManySeeds()
    {
        var bad = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(1, 41, seed =>
        {
            var region = Setup("base_vs_base").Region;
            region.Seed = seed;
            region.Urbanization = seed % 5 / 4f;
            region.Hilliness = seed % 3 / 2f;
            region.Water = seed % 4 / 3f;
            MapState map;
            try { map = ReadOnlyMap(region, Data); }
            catch (InvalidDataException e) { bad.Add($"{seed}: {e.Message}"); return; }
            CheckFair(map, $"{seed}", bad);
        });
        Check(bad.Count == 0, $"{bad.Count} problems: " + string.Join("; ", bad.Take(15)));
    }

    /// <summary>The middle cell of each separate patch of a good.</summary>
    static List<int> Patches(MapState map, int good)
    {
        var left = Enumerable.Range(0, map.DepositGood.Length).Where(i => map.DepositGood[i] == good + 1).ToHashSet();
        var patches = new List<int>();
        while (left.Count > 0)
        {
            var cells = new List<int> { left.First() };
            left.Remove(cells[0]);
            for (int k = 0; k < cells.Count; k++)
                foreach (int step in new[] { 1, -1, map.Size, -map.Size })
                    if (left.Remove(cells[k] + step)) cells.Add(cells[k] + step);
            var mean = cells.Aggregate(Vector2.Zero, (sum, c) => sum + map.Center(c)) / cells.Count;
            patches.Add(map.CellAt(mean));
        }
        return patches;
    }

    // ---- Base against base ----

    /// <summary>The base-against-base setup with its commanders at the level that has no delay and no error, so that a
    /// test sees only the rule it is about. Tests of the levels themselves use the others.</summary>
    static BattleSetup Steady(string id = "base_vs_base", string level = "exact")
    {
        var setup = Setup(id);
        foreach (var c in setup.Commanders) c.Difficulty = level;
        return setup;
    }

    static BattleSim BaseAgainstBase() => BattleSim.New(Data, Steady());
    static Building HqOf(BattleSim sim, int owner) => sim.Hubs.First(h => h.Owner == owner && sim.Def(h).Id == "headquarters");

    public static void BothSidesStartEven()
    {
        var sim = BaseAgainstBase();
        Check(sim.Hubs[0].Owner == Owners.Player, "the player's headquarters isn't first");
        Building mine = HqOf(sim, Owners.Player), theirs = HqOf(sim, Owners.Enemy);
        Check(mine.Stock.SequenceEqual(theirs.Stock), "starting goods differ");
        var units = Enumerable.Range(0, sim.State.UnitCount).Select(i => sim.State.Units[i]).ToList();
        string Force(int owner) => string.Join(",", units.Where(u => u.Owner == owner).GroupBy(u => u.Type).OrderBy(g => g.Key).Select(g => $"{g.Key}x{g.Count()}"));
        Check(Force(Owners.Player) == Force(Owners.Enemy), $"forces {Force(Owners.Player)} against {Force(Owners.Enemy)}");
        foreach (var u in units)
        {
            var home = HqOf(sim, u.Owner);
            if (sim.StatsOf(u).IsTruck) Check(u.Mode == UnitMode.Docked && u.Dock == home.Id, "a truck isn't docked at its own headquarters");
            else Check(Vector2.Distance(u.Pos, home.Center) < 200, $"a vehicle starts {Vector2.Distance(u.Pos, home.Center):0} m from its headquarters");
        }
        string Supply(int owner) => string.Join(",", sim.State.Setup.StrategicSupply
            .Where(l => sim.State.Buildings.Find(b => b.EntryPoint == l.EntryPoint)!.Owner == owner).Select(l => $"{l.Good} {l.PerMinute}"));
        Check(Supply(Owners.Player) != "" && Supply(Owners.Player) == Supply(Owners.Enemy), $"supply {Supply(Owners.Player)} against {Supply(Owners.Enemy)}");
    }

    public static void DestroyingTheEnemyHeadquartersWins()
    {
        var sim = BaseAgainstBase();
        Destroy(sim, sim.State.Buildings.First(b => b.EntryPoint == "east_road"));
        var other = EnemyDepot(sim, sim.Map.CellAt(HqOf(sim, Owners.Enemy).Center + new Vector2(0, 240)));
        Check(sim.State.Outcome == BattleOutcome.None, "won too soon");
        Destroy(sim, HqOf(sim, Owners.Enemy));
        Check(sim.FindBuilding(other.Id) != null && sim.State.Outcome == BattleOutcome.Victory, $"outcome {sim.State.Outcome}");
        var result = sim.Result();
        Check(result.EnemyOutposts == 0 && result.EnemyOutpostsDestroyed == 0, result.ToJson());
    }

    public static void AnEvenBattleSavesAndLoads()
    {
        var sim = BaseAgainstBase();
        var theirs = HqOf(sim, Owners.Enemy);
        sim.BuildRoad(Gate(sim, theirs) + sim.Map.Size, Gate(sim, theirs) + 8 * sim.Map.Size, Owners.Enemy);
        Run(sim, 10);
        var loaded = SaveGame.Read(SaveGame.Write(sim), Data);
        Run(sim, 60);
        Run(loaded, 60);
        Check(SaveGame.Write(loaded).SequenceEqual(SaveGame.Write(sim)), "the loaded battle diverged");
    }

    // ---- The commander ----

    static CommanderState CommanderOf(BattleSim sim, int owner = Owners.Enemy) => sim.State.Commanders.Single(c => c.Owner == owner);

    public static void OnlyTheViewAndOrdersTouchTheSimulation()
    {
        string[] may = { "SideView.cs", "Orders.cs", "Commander.cs" };
        var files = Directory.GetFiles(Path.Combine(DataDir, "..", "..", "src", "LogRts.Sim", "Ai"), "*.cs");
        Check(files.Length > 10, "the commander's code isn't where it was");
        foreach (string file in files.Where(f => !may.Contains(Path.GetFileName(f))))
        {
            string text = File.ReadAllText(file), name = Path.GetFileName(file);
            Check(!text.Contains("BattleSim") && !text.Contains("BattleState"), $"{name} goes past the view and the orders");
            // Marks on its own things that only the enemy knows about.
            Check(!System.Text.RegularExpressions.Regex.IsMatch(text, @"\.(Seen|Spotted|Shared)\b"), $"{name} reads what the enemy has seen");
        }
    }

    [Long]
    public static void ACommanderSavesAndLoads()
    {
        var setup = Setup("base_vs_base");
        setup.Commanders = new() { new() { Owner = Owners.Player }, new() { Owner = Owners.Enemy, Difficulty = "hard" } };
        var sim = BattleSim.New(Data, setup);
        Run(sim, 20);
        // More group orders at once than may go out: some are waiting when it is saved.
        var commander = sim.Commanders[1];
        var tanks = commander.View.Own.Where(u => sim.IsArmed(u)).Select(u => u.Id).ToList();
        // What it ordered for itself is out of the way: they stand, and no group order has just gone out.
        commander.Orders.Stop(tanks);
        commander.State.Sent.Clear();
        commander.State.Waiting.Clear();
        foreach (int id in tanks) commander.Orders.Move(new[] { id }, commander.View.Home + new Vector2(-150, id % 7 * 20));
        int sent() => tanks.Count(id => Get(sim, id).Mode == UnitMode.Moving);
        Check(sent() == 2 && commander.State.Waiting.Count == tanks.Count - 2, $"{sent()} of {tanks.Count} sent at once");
        commander.Operations.Start(new Operation { Kind = OperationKind.Raid, Why = "to have one in the save" });
        var loaded = SaveGame.Read(SaveGame.Write(sim), Data);
        Run(sim, 60);
        Run(loaded, 60);
        Check(commander.State.Waiting.Count == 0 && commander.State.Operations.All(o => o.Kind == OperationKind.Scout), "orders or operations never left the queue");
        Check(CommanderOf(sim).Log.Count > 3 && CommanderOf(sim, Owners.Player).Log.Count > 3, "the commanders did nothing");
        Check(SaveGame.Write(loaded).SequenceEqual(SaveGame.Write(sim)), "the loaded battle diverged");
    }

    /// <summary>Keep this working as the commander learns to do more: lengthen it, or put the tanks elsewhere.</summary>
    public static void ACommanderActsOnlyOnWhatItHasSeen()
    {
        BattleSim With(float x, float z)
        {
            var sim = BaseAgainstBase();
            float size = sim.Map.WorldSize;
            int tank = Add(sim, "main_battle_tank", Owners.Player, Open(sim, new Vector2(size * x, size * z)));
            Run(sim, 60);
            Check(!Get(sim, tank).Spotted && CommanderOf(sim).Log.Count > 3, "the tank was seen, or the commander did nothing");
            return sim;
        }
        static string Did(BattleSim sim) => System.Text.Json.JsonSerializer.Serialize(new
        {
            Commander = CommanderOf(sim), Buildings = sim.State.Buildings.Where(b => b.Owner == Owners.Enemy), sim.State.RoadWorks,
            Units = sim.State.Units.Take(sim.State.UnitCount).Where(u => u.Owner == Owners.Enemy),
        }, new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
        string here = Did(With(0.06f, 0.06f)), there = Did(With(0.5f, 0.94f));
        int differs = Enumerable.Range(0, Math.Min(here.Length, there.Length)).FirstOrDefault(i => here[i] != there[i], -1);
        Check(here == there, $"it acted on something it can't have seen: {here[Math.Max(0, differs - 120)..Math.Min(here.Length, differs + 40)]} against {there[Math.Max(0, differs - 120)..Math.Min(there.Length, differs + 40)]}");
    }

    public static void StrengthCountsWhatCanFight()
    {
        var sim = Equal();
        sim.State.Commanders.Add(new CommanderState { Owner = Owners.Enemy, Difficulty = "exact" });
        sim = SaveGame.Read(SaveGame.Write(sim), Data);
        var strength = sim.Commanders[0].Strength;
        float Of(string type, Func<Unit, Unit>? change = null)
        {
            var u = Get(sim, Add(sim, type, Owners.Enemy, FarAfield(sim)));
            return strength.Of(change == null ? u : change(u));
        }
        Near(Of("main_battle_tank"), 110, 5, "a tank");
        Near(Of("recon_vehicle"), 50, 5, "a recon vehicle");
        Near(Of("armed_robot"), 36, 5, "a robot");
        Near(Of("main_battle_tank", u => u with { Health = 0.5f }), Of("main_battle_tank") / 2, 0.1f, "half a tank");
        Check(Of("drone_launcher") == 60 && Of("drone_launcher", u => u with { Drones = 0 }) == 0 && Of("cargo_truck") == 0, "launchers or trucks count wrong");
        Check(Of("main_battle_tank", u => u with { Ammo = 0 }) == 0, "a tank with nothing to shoot counts");
        sim.State.Tick = 6000;
        float Seen(float ago, bool live = false) => strength.Of(new Contact(1, Data.Unit("main_battle_tank"), default, 1, 6000 - (long)(ago * 10), live));
        Check(Seen(30) == Seen(0) && Seen(165) is > 50 and < 60 && Seen(300) == 0 && Seen(400, true) == Seen(0), "age counts wrong");
    }

    public static void TheAiFileIsChecked()
    {
        void Wrong(string from, string to, string expected)
        {
            string text = File.ReadAllText(Path.Combine(DataDir, "ai.json"));
            Check(text.Contains(from), $"ai.json has no {from}");
            try { GameData.Load(f => f == "ai.json" ? text.Replace(from, to) : File.ReadAllText(Path.Combine(DataDir, f))); }
            catch (InvalidDataException e) { Check(e.Message.Contains(expected), $"unclear error: {e.Message}"); return; }
            Check(false, $"accepted {to}");
        }
        Wrong("\"oil_well\"", "\"oil_wall\"", "oil_wall");
        Wrong("\"fuel\": 100", "\"fule\": 100", "fule");
        Wrong("\"hard\":", "\"harder\":", "hard");
        Wrong("\"openings\": {", "\"openings\": { \"none\": { \"steps\": [] },", "empty");
    }

    // ---- The quartermaster ----

    /// <summary>An even battle whose enemy wants just these things and has just these goods. It thinks on the third tick.</summary>
    static BattleSim Wanting(GameData data, Dictionary<string, float> stock, params string[] buildings)
    {
        var sim = BattleSim.New(data, Steady());
        CommanderOf(sim).Wants = buildings.Select(b => new Want { Kind = WantKind.Building, Type = data.Building(b), Reason = "for the test" }).ToList();
        HqOf(sim, Owners.Enemy).Stock = data.Amounts(stock);
        return sim;
    }

    static string Wants(BattleSim sim) => string.Join(" ", CommanderOf(sim).Wants.Select(w => sim.Data.Buildings[w.Type].Id));
    static string Built(BattleSim sim) => string.Join(" ", sim.State.Buildings.Where(b => b.Owner == Owners.Enemy && sim.Def(b).Buildable).Select(b => sim.Def(b).Id));
    static string LogText(BattleSim sim) => string.Join(" | ", CommanderOf(sim).Log.Select(e => e.Text));
    static void NoMore(BattleSim sim, string good)
    {
        for (int i = 0; i < sim.Map.DepositGood.Length; i++)
            if (sim.Map.DepositGood[i] == sim.Data.Good(good) + 1) sim.Map.DepositGood[i] = 0;
    }

    public static void AMissingGoodAsksForWhatMakesIt()
    {
        var sim = Wanting(Data, new() { ["steel"] = 20, ["parts"] = 500 }, "vehicle_plant");
        Run(sim, 0.3f);
        Check(Wants(sim) == "iron_mine steel_mill vehicle_plant", $"wants {Wants(sim)}; {LogText(sim)}");
        Check(LogText(sim).Contains("Steel mill: steel is 60 short and income is 0 a minute"), LogText(sim));
        // Asked again, it doesn't ask twice; once it can pay, it goes to work in that order.
        Run(sim, 4);
        Check(Wants(sim) == "iron_mine steel_mill vehicle_plant", $"later it wants {Wants(sim)}");
        HqOf(sim, Owners.Enemy).Stock[Data.Good("steel")] = 400;
        Run(sim, 2);
        Check(Built(sim) == "iron_mine", $"built {Built(sim)}; {LogText(sim)}");
    }

    public static void TheChainSearchNeverLoops()
    {
        var sim = Wanting(Data, new() { ["parts"] = 500 }, "vehicle_plant");
        NoMore(sim, "iron_ore");
        Run(sim, 10);
        Check(Wants(sim) == "vehicle_plant", $"wants {Wants(sim)}");
        Check(CommanderOf(sim).Log.Count(e => e.Text.Contains("Vehicle plant has to wait: steel is 80 short")) == 1, LogText(sim));
        // Iron that takes steel to dig, for steel that takes iron to make.
        var circle = GameData.Load(f => File.ReadAllText(Path.Combine(DataDir, f))
            .Replace("\"seconds\": 8, \"deposit\": \"iron_ore\",", "\"seconds\": 8, \"inputs\": { \"steel\": 1 },"));
        sim = Wanting(circle, new() { ["parts"] = 500 }, "vehicle_plant");
        Run(sim, 1);
        Check(Wants(sim) == "vehicle_plant" && LogText(sim).Contains("has to wait"), $"in a circle it wants {Wants(sim)}");
    }

    public static void TheFirstWantReservesItsGoods()
    {
        // The factory lacks electronics, which nothing here can make. The warehouse would need steel it is waiting with.
        var sim = Wanting(Data, new() { ["steel"] = 80, ["parts"] = 100 }, "drone_factory", "warehouse");
        NoMore(sim, "copper");
        var stock = HqOf(sim, Owners.Enemy).Stock;
        int steel = Data.Good("steel");
        Run(sim, 4);
        Check(Built(sim) == "", $"built {Built(sim)} with goods the first want needs");
        stock[steel] = 90;
        Run(sim, 2);
        Check(Built(sim) == "warehouse", $"built {Built(sim)} with what was left over; {LogText(sim)}");
        stock[Data.Good("electronics")] = 20;
        Run(sim, 4);
        Check(Built(sim) == "warehouse drone_factory" && Wants(sim) == "", $"built {Built(sim)}, wants {Wants(sim)}");
        // From the fifth minute some steel is kept back, though not from a generator.
        sim.State.Tick = 3000;
        stock[steel] = 50;
        CommanderOf(sim).Wants.Add(new Want { Type = Data.Building("warehouse"), Count = 2 });
        NoMore(sim, "iron_ore");
        Run(sim, 2);
        Check(Built(sim) == "warehouse drone_factory", "spent its reserve");
        CommanderOf(sim).Wants[0] = new Want { Type = Data.Building("diesel_generator") };
        Run(sim, 2);
        Check(Built(sim).EndsWith("diesel_generator"), $"kept its reserve from the generator: {LogText(sim)}");
    }

    public static void PowerComesBeforeWhatNeedsIt()
    {
        var sim = Wanting(Data, new() { ["steel"] = 500, ["parts"] = 500, ["fuel"] = 100 }, "oil_well", "iron_mine", "refinery", "steel_mill");
        Run(sim, 10);
        Check(Built(sim) == "oil_well iron_mine diesel_generator refinery steel_mill", $"built {Built(sim)}; {LogText(sim)}");
    }

    public static void TheTestOpeningGetsBuilt()
    {
        var setup = Steady();
        setup.Commanders[0].Opening = "test";
        var sim = BattleSim.New(Data, setup);
        Run(sim, 360);
        foreach (var step in Data.AiRules.Openings["test"].Steps)
        {
            int have = step.Building != null ? sim.State.Buildings.Count(b => b.Owner == Owners.Enemy && b.Complete && sim.Def(b).Id == step.Building)
                : Count(sim, u => u.Owner == Owners.Enemy && Data.Units[u.Type].Id == step.Unit);
            Check(have >= step.Count, $"{have} of {step.Building}{step.Unit}; {LogText(sim)}");
        }
        Check(CommanderOf(sim).OpeningDoneAt > 0 && !CommanderOf(sim).Log.Exists(e => e.Refused), LogText(sim));
    }

    // ---- The map and where to build ----

    [Long]
    public static void EveryEvenMapHasARouteAndStagingPoints()
    {
        var bad = new System.Collections.Concurrent.ConcurrentBag<string>();
        int two = 0;
        Parallel.For(1, 21, seed =>
        {
            var setup = Setup("base_vs_base");
            setup.Region.Seed = seed;
            setup.Commanders.Clear();
            var sim = Survey(BattleSim.New(Data, setup));
            var map = new MapAnalysis(new SideView(sim, Owners.Enemy));
            if (map.Routes.Count is < 1 or > 3) bad.Add($"{seed}: {map.Routes.Count} routes");
            if (map.Routes.Count > 1) Interlocked.Increment(ref two);
            foreach (var route in map.Routes)
            {
                if (route.Points.Any(p => !sim.Map.PassableAt(p) && sim.Map.Occupant[sim.Map.CellAt(p)] == 0)) bad.Add($"{seed}: a route can't be driven");
                if (route.Staging.Count < 2) bad.Add($"{seed}: {route.Staging.Count} staging points on a route");
                foreach (var at in route.Staging)
                    if (map.FromHome(at) == float.MaxValue || map.FromEnemy(at) == float.MaxValue) bad.Add($"{seed}: a staging point can't be reached");
            }
            if (map.Sites.Count(s => s.IsDeposit) < 10 || map.Sites.Count(s => !s.IsDeposit) != 4) bad.Add($"{seed}: {map.Sites.Count} sites");
        });
        Check(bad.Count == 0, $"{bad.Count} problems: " + string.Join("; ", bad.Take(10)));
        Check(two >= 12, $"only {two} of 20 maps have two routes or more");
    }

    /// <summary>An even battle whose enemy commander is at hand, with everything it could need in store.</summary>
    static (BattleSim Sim, Commander Commander) Planning(int seed = 4207)
    {
        var setup = Steady();
        setup.Region.Seed = seed;
        var sim = BattleSim.New(Data, setup);
        var commander = sim.Commanders[0];
        commander.State.Wants.Clear();
        sim.Tick();
        Survey(sim);
        return (sim, commander);
    }

    public static void AMineIsPlacedWhereMostOfItIsOnTheDeposit()
    {
        var (sim, commander) = Planning();
        var planner = new BasePlanner(commander.View, () => commander.Map, commander.Log);
        foreach (string id in new[] { "oil_well", "iron_mine", "copper_mine" })
        {
            int type = Data.Building(id), good = Data.Good(Data.Recipe(Data.Buildings[type].Recipe!).Deposit!);
            var (x, z) = planner.Site(type, null) ?? throw new Exception($"no place for a {id}");
            var size = Data.Buildings[type].Size;
            float Share(int atX, int atZ) => Enumerable.Range(0, size[0] * size[1])
                .Count(k => sim.Map.DepositGood[sim.Map.Index(atX + k % size[0], atZ + k / size[0])] == good + 1) / (float)(size[0] * size[1]);
            float best = 0;
            for (int dz = -3; dz <= 3; dz++)
                for (int dx = -3; dx <= 3; dx++)
                    if (sim.CheckPlacement(type, x + dx, z + dz, Owners.Enemy, paid: true) == null) best = MathF.Max(best, Share(x + dx, z + dz));
            Check(Share(x, z) > 0.5f && Share(x, z) >= best - 0.12f, $"a {id} with {Share(x, z):P0} on its deposit, where {best:P0} was to be had");
        }
    }

    public static void EveryStartHasAPlaceForTheMinesOfItsOpening()
    {
        // On 11 and 52 one side's own patch is a longer drive for it than for the enemy; on 40 half the map is reached only
        // by an old road cut through steep ground.
        Parallel.ForEach(new[] { 11, 40, 52 }, seed =>
        {
            var (sim, commander) = Planning(seed);
            foreach (int owner in new[] { Owners.Player, Owners.Enemy })
            {
                var view = new SideView(sim, owner);
                var map = new MapAnalysis(view);
                var planner = new BasePlanner(view, () => map, commander.Log);
                foreach (string id in new[] { "copper_mine", "rare_earth_mine" })
                    Check(planner.Site(Data.Building(id), null) != null, $"seed {seed}: side {owner} has no place for a {id}");
            }
        });
    }

    [Long]
    public static void ABaseLeavesRoomToDrive()
    {
        string[] ids =
        {
            "oil_well", "iron_mine", "diesel_generator", "refinery", "steel_mill", "vehicle_plant", "diesel_generator", "machine_shop", "chemical_plant",
            "munitions_factory", "warehouse", "electronics_plant", "diesel_generator", "drone_factory", "warehouse",
        };
        Parallel.For(1, 6, seed =>
        {
            var (sim, commander) = Planning(seed);
            var planner = new BasePlanner(commander.View, () => commander.Map, commander.Log);
            var hq = HqOf(sim, Owners.Enemy);
            var placed = new List<Building> { hq };
            foreach (string id in ids)
            {
                Array.Fill(hq.Stock, 600);
                int type = Data.Building(id);
                // Long enough for the commander to have seen what was built last.
                commander.State.Wants.Clear();
                Run(sim, 2);
                var (x, z) = planner.Site(type, null) ?? throw new Exception($"seed {seed}: no place for a {id} after {placed.Count - 1}");
                string? error = sim.PlaceBuilding(type, x, z, Owners.Enemy);
                Check(error == null, $"seed {seed}: {id}: {error}");
                placed.Add(sim.State.Buildings[^1]);
                placed[^1].Complete = true;
            }
            foreach (var a in placed)
                foreach (var b in placed)
                    Check(a == b || a.X > b.X + b.W || b.X > a.X + a.W || a.Z > b.Z + b.H || b.Z > a.Z + a.H, $"seed {seed}: the {sim.Def(a).Id} at {a.X},{a.Z} {a.W}x{a.H} touches the {sim.Def(b).Id} at {b.X},{b.Z} {b.W}x{b.H}");
            var field = new FlowField();
            foreach (var plant in placed.Where(b => sim.Def(b).Produces.Count > 0 && b != hq))
            {
                field.Build(sim.Map, sim.Map.Nearest(sim.Map.Index(plant.X + plant.W / 2, plant.Z + plant.H / 2), 20, sim.Map.Passable));
                foreach (var e in sim.Map.EntryPoints)
                {
                    int entry = sim.Map.Nearest(sim.Map.Index(e.X, e.Z), 6, sim.Map.Passable);
                    Check(field.Reaches(entry), $"seed {seed}: a vehicle from the {sim.Def(plant).Id} can't reach {e.Id}");
                }
            }
        });
    }

    // ---- Openings ----

    public static void EveryOpeningNamesRealThings()
    {
        // Steel, fuel and parts come from home whatever the map; everything else has to be made first.
        var sent = Data.Rules.Supply.Lines.Where(l => l.Chance >= 1).Select(l => l.Good).ToHashSet();
        foreach (var (name, opening) in Data.AiRules.Openings)
        {
            var made = new HashSet<string>(sent);
            foreach (var step in opening.Steps)
            {
                if (step.Unit != null) { Data.Unit(step.Unit); continue; }
                var def = Data.Buildings[Data.Building(step.Building!)];
                if (def.Recipe == null) continue;
                var recipe = Data.Recipe(def.Recipe);
                foreach (string input in recipe.Inputs.Keys)
                    Check(made.Contains(input), $"{name}: the {def.Id} comes before anything that gives it {input}");
                made.UnionWith(recipe.Outputs.Keys);
            }
        }
        Check(Data.AiRules.Openings.Count(o => o.Value.Weight > 0) == 3, "there should be three openings to draw from");
    }

    // ---- Roads and convoys ----

    /// <summary>An even battle whose enemy wants nothing but what a test asks for.</summary>
    /// <param name="exact">On the map with only the deposits it lists, for tests that turn on who meets whom on the way.</param>
    static BattleSim Hauling(string level = "exact", bool exact = false)
    {
        var setup = Steady("base_vs_base", level);
        setup.Region.ExactDeposits = exact;
        var sim = BattleSim.New(Data, setup);
        CommanderOf(sim).Wants.Clear();
        return sim;
    }

    static List<ConvoyRoute> RoutesOf(BattleSim sim, int owner = Owners.Enemy) => sim.State.Routes.Where(r => r.Owner == owner && r.Company == 0).ToList();

    public static void ItFetchesWhatArrivesAtItsEntryPoints()
    {
        var sim = Hauling();
        Run(sim, 240);
        var entries = sim.State.Buildings.Where(b => b.Owner == Owners.Enemy && b.EntryPoint != null).Select(b => b.Id).ToHashSet();
        var lines = sim.State.Setup.StrategicSupply.Where(l => entries.Contains(sim.State.Buildings.First(b => b.EntryPoint == l.EntryPoint).Id)).ToList();
        foreach (var line in lines)
        {
            var route = RoutesOf(sim).Find(r => r.Good == Data.Good(line.Good) && entries.Contains(r.From));
            Check(route != null && route.Delivered > 0, $"no {line.Good} brought in: {route?.Status} {route?.Trucks} trucks {route?.Delivered}; {LogText(sim)}");
        }
    }

    public static void ARaidedRouteGetsEscorts()
    {
        var sim = Hauling();
        Run(sim, 20);
        int route = RoutesOf(sim).First(r => r.Good == Data.Good("steel")).Id;
        for (int i = 0; i < sim.State.UnitCount; i++)
            if (sim.State.Units[i].Route == route) { sim.State.Units[i].Health = 0; break; }
        bool Escorted() => sim.State.Routes.Find(r => r.Id == route) is { } r && r.Design.Any(t => sim.StatsFor(Owners.Player).Units[t].Range > 0) && r.Convoys.Count > 0;
        for (int t = 0; t < 1800 && !Escorted(); t++) sim.Tick();
        var r = sim.State.Routes.Find(r => r.Id == route)!;
        Check(Escorted(), $"the raided route has no escorted convoy after {sim.State.Tick}: {string.Join(",", r.Design)} convoys {r.Convoys.Count} {r.Status} {sim.ConvoyShortfall(r)}; {LogText(sim)}");
    }

    public static void ARouteLeavesAGroupTheVehicleMadeForIt()
    {
        // A route takes idle haulers at a base sooner than a group takes on the one made for it.
        var sim = Hauling();
        Run(sim, 20);
        var route = RoutesOf(sim).First(r => r.Good == Data.Good("steel"));
        int On() => Enumerable.Range(0, sim.State.UnitCount).Count(i => sim.State.Units[i].Route == route.Id);
        CommanderOf(sim).Wants.Add(new Want { Kind = WantKind.Unit, Type = Data.Unit("cargo_truck"), Count = 99, Reason = "for group 4" });
        sim.SetRouteTrucks(route.Id, On() + 2, Owners.Enemy);
        Run(sim, 3);
        Check(route.Trucks == On(), $"the route still wants {route.Trucks} with {On()}, so it would take the group's; {LogText(sim)}");
    }

    public static void ADepotItBuildsGetsARoadAndSupplies()
    {
        var sim = Hauling();
        var hq = HqOf(sim, Owners.Enemy);
        CommanderOf(sim).Wants.Add(new Want { Kind = WantKind.Building, Type = Data.Building("depot"), Reason = "for the test" });
        Building? Depot() => sim.State.Buildings.Find(b => b.Owner == Owners.Enemy && sim.Def(b).Id == "depot");
        int fuel = Data.Good("fuel");
        for (int t = 0; t < 3000 && !(Depot() is { Complete: true } d && d.Stock[fuel] > 0); t++) sim.Tick();
        Check(Depot() is { Complete: true } depot && sim.RoadConnected(hq, depot) && depot.Stock[fuel] > 0, $"no stocked depot on the road; {LogText(sim)}");
    }

    // ---- Expansion, rebuilding and rescue ----

    public static void AnEmptyDepositIsReplaced()
    {
        var sim = Hauling();
        CommanderOf(sim).Wants.Add(new Want { Kind = WantKind.Building, Type = Data.Building("iron_mine"), Reason = "for the test" });
        Run(sim, 40);
        var mine = sim.State.Buildings.First(b => b.Owner == Owners.Enemy && sim.Def(b).Id == "iron_mine");
        for (int z = mine.Z; z < mine.Z + mine.H; z++)
            for (int x = mine.X; x < mine.X + mine.W; x++) sim.Map.DepositAmount[sim.Map.Index(x, z)] = 0;
        Run(sim, 40);
        Check(sim.State.Buildings.Count(b => b.Owner == Owners.Enemy && sim.Def(b).Id == "iron_mine") == 2, $"the mine wasn't replaced; {LogText(sim)}");
    }

    public static void ARunningOutMineIsReplacedWhenItsGoodRunsLow()
    {
        int Mines(BattleSim sim) => sim.State.Buildings.Count(b => b.Owner == Owners.Enemy && sim.Def(b).Id == "iron_mine");
        foreach (float ore in new[] { 0f, 1000f })
        {
            var sim = Hauling();
            CommanderOf(sim).Wants.Add(new Want { Kind = WantKind.Building, Type = Data.Building("iron_mine"), Reason = "for the test" });
            Run(sim, 40);
            // Half of what is under it dug out: it still digs, but at half the rate.
            var mine = sim.State.Buildings.First(b => b.Owner == Owners.Enemy && sim.Def(b).Id == "iron_mine");
            for (int i = 0; i < (mine.W * mine.H + 1) / 2; i++) sim.Map.DepositAmount[sim.Map.Index(mine.X + i % mine.W, mine.Z + i / mine.W)] = 0;
            HqOf(sim, Owners.Enemy).Stock[Data.Good("iron_ore")] = ore;
            Run(sim, 40);
            if (ore == 0) Check(Mines(sim) == 2, $"the mine wasn't replaced; {LogText(sim)}");
            else Check(Mines(sim) == 1, "replaced with plenty of ore in store");
        }
    }

    public static void ShortOfFuelItBuildsWhatMakesMore()
    {
        var sim = Wanting(Data, new() { ["steel"] = 600, ["parts"] = 600, ["fuel"] = 50 });
        CommanderOf(sim).OpeningDoneAt = 1;
        Run(sim, 61);
        string asked = Wants(sim) + " " + Built(sim);
        Check(asked.Contains("refinery") && asked.Contains("oil_well"), $"wants {Wants(sim)}, built {Built(sim)}; {LogText(sim)}");
    }

    [Long]
    public static void ALostBuildingIsRebuiltOnceTheEnemyHasGone()
    {
        var setup = Steady();
        setup.Commanders[0].Opening = "test";
        var sim = BattleSim.New(Data, setup);
        Run(sim, 90);
        Building? Refinery() => sim.State.Buildings.Find(b => b.Owner == Owners.Enemy && sim.Def(b).Id == "refinery");
        var lost = Refinery()!;
        // A tank of the player's beside where it stood, which the enemy can see.
        var at = lost.Center;
        int tank = Add(sim, "main_battle_tank", Owners.Player, Open(sim, at + new Vector2(0, -60)));
        sim.NoDeaths = true;
        Destroy(sim, lost);
        Run(sim, 80);
        Check(Refinery() == null, $"rebuilt with the enemy on the spot; {LogText(sim)}");
        sim.NoDeaths = false;
        for (int i = 0; i < sim.State.UnitCount; i++)
            if (sim.State.Units[i].Id == tank) sim.State.Units[i].Health = 0;
        Run(sim, 200);
        Check(Refinery() != null, $"never rebuilt; {LogText(sim)}");
    }

    public static void ALostMineIsntForgottenWhileItsPlaceIsUnsafe()
    {
        var setup = Steady();
        setup.Commanders[0].Opening = "test";
        var sim = BattleSim.New(Data, setup);
        Run(sim, 90);
        Building? Mine() => sim.State.Buildings.Find(b => b.Owner == Owners.Enemy && sim.Def(b).Id == "iron_mine");
        var lost = Mine()!;
        var patch = sim.Commanders[0].Map.Sites.Where(s => s.Good == Data.Good("iron_ore")).MinBy(s => Vector2.Distance(s.Center, lost.Center))!;
        // Far enough from the mine for it to be wanted again, and too near its deposit for the planner.
        int cell = Enumerable.Range(0, sim.Map.Cost.Length).Where(c => sim.Map.Passable(c) && Vector2.Distance(sim.Map.Center(c), lost.Center) > 201
            && Vector2.Distance(sim.Map.Center(c), patch.Center) < 199).MinBy(c => Vector2.Distance(sim.Map.Center(c), HqOf(sim, Owners.Enemy).Center));
        Check(cell > 0, "nowhere to stand");
        int tank = Add(sim, "main_battle_tank", Owners.Player, sim.Map.Center(cell));
        sim.NoDeaths = true;
        Destroy(sim, lost);
        Run(sim, 80);
        Check(Mine() == null, $"rebuilt with the enemy beside it; {LogText(sim)}");
        Check(CommanderOf(sim).Standing.Exists(l => l.Type == lost.Type && l.Awaited()), $"the mine is forgotten; {LogText(sim)}");
        sim.NoDeaths = false;
        for (int i = 0; i < sim.State.UnitCount; i++)
            if (sim.State.Units[i].Id == tank) sim.State.Units[i].Health = 0;
        Run(sim, 200);
        Check(Mine() != null, $"never rebuilt; {LogText(sim)}");
        Check(!CommanderOf(sim).Standing.Exists(l => l.Id == lost.Id), "still on the list once it is put up again");
        // Asked for, and then the want is dropped because somebody drives by: it is asked for again.
        lost = Mine()!;
        Destroy(sim, lost);
        // It can't pay, and has ore enough not to want a mine for other reasons.
        void Poor() { var stock = HqOf(sim, Owners.Enemy).Stock; Array.Clear(stock); stock[Data.Good("iron_ore")] = 600; }
        bool Wanted() => CommanderOf(sim).Wants.Exists(w => w.Type == lost.Type && w.Reason.StartsWith("rebuilding"));
        for (int t = 0; t < 1500 && !Wanted(); t++) { Poor(); sim.Tick(); }
        Check(Wanted(), $"not asked for the second time; {LogText(sim)}");
        CommanderOf(sim).Wants.RemoveAll(w => w.Type == lost.Type);
        for (int t = 0; t < 50 && !Wanted(); t++) { Poor(); sim.Tick(); }
        Check(Wanted(), $"forgotten once its want was dropped; {LogText(sim)}");
    }

    public static void RescuesAreLimitedAndLogged()
    {
        var sim = Hauling();
        // Nothing comes in and nothing can: no home supply, no deposits, and a want that can't be paid for.
        sim.State.Setup.StrategicSupply.Clear();
        sim = SaveGame.Read(SaveGame.Write(sim), Data);
        NoMore(sim, "iron_ore");
        var hq = HqOf(sim, Owners.Enemy);
        CommanderOf(sim).Wants = new() { new Want { Kind = WantKind.Building, Type = Data.Building("drone_factory"), Count = 99, Reason = "for the test" } };
        var times = new List<long>();
        for (int round = 0; round < 8; round++)
        {
            Array.Clear(hq.Stock);
            foreach (var b in sim.State.Buildings.Where(b => b.Owner == Owners.Enemy && sim.Def(b).Buildable).ToList()) sim.Demolish(b.Id, Owners.Enemy);
            sim.State.Tick += 3100;
            Run(sim, 3);
        }
        var given = sim.State.Rescued.Select(r => r.Tick).Distinct().ToList();
        Check(given.Count == 4 && CommanderOf(sim).Rescues.Select(r => r.Tick).Distinct().Count() == 4, $"{given.Count} rescues; {LogText(sim)}");
        Check(sim.State.Rescued.All(r => r.Amount <= 60) && given.Zip(given.Skip(1)).All(p => p.Second - p.First >= 3000), "too much or too soon");
        Check(sim.GrantRescue(Owners.Enemy, Data.Good("steel"), 10) != null && sim.GrantRescue(Owners.Player, Data.Good("steel"), 10) != null, "granted past the limits");
        Check(CommanderOf(sim).Log.Any(e => e.Text.StartsWith("Rescued with")), "rescues aren't logged");
    }
}

public static partial class Tests
{
    // ---- Scouting, groups, defense and raids ----

    static Vector2 Toward(BattleSim sim, Vector2 from, Vector2 to, float meters) => Open(sim, from + Vector2.Normalize(to - from) * meters);
    static Vector2 HomeOf(BattleSim sim, int owner) => HqOf(sim, owner).Center;
    /// <summary>Some way out in front of a side's headquarters.</summary>
    static Vector2 Before(BattleSim sim, int owner, float meters) => Toward(sim, HomeOf(sim, owner), HomeOf(sim, Owners.Other(owner)), meters);

    static List<int> Several(BattleSim sim, string type, int count, Vector2 at, int owner = Owners.Enemy) =>
        Enumerable.Range(0, count).Select(i => Add(sim, type, owner, Open(sim, at + new Vector2(i % 4 * 9, i / 4 * 9)))).ToList();

    static List<Unit> GroupOf(BattleSim sim, int company) =>
        sim.State.Units.Take(sim.State.UnitCount).Where(u => u.Owner == Owners.Enemy && u.Company == company).ToList();

    static void Destroy(BattleSim sim, IEnumerable<int> units)
    {
        foreach (int id in units)
            if (sim.UnitIndex(id) >= 0) sim.State.Units[sim.UnitIndex(id)].Health = 0;
    }

    /// <summary>The even battle with the enemy's starting army gone, so that a test chooses what its groups hold.</summary>
    static BattleSim Mustering(string level = "exact", bool exact = false)
    {
        var sim = Hauling(level, exact);
        Destroy(sim, sim.State.Units.Take(sim.State.UnitCount)
            .Where(u => u.Owner == Owners.Enemy && !sim.StatsOf(u).IsTruck && sim.Data.Units[u.Type].Role != "engineer").Select(u => u.Id).ToList());
        Run(sim, 0.1f);
        // Exactly a second more, for the strategist to note them gone, and then it never had them. A whole second
        // keeps the tests that time a probe against its once-a-second watch where they were.
        for (int i = 0; i < 10; i++) sim.Tick();
        CommanderOf(sim).Losses.Clear();
        return sim;
    }

    [Long]
    public static void ScoutsFindTheEnemyBase()
    {
        int found = 0;
        for (int seed = 1; seed <= 5 && found < 4; seed++) // four is enough, whatever the last would do
        {
            var (sim, _) = Planning(seed);
            Several(sim, "recon_vehicle", 2, Before(sim, Owners.Enemy, 70));
            for (int minute = 0; minute < 10 && !sim.Commanders[0].View.EnemyBuildings.Any(); minute++) Run(sim, 60);
            if (sim.Commanders[0].View.EnemyBuildings.Any()) found++;
        }
        Check(found >= 4, $"found the enemy's base on {found} maps of 5");
    }

    public static void ScoutsTurnBackFromGuns()
    {
        var sim = Mustering();
        int scout = Add(sim, "recon_vehicle", Owners.Enemy, Before(sim, Owners.Enemy, 70));
        Run(sim, 10);
        var op = CommanderOf(sim).Operations.Single(o => o.Kind == OperationKind.Scout && o.Unit == scout);
        Check(Get(sim, scout).Mode == UnitMode.Moving, "the scout didn't set off");
        Several(sim, "main_battle_tank", 2, Toward(sim, Get(sim, scout).Pos, op.Target, 120), Owners.Player);
        Run(sim, 8);
        Check(LogText(sim).Contains("armed enemies: turns back"), "the scout drove on into the guns");
    }

    public static void AHintComesOnlyAfterALongBlindSpell()
    {
        var sim = Hauling();
        var view = sim.Commanders[0].View;
        var rules = Data.AiRules.Scouting;
        var rng = CommanderOf(sim).Rng;
        Check(view.Hint(rng, 0, 0) == null, "told where the enemy is from the start");
        sim.State.Tick = (long)((rules.HintMinute + rules.BlindMinutes) * 600);
        Check(view.Hint(rng, sim.State.Tick - 600, sim.State.Tick - 600) == null, "told again at once");
        var hint = view.Hint(rng, 0, 0);
        Check(hint != null, "never told, though it has seen nothing");
        var theirs = sim.State.Buildings.Where(b => b.Owner == Owners.Player && b.EntryPoint == null).ToList();
        Check(theirs.Any(b => Vector2.Distance(b.Center, hint!.Value) <= rules.HintMeters + 1), "the report is nowhere near");
        Check(theirs.All(b => Vector2.Distance(b.Center, hint!.Value) > 1), "told exactly where a building stands");
    }

    public static void NewVehiclesFillTheHomeGuardFirst()
    {
        var sim = Mustering();
        var at = Before(sim, Owners.Enemy, 70);
        var first = Several(sim, "main_battle_tank", 2, at);
        Run(sim, 10);
        Check(first.All(id => Get(sim, id).Company == 1), "the first tanks didn't join the home guard");
        var next = Several(sim, "main_battle_tank", 2, at + new Vector2(0, 20));
        Run(sim, 10);
        var went = next.Select(id => Get(sim, id).Company).ToList();
        Check(went.Contains(2) && went.All(c => c > 1), $"with the guard's tanks full, the next went to groups {string.Join(" and ", went)}");
    }

    static void Enlist(BattleSim sim, int company, IEnumerable<int> units)
    {
        foreach (int id in units) Check(sim.JoinCompany(id, company, Owners.Enemy) == null, "couldn't put it in the group");
    }

    public static void ABrokenGroupIsMerged()
    {
        var sim = Mustering();
        var at = Before(sim, Owners.Enemy, 70);
        Several(sim, "recon_vehicle", 2, at); // spare ones, for scouting
        Enlist(sim, 2, Several(sim, "main_battle_tank", 2, at + new Vector2(0, 20)));
        int left = Several(sim, "recon_vehicle", 1, at + new Vector2(0, 40))[0];
        // Most of a raiding group: over half of what it is meant to have
        var rest = Several(sim, "recon_vehicle", 3, at + new Vector2(0, 60)).Append(Add(sim, "main_battle_tank", Owners.Enemy, at + new Vector2(0, 80))).ToList();
        Enlist(sim, 3, rest.Append(left));
        Run(sim, 10);
        Check(Get(sim, left).Company == 3, "moved while its group was whole");
        Destroy(sim, rest);
        Run(sim, 20);
        Check(Get(sim, left).Company == 2, $"the last of group 3 is in group {Get(sim, left).Company}");
    }

    public static void GroupsWaitOffTheRoad()
    {
        var sim = Mustering();
        var tanks = Several(sim, "main_battle_tank", 2, Before(sim, Owners.Enemy, 60));
        Run(sim, 90);
        var post = sim.Commanders[0].View.Home;
        foreach (int id in tanks)
        {
            var u = Get(sim, id);
            Check(u.Mode != UnitMode.Moving, "still on its way to wait");
            Check(sim.Map.RoadCells[sim.Map.CellAt(u.Pos)] == 0, "waits on the road");
            Check(Vector2.Distance(u.Pos, HomeOf(sim, Owners.Enemy)) < 220, "waits far from the headquarters");
        }
    }

    static (BattleSim Sim, List<int> Guard) Guarded()
    {
        var sim = Mustering();
        var at = Before(sim, Owners.Enemy, 70);
        var guard = Several(sim, "main_battle_tank", 2, at).Concat(Several(sim, "armed_robot", 2, at + new Vector2(0, 20))).ToList();
        Run(sim, 10);
        return (sim, guard);
    }

    public static void TheHomeGuardMeetsARaid()
    {
        var (sim, _) = Guarded();
        int raider = Add(sim, "recon_vehicle", Owners.Player, Before(sim, Owners.Enemy, 170));
        Run(sim, 60);
        Check(LogText(sim).Contains("Defend"), "no defense began");
        Check(sim.UnitIndex(raider) < 0 || Get(sim, raider).Health < 1, "the raider was left alone");
    }

    public static void ASmallProbeDoesntPullTheWholeArmyHome()
    {
        var (sim, _) = Guarded();
        Several(sim, "main_battle_tank", 2, Before(sim, Owners.Enemy, 90));
        Run(sim, 10);
        // From behind the headquarters, which sees it, so that it lives long enough to be noticed: in front, the
        // guard shoots it in less than the second between two looks for threats.
        Add(sim, "recon_vehicle", Owners.Player, Before(sim, Owners.Enemy, -220));
        Run(sim, 8);
        var op = CommanderOf(sim).Operations.First(o => o.Kind == OperationKind.Defend);
        Check(op.Companies.SequenceEqual(new[] { 1 }), $"called groups {string.Join(",", op.Companies)} for one scout car");
    }

    public static void AWeakDefenseGathersFirst()
    {
        var sim = Mustering();
        var depot = EnemyDepot(sim, sim.Map.CellAt(Before(sim, Owners.Enemy, Data.AiRules.Defense.LastStand + 250)));
        int tank = Add(sim, "main_battle_tank", Owners.Enemy, Before(sim, Owners.Enemy, 70));
        Run(sim, 10);
        Several(sim, "main_battle_tank", 4, Open(sim, depot.Center + new Vector2(70, 0)), Owners.Player);
        Add(sim, "recon_vehicle", Owners.Enemy, Open(sim, depot.Center - new Vector2(20, 0)));
        Run(sim, 8);
        var op = CommanderOf(sim).Operations.First(o => o.Kind == OperationKind.Defend);
        Check(op.Phase == OperationPhase.Gather && op.Companies.Count > 0, $"{op.Phase} with {op.Companies.Count} group(s)");
        Check(Vector2.Distance(Get(sim, tank).Slot, depot.Center) > 150, "sent one tank out against four");
    }

    /// <summary>A battle at the minute the first raid may go, with a raiding group just formed and trucks seen on the player's road.</summary>
    static (BattleSim Sim, Vector2 Trucks) Raiding(float spread, bool tenders = true)
    {
        var sim = Mustering();
        Run(sim, Data.AiRules.Difficulties["normal"].FirstRaidMinute * 60 - 6);
        var at = Before(sim, Owners.Enemy, 90);
        Several(sim, "recon_vehicle", 2, at); // spare ones, for scouting
        Enlist(sim, 2, Several(sim, "recon_vehicle", 2, at + new Vector2(0, 20)).Concat(Several(sim, "main_battle_tank", 2, at + new Vector2(spread, 40))));
        // Its tanker and supply truck, to follow it out: without them it may go only as far as it can come back from.
        if (tenders) Enlist(sim, 2, new[] { Add(sim, "fuel_tanker", Owners.Enemy, at + new Vector2(-20, 0)), Add(sim, "supply_truck", Owners.Enemy, at + new Vector2(-20, 20)) });
        var trucks = Before(sim, Owners.Player, 450); // farther out than its home guard keeps
        CommanderOf(sim).Trucks.Add(new TargetSeen { At = trucks, Tick = sim.State.Tick });
        return (sim, trucks);
    }

    static Operation RaidOf(BattleSim sim, float within)
    {
        for (int i = 0; i < within; i++)
        {
            if (CommanderOf(sim).Operations.FirstOrDefault(o => o.Kind == OperationKind.Raid) is { } op) return op;
            Run(sim, 1);
        }
        throw new Exception("no raid began: " + LogText(sim));
    }

    static void Until(BattleSim sim, float seconds, Func<bool> done, string otherwise)
    {
        for (int i = 0; i < seconds && !done(); i++) Run(sim, 1);
        Check(done(), otherwise);
    }

    public static void ARaidHitsAConvoyRoadItHasSeen()
    {
        var (sim, trucks) = Raiding(0);
        var op = RaidOf(sim, 30);
        Check(Vector2.Distance(op.Target, trucks) < 1, $"raids {op.Why}, not where the trucks were seen");
        // It goes round the player's headquarters, not up the road from it.
        var home = HomeOf(sim, Owners.Player);
        float nearest = op.Waypoints.Min(w => Vector2.Distance(w, home));
        Check(nearest >= Vector2.Distance(op.Waypoints[^1], home) - 50, $"passes {nearest:0} m from their headquarters on the way");
        Until(sim, 420, () => op.Phase >= OperationPhase.Strike, "never got there");
        Check(Vector2.Distance(op.Waypoints[^1], trucks) <= Data.AiRules.Raids.AmbushMeters + 1, "lies in wait far from the road");
    }

    public static void RaidersGatherBeforeTheyGo()
    {
        var (sim, _) = Raiding(300); // far enough from where it gathers, which is between the two
        var op = RaidOf(sim, 30);
        Check(op.Phase == OperationPhase.Gather, "set out without gathering");
        Until(sim, 150, () => op.Phase != OperationPhase.Gather, "never set out");
        Check(op.Phase == OperationPhase.Approach, "gave up gathering");
        foreach (int id in op.Units)
            Check(Vector2.Distance(Get(sim, id).Pos, op.Staging) <= Data.AiRules.Raids.GatherMeters + 5, "one set out from somewhere else");
    }

    public static void RaidersLeaveWhenAStrongerForceArrives()
    {
        var (sim, trucks) = Raiding(0);
        var op = RaidOf(sim, 30);
        Until(sim, 150, () => op.Phase == OperationPhase.Approach, "never set out");
        // Out past what its home defends, so that the group is not called back to meet them
        Until(sim, 200, () => Vector2.Distance(Get(sim, op.Units[0]).Pos, HomeOf(sim, Owners.Enemy)) > 700, "never got far");
        var first = Get(sim, op.Units[0]).Pos;
        Several(sim, "main_battle_tank", 8, Toward(sim, first, trucks, 100), Owners.Player);
        Until(sim, 40, () => op.Phase >= OperationPhase.Withdraw, "stayed to be destroyed");
        Check(LogText(sim).Contains("a defense as strong as itself") || LogText(sim).Contains("too few are left"), "left for some other reason: " + LogText(sim));
    }

    public static void WithoutItsTankerARaidGoesOnlyAsFarAsItCanComeBack()
    {
        var (sim, trucks) = Raiding(0, tenders: false);
        var tank = sim.StatsFor(Owners.Player).Units[Data.Unit("main_battle_tank")];
        float there = Vector2.Distance(HomeOf(sim, Owners.Enemy), trucks);
        Check(tank.FuelCapacity / tank.FuelPerKm * 1000 < there * 2 * Data.AiRules.Raids.Detour, "the map is too small for this test");
        // The tanks can get there but not back, which leaves too few to go.
        Run(sim, 30);
        Check(!CommanderOf(sim).Operations.Exists(o => o.Kind == OperationKind.Raid), $"went without its tanker: {LogText(sim)}");
        var at = Before(sim, Owners.Enemy, 90);
        Enlist(sim, 2, new[] { Add(sim, "fuel_tanker", Owners.Enemy, at + new Vector2(-20, 0)), Add(sim, "supply_truck", Owners.Enemy, at + new Vector2(-20, 20)) });
        var op = RaidOf(sim, 30);
        Check(op.Units.Count == 4, $"{op.Units.Count} went with the tanker behind them");
    }

    public static void WithNoTrucksSeenItRaidsTheirSupplyRoad()
    {
        var (sim, _) = Raiding(0);
        CommanderOf(sim).Trucks.Clear();
        var op = RaidOf(sim, 30);
        Check(op.Why == "their supply road", $"raids {op.Why}");
        int cell = sim.Map.CellAt(op.Target);
        Check(sim.Map.RoadCells[cell] != 0, "the target is off the road");
        // As far from their headquarters as it wants, or as far as their roads from home go.
        float farthest = sim.Map.EntryPoints.Where(e => e.Owner == Owners.Player).Max(e => Vector2.Distance(sim.Map.Center(sim.Map.Index(e.X, e.Z)), HomeOf(sim, Owners.Player)));
        Check(Vector2.Distance(op.Target, HomeOf(sim, Owners.Player)) >= MathF.Min(Data.AiRules.Raids.OutsideMeters, farthest * 0.8f), "the target is under their headquarters' guns");
    }

    // ---- The strategist ----

    /// <summary>Runs until the commander takes a stance, or fails with its last reasons.</summary>
    static void UntilStance(BattleSim sim, Stance stance, float seconds)
    {
        Until(sim, seconds, () => CommanderOf(sim).Stance == stance,
            $"still {CommanderOf(sim).Stance}: {string.Join("; ", sim.Commanders[0].Strategist.Last.Select(r => $"{r.Stance} {r.Why}"))}");
    }

    public static void AStrongThreatAtHomeTurnsItToDefense()
    {
        var (sim, _) = Guarded();
        // Past the time it must keep its first stance, so that only the threat decides.
        Run(sim, Data.AiRules.Strategist.HoldSeconds);
        Check(CommanderOf(sim).Stance != Stance.Defend, "defends with nobody there");
        // The same at a depot out on its own is met by base defense, without calling everyone home.
        var depot = EnemyDepot(sim, sim.Map.CellAt(Before(sim, Owners.Enemy, 800)));
        // Out of range of it, and seen from it.
        var far = Several(sim, "main_battle_tank", 3, Open(sim, depot.Center + new Vector2(0, 280)), Owners.Player);
        Add(sim, "recon_vehicle", Owners.Enemy, Open(sim, depot.Center + new Vector2(0, 60)));
        for (int second = 0; second < 25; second++)
        {
            Run(sim, 1);
            Check(CommanderOf(sim).Stance != Stance.Defend, "called everyone home for a depot on its own");
        }
        Check(LogText(sim).Contains("begins: enemies of strength") && depot.Health > 0, "didn't see them at the depot, or lost it");
        Destroy(sim, far);
        Several(sim, "main_battle_tank", 8, Before(sim, Owners.Enemy, 200), Owners.Player);
        UntilStance(sim, Stance.Defend, 25);
        Check(LogText(sim).Contains("-> Defend: enemies of strength"), "the change wasn't written down with its reason");
    }

    public static void HeavyLossesMakeItRecover()
    {
        var sim = Mustering();
        var tanks = Several(sim, "main_battle_tank", 8, Before(sim, Owners.Enemy, 70));
        Run(sim, Data.AiRules.Strategist.HoldSeconds + 5);
        Check(CommanderOf(sim).Stance != Stance.Recover, "recovers from nothing");
        Destroy(sim, tanks.Take(4));
        UntilStance(sim, Stance.Recover, 25);
        Check(LogText(sim).Contains("lost 4 of its"), "the reason doesn't say what was lost: " + LogText(sim));
    }

    [Long]
    public static void StancesDontFlicker()
    {
        var setup = Steady();
        setup.Region.ExactDeposits = true; // a map on which this much happens within the time
        var sim = BattleSim.New(Data, setup);
        var changes = new List<(float Seconds, Stance From, Stance To)>();
        var now = CommanderOf(sim).Stance;
        for (int second = 0; second < 20 * 60; second++)
        {
            // Something happens now and then: enemies at its door, losses, a probe.
            if (second == 9 * 60) Several(sim, "main_battle_tank", 6, Before(sim, Owners.Enemy, 280), Owners.Player);
            if (second == 13 * 60) Destroy(sim, sim.State.Units.Take(sim.State.UnitCount).Where(u => u.Owner == Owners.Player && sim.IsArmed(u)).Select(u => u.Id).ToList());
            if (second == 15 * 60) Destroy(sim, CommanderOf(sim).ScoutIds.Concat(GroupOf(sim, 1).Select(u => u.Id)).ToList());
            if (second % 50 == 0) Add(sim, "recon_vehicle", Owners.Player, Before(sim, Owners.Enemy, 300 + second % 7 * 20));
            Run(sim, 1);
            var stance = CommanderOf(sim).Stance;
            if (stance != now) changes.Add((second, now, stance));
            now = stance;
        }
        var counted = changes.Where(c => c.From != Stance.Defend && c.To != Stance.Defend).ToList();
        string all = string.Join(", ", changes.Select(c => $"{c.Seconds:0} s {c.To}"));
        Check(changes.Count >= 3, $"too little happened to tell: {all}");
        for (int i = 1; i < counted.Count; i++)
            Check(counted[i].Seconds - counted[i - 1].Seconds >= Data.AiRules.Strategist.HoldSeconds - 1, $"changed twice within {Data.AiRules.Strategist.HoldSeconds:0} s: {all}");
    }
}

public static partial class Tests
{
    // ---- Assaults ----

    /// <summary>The fighting part of a main force group: tanks, and whatever else a test gives it.</summary>
    static List<int> Fighting(BattleSim sim, int company, Vector2 at, int tanks, params string[] more)
    {
        var units = Several(sim, "main_battle_tank", tanks, at)
            .Concat(more.Select((type, i) => Add(sim, type, Owners.Enemy, Open(sim, at + new Vector2(i % 4 * 9, 20 + i / 4 * 9))))).ToList();
        Enlist(sim, company, units);
        return units;
    }

    /// <summary>A group's tanker and supply truck.</summary>
    static void Tenders(BattleSim sim, int company, Vector2 at) =>
        Enlist(sim, company, new[] { Add(sim, "fuel_tanker", Owners.Enemy, Open(sim, at + new Vector2(-25, 0))), Add(sim, "supply_truck", Owners.Enemy, Open(sim, at + new Vector2(-25, 20))) });

    /// <summary>A main force group with its tanker and supply truck.</summary>
    static List<int> MainGroup(BattleSim sim, int company, Vector2 at, int tanks, params string[] more)
    {
        var units = Fighting(sim, company, at, tanks, more);
        Tenders(sim, company, at);
        return units;
    }

    /// <summary>Lets the enemy see a player building, as if a scout had passed it.</summary>
    static void Show(BattleSim sim, Building building)
    {
        int scout = Add(sim, "recon_vehicle", Owners.Enemy, Open(sim, building.Center + new Vector2(0, 40)));
        Run(sim, 1);
        Destroy(sim, new[] { scout });
        Run(sim, 2);
        CommanderOf(sim).Losses.Clear();
        Check(sim.Commanders[0].View.EnemyBuildings.Any(b => b.Id == building.Id), $"the enemy never saw the {sim.Def(building).Id}");
    }

    /// <summary>A player depot so far out in front of the enemy, which the enemy has seen.</summary>
    static Building ShownDepot(BattleSim sim, float meters)
    {
        var depot = PlayerDepot(sim, Before(sim, Owners.Enemy, meters));
        Show(sim, depot);
        return depot;
    }

    static Operation AssaultOn(BattleSim sim, Building building, params int[] companies)
    {
        var c = sim.Commanders[0];
        var target = c.Targets.All(c.View.Home).Single(t => t.Building == building.Id);
        c.Assaults.Start(new AssaultPlan(target, companies.ToList(), 0, 200, "a test"));
        return CommanderOf(sim).Operations.Last(o => o.Kind == OperationKind.Assault);
    }

    static string OpText(BattleSim sim, Operation op) => $"{op.Phase} ({op.Waiting}): {LogText(sim)}";

    public static void GroupsStrikeTogether()
    {
        var sim = Mustering();
        var home = HomeOf(sim, Owners.Enemy);
        var depot = ShownDepot(sim, 750);
        var side = Vector2.Normalize(new Vector2(-(depot.Center - home).Y, (depot.Center - home).X));
        // One group slower than the other, and from somewhere else.
        var slow = MainGroup(sim, 4, Before(sim, Owners.Enemy, 70), 3, "armed_robot", "armed_robot", "armed_robot", "mobile_command_post");
        var fast = MainGroup(sim, 5, Open(sim, home + side * 250), 3, "recon_vehicle", "recon_vehicle");
        Run(sim, 20);
        var op = AssaultOn(sim, depot, 4, 5);
        float? Reached(List<int> group)
        {
            var front = group.Where(id => sim.UnitIndex(id) >= 0 && Data.Units[Get(sim, id).Type].Id != "mobile_command_post").ToList();
            return front.Count(id => Vector2.Distance(Get(sim, id).Pos, depot.Center) <= 250) * 2 >= front.Count ? sim.State.Tick * BattleSim.TickSeconds : null;
        }
        float? slowAt = null, fastAt = null;
        Until(sim, 900, () => (slowAt ??= Reached(slow)) != null & (fastAt ??= Reached(fast)) != null, $"never both got there: {OpText(sim, op)}");
        Check(op.Units.Intersect(slow).Any() && op.Units.Intersect(fast).Any(), "one group stayed behind");
        Check(MathF.Abs(slowAt!.Value - fastAt!.Value) <= 20, $"got there {MathF.Abs(slowAt.Value - fastAt.Value):0} s apart");
    }

    public static void AnAssaultIsCalledOffWhenTheDefenseHasGrown()
    {
        var sim = Survey(Mustering(exact: true)); // no deposit left for its scout car to go and look for
        ClearTrees(sim); // it sees what stands in the open
        var home = HomeOf(sim, Owners.Enemy);
        var depot = ShownDepot(sim, 750);
        var group = MainGroup(sim, 4, Before(sim, Owners.Enemy, 70), 3, "armed_robot", "armed_robot", "recon_vehicle", "mobile_command_post");
        Run(sim, 20);
        var op = AssaultOn(sim, depot, 4);
        Until(sim, 300, () => op.Phase == OperationPhase.Approach, $"never set out: {OpText(sim, op)}");
        // While it is on its way, the depot gets a guard twice its strength, in sight of where it will look from.
        Several(sim, "main_battle_tank", 8, Toward(sim, depot.Center, op.Waypoints[^1], 85), Owners.Player);
        Until(sim, 300, () => op.Phase >= OperationPhase.Strike, $"never got there: {OpText(sim, op)}");
        Check(op.Phase == OperationPhase.Withdraw && CommanderOf(sim).Assaults[^1].Outcome == AssaultOutcome.CalledOff, $"went in: {OpText(sim, op)}");
        Check(LogText(sim).Contains("called off"), "the reason wasn't written down");
        Check(group.All(id => sim.UnitIndex(id) >= 0), "lost some before it turned back");
    }

    public static void LaunchersStayBehindTheLine()
    {
        var sim = Mustering();
        var home = HomeOf(sim, Owners.Enemy);
        var depot = ShownDepot(sim, 750);
        var group = MainGroup(sim, 4, Before(sim, Owners.Enemy, 70), 4, "drone_launcher", "recon_vehicle", "mobile_command_post");
        Run(sim, 20);
        // A guard it is strong enough for, behind the depot, which it sees from where it looks.
        var guards = Several(sim, "main_battle_tank", 2, Toward(sim, depot.Center, home, -40), Owners.Player)
            .Concat(Several(sim, "armed_robot", 2, Toward(sim, depot.Center, home, -60), Owners.Player)).ToList();
        Run(sim, 5);
        var op = AssaultOn(sim, depot, 4);
        Until(sim, 400, () => op.Phase >= OperationPhase.Strike, $"never went in: {OpText(sim, op)}");
        int launcher = group.Single(id => Data.Units[Get(sim, id).Type].Id == "drone_launcher");
        int post = group.Single(id => Data.Units[Get(sim, id).Type].Id == "mobile_command_post");
        var tanks = group.Where(id => Data.Units[Get(sim, id).Type].Id == "main_battle_tank").ToList();
        int fired = 0, seconds = 0;
        var gaps = new List<float>();
        for (; seconds < 120 && op.Phase == OperationPhase.Strike; seconds++)
        {
            Run(sim, 1);
            var line = tanks.Where(id => sim.UnitIndex(id) >= 0).Select(id => Get(sim, id).Pos).ToList();
            if (line.Count == 0 || sim.UnitIndex(launcher) < 0 || sim.UnitIndex(post) < 0) break;
            float front = line.Min(p => Vector2.Distance(p, depot.Center));
            Check(Vector2.Distance(Get(sim, launcher).Pos, depot.Center) > front, $"the launcher is ahead of the line after {seconds} s");
            if (Get(sim, launcher).Drones < Data.Units[Get(sim, launcher).Type].Drones!.Capacity) fired++;
            var centre = line.Aggregate(Vector2.Zero, (a, p) => a + p) / line.Count;
            // Once the guard is gone from there, there is nothing left to stay behind for, and it closes up.
            if (guards.Any(id => sim.UnitIndex(id) >= 0 && Vector2.Distance(Get(sim, id).Pos, depot.Center) < 200)) gaps.Add(Vector2.Distance(Get(sim, post).Pos, centre));
        }
        Check(fired > 0, $"the launcher never fired in {seconds} s of fighting: {OpText(sim, op)}");
        // Once it has had time to fall back: the command post is behind, but within reach of the line.
        var settled = gaps.Skip(20).ToList();
        Check(settled.Count > 0, $"the fight was over too soon: {seconds} s");
        float within = settled.Count(g => g >= 100 && g <= 300) / (float)settled.Count;
        Check(within >= 0.7f, $"the command post was 100-300 m behind only {within:P0} of the time: {string.Join(" ", settled.Select(g => g.ToString("0")))}");
    }

    public static void NoAssaultLeavesWithoutSupply()
    {
        var sim = Mustering();
        var depot = ShownDepot(sim, 750);
        var hq = HqOf(sim, Owners.Enemy);
        var at = Before(sim, Owners.Enemy, 70);
        var group = Fighting(sim, 4, at, 3, "armed_robot", "armed_robot", "recon_vehicle", "mobile_command_post");
        foreach (int id in group) sim.State.Units[sim.UnitIndex(id)].Fuel /= 2;
        Run(sim, 10);
        var op = AssaultOn(sim, depot, 4);
        // No tanker or supply truck in the group: it asks for them, and waits.
        Until(sim, 60, () => op.Waiting.Contains("has no"), $"didn't miss its tanker: {OpText(sim, op)}");
        Check(CommanderOf(sim).Wants.Exists(w => w.Kind == WantKind.Unit && w.Reason == "for group 4"), "didn't ask for what it misses");
        Tenders(sim, 4, at);
        // Then a headquarters with too little ammunition to spare.
        int ammunition = Data.Good("ammunition");
        for (int i = 0; i < 60; i++)
        {
            hq.Stock[ammunition] = 10;
            Run(sim, 1);
            Check(op.Phase == OperationPhase.Gather, $"set out with nothing at home: {OpText(sim, op)}");
        }
        Check(op.Waiting.Contains("its base would have"), $"waits for {op.Waiting}");
        hq.Stock[ammunition] = 300;
        Until(sim, 240, () => op.Phase != OperationPhase.Gather, $"never set out: {OpText(sim, op)}");
        Check(op.Phase == OperationPhase.Approach, $"gave up: {OpText(sim, op)}");
        Check(sim.State.Routes.Exists(r => r.Owner == Owners.Enemy && r.Company == 4 && r.Convoys.Count > 0), "set out without its supply line running");
        foreach (int id in op.Units)
        {
            var u = Get(sim, id);
            ref readonly var s = ref sim.StatsOf(u);
            Check(u.Fuel >= s.FuelCapacity * Data.AiRules.Assaults.FullShare - 0.01f && u.Ammo >= s.AmmoCapacity * Data.AiRules.Assaults.FullShare - 0.01f,
                $"a {Data.Units[u.Type].Id} set out with {u.Fuel:0} fuel and {u.Ammo:0} ammunition");
        }
    }

    public static void ADistantTargetGetsAForwardDepotFirst()
    {
        var sim = Mustering();
        var home = HomeOf(sim, Owners.Enemy);
        var depot = ShownDepot(sim, 1700);
        MainGroup(sim, 4, Before(sim, Owners.Enemy, 70), 3, "armed_robot", "armed_robot", "recon_vehicle", "mobile_command_post");
        Run(sim, 10);
        var op = AssaultOn(sim, depot, 4);
        Check(op.DepotSite is { } site && Vector2.Distance(site, depot.Center) < Data.AiRules.Assaults.DepotShort * 1.5f, $"no forward depot for a target this far: {OpText(sim, op)}");
        Run(sim, 5);
        Check(LogText(sim).Contains($"a forward operating base for assault {op.Id}"), "didn't ask for the depot");
        Building? Forward() => sim.State.Buildings.Find(b => b.Owner == Owners.Enemy && sim.Def(b).Id == "depot" && b.Complete && Vector2.Distance(b.Center, op.DepotSite!.Value) < 150);
        Until(sim, Data.AiRules.Assaults.DepotSeconds, () => op.Phase != OperationPhase.Gather || Forward() != null, $"no depot: {OpText(sim, op)}");
        Check(op.Phase == OperationPhase.Gather, $"left before the depot stood: {OpText(sim, op)}");
        var forward = Forward()!;
        // While the depot holds nothing, the force stays out of its reach, which would empty it, and waits. (Its
        // tankers and supply trucks load where their supply line starts, which is the nearest base.)
        float reach = sim.StatsOf(forward).HubRadius;
        var members = () => op.Companies.SelectMany(c => GroupOf(sim, c)).Where(u => Data.Units[u.Type].Tender == null).ToList();
        for (int second = 0; second < 90; second++)
        {
            forward.Stock[Data.Good("fuel")] = 0;
            Run(sim, 1);
            Check(op.Phase == OperationPhase.Gather && op.Base != forward.Id, $"moved up to an empty depot: {OpText(sim, op)}");
            Check(members().All(u => Vector2.Distance(u.Pos, forward.Center) > reach), $"waits inside the reach of an empty depot: {OpText(sim, op)}");
        }
        Check(op.Waiting.Contains("stocked") || op.Waiting.Contains("guard") || op.Waiting.Contains("loading"), $"waits for {op.Waiting}");
        Until(sim, Data.AiRules.Assaults.DepotSeconds, () => op.Phase != OperationPhase.Gather, $"never set out from the depot: {OpText(sim, op)}");
        Check(op.Phase == OperationPhase.Approach && op.Base == forward.Id, $"{op.Phase} from base {op.Base}: {OpText(sim, op)}");
        Check(op.Units.All(id => Vector2.Distance(Get(sim, id).Pos, forward.Center) < 250), "set out from somewhere else");
    }

    public static void AForwardDepotIsBuiltWhereItsForceCanClearWhatWasSeen()
    {
        var sim = Mustering();
        var c = sim.Commanders[0];
        var planner = new BasePlanner(c.View, () => c.Map, c.Log, c.Strength);
        int depot = Data.Building("depot");
        var place = Before(sim, Owners.Enemy, 450);
        Check(planner.GuardedDepot(depot, place, 0) != null, "no room for a depot there at all");
        // A scout of theirs goes past and is seen.
        Add(sim, "recon_vehicle", Owners.Player, Open(sim, place + new Vector2(40, 0)));
        Add(sim, "recon_vehicle", Owners.Enemy, Open(sim, place + new Vector2(-60, 0)));
        Run(sim, 2);
        Check(c.View.Contacts.Any(k => Vector2.Distance(k.Pos, place) < Data.AiRules.Planner.SafeMeters), "the scout wasn't seen");
        Check(planner.GuardedDepot(depot, place, 0) == null, "builds beside a seen enemy with nobody to guard it");
        Check(planner.GuardedDepot(depot, place, 500) != null, "a force of 500 won't build past one scout");
        Check(planner.GuardedDepot(depot, place, 10) == null, "a force of 10 builds past a scout it can't clear");
    }

    [Long]
    public static void AForwardDepotSiteThatCouldntBeBegunIsLeftAlone()
    {
        var sim = Mustering();
        var depot = ShownDepot(sim, 1700);
        MainGroup(sim, 4, Before(sim, Owners.Enemy, 70), 3, "armed_robot", "recon_vehicle");
        MainGroup(sim, 5, Before(sim, Owners.Enemy, 90), 3, "armed_robot", "recon_vehicle");
        Run(sim, 10);
        var first = AssaultOn(sim, depot, 4);
        Check(first.DepotSite is { }, $"no forward depot for a target this far: {OpText(sim, first)}");
        sim.Commanders[0].Staging.Failed(first.DepotSite!.Value);
        var second = AssaultOn(sim, depot, 5);
        Check(second.DepotSite is not { } site || Vector2.Distance(site, first.DepotSite!.Value) >= Data.AiRules.Assaults.FailedSiteMeters,
            $"chose the failed site again: {first.DepotSite} and {second.DepotSite}");
        // The memory is kept in the save and goes after a while.
        Check(CommanderOf(sim).FailedSites.Count == 1, "the failed site wasn't kept");
        var loaded = SaveGame.Read(SaveGame.Write(sim), Data);
        Check(loaded.State.Commanders.Single(k => k.Owner == Owners.Enemy).FailedSites.Count == 1, "the failed site was lost in the save");
        Run(sim, Data.AiRules.Assaults.FailedSiteMinutes * 60 + 1);
        sim.Commanders[0].Staging.ForwardSite(new List<Vector2>(), depot.Center, 0);
        Check(CommanderOf(sim).FailedSites.Count == 0, "the failed site is remembered for ever");
    }

    public static void AnAssaultCanActuallyDestroyAHeadquarters()
    {
        var sim = Mustering();
        // Nothing of theirs is left to guard it.
        Destroy(sim, sim.State.Units.Take(sim.State.UnitCount).Where(u => u.Owner == Owners.Player && sim.IsArmed(u)).Select(u => u.Id).ToList());
        var theirs = HqOf(sim, Owners.Player);
        var depot = EnemyDepot(sim, sim.Map.CellAt(Toward(sim, theirs.Center, HomeOf(sim, Owners.Enemy), 700)), 400);
        var at = Toward(sim, depot.Center, HomeOf(sim, Owners.Enemy), 60);
        MainGroup(sim, 4, at, 4, "armed_robot", "armed_robot", "armed_robot", "recon_vehicle", "mobile_command_post");
        MainGroup(sim, 5, at + new Vector2(0, 50), 4, "armed_robot", "armed_robot", "armed_robot", "recon_vehicle", "mobile_command_post");
        Run(sim, 5);
        Show(sim, theirs);
        var op = AssaultOn(sim, theirs, 4, 5);
        Until(sim, 1200, () => sim.State.Buildings.Find(b => b.Id == theirs.Id) is not { Health: > 0 }, $"their headquarters still stands: {OpText(sim, op)}");
        Check(!LogText(sim).Contains($"Assault {op.Id}, withdraw"), $"pulled back before it was done: {OpText(sim, op)}");
    }

    public static void ALosingAssaultWithdrawsWithSomethingLeft()
    {
        var sim = Mustering();
        var home = HomeOf(sim, Owners.Enemy);
        var depot = ShownDepot(sim, 750);
        var group = MainGroup(sim, 4, Before(sim, Owners.Enemy, 70), 4, "armed_robot", "armed_robot", "armed_robot", "recon_vehicle", "mobile_command_post");
        Run(sim, 20);
        var op = AssaultOn(sim, depot, 4);
        Until(sim, 400, () => op.Phase >= OperationPhase.Strike, $"never went in: {OpText(sim, op)}");
        // Far more than it bargained for turns up in front of it.
        var front = op.Units.Where(id => sim.UnitIndex(id) >= 0).Select(id => Get(sim, id).Pos).Aggregate(Vector2.Zero, (a, p) => a + p) / op.Units.Count;
        Several(sim, "main_battle_tank", 12, Toward(sim, front, depot.Center, 150), Owners.Player);
        Until(sim, 90, () => op.Phase >= OperationPhase.Withdraw, $"stayed to be destroyed: {OpText(sim, op)}");
        Check(CommanderOf(sim).Assaults[^1].Outcome == AssaultOutcome.Failed, $"noted as {CommanderOf(sim).Assaults[^1].Outcome}");
        // A raid sent straight after the loss would go the way the group went.
        Check(CommanderOf(sim).NextRaidAt >= sim.State.Tick + (long)(Data.AiRules.Pacing.NoRaidSeconds * 10) - 50, "a raid may go straight after the failed assault");
        // Tanks that can still fire cover the others.
        Check(op.Resting.Count > 0 && op.Resting.All(id => Data.Units[Get(sim, id).Type].Id == "main_battle_tank"), "no rearguard of tanks");
        Check(group.Count(id => sim.UnitIndex(id) >= 0) > 1, "nothing was left to withdraw");
        Until(sim, Data.AiRules.Assaults.HomeSeconds * 2, () => op.Phase == OperationPhase.Done, $"never got back: {OpText(sim, op)}");
        var left = group.Where(id => sim.UnitIndex(id) >= 0).ToList();
        Check(left.Count > 0, "all were lost on the way back");
        Check(left.Count(id => sim.Commanders[0].View.BaseCovering(Get(sim, id).Pos) != null) * 2 >= left.Count, "most of those left aren't at a base");
    }

    public static void ItAvoidsTheRoadWhereItWasAmbushed()
    {
        var sim = Mustering();
        var c = sim.Commanders[0];
        var depot = ShownDepot(sim, 800);
        MainGroup(sim, 4, Before(sim, Owners.Enemy, 70), 4, "armed_robot", "armed_robot", "recon_vehicle", "mobile_command_post");
        Run(sim, 20);
        var first = AssaultOn(sim, depot, 4);
        Until(sim, 300, () => first.Phase == OperationPhase.Approach && first.NextWaypoint >= 1, $"never got going: {OpText(sim, first)}");
        // Ambushed on the way: most of the group is lost where it is.
        var hit = first.Units.Where(id => Data.Units[Get(sim, id).Type].Id != "mobile_command_post").Take(5).ToList();
        var ambush = hit.Select(id => Get(sim, id).Pos).Aggregate(Vector2.Zero, (a, p) => a + p) / hit.Count;
        Destroy(sim, hit);
        Run(sim, 2);
        float danger = c.Danger.At(ambush);
        Check(danger >= Data.AiRules.Danger.ScoutsAvoid, $"only {danger:0} of danger where five were lost");
        Until(sim, 600, () => first.Phase == OperationPhase.Done, $"the first never ended: {OpText(sim, first)}");
        // The next goes round, and the place cools off by half every five minutes.
        MainGroup(sim, 5, Before(sim, Owners.Enemy, 70), 4, "armed_robot", "armed_robot", "recon_vehicle", "mobile_command_post");
        Run(sim, 20);
        var second = AssaultOn(sim, depot, 5);
        var way = second.Waypoints.Prepend(second.Staging).Append(depot.Center).ToList();
        float nearest = float.MaxValue;
        for (int i = 1; i < way.Count; i++)
            for (float t = 0; t <= 1; t += 0.05f) nearest = MathF.Min(nearest, Vector2.Distance(Vector2.Lerp(way[i - 1], way[i], t), ambush));
        Check(nearest >= Data.AiRules.Danger.Square, $"goes within {nearest:0} m of where it was ambushed");
        float now = c.Danger.At(ambush);
        Run(sim, Data.AiRules.Danger.HalfLifeSeconds);
        float later = c.Danger.At(ambush);
        Check(MathF.Abs(later - now / 2) <= now * 0.1f, $"the danger went from {now:0} to {later:0} in one half-life");
    }

    /// <summary>A group that has just gone in against a weak depot, with another one near it to go on to.</summary>
    static (BattleSim Sim, Operation Op, List<int> Group) Winning()
    {
        var sim = Mustering();
        var home = HomeOf(sim, Owners.Enemy);
        var depot = ShownDepot(sim, 750);
        var side = Vector2.Normalize(new Vector2(-(depot.Center - home).Y, (depot.Center - home).X));
        // Beyond the place it strikes, so that going there is a follow-up.
        Show(sim, PlayerDepot(sim, depot.Center + side * (Data.AiRules.Assaults.StrikeReach + 100)));
        var group = MainGroup(sim, 4, Before(sim, Owners.Enemy, 70), 4, "armed_robot", "armed_robot", "recon_vehicle", "mobile_command_post");
        Run(sim, 20);
        var op = AssaultOn(sim, depot, 4);
        Until(sim, 400, () => op.Phase >= OperationPhase.Strike, $"never went in: {OpText(sim, op)}");
        depot.Health = 0.1f;
        return (sim, op, group);
    }

    static float AmmoOf(BattleSim sim, IEnumerable<int> units)
    {
        var tanks = units.Where(id => sim.UnitIndex(id) >= 0 && Data.Units[Get(sim, id).Type].Id == "main_battle_tank").ToList();
        return tanks.Average(id => Get(sim, id).Ammo / sim.StatsOf(Get(sim, id)).AmmoCapacity);
    }

    static Operation? NextOf(BattleSim sim, Operation op) => CommanderOf(sim).Operations.Find(o => o.Kind == OperationKind.Assault && o.Id > op.Id && o.FollowUp);

    public static void AWinIsFollowedUpOnlyWithSupplies()
    {
        // Well supplied: it goes straight on.
        var (sim, op, _) = Winning();
        Until(sim, 60, () => NextOf(sim, op) != null, $"didn't go on: {OpText(sim, op)}");
        Check(op.Won && CommanderOf(sim).Assaults.Exists(a => a.Outcome == AssaultOutcome.Won), "the win wasn't noted");

        // Nearly out of ammunition: it holds for its supply, and goes on only once it has enough.
        (sim, op, var group) = Winning();
        foreach (int id in group) sim.State.Units[sim.UnitIndex(id)].Ammo *= 0.3f;
        Until(sim, 60, () => op.Won, $"didn't win: {OpText(sim, op)}");
        Run(sim, 3);
        Check(NextOf(sim, op) == null, $"went on with ammunition at {AmmoOf(sim, group):P0}");
        Check(LogText(sim).Contains("won and holds for its supply") || op.Phase == OperationPhase.Withdraw, $"neither held nor went back: {OpText(sim, op)}");
        for (int i = 0; i < (Data.AiRules.Assaults.HoldSeconds + 10) / BattleSim.TickSeconds && NextOf(sim, op) == null; i++)
        {
            float ammo = AmmoOf(sim, group);
            sim.Tick();
            if (NextOf(sim, op) != null) Check(ammo >= Data.AiRules.Assaults.FollowAmmo - 0.1f, $"went on with its tanks' ammunition at {ammo:P0}");
        }
    }

    // ---- Repairs ----

    /// <summary>A finished enemy building near its headquarters, there without being paid for, as knocked about as a test wants.</summary>
    static Building Standing(BattleSim sim, string type, float health = 1)
    {
        bool equal = sim.State.Setup.EqualSides;
        sim.State.Setup.EqualSides = false;
        int spot = Spot(sim, type, HqOf(sim, Owners.Enemy), Owners.Enemy);
        Check(PlaceAt(sim, type, spot, Owners.Enemy) == null, $"couldn't put up a {type}");
        sim.State.Setup.EqualSides = equal;
        var b = sim.State.Buildings[^1];
        (b.Complete, b.Progress, b.Health) = (true, 1, health);
        return b;
    }

    static void Hurt(BattleSim sim, IEnumerable<int> units, float health)
    {
        foreach (int id in units) sim.State.Units[sim.UnitIndex(id)].Health = health;
    }

    static float HealthOf(BattleSim sim, IEnumerable<int> units) => units.Average(id => Get(sim, id).Health);

    public static void TheOpponentRepairsItsBuildingsButNotItsHeadquarters()
    {
        var sim = Mustering();
        var hq = HqOf(sim, Owners.Enemy);
        Array.Fill(hq.Stock, 500);
        var plant = Standing(sim, "vehicle_plant", 0.4f);
        hq.Health = 0.3f;
        // With an armed enemy in sight of it, nobody goes.
        ClearTrees(sim);
        int tank = Add(sim, "main_battle_tank", Owners.Player, Open(sim, plant.Center + new Vector2(150, 0)));
        sim.State.Units[sim.UnitIndex(tank)].Ammo = 0;
        Run(sim, 10);
        Check(!sim.State.Units.Take(sim.State.UnitCount).Any(u => u.Repairing), $"sent an engineer with the enemy near: {LogText(sim)}");
        Destroy(sim, new[] { tank });
        Until(sim, 300, () => plant.Health >= 1, $"the plant is at {plant.Health:P0}: {LogText(sim)}");
        Run(sim, 20);
        Check(hq.Health == 0.3f, "the headquarters was repaired");
        Check(!LogText(sim).Contains("Refused"), $"it tried what the rules don't allow: {LogText(sim)}");
    }

    public static void TheOpponentsRepairsLeaveItsReserveAlone()
    {
        var sim = Mustering();
        var hq = HqOf(sim, Owners.Enemy);
        int steel = Data.Good("steel");
        float reserve = Data.AiRules.Economy.Reserve["steel"];
        sim.State.Tick = (long)(Data.AiRules.Economy.ReserveFromMinute * 600);
        // Steel only as a test gives it.
        foreach (var r in RoutesOf(sim)) sim.DeleteRoute(r.Id, Owners.Enemy);
        Array.Fill(hq.Stock, 500);
        hq.Stock[steel] = reserve + 15;
        var plant = Standing(sim, "vehicle_plant", 0.3f);
        var depot = Standing(sim, "vehicle_repair_depot");
        var tanks = Fighting(sim, 4, Before(sim, Owners.Enemy, 70), 4);
        Hurt(sim, tanks, 0.3f);
        for (int i = 0; i < 90; i++)
        {
            Run(sim, 1);
            Check(hq.Stock[steel] >= reserve - 0.01f, $"repairs took it down to {hq.Stock[steel]:0.0} steel after {i} s: {LogText(sim)}");
        }
        Check(depot.Stock[steel] > 0 || HealthOf(sim, tanks) > 0.3f, $"it used nothing of what was above the reserve: {LogText(sim)}");
        Check(plant.Health < 1, "the plant was repaired with steel it didn't have");
    }

    public static void TheOpponentBuildsARepairDepotOnceThereIsWorkForIt()
    {
        var sim = Mustering();
        Array.Fill(HqOf(sim, Owners.Enemy).Stock, 600);
        var tanks = Fighting(sim, 4, Before(sim, Owners.Enemy, 70), 4);
        bool Wanted() => CommanderOf(sim).Wants.Any(w => w.Kind == WantKind.Building && w.Type == Data.Building("vehicle_repair_depot")) || Built(sim).Contains("vehicle_repair_depot");
        CommanderOf(sim).OpeningDoneAt = sim.State.Tick;
        Run(sim, 10);
        Check(!Wanted(), "wants a repair depot with nothing to repair");
        Hurt(sim, tanks, 0.3f);
        CommanderOf(sim).OpeningDoneAt = 0;
        sim.Commanders[0].Repairs.Think();
        Check(!Wanted(), "wants a repair depot before its opening is done");
        CommanderOf(sim).OpeningDoneAt = sim.State.Tick;
        Until(sim, 400, () => HealthOf(sim, tanks.Where(id => sim.UnitIndex(id) >= 0)) >= 0.99f, $"built {Built(sim)}, tanks at {HealthOf(sim, tanks):P0}: {LogText(sim)}");
        Check(Built(sim).Split(' ').Count(b => b == "vehicle_repair_depot") == 1, $"built {Built(sim)}");
    }

    public static void TheOpponentsMainGroupsGetAFieldMaintenanceVehicle()
    {
        var sim = Mustering();
        Array.Fill(HqOf(sim, Owners.Enemy).Stock, 600);
        int type = Data.Unit("field_maintenance_vehicle");
        CommanderOf(sim).OpeningDoneAt = sim.State.Tick;
        Several(sim, "recon_vehicle", 2, Before(sim, Owners.Enemy, 40)); // its scouts
        // A group still being filled up, with vehicles enough to fight.
        MainGroup(sim, 4, Before(sim, Owners.Enemy, 70), 4);
        // The groups before it in the list are whole.
        Fighting(sim, 1, Before(sim, Owners.Enemy, 60), 2, "armed_robot", "armed_robot");
        for (int c = 2; c <= 3; c++) MainGroup(sim, c, Before(sim, Owners.Enemy, 90), 1, "recon_vehicle", "recon_vehicle", "recon_vehicle", "recon_vehicle");
        // The vehicles' own tanks take what fuel there is, and without any it orders nothing.
        Run(sim, 10);
        Array.Fill(HqOf(sim, Owners.Enemy).Stock, 600);
        Until(sim, 120, () => GroupOf(sim, 4).Any(u => u.Type == type), $"none was made for it, with {HqOf(sim, Owners.Enemy).Stock[Data.Good("fuel")]:0} fuel: {LogText(sim)}");
        Check(LogText(sim).Contains("Orders one field maintenance vehicle: for group 4"), $"not ordered for the group: {LogText(sim)}");
    }

    public static void ADamagedGroupIsRepairedBeforeTheNextAttack()
    {
        var sim = Mustering();
        Array.Fill(HqOf(sim, Owners.Enemy).Stock, 600);
        ShownDepot(sim, 750);
        Standing(sim, "vehicle_repair_depot");
        // Out of the repair depot's reach, so that nothing would go there but by order.
        var group = MainGroup(sim, 4, Before(sim, Owners.Enemy, 250), 5, "armed_robot", "armed_robot", "recon_vehicle", "mobile_command_post");
        Run(sim, 10);
        Check(sim.Commanders[0].Assaults.Plan(out string why) != null, $"it wouldn't attack even when whole: {why}");
        var tanks = group.Take(5).ToList();
        Hurt(sim, group, 0.5f);
        Until(sim, 10, () => CommanderOf(sim).Mending.Any(m => m.Company == 4 && !m.Over), $"the group isn't held back: {LogText(sim)}");
        Check(sim.Commanders[0].Assaults.Plan(out why) == null && why.Contains("repaired"), $"it would attack with it: {why}");
        // The note is part of a save.
        sim = SaveGame.Read(SaveGame.Write(sim), Data);
        Check(sim.Commanders[0].Repairs.Held(4), "the save forgot that the group is held back");
        bool Attacking() => CommanderOf(sim).Operations.Exists(o => o.Kind == OperationKind.Assault);
        Until(sim, Data.AiRules.Repairs.WaitSeconds, () => { Check(!Attacking(), "attacked before it was repaired"); return !sim.Commanders[0].Repairs.Held(4); }, $"still held: {LogText(sim)}");
        Check(HealthOf(sim, tanks) >= 0.85f, $"let go at {HealthOf(sim, tanks):P0}: {LogText(sim)}");
        Check(sim.Commanders[0].Assaults.Plan(out why) != null || Attacking(), $"it doesn't attack once repaired: {why}");
    }

    public static void AGroupIsNotHeldBackWhenRepairsCantHelp()
    {
        // No depot; then one without steel to work with.
        var sim = Mustering();
        Hurt(sim, MainGroup(sim, 4, Before(sim, Owners.Enemy, 100), 4), 0.4f);
        Run(sim, 6);
        Check(CommanderOf(sim).Mending.Count == 0, "held back with no depot");
        foreach (var r in RoutesOf(sim)) sim.DeleteRoute(r.Id, Owners.Enemy);
        HqOf(sim, Owners.Enemy).Stock[Data.Good("steel")] = 0;
        Standing(sim, "vehicle_repair_depot");
        Run(sim, 6);
        Check(CommanderOf(sim).Mending.Count == 0, $"held back for a depot with nothing in it: {LogText(sim)}");
    }

    // ---- Milestone 6: character ----

    /// <summary>A battle at a level, with an enemy that has no army, and its commander.</summary>
    static (BattleSim Sim, Commander Commander) AtLevel(string level)
    {
        var sim = Mustering(level);
        return (sim, sim.Commanders[0]);
    }

    public static void ReactionsAreDelayedByTheLevel()
    {
        foreach (var level in new[] { "exact", "easy", "normal", "hard" })
        {
            var (sim, c) = AtLevel(level);
            var react = Data.AiRules.Difficulties[level].ReactSeconds;
            // A tank in plain view of the enemy's headquarters, and never shot at.
            int tank = Add(sim, "main_battle_tank", Owners.Player, Before(sim, Owners.Enemy, 120));
            long seen = -1, reacted = -1;
            for (int i = 0; i < 90 / BattleSim.TickSeconds && reacted < 0; i++)
            {
                sim.Tick();
                if (seen < 0 && c.View.Contacts.Any(x => x.Id == tank)) seen = sim.State.Tick;
                if (seen >= 0 && c.View.Reacted.Any(x => x.Id == tank)) reacted = sim.State.Tick;
            }
            Check(seen >= 0 && reacted >= 0, $"{level}: it never saw the tank, or never reacted to it");
            float delay = (reacted - seen) * BattleSim.TickSeconds;
            // The look at what it knows comes once a second, so a second more than the level's longest.
            Check(delay >= react[0] - 0.2f && delay <= react[1] + 1.5f, $"{level}: reacted after {delay:0.0} s, not within {react[0]}-{react[1]} s");
        }
        // The same tank is reacted to at once for the player's allies' sake: what it has already noticed isn't delayed again.
        var (again, ac) = AtLevel("hard");
        int t = Add(again, "main_battle_tank", Owners.Player, Before(again, Owners.Enemy, 120));
        Run(again, 20);
        Check(ac.View.Reacted.Any(x => x.Id == t), "it hasn't reacted after twenty seconds");
        var saved = SaveGame.Read(SaveGame.Write(again), Data);
        Run(saved, 2);
        Check(saved.Commanders[0].View.Reacted.Any(x => x.Id == t), "a loaded battle forgot what it had noticed");
    }

    public static void OnlyHardGetsMoreGoods()
    {
        float Stock(string level, int owner)
        {
            var sim = BattleSim.New(Data, Steady("base_vs_base", level));
            return HqOf(sim, owner).Stock!.Sum();
        }
        float Supply(string level, int owner)
        {
            var sim = BattleSim.New(Data, Steady("base_vs_base", level));
            var entries = sim.State.Setup.Region.EntryPoints.Where(e => e.Owner == owner).Select(e => e.Id).ToHashSet();
            return sim.State.Setup.StrategicSupply.Where(s => entries.Contains(s.EntryPoint)).Sum(s => s.PerMinute);
        }
        foreach (var level in new[] { "easy", "normal" })
        {
            Check(Stock(level, Owners.Enemy) == Stock(level, Owners.Player), $"{level}: the enemy starts with other goods than the player");
            Check(Supply(level, Owners.Enemy) == Supply(level, Owners.Player), $"{level}: the enemy gets other goods from home than the player");
        }
        Near(Stock("hard", Owners.Enemy) / Stock("hard", Owners.Player), 1.25f, 0.01f, "the enemy's starting goods on Hard");
        Check(Supply("hard", Owners.Player) > 0, "no supply to measure");
        Near(Supply("hard", Owners.Enemy) / Supply("hard", Owners.Player), 1.25f, 0.06f, "the enemy's supply from home on Hard");
        Check(Data.AiRules.Difficulties.Where(d => d.Key != "hard").All(d => d.Value.GoodsBonus == 0), "another level has a goods bonus");
    }

    public static void AFeintGoesAnotherWayAndComesHome()
    {
        var sim = Mustering();
        var c = sim.Commanders[0];
        var home = HomeOf(sim, Owners.Enemy);
        var depot = ShownDepot(sim, 750);
        MainGroup(sim, 4, Before(sim, Owners.Enemy, 70), 4, "armed_robot", "armed_robot", "recon_vehicle", "mobile_command_post");
        var fast = Fighting(sim, 2, Before(sim, Owners.Enemy, 100), 1, "recon_vehicle", "recon_vehicle", "recon_vehicle", "recon_vehicle");
        Tenders(sim, 2, Before(sim, Owners.Enemy, 100));
        Run(sim, 20);
        var assault = AssaultOn(sim, depot, 4);
        var feint = c.Feints.Plan(assault);
        Check(feint != null, $"no feint planned: {LogText(sim)}");
        feint = feint!;
        Check(feint.Units.Count is >= 2 and <= 4 && feint.Units.All(id => Data.Units[Get(sim, id).Type].Id == "recon_vehicle" && fast.Contains(id)), "it didn't take two to four of the raiders' fast vehicles");
        Check(feint.Lead is >= 60 and <= 90 && assault.Partner == feint.Id, $"lead {feint.Lead}, partner {assault.Partner}");
        // Its way isn't the assault's.
        float apart = feint.Waypoints.Min(w => assault.Waypoints.Append(assault.Target).Min(a => Vector2.Distance(a, w)));
        Check(apart >= Data.AiRules.Feints.Different * 0.5f, $"the feint's way is only {apart:0} m from the assault's");

        long? out1 = null, out2 = null;
        bool struck = false;
        Until(sim, 700, () =>
        {
            out1 ??= feint.Phase >= OperationPhase.Approach ? sim.State.Tick : null;
            out2 ??= assault.Phase >= OperationPhase.Approach ? sim.State.Tick : null;
            struck |= feint.Phase >= OperationPhase.Strike;
            return feint.Phase == OperationPhase.Done && out2 != null;
        }, $"the feint never finished: {feint.Phase}, {assault.Phase}: {LogText(sim)}");
        Check(out1 != null && out1 < out2, "the assault went before the feint");
        float gap = (out2!.Value - out1!.Value) * BattleSim.TickSeconds;
        Check(gap >= feint.Lead - 2 && gap <= Data.AiRules.Feints.LeadSeconds[1] + 5, $"the assault went {gap:0} s after the feint, with a lead of {feint.Lead:0}");
        Check(struck, "it never showed itself at the edge");
        // The vehicles that are left are back with the group that lent them.
        var left = fast.Where(id => sim.UnitIndex(id) >= 0).ToList();
        Check(left.All(id => Get(sim, id).Company == 2 || c.State.ScoutIds.Contains(id)), $"left in group(s) {string.Join(",", left.Select(id => Data.Units[Get(sim, id).Type].Id + Get(sim, id).Company))}: {LogText(sim)}");
        Check(LogText(sim).Contains("a feint"), "not in the log");
    }

    public static void AFeintNeedsFastVehiclesToSpare()
    {
        var sim = Mustering();
        var c = sim.Commanders[0];
        var depot = ShownDepot(sim, 750);
        MainGroup(sim, 4, Before(sim, Owners.Enemy, 70), 4, "armed_robot", "armed_robot", "recon_vehicle", "mobile_command_post");
        // The raiders have no fast vehicles to lend: no feint, and the reason is in the log.
        Run(sim, 20);
        var assault = AssaultOn(sim, depot, 4);
        Check(c.Feints.Plan(assault) == null && assault.Partner == 0, "a feint with no raiders to lend");
        Check(LogText(sim).Contains("No feint"), "no reason in the log");
    }

    public static void TheLastHalfHourIsDecisive()
    {
        var sim = Mustering();
        var c = sim.Commanders[0];
        var depot = ShownDepot(sim, 750);
        var at = Before(sim, Owners.Enemy, 70);
        var tanks = Several(sim, "main_battle_tank", 2, at);
        var robots = Several(sim, "armed_robot", 2, at + new Vector2(0, 20));
        var side = Vector2.Normalize(new Vector2(-(depot.Center - HomeOf(sim, Owners.Enemy)).Y, (depot.Center - HomeOf(sim, Owners.Enemy)).X));
        MainGroup(sim, 4, Before(sim, Owners.Enemy, 110), 4, "armed_robot", "armed_robot", "recon_vehicle", "mobile_command_post");
        MainGroup(sim, 5, Open(sim, HomeOf(sim, Owners.Enemy) + side * 180), 4, "armed_robot", "armed_robot", "recon_vehicle", "mobile_command_post");
        MainGroup(sim, 6, Open(sim, HomeOf(sim, Owners.Enemy) - side * 180), 4, "armed_robot", "armed_robot", "recon_vehicle", "mobile_command_post");
        Run(sim, 20);
        Check(tanks.Concat(robots).All(id => Get(sim, id).Company == 1), "the guard isn't whole to begin with");
        Check(!c.View.Pushing && c.Assaults.Plan(out _)?.Target.Building == depot.Id, "before the push it doesn't choose the depot");
        // Minute sixty.
        sim.State.Tick = (long)(Data.AiRules.Pacing.PushMinute * 60 / BattleSim.TickSeconds);
        Run(sim, 5);
        Check(c.View.Pushing, "not pushing at the minute");
        Check(tanks.All(id => Get(sim, id).Company == 1) && robots.All(id => Get(sim, id).Company != 1), $"the guard didn't shrink to the two tanks: {string.Join(",", tanks.Concat(robots).Select(id => Get(sim, id).Company))}");
        Check(c.Assaults.Plan(out string shortfall) == null && shortfall.Contains("headquarters"), $"it would still attack the depot: {shortfall}");
        Show(sim, HqOf(sim, Owners.Player));
        var plan = c.Assaults.Plan(out shortfall);
        Check(plan?.Target.Headquarters == true, $"it didn't take the headquarters: {shortfall}");
        // Attacks come closer together.
        Check(LogText(sim).Contains("final push"), "the guard's shrinking isn't in the log");
    }

    public static void TheResultTellsWhatTheEnemyDid()
    {
        var (sim, op, _) = Winning();
        Until(sim, 60, () => op.Won, $"didn't win: {OpText(sim, op)}");
        var c = sim.Commanders[0];
        var result = sim.Result();
        Check(result.Difficulty == "exact", $"level {result.Difficulty}");
        Check(result.EnemyTimeline.Any(m => m.Text.StartsWith("Destroyed")), $"the win isn't in the account: {string.Join(" | ", result.EnemyTimeline.Select(m => m.Text))}");
        Check(result.EnemyTimeline.Zip(result.EnemyTimeline.Skip(1)).All(p => p.First.Seconds <= p.Second.Seconds), "not in order");
        Check(result.EnemyTimeline.All(m => !m.Text.Contains("depot_") && !m.Text.Contains("Company") && m.Text.Length > 10), "not in plain words");
        Check(result.EnemyRescues == 0, "a rescue that never was");
        // A long battle keeps the beginning and the latest.
        for (int i = 0; i < 40; i++) c.Log.Moment($"Move {i}");
        c.State.Rescues.Add(new Rescue { Tick = 5 });
        c.State.Rescues.Add(new Rescue { Tick = 5 });
        c.State.Rescues.Add(new Rescue { Tick = 9 });
        result = sim.Result();
        var rules = Data.AiRules.Timeline;
        Check(result.EnemyTimeline.Count == rules.Most && result.EnemyTimeline[^1].Text == "Move 39", $"{result.EnemyTimeline.Count} entries, the last '{result.EnemyTimeline[^1].Text}'");
        Check(result.EnemyTimeline.Take(rules.KeepFirst).SequenceEqual(sim.Result().EnemyTimeline.Take(rules.KeepFirst), new TimelineEntryComparer()), "the first moves changed");
        Check(result.EnemyRescues == 2, $"{result.EnemyRescues} rescues, two were given");
        Check(result.ToJson().Contains("enemyTimeline"), "not in the file");
        // A battle with no commander has no account.
        var plain = Bare();
        Check(plain.Result().EnemyTimeline.Count == 0 && plain.Result().Difficulty == "", "an account with no commander");
    }

    sealed class TimelineEntryComparer : IEqualityComparer<TimelineEntry>
    {
        public bool Equals(TimelineEntry? a, TimelineEntry? b) => a?.Seconds == b?.Seconds && a?.Text == b?.Text;
        public int GetHashCode(TimelineEntry e) => HashCode.Combine(e.Seconds, e.Text);
    }
}
