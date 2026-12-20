using System.Numerics;
using LogRts.Sim;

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

    /// <summary>A finished enemy depot near a cell. Put up before it could be asked to pay, and filled.</summary>
    static Building EnemyDepot(BattleSim sim, int nearCell, float stock = 200)
    {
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
        Check(sim.BuildRoad(mine, mine + 6 * sim.Map.Size, Owners.Player) == null && sim.BuildRoad(theirs, theirs + 6 * sim.Map.Size, Owners.Enemy) == null, "couldn't plan");
        Add(sim, "engineering_vehicle", Owners.Player, sim.Map.Center(mine));
        Add(sim, "engineering_vehicle", Owners.Enemy, sim.Map.Center(theirs));
        float ours = hq.Stock[steel], enemys = depot.Stock[steel];
        Run(sim, 2);
        Check(hq.Stock[steel] < ours && depot.Stock[steel] < enemys, "a side didn't pay for its road");
        int left = sim.Roads(Owners.Enemy).Queue.Count;
        Check(left > 0, "too short a road to cancel");
        sim.CancelRoads(Owners.Enemy);
        Check(sim.Roads(Owners.Player).Queue.Count > 0 && sim.Roads(Owners.Enemy).Queue.Count == 0, "canceled the wrong queue");
        float after = depot.Stock[steel];
        Run(sim, 30);
        Check(sim.Roads(Owners.Player).Queue.Count == 0, "the player's road stopped too");
        Near(depot.Stock[steel], after, 0.01f, "the enemy's steel after canceling");
    }

    public static void TheResultCountsTheRoadThePlayerBuilt()
    {
        var sim = Equal();
        int from = Gate(sim, Hq(sim)) + sim.Map.Size;
        Check(sim.BuildRoad(from, from + 4 * sim.Map.Size, Owners.Player) == null, "couldn't plan");
        int cells = sim.Roads(Owners.Player).Queue.Count;
        Add(sim, "engineering_vehicle", Owners.Player, sim.Map.Center(from));
        Run(sim, 30);
        Check(cells > 0 && sim.Result().RoadCellsBuilt == cells, $"{sim.Result().RoadCellsBuilt} of {cells} cells counted");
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
        Add(sim, "engineering_vehicle", Owners.Player, Open(sim, home + new Vector2(0, 100)));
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
        Check(sim.FuelShare(Get(sim, tank)) == 1 && sim.AmmoShare(Get(sim, tank)) == 1 && Get(sim, tank).Fuel == sim.Stats.Units[Get(sim, tank).Type].FuelCapacity, "used supply");
    }

    // ---- Even maps ----

    static string MapHash(int seed)
    {
        var region = Setup("sandbox").Region;
        region.Seed = seed;
        var map = MapGenerator.Generate(region, Data);
        var bytes = new byte[map.Heights.Length * sizeof(float)];
        Buffer.BlockCopy(map.Heights, 0, bytes, 0, bytes.Length);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes.Concat(map.RoadCells).Concat(map.DepositGood).ToArray()))[..16];
    }

    public static void FrontierMapsAreUnchanged()
    {
        string[] expected =
        {
            "53403532E537350C", "FB07EEE3754C30FC", "788F5B69400C6100", "3FBD43FB0CA33EFE", "59EBA46AFFAECF9A",
            "DBFAAE0045E3578A", "DE7F1C8848AAF688", "41FDBB9F6FCCFB84", "BE250FF58776F738", "CC694F92F8694AA7",
        };
        var got = Enumerable.Range(1, 10).Select(MapHash).ToArray();
        Check(got.SequenceEqual(expected), string.Join(", ", got.Select(h => $"\"{h}\"")));
    }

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
            try { map = MapGenerator.Generate(region, Data); }
            catch (InvalidDataException e) { bad.Add($"{seed}: {e.Message}"); return; }
            var fields = new[] { new FlowField(), new FlowField() };
            var homes = new[] { map.Index(map.StartX, map.StartZ), map.Index(map.EnemyX, map.EnemyZ) };
            for (int side = 0; side < 2; side++) fields[side].Build(map, homes[side]);
            void Level(string what, int cell, int otherCell)
            {
                float a = fields[0].Meters(map, cell), b = fields[1].Meters(map, otherCell);
                if (!fields[0].Reaches(cell) || !fields[1].Reaches(otherCell) || MathF.Max(a, b) > MathF.Min(a, b) * 4 / 3)
                    bad.Add($"{seed}: {what} {a:0} m against {b:0} m");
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
                if (lists[0].Count != lists[1].Count) { bad.Add($"{seed}: {id} {lists[0].Count} against {lists[1].Count}"); continue; }
                for (int k = 0; k < lists[0].Count; k++) Level(id, lists[0][k], lists[1][k]);
                foreach (int middle in patches.Except(lists[0]).Except(lists[1])) Level($"middle {id}", middle, middle);
                if (id is "crude_oil" or "iron_ore")
                    foreach (int side in new[] { 0, 1 })
                        if (lists[side].Count == 0 || Far(lists[side][0], side) > 128) bad.Add($"{seed}: no {id} near side {side + 1}");
            }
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

    static BattleSim BaseAgainstBase() => BattleSim.New(Data, Setup("base_vs_base"));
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
            if (sim.Stats.Units[u.Type].IsTruck) Check(u.Mode == UnitMode.Docked && u.Dock == home.Id, "a truck isn't docked at its own headquarters");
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
}
