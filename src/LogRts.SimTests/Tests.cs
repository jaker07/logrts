using System.Numerics;
using LogRts.Sim;

namespace LogRts.SimTests;

public static partial class Tests
{
    static readonly string DataDir = FindDataDir();
    internal static readonly GameData Data = GameData.LoadFrom(DataDir);

    static string FindDataDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "game", "data"))) return Path.Combine(d.FullName, "game", "data");
        throw new DirectoryNotFoundException("game/data");
    }

    internal static BattleSetup Setup(string id) => BattleSetup.Parse(File.ReadAllText(Path.Combine(DataDir, "setups", id + ".json")));
    static BattleSim Sandbox() => BattleSim.New(Data, Setup("sandbox"));
    /// <summary>Both sides have explored the whole map, so that they know every deposit: for tests about something else.</summary>
    static BattleSim Survey(BattleSim sim)
    {
        foreach (int owner in new[] { Owners.Player, Owners.Enemy })
            if (sim.FullSide(owner)) sim.State.Memory(owner).Explored = Enumerable.Repeat((byte)1, sim.Map.Size * sim.Map.Size).ToArray();
        return sim;
    }

    // Adding a test (see Testing in CLAUDE.md):
    // - Any public static method here is a test. They run at the same time, so share nothing that changes.
    // - Rules are tested here, not in the in-game test. Build the smallest battle that shows the rule (Bare()
    //   for an empty map), and put several related checks in it rather than building it again.
    // - Name it as a sentence about the rule, with the feature's word in it, so it can be picked by name.
    // - Simulate only as long as the rule needs; anything over a second of real time needs a reason.
    //   -- --times shows what each took. One of several seconds that can't be split gets [Long], so that it starts first.
    // - When a new test covers an old one, delete the old one.

    public static void EverythingHasItsInterfaceIcon()
    {
        // Drawn by the rules in UI_GUIDE.md, section 6. The game would fall back on another picture without a word.
        string icons = Path.Combine(DataDir, "..", "assets", "ui");
        foreach (string id in Data.Goods.Select(g => "good_" + g.Id).Concat(Data.Units.Select(u => "unit_" + u.Id)).Concat(Data.Buildings.Where(b => b.Buildable).Select(b => "cat_" + b.Category)))
            Check(File.Exists(Path.Combine(icons, id + ".svg")), $"no icon {id}.svg");
        foreach (string svg in Directory.GetFiles(icons, "*.svg"))
            Check(File.Exists(svg + ".import") && File.ReadAllText(svg + ".import").Contains("importer=\"keep\""), $"{Path.GetFileName(svg)} has no .import file that keeps it as it is");
    }

    public static void BuildingsYouCanBuildAreInAMenuCategory()
    {
        string[] shown = { "base", "extraction", "materials", "arms" };
        foreach (var def in Data.Buildings.Where(b => b.Buildable))
            Check(shown.Contains(def.Category), $"{def.Id} has no category the build menu shows ('{def.Category}')");
    }

    public static void MusicMoodStaysCalmWithoutContactAndRisesWithAttacks()
    {
        var mood = new MusicMood();
        var hit = new List<BattleEvent> { new(BattleEventKind.UnitHit, 0, Owners.Player, default) };
        var foe = new List<BattleEvent> { new(BattleEventKind.UnitHit, 0, Owners.Enemy, default), new(BattleEventKind.UnitDestroyed, 0, Owners.Enemy, default) };
        // Quiet start, and the player hitting the enemy is not an attack on the player.
        for (int s = 0; s < 120; s++) { mood.Take(s % 10 == 0 ? foe : new List<BattleEvent>()); mood.Advance(1); }
        Check(mood.Level < 0.01, $"no contact stays calm ({mood.Level:0.000})");
        // A stray hit now and then is a little tense, not urgent.
        for (int s = 0; s < 60; s++) { if (s % 15 == 0) mood.Take(hit); mood.Advance(1); }
        Check(mood.Level is > 0.01 and < 0.2, $"stray hits are only a little tense ({mood.Level:0.000})");
        // A sustained fight is urgent.
        for (int s = 0; s < 40; s++) { for (int k = 0; k < 6; k++) mood.Take(hit); mood.Advance(1); }
        Check(mood.Level > 0.7, $"a sustained fight is urgent ({mood.Level:0.000})");
        // It falls back slowly: still tense soon after, calm again after a few minutes.
        for (int s = 0; s < 20; s++) mood.Advance(1);
        Check(mood.Level > 0.4, $"it does not drop the moment the shooting stops ({mood.Level:0.000})");
        for (int s = 0; s < 240; s++) mood.Advance(1);
        Check(mood.Level < 0.1, $"it settles when the quiet lasts ({mood.Level:0.000})");
    }

    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }
    static void Near(float actual, float expected, float tolerance, string what) =>
        Check(MathF.Abs(actual - expected) <= tolerance, $"{what}: expected {expected}, got {actual}");
    static void Run(BattleSim sim, float seconds) { for (int i = 0; i < seconds / BattleSim.TickSeconds; i++) sim.Tick(); }
    static Building Hq(BattleSim sim) => sim.Hubs.First(h => sim.Def(h).Id == "headquarters");
    static void Fill(BattleSim sim, float amount = 600) => Array.Fill(Hq(sim).Stock, amount);

    /// <summary>Places a building at the legal spot closest to a cell.</summary>
    static Building Place(BattleSim sim, string type, int nearCell, int reach = 40)
    {
        int t = Data.Building(type);
        int spot = sim.Map.Nearest(nearCell, reach, i => sim.CheckPlacement(t, i % sim.Map.Size, i / sim.Map.Size, Owners.Player) == null);
        Check(spot >= 0, $"no legal spot for {type}");
        Check(sim.PlaceBuilding(t, spot % sim.Map.Size, spot / sim.Map.Size, Owners.Player) == null, $"placing {type} failed");
        var building = sim.State.Buildings[^1];
        // An engineering vehicle right beside it, so that construction starts at once.
        int engineer = Add(sim, "engineering_vehicle", Owners.Player, Beside(sim, building));
        Check(sim.AssignBuild(new[] { engineer }, building.Id, Owners.Player) == null, "couldn't assign the engineer");
        return building;
    }

    static Vector2 Beside(BattleSim sim, Building b) =>
        sim.Map.Center(sim.Map.Nearest(sim.Map.Index(b.X - 1, b.Z + b.H / 2), 6, sim.Map.Passable));

    static int HqCell(BattleSim sim) => sim.Map.Index(sim.Map.StartX, sim.Map.StartZ);

    // ---- Map generation ----

    public static void SameSeedGivesSameMap()
    {
        var a = MapGenerator.Generate(Setup("sandbox").Region, Data);
        var b = MapGenerator.Generate(Setup("sandbox").Region, Data);
        Check(a.Heights.SequenceEqual(b.Heights) && a.GroundCells.SequenceEqual(b.GroundCells) && a.RoadCells.SequenceEqual(b.RoadCells), "maps differ");
        var region = Setup("sandbox").Region;
        region.Seed++;
        Check(!a.Heights.SequenceEqual(MapGenerator.Generate(region, Data).Heights), "different seeds gave the same map");
    }

    /// <summary>The generator has to hold up over many seeds, not just the ones in the setup files.</summary>
    [Long]
    public static void ManySeedsGivePlayableMaps()
    {
        var bad = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Parallel.For(1, 61, seed =>
        {
            var setup = Setup("sandbox");
            setup.Region.Seed = seed;
            setup.Region.Urbanization = seed % 5 / 4f;
            setup.Region.Hilliness = seed % 3 / 2f;
            setup.Region.Water = seed % 4 / 3f;
            BattleSim sim;
            try { sim = BattleSim.New(Data, setup); }
            catch (Exception e) { bad.Enqueue($"{seed}: {e.Message}"); return; }
            var map = sim.Map;
            var field = new FlowField();
            field.Build(map, map.Index(map.StartX, map.StartZ + 2));
            if (!field.Reaches(map.Nearest(map.Index(map.EnemyX, map.EnemyZ), 3, map.Passable))) bad.Enqueue($"{seed}: enemy start unreachable");
            foreach (var hub in sim.Hubs)
                if (!sim.RoadConnected(hub, Hq(sim))) bad.Enqueue($"{seed}: {hub.EntryPoint ?? "hq"} has no road to the base");
            for (int g = 0; g < Data.Goods.Count; g++)
                if (setup.Region.Deposits.Any(d => Data.Good(d.Good) == g) && !Enumerable.Range(0, map.DepositGood.Length).Any(i => map.DepositGood[i] == g + 1 && field.Reaches(i)))
                    bad.Enqueue($"{seed}: {Data.Goods[g].Id} unreachable");
            foreach (string mine in new[] { "oil_well", "iron_mine" })
                if (map.Nearest(HqCell(sim), 16, i => sim.CheckPlacement(Data.Building(mine), i % map.Size, i / map.Size, Owners.Player) == null) < 0) bad.Enqueue($"{seed}: no {mine} site near the base");
            float open = map.Cost.Count(c => c != 0) / (float)map.Cost.Length;
            if (open < 0.6f) bad.Enqueue($"{seed}: only {open:P0} drivable");
        });
        Check(bad.Count == 0, $"{bad.Count} problems: " + string.Join("; ", bad.Take(12)));
    }

    /// <summary>Oil and iron in the headquarters' reach, and one more of each a short drive away, unless the map says otherwise.</summary>
    [Long]
    public static void EveryStartHasASecondOilAndIronDeposit()
    {
        var bad = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Parallel.For(0, 80, k =>
        {
            int seed = k / 2 + 1;
            var region = Setup(k % 2 == 0 ? "sandbox" : "base_vs_base").Region;
            region.Seed = seed;
            region.Urbanization = seed % 5 / 4f;
            region.Hilliness = seed % 3 / 2f;
            region.Water = seed % 4 / 3f;
            var map = ReadOnlyMap(region, Data);
            foreach (var (x, z) in k % 2 == 0 ? new[] { (map.StartX, map.StartZ) } : new[] { (map.StartX, map.StartZ), (map.EnemyX, map.EnemyZ) })
            {
                var field = new FlowField();
                field.Build(map, map.Index(x, z));
                foreach (string good in new[] { "crude_oil", "iron_ore" })
                {
                    var found = Patches(map, Data.Good(good)).Select(p => (Cell: p, Meters: Vector2.Distance(map.Center(p), map.Center(map.Index(x, z))))).OrderBy(p => p.Meters).ToList();
                    if (found.Count < 2 || found[0].Meters > 128) { bad.Enqueue($"{region.Layout} {seed}: {good} at {string.Join(", ", found.Select(f => $"{f.Meters:0}"))} m"); continue; }
                    if (found[1].Meters > 400) bad.Enqueue($"{region.Layout} {seed}: the second {good} is {found[1].Meters:0} m away");
                    if (!field.Reaches(found[1].Cell)) bad.Enqueue($"{region.Layout} {seed}: the second {good} can't be reached");
                }
            }
        });
        Check(bad.IsEmpty, $"{bad.Count} problems: " + string.Join("; ", bad.Take(12)));

        var exact = Setup("stress_1000").Region;
        exact.ExactDeposits = true;
        Check(Patches(MapGenerator.Generate(exact, Data), Data.Good("crude_oil")).Count == 1, "a map with exact deposits was given more");
    }

    public static void ADepositSaysWhatIsLeftAsLastSeen()
    {
        var sim = Survey(BattleSim.New(Data, Setup("sandbox")));
        sim.Tick();
        var near = Patches(sim.Map, Data.Good("iron_ore")).OrderBy(p => Vector2.Distance(sim.Map.Center(p), Hq(sim).Center)).ToList();
        var first = sim.DepositAt(near[0])!;
        Check(first.Good == Data.Good("iron_ore") && first.Base == Hq(sim) && first.InSight, "the near deposit isn't known for what it is");
        Near(first.Left, 12000, 1, "what is in it");
        Check(sim.DepositAt(HqCell(sim)) == null, "a deposit under the headquarters");
        sim.Map.DepositAmount[first.Cells[0]] -= 100;
        Run(sim, 2);
        Near(sim.DepositAt(near[0])!.Left, 11900, 1, "after digging in sight");

        var remote = near.Select(p => sim.DepositAt(p)!).Last(d => !d.Cells.Any(sim.CellInSight));
        Check(remote.Base == null && !remote.InSight, "a far deposit is in reach");
        sim.Map.DepositAmount[remote.Cells[0]] -= 100;
        Run(sim, 2);
        Near(sim.DepositAt(remote.Cells[0])!.Left, remote.Left, 0.01f, "digging out of sight shows");
        var again = SaveGame.Read(SaveGame.Write(sim), Data);
        Near(again.DepositAt(remote.Cells[0])!.Left, remote.Left, 0.01f, "after loading");
        Add(sim, "recon_vehicle", Owners.Player, sim.Map.Center(sim.Map.Nearest(remote.Cells[0], 10, sim.Map.Passable)));
        Run(sim, 2);
        Near(sim.DepositAt(remote.Cells[0])!.Left, remote.Left - 100, 0.01f, "once someone looks");
    }

    // ---- Construction and economy ----

    public static void PlacementRules()
    {
        var sim = Sandbox();
        int shop = Data.Building("machine_shop"), n = sim.Map.Size;
        Check(sim.CheckPlacement(shop, sim.Map.StartX, sim.Map.StartZ, Owners.Player) != null, "allowed on top of the headquarters");
        Check(sim.CheckPlacement(shop, sim.Map.EnemyX, sim.Map.EnemyZ, Owners.Player) != null, "allowed far from any base");
        Check(sim.CheckPlacement(shop, n - 1, 5, Owners.Player) != null, "allowed over the map edge");
        Check(sim.CheckPlacement(Data.Building("iron_mine"), sim.Map.StartX + 4, sim.Map.StartZ - 4, Owners.Player) != null, "mine allowed without a deposit");
        Check(sim.CheckPlacement(Data.Building("depot"), sim.Map.StartX + 6, sim.Map.StartZ, Owners.Player) != null, "depot allowed inside the base");
    }

    public static void ConstructionCostsGoodsAndTakesTime()
    {
        var sim = Sandbox();
        float steel = Hq(sim).Stock[Data.Good("steel")];
        var shop = Place(sim, "machine_shop", HqCell(sim));
        Run(sim, 1);
        Near(Hq(sim).Stock[Data.Good("steel")], steel - 40, 0.01f, "steel after paying");
        Check(!shop.Complete, "finished instantly");
        Run(sim, 31);
        Check(shop.Complete, "not finished on time");
    }

    public static void OrdersTakeTheirGoodsAtOnceAndCancellingGivesThemBack()
    {
        var sim = Sandbox();
        var hq = Hq(sim);
        int steel = Data.Good("steel"), shop = Data.Building("machine_shop"), tank = Data.Unit("main_battle_tank");
        Array.Clear(hq.Stock);
        Check(sim.BuildingShortfall(shop)?.Contains("steel (need 40, have 0)") == true, $"no reason given: {sim.BuildingShortfall(shop)}");
        // Goods still at the map edge buy nothing.
        Array.Fill(sim.Hubs.First(h => h.EntryPoint == "west_road").Stock, 300);
        Check(sim.BuildingShortfall(shop) != null, "paid for out of an entry point");
        int n = sim.Map.Size, spot = sim.Map.Nearest(HqCell(sim), 40, i => sim.CheckPlacement(shop, i % n, i / n, Owners.Player)?.StartsWith("Not enough") == true);
        Check(spot >= 0 && sim.PlaceBuilding(shop, spot % n, spot / n, Owners.Player) != null, "built with nothing");

        Fill(sim);
        var site = Place(sim, "machine_shop", HqCell(sim));
        Near(hq.Stock[steel], 560, 0.01f, "steel once the site is marked out");
        Near(sim.DemolitionReturns(site)[steel], 600 - hq.Stock[steel], 0.01f, "steel promised for calling it off");
        Check(sim.Demolish(site.Id, Owners.Player) == null, "couldn't call it off");
        Near(hq.Stock[steel], 600, 0.01f, "steel after calling it off");

        Fill(sim);
        Check(sim.UnitShortfall(hq, Data.Unit("engineering_vehicle")) == null, "can't afford an engineer");
        var plant = Place(sim, "vehicle_plant", HqCell(sim));
        Run(sim, 52);
        Fill(sim);
        Check(sim.QueueUnit(plant.Id, tank, Owners.Player) == null && sim.QueueUnit(plant.Id, tank, Owners.Player) == null, "couldn't queue");
        Near(hq.Stock[steel], 520, 0.01f, "steel with two tanks on order");
        Run(sim, 10);
        Check(plant.QueueProgress > 0 && sim.CancelQueued(plant.Id, 0, Owners.Player) == null, "couldn't cancel a half-built tank");
        Near(hq.Stock[steel], 560, 0.01f, "steel after cancelling one");
        Near(sim.DemolitionReturns(plant)[steel], 80, 0.01f, "steel promised for a finished plant (half of 80) with a tank on order (40)");
        sim.Demolish(plant.Id, Owners.Player);
        Near(hq.Stock[steel], 640, 0.01f, "steel after demolishing a finished plant");
        hq.Stock[steel] = 1;
        Check(sim.QueueUnit(hq.Id, Data.Unit("engineering_vehicle"), Owners.Player) != null && hq.Queue.Count == 0, "queued with nothing");
    }

    /// <summary>An extractor beyond the base, with a road to it.</summary>
    static Building RemoteSite(BattleSim sim, string type, int owner = Owners.Player, Building? home = null)
    {
        home ??= Hq(sim);
        Survey(sim);
        int t = Data.Building(type), n = sim.Map.Size;
        var def = Data.Buildings[t];
        int wanted = Data.Good(Data.Recipe(def.Recipe!).Deposit!) + 1;
        // Mostly on the ore, so that it produces at a fair rate.
        bool Rich(int i) => Enumerable.Range(0, def.Size[0] * def.Size[1])
            .Count(k => sim.Map.DepositGood[i + k % def.Size[0] + k / def.Size[0] * n] == wanted) * 2 > def.Size[0] * def.Size[1];
        int from = sim.Map.CellAt(home.Center);
        int spot = sim.Map.Nearest(from, n, i => sim.CheckPlacement(t, i % n, i / n, owner) == null
            && Vector2.Distance(sim.Map.Center(i), home.Center) > 200 && Vector2.Distance(sim.Map.Center(i), Hq(sim).Center) > 200 && Rich(i));
        Check(spot >= 0 && sim.PlaceBuilding(t, spot % n, spot / n, owner) == null, $"no remote place for a {type}");
        var b = sim.State.Buildings[^1];
        b.Complete = true;
        var road = sim.PlanRoad(home == Hq(sim) ? HqCell(sim) + 2 * n : sim.Map.Index(home.X + 1, home.Z + home.H), sim.Map.Nearest(sim.Map.Index(b.X - 1, b.Z + b.H / 2), 4, c => sim.Map.Occupant[c] == 0 && sim.Map.Passable(c)));
        Check(road != null, "no way to the site");
        foreach (int c in road!) sim.Map.SetRoad(c, RoadKind.Built);
        return b;
    }

    public static void RemoteSitesAreCollectedByTheRightTruck()
    {
        foreach (var (type, good, carrier) in new[] { ("iron_mine", "iron_ore", "cargo_truck"), ("oil_well", "crude_oil", "fuel_tanker") })
        {
            var sim = Sandbox();
            Fill(sim, 300);
            var hq = Hq(sim);
            int g = Data.Good(good);
            hq.Stock[g] = 0;
            var site = RemoteSite(sim, type);
            Check(sim.IsRemote(site), "it belongs to a base");
            Run(sim, 2);
            var route = sim.CollectionRoute(site);
            Check(route != null && route.To == hq.Id && route.Trucks == 1, $"{type}: no route to the nearest base");
            Run(sim, 4);
            var hauler = Enumerable.Range(0, sim.State.UnitCount).Where(i => sim.State.Units[i].Route == route!.Id).Select(i => sim.State.Units[i].Type).ToList();
            Check(hauler.Count == 1 && hauler[0] == Data.Unit(carrier), $"{type}: collected by the wrong vehicle");
            Run(sim, 240);
            Check(route!.Delivered >= 10 && hq.Stock[g] >= 10, $"{type}: delivered {route.Delivered}, {route.Status}, {site.Stock[g]} on site");
        }
    }

    /// <summary>A steel line from the west road to the headquarters, with plenty waiting to be fetched.</summary>
    static (BattleSim Sim, ConvoyRoute Line) SteelLine(params (string Type, int Count)[] design)
    {
        var sim = Sandbox();
        var entry = sim.Hubs.First(h => h.EntryPoint == "west_road");
        entry.Stock[Data.Good("steel")] = 400;
        Check(sim.CreateRoute(entry.Id, Hq(sim).Id, Data.Good("steel"), 0, Owners.Player) == null, "no route");
        var line = sim.State.Routes[0];
        foreach (var (type, count) in design)
            Check(sim.SetDesign(line.Id, Data.Unit(type), count, Owners.Player) == null, $"couldn't design in {count} {type}");
        return (sim, line);
    }

    static List<Unit> Members(BattleSim sim, ConvoyRoute line) =>
        Enumerable.Range(0, sim.State.UnitCount).Select(i => sim.State.Units[i]).Where(u => u.Route == line.Id).ToList();

    public static void ConvoyDesignsNeedACarrierAndStopAtSeven()
    {
        var (sim, line) = SteelLine();
        int truck = Data.Unit("cargo_truck"), tank = Data.Unit("main_battle_tank");
        Check(sim.SetDesign(line.Id, tank, 1, Owners.Player) != null, "a convoy of nothing but escort");
        Check(sim.SetDesign(line.Id, Data.Unit("fuel_tanker"), 1, Owners.Player) != null, "a tanker carrying steel");
        Check(sim.SetDesign(line.Id, truck, 2, Owners.Player) == null && sim.SetDesign(line.Id, tank, 1, Owners.Player) == null, "couldn't design");
        Check(sim.SetDesign(line.Id, truck, 7, Owners.Player) != null, "eight vehicles allowed");
        Check(sim.SetDesign(line.Id, truck, 0, Owners.Player) != null, "left an escort with nothing to carry");
        Check(Members(sim, line).Count == 3, "the line's first convoy wasn't filled");
        int spare = sim.FreeCount(line, tank) + 1, added = 1;
        while (sim.AddConvoy(line.Id, Owners.Player) == null) added++;
        Check(added == Math.Min(spare, 4) && Members(sim, line).Count == added * 3, $"{added} convoys from {spare} tanks and 8 trucks");
        Check(sim.ConvoyShortfall(line)!.Contains(spare <= 4 ? "main battle tank" : "cargo truck"), $"no reason: {sim.ConvoyShortfall(line)}");
        sim.RemoveConvoy(line.Id, Owners.Player);
        Check(Members(sim, line).Count == (added - 1) * 3, "a removed convoy kept its vehicles");
        sim.SetDesign(line.Id, tank, 0, Owners.Player);
        Check(Members(sim, line).All(u => u.Type == truck) && line.Convoys.Count == added - 1, "the escort wasn't stood down");
    }

    public static void ConvoysAreReplacedOrShownShort()
    {
        var (sim, line) = SteelLine(("cargo_truck", 1), ("main_battle_tank", 1));
        int tank = Data.Unit("main_battle_tank");
        void Lose()
        {
            int i = sim.UnitIndex(Members(sim, line).First(u => u.Type == tank).Id);
            sim.State.Units[i].Health = 0;
            Run(sim, 2);
        }
        Lose();
        Check(Members(sim, line).Any(u => u.Type == tank) && !line.Short && sim.FullConvoys(line) == 1, "not replaced");
        for (int i = 0; i < sim.State.UnitCount; i++)
            if (sim.State.Units[i].Type == tank && sim.State.Units[i].Route == 0) sim.State.Units[i].Company = 1;
        int i0 = sim.UnitIndex(Members(sim, line).First(u => u.Type == tank).Id);
        sim.State.Units[i0].Health = 0;
        bool alarm = false;
        for (int t = 0; t < 30; t++) { sim.Tick(); alarm |= sim.Events.Any(e => e.Kind == BattleEventKind.ConvoyShort); }
        Check(alarm && line.Short && sim.FullConvoys(line) == 0, "no alarm for a convoy that can't be made whole");
        Run(sim, 120);
        Check(line.Delivered <= 0 && Members(sim, line).All(u => u.Job != TruckJob.ToDestination), "an incomplete convoy set out");
    }

    public static void ConvoysTravelWholeAndDeliver()
    {
        var (sim, line) = SteelLine(("cargo_truck", 2), ("main_battle_tank", 1));
        for (int t = 0; t < 3000 && Members(sim, line).All(u => u.Job != TruckJob.ToDestination); t++) sim.Tick();
        Check(Members(sim, line).Count(u => u.Job == TruckJob.ToDestination) == 3, "didn't leave together");
        Run(sim, 200);
        Check(line.Delivered >= 40, $"delivered {line.Delivered}");
    }

    public static void AttackedConvoyEscortsFightAndTrucksGetClear()
    {
        var (sim, line) = SteelLine(("cargo_truck", 2), ("main_battle_tank", 2));
        var road = sim.RouteCells(line)!;
        var trucks = Members(sim, line).Where(u => u.Type == Data.Unit("cargo_truck")).Select(u => u.Id).ToList();
        Unit Truck(int id) => sim.State.Units[sim.UnitIndex(id)];
        // Wait for the loaded convoy to be well out on the road, then put an enemy across it ahead.
        int ahead = 0;
        for (int t = 0; t < 4000; t++)
        {
            sim.Tick();
            var lead = Truck(trucks[0]);
            if (lead.Job != TruckJob.ToDestination || lead.Mode != UnitMode.Road || lead.Path == null || lead.PathPos < 4) continue;
            ahead = Math.Min(lead.Path.Length - 1, lead.PathPos + 28); // too far for the escorts to hit it from where they are
            break;
        }
        Check(ahead > 0, "the convoy never got going");
        var at = sim.Map.Center(Truck(trucks[0]).Path![ahead]);
        int enemy = Add(sim, "recon_vehicle", Owners.Enemy, at);
        float before = trucks.Min(id => Vector2.Distance(Truck(id).Pos, at));
        bool fought = false, fled = false;
        for (int t = 0; t < 600 && sim.UnitIndex(enemy) >= 0; t++)
        {
            sim.Tick();
            fought |= Members(sim, line).Any(u => u.Type == Data.Unit("main_battle_tank") && u.Order == UnitOrder.AttackMove);
            fled |= trucks.Any(id => sim.UnitIndex(id) >= 0 && Truck(id).Retreating);
        }
        Check(fought, "the escorts didn't counter attack");
        Check(fled, $"no truck turned back (they were {before:0} m off)");
        Check(sim.UnitIndex(enemy) < 0, "the attacker survived two tanks");
        float delivered = line.Delivered;
        Run(sim, 240);
        Check(line.Delivered > delivered && !line.Convoys[0].Threatened, $"the convoy didn't carry on: {line.Delivered}, {line.Status}");
    }

    public static void CompanySupplyLinesCarryFuelAndAmmunitionOutToTheCompany()
    {
        var sim = Sandbox();
        Fill(sim, 500);
        List<int> Of(string type) => Enumerable.Range(0, sim.State.UnitCount)
            .Where(i => sim.State.Units[i].Type == Data.Unit(type)).Select(i => sim.State.Units[i].Id).ToList();
        var tanks = Of("main_battle_tank").Take(3).ToList();
        var members = tanks.Concat(Of("fuel_tanker").Take(1)).Concat(Of("supply_truck").Take(1)).Concat(Of("recon_vehicle").Take(1)).ToList();
        Check(sim.FormCompany(1, members, Owners.Player) && sim.CompanyMembers(1, Owners.Player).Count == 6, "no company");
        Run(sim, 2);
        var line = sim.CompanyLine(1);
        Check(line != null && line.From == Hq(sim).Id, "no line from the headquarters");
        // Out in the field, well beyond the base, and running low.
        var out_ = Open(sim, Hq(sim).Center + new Vector2(320, 0));
        for (int k = 0; k < members.Count; k++)
        {
            ref var u = ref sim.State.Units[sim.UnitIndex(members[k])];
            u.Pos = u.PrevPos = Open(sim, out_ + new Vector2(k % 3 * 20, k / 3 * 20));
            if (tanks.Contains(members[k])) { u.Fuel *= 0.2f; u.Ammo *= 0.2f; }
        }
        Check(sim.SetDesign(line!.Id, Data.Unit("cargo_truck"), 1, Owners.Player) != null, "a cargo truck on a company's line");
        foreach (string type in new[] { "fuel_tanker", "supply_truck", "recon_vehicle" })
            Check(sim.SetDesign(line.Id, Data.Unit(type), 1, Owners.Player) == null, $"couldn't design in a {type}");
        Check(sim.AddConvoy(line.Id, Owners.Player) == null && sim.ConvoyMembers(line, line.Convoys[0]).Count == 3, "the company's own vehicles didn't form it");
        Check(sim.AddConvoy(line.Id, Owners.Player) != null, "a second convoy out of one tanker");
        var phases = new HashSet<ConvoyPhase>();
        for (int t = 0; t < 3000 && !(phases.Contains(ConvoyPhase.Delivering) && line.Convoys[0].Phase == ConvoyPhase.AtBase); t++)
        {
            sim.Tick();
            phases.Add(line.Convoys[0].Phase);
        }
        Check(phases.Count == 4 && line.Convoys[0].Phase == ConvoyPhase.AtBase, $"got as far as {string.Join(", ", phases)}, now {line.Convoys[0].Phase}");
        float fuel = tanks.Average(id => sim.FuelShare(Get(sim, id))), ammo = tanks.Average(id => sim.AmmoShare(Get(sim, id)));
        Check(fuel > 0.7f && ammo > 0.7f, $"tanks left with fuel {fuel:P0}, ammunition {ammo:P0}");
        sim.Disband(1, Owners.Player);
        Run(sim, 2);
        Check(sim.CompanyLine(1) == null && Enumerable.Range(0, sim.State.UnitCount).All(i => sim.State.Units[i].Convoy == 0), "the line outlived its company");
    }

    public static void RailSupplyFollowsTheHomeEconomy()
    {
        SupplySpec[] Roll(float strength, int seed)
        {
            var setup = Setup("sandbox");
            setup.Economy = new EconomySpec { Strength = strength, Seed = seed };
            return BattleSim.New(Data, setup).State.Setup.StrategicSupply.ToArray();
        }
        float Total(SupplySpec[] s) => s.Where(l => l.Good is "steel" or "fuel" or "parts").Sum(l => l.PerMinute);
        var weak = Roll(0.7f, 5);
        var strong = Roll(1.3f, 5);
        Check(new[] { "steel", "fuel", "parts" }.All(g => weak.Any(l => l.Good == g && l.PerMinute > 0)), "a staple isn't sent");
        Check(Total(strong) > Total(weak) * 1.5f, $"a strong economy sends {Total(strong)}, a weak one {Total(weak)}");
        Check(Enumerable.Range(1, 8).Select(i => string.Join(",", Roll(1, i).Select(l => l.Good + l.PerMinute))).Distinct().Count() > 4, "the roll hardly varies");
    }

    /// <summary>Iron ore in, parts out, with every step fed by the one before it.</summary>
    public static void ProductionChainRuns()
    {
        var sim = Sandbox();
        Fill(sim, 400);
        foreach (string b in new[] { "iron_mine", "steel_mill", "machine_shop", "diesel_generator" }) Place(sim, b, HqCell(sim));
        Run(sim, 60);
        var hq = Hq(sim);
        Array.Clear(hq.Stock);
        hq.Stock[Data.Good("fuel")] = 100;
        foreach (var b in sim.State.Buildings.Where(b => b.EntryPoint == null)) if (b != hq) Array.Clear(b.Stock);
        Run(sim, 300);
        Check(hq.Stock[Data.Good("parts")] > 5, $"made {hq.Stock[Data.Good("parts")]} parts");
        Check(hq.Stock[Data.Good("fuel")] < 100, "generator burned no fuel");
    }

    public static void GoodsAreConserved()
    {
        var sim = Sandbox();
        Fill(sim, 100);
        var mill = Place(sim, "steel_mill", HqCell(sim));
        Run(sim, 45);
        int ore = Data.Good("iron_ore"), steel = Data.Good("steel");
        var hq = Hq(sim);
        Run(sim, 200);
        float oreUsed = 100 - hq.Stock[ore] - mill.Stock[ore];
        float steelMade = hq.Stock[steel] + mill.Stock[steel] - (100 - 50);
        // One batch may be in progress: its ore is gone but its steel isn't made yet.
        float pending = mill.Working ? 10 : 0;
        Near(steelMade, (oreUsed - pending) * 0.6f, 0.05f, "steel made from the ore used");
    }

    public static void MinimumKeepsGoodsFromProduction()
    {
        var sim = Sandbox();
        Fill(sim, 100);
        var mill = Place(sim, "steel_mill", HqCell(sim));
        Run(sim, 45);
        var hq = Hq(sim);
        int ore = Data.Good("iron_ore"), steel = Data.Good("steel");
        Check(BattleSim.Minimum(hq, ore) == 0 && BattleSim.Minimum(mill, ore) == 0, "a minimum isn't zero by default");
        Check(sim.SetMinimum(hq.Id, ore, -5, Owners.Player) == null && BattleSim.Minimum(hq, ore) == 0, "a negative minimum isn't held at zero");
        Check(sim.SetMinimum(hq.Id, ore, 100, Owners.Enemy) != null, "the other side set a minimum");
        void Reset(float stock) { Array.Clear(mill.Stock); mill.Working = false; mill.RecipeProgress = 0; hq.Stock[ore] = stock; hq.Stock[steel] = 0; }

        // At the minimum nothing is taken, so the mill makes nothing.
        Reset(100);
        sim.SetMinimum(hq.Id, ore, 100, Owners.Player);
        Run(sim, 120);
        Check(hq.Stock[ore] == 100 && hq.Stock[steel] == 0 && mill.Stock[steel] == 0, $"made steel at the minimum: ore {hq.Stock[ore]}");

        // A little above it isn't enough for a batch (10), so it still waits, and the ore stays above the minimum.
        Reset(105);
        Run(sim, 120);
        Check(hq.Stock[ore] >= 100 && hq.Stock[steel] + mill.Stock[steel] == 0, $"ran below the minimum: ore {hq.Stock[ore]}");

        // Back above it by enough, production resumes, and stops again at the minimum.
        hq.Stock[ore] = 130;
        Run(sim, 200);
        Check(hq.Stock[steel] + mill.Stock[steel] > 0, "production didn't resume above the minimum");
        Check(hq.Stock[ore] >= 100 - 1e-3f, $"took ore below the minimum: {hq.Stock[ore]}");

        // The building's own minimum holds back what it already has in its buffer.
        Reset(0);
        mill.Stock[ore] = 50;
        sim.SetMinimum(mill.Id, ore, 45, Owners.Player);
        Run(sim, 120);
        Check(mill.Stock[ore] >= 45 - 1e-3f, $"the mill used ore below its own minimum: {mill.Stock[ore]}");

        // Building still takes what is kept: the minimum is for that.
        Fill(sim, 300);
        for (int g = 0; g < Data.Goods.Count; g++) sim.SetMinimum(hq.Id, g, 300, Owners.Player);
        Check(sim.BuildingShortfall(Data.Building("steel_mill")) == null, "construction was blocked by a minimum");
    }

    public static void PowerShortageSlowsProduction()
    {
        float Made(int generators)
        {
            var sim = Sandbox();
            Fill(sim, 500);
            for (int i = 0; i < 3; i++) Place(sim, "steel_mill", HqCell(sim));
            for (int i = 0; i < generators; i++) Place(sim, "diesel_generator", HqCell(sim));
            Run(sim, 120); // built, and input buffers filled
            float before = Hq(sim).Stock[Data.Good("iron_ore")];
            Run(sim, 60);
            return before - Hq(sim).Stock[Data.Good("iron_ore")];
        }
        float low = Made(0), full = Made(1);
        Check(low < full * 0.75f, $"ore used: {low} without enough power, {full} with");
    }

    public static void GeneratorsGetTheirFuelBeforeVehicles()
    {
        var sim = Bare(); // no tankers about
        Fill(sim, 400);
        var generator = Place(sim, "diesel_generator", HqCell(sim));
        Run(sim, 40);
        Check(generator.Complete, "the generator wasn't built");
        var hq = Hq(sim);
        int fuel = Data.Good("fuel");
        float kept = sim.StatsOf(generator).FuelPerSecond * Data.Rules.Fuel.GeneratorReserveSeconds;
        int tank = Add(sim, "main_battle_tank", Owners.Player, FromHq(sim, 60, 0));
        sim.State.Units[sim.UnitIndex(tank)].Fuel = 0;
        hq.Stock[fuel] = kept;
        Run(sim, 5);
        Check(Get(sim, tank).Fuel < 0.01f, $"the tank took {Get(sim, tank).Fuel:0.0} of the generator's fuel");
        // What is over the reserve is anyone's.
        hq.Stock[fuel] = kept + 10;
        Run(sim, 10);
        Near(Get(sim, tank).Fuel, 10, 0.5f, "fuel the tank took from what was spare");
    }

    public static void FullByproductDoesNotStopFuel()
    {
        var sim = Sandbox();
        Place(sim, "refinery", HqCell(sim));
        var hq = Hq(sim);
        hq.Stock[Data.Good("steel")] = 200;
        Run(sim, 45);
        hq.Stock[Data.Good("crude_oil")] = 500;
        hq.Stock[Data.Good("chemicals")] = hq.Capacity;
        hq.Stock[Data.Good("fuel")] = 0;
        Run(sim, 200);
        Check(hq.Stock[Data.Good("fuel")] > 30, $"only {hq.Stock[Data.Good("fuel")]} fuel");
    }

    public static void MinesRunOut()
    {
        var sim = Sandbox();
        Fill(sim, 200);
        var mine = Place(sim, "iron_mine", HqCell(sim));
        Run(sim, 60);
        for (int i = 0; i < sim.Map.DepositAmount.Length; i++) sim.Map.DepositAmount[i] = MathF.Min(sim.Map.DepositAmount[i], 1);
        Run(sim, 300);
        Check(mine.Status == BuildingStatus.DepositEmpty, $"status is {mine.Status}");
    }

    public static void TechModifiersApply()
    {
        var setup = Setup("sandbox");
        setup.Tech.Add("improved_trucks");
        var sim = BattleSim.New(Data, setup);
        Near(sim.StatsFor(Owners.Player).Units[Data.Unit("cargo_truck")].Cargo, 25, 0.001f, "truck cargo");
    }

    public static void VehiclePlantBuildsUnits()
    {
        var sim = Sandbox();
        Fill(sim);
        var plant = Place(sim, "vehicle_plant", HqCell(sim));
        Run(sim, 51);
        int before = sim.State.UnitCount;
        Check(sim.QueueUnit(plant.Id, Data.Unit("main_battle_tank"), Owners.Player) == null, "couldn't queue");
        Check(sim.QueueUnit(plant.Id, Data.Unit("cargo_truck"), Owners.Player) == null, "couldn't queue");
        Run(sim, 60);
        Check(sim.State.UnitCount == before + 2, "units not built");
        Check(sim.State.Units[before].Mode == UnitMode.Idle && sim.Map.PassableAt(sim.State.Units[before].Pos), "tank isn't on open ground");
    }

    // ---- Roads and convoys ----

    public static void RoadsCostSteelAndOpenTheWay()
    {
        var sim = Sandbox();
        Fill(sim, 400);
        int from = HqCell(sim) + 2 * sim.Map.Size, to = sim.Map.Nearest(from + 20, 10, i => sim.Map.GroundAt(i) == Ground.Grass && sim.Map.RoadCells[i] == 0);
        Check(sim.BuildRoad(from, to, Owners.Player) == null, "couldn't plan");
        int cells = sim.PlannedRoad(Owners.Player).Count;
        float price = sim.RoadCost(sim.PlannedRoad(Owners.Player).ToArray())[Data.Good("steel")];
        Check(price >= cells * 0.5f && price <= cells * 0.5f * 1.42f, $"price {price} for {cells} cells");
        Add(sim, "engineering_vehicle", Owners.Player, sim.Map.Center(from));
        Run(sim, cells * 2 + 20); // including the drive out to the work
        Check(sim.Map.RoadCells[to] != 0 && sim.PlannedRoad(Owners.Player).Count == 0, "road not finished");
        Near(400 - Hq(sim).Stock[Data.Good("steel")], price, 1, "steel spent");
    }

    public static void ConvoysDeliverFromEntryPoints()
    {
        var sim = Sandbox();
        int steel = Data.Good("steel");
        var entry = sim.Hubs.First(h => h.EntryPoint == "west_road");
        entry.Stock[steel] = 200;
        float before = Hq(sim).Stock[steel];
        Check(sim.CreateRoute(entry.Id, Hq(sim).Id, steel, 4, Owners.Player) == null, "no route");
        Run(sim, 400);
        var route = sim.State.Routes[0];
        Check(route.Delivered >= 80, $"delivered {route.Delivered}, status {route.Status}");
        Near(Hq(sim).Stock[steel] - before, route.Delivered, 0.1f, "steel arriving at the base");
    }

    public static void ConvoysCarryOnlyWhatArrivesAndGiveUpWhenNothingDoes()
    {
        var sim = Sandbox();
        int copper = Data.Good("copper");
        var entry = sim.Hubs.First(h => h.EntryPoint == "west_road");
        var hq = Hq(sim);
        // A route from an entry point is only for what home sends there.
        Check(!sim.Arrivals(entry).Any(a => a.Good == copper) && entry.Stock[copper] < 1, "the test needs a good that doesn't arrive there");
        Check(sim.CreateRoute(entry.Id, hq.Id, copper, 1, Owners.Player) is { } refused && refused.Contains("arrives"), "a route for a good that never arrives was made");
        // One whose goods run out: the truck waits its time, then goes back to a base and isn't replaced.
        entry.Stock[copper] = 1;
        Check(sim.CreateRoute(entry.Id, hq.Id, copper, 1, Owners.Player) == null, "a route for goods that are there was refused");
        entry.Stock[copper] = 0;
        var route = sim.State.Routes[^1];
        Run(sim, 2);
        int truck = Enumerable.Range(0, sim.State.UnitCount).First(i => sim.State.Units[i].Route == route.Id);
        float gaveUp = 0;
        for (int t = 0; t < 6000; t++)
        {
            sim.Tick();
            ref var u = ref sim.State.Units[truck];
            if (gaveUp == 0 && u.Route == 0) gaveUp = sim.State.Tick * BattleSim.TickSeconds;
            if (u.Mode == UnitMode.Docked && u.Dock == hq.Id && u.Route == 0) break;
        }
        var back = sim.State.Units[truck];
        Check(gaveUp >= Data.Rules.ConvoyGiveUpSeconds, $"gave up at {gaveUp:0} s");
        Check(back.Mode == UnitMode.Docked && back.Dock == hq.Id && back.Job == TruckJob.None, $"the truck is {back.Mode} {back.Job} at {back.Dock}, not free at the base");
        Check(route.Status == RouteStatus.OriginEmpty, $"route shows {route.Status}");
        Run(sim, 5);
        Check(sim.CountTrucks(Owners.Player, u => u.Route == route.Id) == 0, "another truck was sent to wait");
        // When there is something again, trucks go again.
        entry.Stock[copper] = 40;
        Run(sim, 2);
        Check(sim.CountTrucks(Owners.Player, u => u.Route == route.Id) == 1, "no truck went back once there was copper");
    }

    public static void ConvoyTrucksTravelTogether()
    {
        var sim = Sandbox();
        var entry = sim.Hubs.First(h => h.EntryPoint == "west_road");
        entry.Stock[Data.Good("steel")] = 400;
        sim.CreateRoute(entry.Id, Hq(sim).Id, Data.Good("steel"), 4, Owners.Player);
        for (int t = 0; t < 6000; t++)
        {
            sim.Tick();
            int loaded = sim.CountTrucks(Owners.Player, u => u.Job == TruckJob.ToDestination);
            if (loaded > 0) { Check(loaded == 4, $"left with {loaded} trucks"); return; }
        }
        Check(false, "never left");
    }

    public static void ForwardDepotIsSuppliedByConvoy()
    {
        var sim = Sandbox();
        Fill(sim);
        var depot = Place(sim, "depot", HqCell(sim) + 30, 60);
        sim.CreateRoute(Hq(sim).Id, depot.Id, Data.Good("ammunition"), 3, Owners.Player);
        Run(sim, 30);
        if (!sim.RoadConnected(Hq(sim), depot))
        {
            Check(sim.State.Routes[0].Status == RouteStatus.NoRoad, $"status is {sim.State.Routes[0].Status}, expected NoRoad");
            int access = sim.Map.Index(depot.X + 1, depot.Z + depot.H);
            Check(sim.BuildRoad(HqCell(sim) + 2 * sim.Map.Size, access, Owners.Player) == null, "can't reach the depot by road");
        }
        Run(sim, 300);
        Check(depot.Stock[Data.Good("ammunition")] >= 60, $"depot has {depot.Stock[Data.Good("ammunition")]} ammunition, route is {sim.State.Routes[0].Status}");
    }

    public static void SupplyLineMaximumHoldsLoadsOutsideAndResumes()
    {
        var sim = Sandbox();
        Fill(sim);
        var depot = Place(sim, "depot", HqCell(sim) + 30, 60);
        sim.BuildRoad(HqCell(sim) + 2 * sim.Map.Size, sim.Map.Index(depot.X + 1, depot.Z + depot.H), Owners.Player);
        int steel = Data.Good("steel");
        Check(sim.CreateRoute(Hq(sim).Id, depot.Id, steel, 4, Owners.Player) == null, "no route");
        var route = sim.State.Routes[0];
        Check(route.Max == 0, "a maximum isn't zero by default");
        sim.SetRouteMax(route.Id, 30, Owners.Player);
        depot.Stock[steel] = 0;
        Run(sim, 400);
        Check(depot.Stock[steel] >= 29 && depot.Stock[steel] <= 30 + 1e-3f, $"the depot holds {depot.Stock[steel]} steel with a maximum of 30");
        Check(route.Status == RouteStatus.AtMaximum, $"status is {route.Status}");
        // Loads are carried and wait beside the road, not on it or inside the depot (one that was part-unloaded when the limit came may stay docked).
        var held = Enumerable.Range(0, sim.State.UnitCount).Select(i => sim.State.Units[i]).Where(u => u.Route == route.Id && u.Cargo > 0).ToList();
        Check(held.Count >= 1 && held.Count(u => u.Mode == UnitMode.Idle && u.Job == TruckJob.ToDestination && sim.Map.RoadCells[sim.Map.CellAt(u.Pos)] == 0) >= held.Count - 1, $"{held.Count} loaded trucks, not all waiting beside the road: " + string.Join(", ", held.Select(u => $"{u.Mode}/{u.Job}/{u.Cargo:0}")));
        Check(held.Where(u => u.Mode != UnitMode.Docked).All(u => u.Speed < 0.1f), "loaded trucks keep driving");

        // Once the depot falls below the maximum the waiting loads go in at once.
        depot.Stock[steel] = 0;
        Run(sim, 20);
        Check(depot.Stock[steel] > 5 && depot.Stock[steel] <= 30 + 1e-3f, $"after it fell, the depot has {depot.Stock[steel]} steel");
        sim.SetRouteMax(route.Id, 0, Owners.Player);
        Run(sim, 200);
        Check(depot.Stock[steel] > 40, "no limit didn't let deliveries go past the old maximum");
    }

    public static void LoadsWaitingOutsideABaseLeaveItsRoadFree()
    {
        // Copper comes in to a base that has all it may hold; new trucks for a second line still get out.
        var (sim, home, far, line) = CopperLine(4);
        int copper = Data.Good("copper"), chemicals = Data.Good("chemicals"), truck = Data.Unit("cargo_truck");
        sim.DeleteRoute(line.Id, Owners.Player);
        Check(sim.CreateRoute(far.Id, home.Id, copper, 7, Owners.Player) == null, "no line in");
        var into = sim.State.Routes[^1];
        sim.SetRouteMax(into.Id, 10, Owners.Player);
        far.Stock[copper] = 400;
        far.Stock[chemicals] = 100;
        home.Stock[copper] = 10;
        Until(sim, () => Members(sim, into).Count(u => u.Job == TruckJob.ToDestination && u.Mode == UnitMode.Idle) == 7, 400, "the loads don't wait outside");
        Check(sim.CreateRoute(far.Id, home.Id, chemicals, 7, Owners.Player) == null, "no second line");
        var second = sim.State.Routes[^1];
        foreach (string id in new[] { "steel", "parts" }) home.Stock[Data.Good(id)] = 200;
        for (int k = 0; k < 6; k++) Check(sim.QueueUnit(home.Id, truck, Owners.Player) is null, "can't build trucks");
        Until(sim, () => second.Delivered > 30, 600, "the second line is blocked by the loads that wait");
        Check(Members(sim, second).Count == 7 && home.Stock[copper] < 10.01f, $"the line has {Members(sim, second).Count} of 7 trucks");
    }

    public static void ANewTruckComesOutOfTheBuildingAndDrivesToTheLineThatNeedsIt()
    {
        var (sim, home, far, line) = CopperLine(4);
        home.Stock[Data.Good("copper")] = far.Stock[Data.Good("chemicals")] = 300;
        // More places than there are trucks.
        Check(sim.CreateRoute(far.Id, home.Id, Data.Good("chemicals"), 7, Owners.Player) == null, "no second line");
        Run(sim, 60);
        Check(sim.Lacking(sim.State.Routes[^1]) is [var lack] && lack.Type == Data.Unit("cargo_truck"), "the line should say that it lacks trucks");
        foreach (string id in new[] { "steel", "parts" }) home.Stock[Data.Good(id)] = 200;
        int last = sim.State.NextId;
        Check(sim.QueueUnit(home.Id, Data.Unit("cargo_truck"), Owners.Player) is null, "can't build one");
        Unit New() => sim.State.Units.Take(sim.State.UnitCount).FirstOrDefault(u => u.Id >= last && sim.IsTruck(u.Type));
        for (int t = 0; t < 1200 && New().Id == 0; t++) sim.Tick();
        Check(New() is { Id: > 0, Mode: not UnitMode.Docked, Route: > 0 }, $"it should stand outside with a line: {New().Mode} {New().Route}");
        Until(sim, () => New() is { Mode: UnitMode.Docked } u && u.Dock == sim.State.Routes.Find(r => r.Id == u.Route)!.From, 300, "it didn't drive to the start of its line");
    }

    /// <summary>A headquarters and a forward operating base joined by road, with empty stores, and a line between them that
    /// takes copper out: chosen, like the other goods here, because nothing makes or uses it.</summary>
    static (BattleSim Sim, Building Home, Building Far, ConvoyRoute Line) CopperLine(int trucks)
    {
        var sim = Sandbox();
        Fill(sim);
        var far = Place(sim, "depot", HqCell(sim) + 30, 60);
        sim.BuildRoad(HqCell(sim) + 2 * sim.Map.Size, sim.Map.Index(far.X + 1, far.Z + far.H), Owners.Player);
        for (int t = 0; t < 3000 && !sim.RoadConnected(Hq(sim), far); t++) sim.Tick();
        foreach (var b in new[] { Hq(sim), far })
            foreach (string id in new[] { "copper", "chemicals", "rare_earths" }) b.Stock[Data.Good(id)] = 0;
        Check(sim.CreateRoute(Hq(sim).Id, far.Id, Data.Good("copper"), trucks, Owners.Player) == null, "no line");
        return (sim, Hq(sim), far, sim.State.Routes[^1]);
    }

    /// <summary>All there is of a good: in stores and aboard.</summary>
    static float Total(BattleSim sim, int good) => sim.State.Buildings.Sum(b => b.Stock[good])
        + Enumerable.Range(0, sim.State.UnitCount).Where(i => sim.State.Units[i].CargoGood == good).Sum(i => sim.State.Units[i].Cargo);

    public static void OneLineCarriesTwoGoodsOutAndOneBackWithoutLosingAny()
    {
        var (sim, home, far, line) = CopperLine(1);
        int copper = Data.Good("copper"), chemicals = Data.Good("chemicals"), rare = Data.Good("rare_earths"), truck = Data.Unit("cargo_truck");
        Check(sim.SetDesign(line.Id, truck, 2, Owners.Player) == null && sim.SetLoad(line.Id, 1, chemicals, -1, Owners.Player) == null, "no second good");
        Check(sim.AddGood(line.Id, rare, true, 1, Owners.Player) == null && line.Places.Count == 2 && line.Places.All(p => p.Back == rare), "no load back on the trucks there are");
        Check(sim.SetLoad(line.Id, 0, copper, chemicals, Owners.Player) != null, "a good goes both ways");
        Check(sim.SetLoad(line.Id, 0, Data.Good("crude_oil"), -1, Owners.Player) != null, "a cargo truck takes crude oil");
        home.Stock[copper] = 70; home.Stock[chemicals] = 45; far.Stock[rare] = 90;
        for (int t = 0; t < 9000; t++)
        {
            sim.Tick();
            if (t % 50 == 0)
                foreach (var (good, all) in new[] { (copper, 70f), (chemicals, 45f), (rare, 90f) }) Near(Total(sim, good), all, 0.05f, Data.Goods[good].Id + " in all");
        }
        Near(far.Stock[copper], 70, 1, "copper brought out");
        Near(far.Stock[chemicals], 45, 1, "chemicals brought out");
        Near(home.Stock[rare], 90, 1, "rare earths brought back");
    }

    public static void OneVehicleCanBeTakenOutOfAConvoyLine()
    {
        var (sim, _, _, line) = CopperLine(2);
        int copper = Data.Good("copper"), chemicals = Data.Good("chemicals"), tank = Data.Unit("main_battle_tank");
        Check(sim.SetLoad(line.Id, 1, chemicals, -1, Owners.Player) == null && sim.SetDesign(line.Id, tank, 1, Owners.Player) == null, "no convoy to take from");
        Check(sim.CantLoad(line, 0, -1, -1) != null && sim.CantLoad(line, 0, copper, chemicals) != null && sim.CantLoad(line, 0, chemicals, -1) == null, "what a vehicle can't be told to carry");
        // The very vehicle named goes, not the last of its type.
        Check(sim.RemovePlace(line.Id, 0, Owners.Player) == null && line.Places.Count == 2 && line.Places[0].Out == chemicals, "the first truck stayed");
        Check(sim.RemovePlace(line.Id, 0, Owners.Player) != null && line.Places.Count == 2, "an escort was left with nothing to guard");
        Check(sim.RemovePlace(line.Id, 5, Owners.Player) != null, "a place that isn't there was taken out");
    }

    public static void ANewCarrierNeverTakesOutWhatTheLineBringsBack()
    {
        var (sim, home, far, _) = CopperLine(1);
        int ammunition = Data.Good("ammunition"), drones = Data.Good("strike_drones"), supply = Data.Unit("supply_truck"), truck = Data.Unit("cargo_truck");
        Check(sim.CreateRoute(home.Id, far.Id, ammunition, 1, Owners.Player) == null, "no ammunition line");
        var line = sim.State.Routes[^1];
        int first = line.Places[0].Type, other = first == truck ? supply : truck;
        int instead = first == truck ? Data.Good("steel") : drones;
        Check(sim.SetLoad(line.Id, 0, instead, ammunition, Owners.Player) == null, "it can't bring ammunition back");
        Check(sim.SetDesign(line.Id, other, 1, Owners.Player) == null && line.Places.Count == 2, "no second carrier");
        Check(line.Places.All(p => p.Out != ammunition) && line.Places[1].Back == ammunition, "ammunition goes both ways on one line");
    }

    public static void LinesNeverLockUpWaitingAtBothEnds()
    {
        // Nothing to take out: the trucks go empty for what waits at the other end, and stop driving once that is gone.
        var (sim, home, far, line) = CopperLine(2);
        int copper = Data.Good("copper"), rare = Data.Good("rare_earths");
        Check(sim.AddGood(line.Id, rare, true, 1, Owners.Player) == null, "no load back");
        Run(sim, 60);
        Check(Members(sim, line).All(u => u.Job != TruckJob.ToDestination), "drove off with nothing to do at either end");
        far.Stock[rare] = 60;
        Run(sim, 300);
        Near(home.Stock[rare], 60, 1, "fetched by trucks that went out empty");
        // A load out for a full store doesn't hold up the load back.
        far.Stock[copper] = far.Capacity;
        home.Stock[copper] = 100;
        far.Stock[rare] = 60;
        Run(sim, 400);
        Near(home.Stock[rare], 120, 1, "fetched although the other end is full of copper");
        // And both ways full at once, then room again.
        far.Stock[rare] = 60; home.Stock[rare] = home.Capacity;
        Run(sim, 300);
        far.Stock[copper] = 0; home.Stock[rare] = 0;
        Run(sim, 500);
        Check(far.Stock[copper] >= 60 && home.Stock[rare] >= 59, $"never got going again: {far.Stock[copper]:0} copper, {home.Stock[rare]:0} rare earths, {line.Status}");
    }

    public static void TrucksBringBackWhatThereIsNoRoomForOnATwoWayLine()
    {
        var (sim, home, far, line) = CopperLine(2);
        int copper = Data.Good("copper"), rare = Data.Good("rare_earths");
        sim.AddGood(line.Id, rare, true, 1, Owners.Player);
        sim.SetRouteMax(line.Id, 10, Owners.Player);
        sim.SetRouteMax(line.Id, 50, Owners.Player, rare);
        home.Stock[copper] = 100; far.Stock[rare] = 200;
        Run(sim, 600);
        Near(far.Stock[copper], 10, 0.01f, "copper at its maximum");
        Near(home.Stock[rare], 50, 0.01f, "rare earths at theirs");
        Near(Total(sim, copper), 100, 0.05f, "copper in all");
        Near(Total(sim, rare), 200, 0.05f, "rare earths in all");
    }

    public static void EscortedConvoysLeaveWithAnEmptyTruckButNotAllEmpty()
    {
        var (sim, home, far, line) = CopperLine(3);
        int copper = Data.Good("copper");
        Check(sim.SetDesign(line.Id, Data.Unit("main_battle_tank"), 1, Owners.Player) == null, "no escort");
        Run(sim, 120);
        Check(Members(sim, line).Count == 4 && Members(sim, line).All(u => u.Job != TruckJob.ToDestination), "left with nothing aboard");
        home.Stock[copper] = 25; // one truck's load and a bit
        Run(sim, 240);
        Near(far.Stock[copper], 25, 0.5f, "copper brought by a part-empty convoy");
    }

    public static void ALineThatWaitsUntilFullSaysWhatItWaitsFor()
    {
        var (sim, home, far, line) = CopperLine(2);
        int copper = Data.Good("copper");
        sim.SetWaitUntilFull(line.Id, copper, true, Owners.Player);
        home.Stock[copper] = 12;
        Run(sim, 200);
        float full = 2 * sim.StatsFor(Owners.Player).Units[Data.Unit("cargo_truck")].Cargo;
        Check(sim.WaitingFor(line) is { } w && w.Good == copper && MathF.Abs(w.Have - 12) < 0.1f && w.Want == full, $"waits for {sim.WaitingFor(line)}, not 12 of {full}");
        Check(far.Stock[copper] == 0, "left part-full");
        home.Stock[copper] = 100;
        Run(sim, 200);
        Check(far.Stock[copper] >= full - 0.5f, "didn't leave once full");
        sim.SetWaitUntilFull(line.Id, copper, false, Owners.Player);
        Check(sim.WaitingFor(line) == null, "still says it waits");
    }

    public static void GoodsAboardSurviveChangedDeletedAndCutOffLines()
    {
        foreach (string how in new[] { "deleted", "base demolished", "convoy removed", "fewer trucks", "other good" })
        {
            var (sim, home, far, line) = CopperLine(3);
            int copper = Data.Good("copper"), rare = Data.Good("rare_earths");
            sim.AddGood(line.Id, rare, true, 1, Owners.Player);
            home.Stock[copper] = 60;
            for (int t = 0; t < 3000 && Members(sim, line).Count(u => u.Job == TruckJob.ToDestination && u.Mode == UnitMode.Road) < 3; t++) sim.Tick();
            Check(Members(sim, line).Sum(u => u.Cargo) > 50, "the trucks never set out");
            switch (how)
            {
                case "deleted": sim.DeleteRoute(line.Id, Owners.Player); break;
                case "base demolished": Check(sim.Demolish(far.Id, Owners.Player) == null, "couldn't demolish"); break;
                case "convoy removed": sim.RemoveConvoy(line.Id, Owners.Player); break;
                case "fewer trucks": Check(sim.SetDesign(line.Id, Data.Unit("cargo_truck"), 1, Owners.Player) == null, "couldn't"); break;
                case "other good": for (int i = 0; i < 3; i++) sim.SetLoad(line.Id, i, Data.Good("chemicals"), -1, Owners.Player); break;
            }
            Run(sim, 400);
            Near(home.Stock[copper] + (sim.FindBuilding(far.Id)?.Stock[copper] ?? 0), 60, 0.05f, $"copper back in store after: {how}");
            Check(sim.CountTrucks(Owners.Player, u => u.Cargo > 0) == 0, $"a truck kept its load after: {how}");
        }
    }

    public static void SavingInMidRunKeepsLoadsAndPlaces()
    {
        var (sim, home, far, line) = CopperLine(2);
        int copper = Data.Good("copper"), rare = Data.Good("rare_earths");
        sim.AddGood(line.Id, rare, true, 1, Owners.Player);
        sim.SetRouteMax(line.Id, 70, Owners.Player, rare);
        sim.SetWaitUntilFull(line.Id, copper, true, Owners.Player);
        home.Stock[copper] = 200; far.Stock[rare] = 200;
        for (int t = 0; t < 3000 && Members(sim, line).All(u => u.Job != TruckJob.ToOrigin || u.Cargo <= 0); t++) sim.Tick();
        var loaded = SaveGame.Read(SaveGame.Write(sim), Data);
        var same = loaded.State.Routes.Find(r => r.Id == line.Id)!;
        Check(same.Places.Count == 2 && same.Places.All(p => p.Back == rare) && same.MaxOf(rare) == 70 && same.WaitsUntilFull(copper), "the line's orders weren't kept");
        Run(sim, 120); Run(loaded, 120);
        Check(SaveGame.Write(loaded).SequenceEqual(SaveGame.Write(sim)), "the loaded battle diverged");
    }

    public static void ThePlayerChoosesWhereAMinesGoodsGo()
    {
        var sim = Sandbox();
        Fill(sim, 300);
        var site = RemoteSite(sim, "iron_mine");
        int ore = Data.Good("iron_ore");
        Run(sim, 2);
        Check(sim.CollectionRoute(site) != null, "no line of its own");
        Check(sim.CreateRoute(site.Id, Hq(sim).Id, Data.Good("copper"), 1, Owners.Player) != null, "copper from an iron mine");
        Check(sim.CreateRoute(site.Id, Hq(sim).Id, ore, 2, Owners.Player) == null, "a mine can't start a line");
        var line = sim.State.Routes.Single(r => r.From == site.Id);
        Check(line.Chosen && sim.AddGood(line.Id, Data.Good("steel"), true, 1, Owners.Player) != null, "steel brought to a mine");
        Run(sim, 200);
        Check(line.Delivered >= 10 && sim.State.Routes.Count(r => r.From == site.Id) == 1, $"delivered {line.Delivered}, {line.Status}");
    }

    /// <summary>A forward operating base out by a remote mine, nearer to it than the headquarters, with a road on to it.</summary>
    static (BattleSim Sim, Building Site, Building Near) MineWithANearerBase()
    {
        var sim = Sandbox();
        Fill(sim, 600);
        var site = RemoteSite(sim, "iron_mine");
        Run(sim, 2);
        var near = Place(sim, "depot", sim.Map.Index(site.X + 16, site.Z), 60);
        var road = sim.PlanRoad(HqCell(sim) + 2 * sim.Map.Size, sim.Map.Index(near.X + 1, near.Z + near.H));
        Check(road != null, "no way to the new base");
        foreach (int c in road!) sim.Map.SetRoad(c, RoadKind.Built);
        Check(sim.IsRemote(site), "the new base covers the mine");
        Check(Vector2.Distance(near.Center, site.Center) < Vector2.Distance(Hq(sim).Center, site.Center), "the new base isn't nearer");
        near.Complete = true;
        return (sim, site, near);
    }

    public static void AMinesLineKeepsTheDestinationThePlayerPicked()
    {
        var (sim, site, near) = MineWithANearerBase();
        Run(sim, 2);
        var line = sim.CollectionRoute(site)!;
        Check(line.To == near.Id && !line.Chosen, "a line of its own doesn't go to the nearest base");
        Check(sim.SetRouteTarget(line.Id, Hq(sim).Id, Owners.Enemy) != null, "the other side moved a line");
        Check(sim.SetRouteTarget(line.Id, site.Id, Owners.Player) != null, "a line sent to a mine");
        Check(sim.SetRouteTarget(line.Id, sim.Hubs.First(h => h.EntryPoint != null).Id, Owners.Player) != null, "a line sent out of the region");
        Check(sim.SetRouteTarget(line.Id, Hq(sim).Id, Owners.Player) == null, "couldn't send it to the headquarters");
        Hq(sim).Stock[Data.Good("iron_ore")] = 0; // room to deliver into
        Run(sim, 120);
        Check(line.To == Hq(sim).Id && line.Delivered >= 10, $"it goes to {line.To}, {line.Delivered} delivered, {line.Status}");
        // Losing the picked base makes the line pick again, and the player hears of it once.
        Check(sim.SetRouteTarget(line.Id, near.Id, Owners.Player) == null, "couldn't send it to the new base");
        Check(sim.Demolish(near.Id, Owners.Player) == null, "couldn't demolish");
        Check(sim.State.Routes.Contains(line) && !line.Chosen && line.To == Hq(sim).Id, "the line didn't fall back on the headquarters");
        int told = 0;
        for (int t = 0; t < 40; t++) { sim.Tick(); told += sim.Events.Count(e => e.Kind == BattleEventKind.LineAutomatic); }
        Check(told == 1, $"told {told} times");
    }

    public static void ALineSentElsewhereInMidRunKeepsItsLoads()
    {
        var (sim, site, near) = MineWithANearerBase();
        Run(sim, 2);
        var line = sim.CollectionRoute(site)!;
        int ore = Data.Good("iron_ore");
        Check(sim.SetRouteTarget(line.Id, near.Id, Owners.Player) == null, "couldn't pick the new base");
        for (int t = 0; t < 3000 && !Members(sim, line).Any(u => u.Job == TruckJob.ToDestination && u.Cargo > 0 && u.Mode == UnitMode.Road); t++) sim.Tick();
        float aboard = Members(sim, line).Sum(u => u.Cargo);
        Check(aboard > 0, "nothing set out");
        Hq(sim).Stock[ore] = near.Stock[ore] = 0;
        Check(sim.SetRouteTarget(line.Id, Hq(sim).Id, Owners.Player) == null, "couldn't turn it round");
        Run(sim, 120);
        Check(near.Stock[ore] == 0 && Hq(sim).Stock[ore] >= aboard - 0.5f, $"{aboard} aboard, {Hq(sim).Stock[ore]} at headquarters, {near.Stock[ore]} at the old base");
    }

    public static void ADeletedMineLineStaysDeleted()
    {
        var sim = Sandbox();
        Fill(sim, 300);
        var site = RemoteSite(sim, "iron_mine");
        int ore = Data.Good("iron_ore");
        Run(sim, 2);
        var line = sim.CollectionRoute(site)!;
        for (int t = 0; t < 3000 && !Members(sim, line).Any(u => u.Cargo >= 5 && u.Mode == UnitMode.Road); t++) sim.Tick();
        var truck = Members(sim, line).Single();
        Hq(sim).Stock[ore] = 0;
        sim.DeleteRoute(line.Id, Owners.Player);
        Check(sim.State.Units[sim.UnitIndex(truck.Id)].Route == 0, "the truck wasn't freed");
        var loaded = SaveGame.Read(SaveGame.Write(sim), Data);
        foreach (var s in new[] { sim, loaded })
        {
            Run(s, 120);
            Check(s.State.Routes.All(r => r.From != site.Id), "the mine got its line back");
            Check(Hq(s).Stock[ore] >= truck.Cargo - 0.5f, $"the load of {truck.Cargo} didn't come home: {Hq(s).Stock[ore]}");
        }
        Check(sim.CreateRoute(site.Id, Hq(sim).Id, ore, 1, Owners.Player) == null && sim.CollectionRoute(site) is { Chosen: true } && !site.NoLine, "no new line");
    }

    public static void ARefusedPriceNamesTheBaseThatIsShort()
    {
        var sim = Sandbox();
        Fill(sim, 600);
        var far = Place(sim, "depot", HqCell(sim) + 30, 60);
        Run(sim, 60);
        Check(far.Complete, "the forward operating base isn't up");
        int tank = Data.Unit("engineering_vehicle"), steel = Data.Good("steel");
        var hq = Hq(sim);
        hq.Stock[steel] = 0;
        far.Stock[steel] = 600;
        var why = sim.UnitShortfall(hq, tank);
        Check(why != null && why.Contains("steel") && why.EndsWith("at the headquarters"), $"'{why}'");
        far.Stock[steel] = 0;
        why = sim.UnitShortfall(hq, tank);
        Check(why != null && !why.Contains("at the"), $"with none anywhere: '{why}'");
    }

    public static void ASupportVehicleTopsUpItsConvoy()
    {
        var (sim, home, far, line) = CopperLine(2);
        int tanker = Data.Unit("fuel_tanker"), fuel = Data.Good("fuel");
        Check(sim.SetSupport(line.Id, Data.Unit("main_battle_tank"), Owners.Player) != null, "a tank as support");
        Check(sim.SetSupport(line.Id, tanker, Owners.Player) == null && line.Places.Count == 3 && line.Escorted, "no support vehicle");
        Check(sim.SetSupport(line.Id, tanker, Owners.Player) == null && line.Places.Count == 3, "two support vehicles");
        home.Stock[Data.Good("copper")] = 200;
        for (int t = 0; t < 3000 && Members(sim, line).Any(u => u.Job != TruckJob.ToDestination || u.Mode != UnitMode.Road); t++) sim.Tick();
        Check(Members(sim, line).Count == 3 && Members(sim, line).All(u => u.Job == TruckJob.ToDestination), "didn't leave together");
        int truck = sim.UnitIndex(Members(sim, line).First(u => u.Type != tanker).Id);
        sim.State.Units[truck].Fuel *= 0.1f;
        float low = sim.State.Units[truck].Fuel;
        for (int t = 0; t < 200 && sim.State.Units[truck].Mode == UnitMode.Road; t++) sim.Tick();
        Check(sim.State.Units[truck].Fuel > low, "the truck wasn't topped up on the road");
        Run(sim, 200);
        Check(far.Stock[Data.Good("copper")] >= 40, $"{far.Stock[Data.Good("copper")]:0} copper arrived, {line.Status}");
    }

    public static void PausedExtractorsAndFactoriesMakeNothing()
    {
        var sim = Sandbox();
        Fill(sim, 100);
        var mill = Place(sim, "steel_mill", HqCell(sim));
        Run(sim, 45);
        var hq = Hq(sim);
        int ore = Data.Good("iron_ore"), steel = Data.Good("steel");
        Check(!mill.Paused, "a building starts paused");
        Check(sim.SetPaused(hq.Id, true, Owners.Enemy) != null, "the other side paused a building");
        Check(sim.SetPaused(mill.Id, true, Owners.Player) == null, "couldn't pause a mill");
        Array.Clear(mill.Stock);
        hq.Stock[ore] = 100; hq.Stock[steel] = 0;
        Run(sim, 120);
        Check(mill.Status == BuildingStatus.Paused, $"status is {mill.Status}");
        Check(hq.Stock[steel] + mill.Stock[steel] == 0 && hq.Stock[ore] == 100 && mill.Stock[ore] == 0, "a paused mill took ore or made steel");
        sim.SetPaused(mill.Id, false, Owners.Player);
        Run(sim, 120);
        Check(hq.Stock[steel] + mill.Stock[steel] > 0, "it didn't start again");
        var mine = Place(sim, "iron_mine", HqCell(sim));
        Run(sim, 60);
        Check(sim.SetPaused(mine.Id, true, Owners.Player) == null, "couldn't pause a mine");
    }

    public static void DeletingRoutesAndDepotsFreesTrucks()
    {
        var sim = Sandbox();
        Fill(sim);
        var depot = Place(sim, "depot", HqCell(sim) + 30, 60);
        sim.BuildRoad(HqCell(sim) + 2 * sim.Map.Size, sim.Map.Index(depot.X + 1, depot.Z + depot.H), Owners.Player);
        sim.CreateRoute(Hq(sim).Id, depot.Id, Data.Good("steel"), 4, Owners.Player);
        Run(sim, 75);
        Check(sim.Demolish(depot.Id, Owners.Player) == null, "couldn't demolish");
        Check(sim.State.Routes.Count == 0, "route still exists");
        Run(sim, 200);
        Check(sim.CountTrucks(Owners.Player, u => u.Job == TruckJob.None && u.Mode == UnitMode.Docked) == 8, "trucks didn't all return to a base");
    }

    // ---- Movement ----

    public static void GroupsReachDistantTargets()
    {
        var sim = Sandbox();
        var ids = Enumerable.Range(0, sim.State.UnitCount).Where(i => !sim.StatsOf(sim.State.Units[i]).IsTruck).Select(i => sim.State.Units[i].Id).ToList();
        var target = sim.Map.Center(sim.Map.Nearest(sim.Map.Index(sim.Map.EnemyX, sim.Map.EnemyZ), 5, sim.Map.Passable));
        Check(sim.MoveUnits(ids, target, Owners.Player) == null, "order refused");
        for (int t = 0; t < 4000; t++)
        {
            sim.Tick();
            foreach (int id in ids) Check(sim.Map.PassableAt(sim.State.Units[sim.UnitIndex(id)].Pos), $"unit inside an obstacle at tick {t}");
        }
        int arrived = ids.Count(id => Vector2.Distance(sim.State.Units[sim.UnitIndex(id)].Pos, target) < 60);
        Check(arrived == ids.Count, $"{arrived} of {ids.Count} arrived");
    }

    public static void IdleUnitsSpreadOut()
    {
        var sim = Sandbox();
        int type = Data.Unit("main_battle_tank"), first = sim.State.UnitCount;
        var p = sim.Map.Center(sim.Map.Nearest(sim.Map.Index(sim.Map.EnemyX, sim.Map.EnemyZ), 5, sim.Map.Passable));
        for (int i = 0; i < 12; i++) sim.AddUnit(type, Owners.Player, p, 0);
        Run(sim, 20);
        for (int i = first; i < first + 12; i++)
            for (int j = i + 1; j < first + 12; j++)
                Check(Vector2.Distance(sim.State.Units[i].Pos, sim.State.Units[j].Pos) > 5, "tanks still overlap");
    }

    public static void BuildingOnUnitsPushesThemOut()
    {
        var sim = Sandbox();
        Fill(sim);
        var shop = Place(sim, "machine_shop", HqCell(sim));
        int i = sim.AddUnit(Data.Unit("main_battle_tank"), Owners.Player, shop.Center, 0);
        int moving = sim.AddUnit(Data.Unit("main_battle_tank"), Owners.Player, shop.Center, 0);
        sim.MoveUnits(new[] { sim.State.Units[moving].Id }, shop.Center + new Vector2(60, 0), Owners.Player);
        Run(sim, 30);
        Check(sim.Map.PassableAt(sim.State.Units[i].Pos), "the idle tank is stuck in the building");
        Check(sim.Map.PassableAt(sim.State.Units[moving].Pos), "the moving tank is stuck in the building");
    }

    // ---- Fuel ----

    /// <summary>A tank on open ground well away from every base.</summary>
    static int FarTank(BattleSim sim)
    {
        var far = sim.Map.Center(sim.Map.Nearest(sim.Map.Index(sim.Map.EnemyX, sim.Map.EnemyZ), 5, sim.Map.Passable));
        Check(sim.Hubs.All(h => Vector2.Distance(h.Center, far) > 250), "the far spot is near a base");
        return sim.AddUnit(Data.Unit("main_battle_tank"), Owners.Player, far, 0);
    }

    static float Capacity(BattleSim sim, int unit) => sim.StatsOf(sim.State.Units[unit]).FuelCapacity;

    public static void DrivingBurnsFuel()
    {
        var sim = Sandbox();
        int i = FarTank(sim), id = sim.State.Units[i].Id;
        var target = sim.Map.Center(sim.Map.Nearest(sim.Map.CellAt(Hq(sim).Center + new Vector2(0, 200)), 10, sim.Map.Passable));
        sim.MoveUnits(new[] { id }, target, Owners.Player);
        float driven = 0;
        for (int t = 0; t < 300; t++)
        {
            sim.Tick();
            driven += sim.State.Units[i].Speed * BattleSim.TickSeconds;
        }
        Check(driven > 150, $"drove only {driven} m");
        float used = Capacity(sim, i) - sim.State.Units[i].Fuel;
        float expected = sim.StatsOf(sim.State.Units[i]).FuelPerKm * driven / 1000;
        Near(used, expected, expected * 0.1f + 0.05f, "fuel used over the drive");
    }

    public static void IdlingBurnsALittle()
    {
        var sim = Sandbox();
        int i = FarTank(sim);
        Run(sim, 120);
        Near(Capacity(sim, i) - sim.State.Units[i].Fuel, 1, 0.02f, "fuel used idling for two minutes");
    }

    public static void EmptyVehiclesCrawl()
    {
        float Driven(float fuelShare)
        {
            var sim = Sandbox();
            int i = FarTank(sim);
            sim.State.Units[i].Fuel = Capacity(sim, i) * fuelShare;
            var start = sim.State.Units[i].Pos;
            sim.MoveUnits(new[] { sim.State.Units[i].Id }, Hq(sim).Center, Owners.Player);
            Run(sim, 30);
            return Vector2.Distance(start, sim.State.Units[i].Pos);
        }
        float full = Driven(1), empty = Driven(0);
        Check(empty > 20, $"an empty tank stopped: {empty} m in 30 s");
        Check(empty < full * 0.35f, $"{empty} m empty, {full} m full");
    }

    public static void VehiclesRefuelFromNearbyStock()
    {
        var sim = Sandbox();
        int fuel = Data.Good("fuel");
        var spot = sim.Map.Center(sim.Map.Nearest(HqCell(sim) + 5 * sim.Map.Size, 10, sim.Map.Passable));
        int i = sim.AddUnit(Data.Unit("main_battle_tank"), Owners.Player, spot, 0);
        sim.State.Units[i].Fuel = 0;
        Hq(sim).Stock[fuel] = 0;
        Run(sim, 5);
        Check(sim.State.Units[i].Fuel == 0 && !sim.CanRefuel(sim.State.Units[i]), "refueled from an empty store");
        float InTanks() => Enumerable.Range(0, sim.State.UnitCount).Sum(k => sim.State.Units[k].Fuel);
        float before = InTanks();
        Hq(sim).Stock[fuel] = 100;
        Run(sim, 20);
        Near(sim.State.Units[i].Fuel, Capacity(sim, i), 0.01f, "tank after refueling");
        // Every parked vehicle also idles fuel away and tops up, a couple of units over this time.
        float gone = 100 - Hq(sim).Stock[fuel], gained = InTanks() - before;
        Check(gone >= gained - 0.01f && gone <= gained + 3, $"{gone} fuel left the store, tanks gained {gained}");
    }

    /// <summary>The Milestone 1 finish line: drive far and you run dry; a supplied forward depot fixes it.</summary>
    public static void ForwardDepotFixesRunningDry()
    {
        var setup = Setup("sandbox");
        setup.Region.ExactDeposits = true; // a map whose roads there and back are long enough to run dry on
        var sim = BattleSim.New(Data, setup);
        int fuel = Data.Good("fuel");
        var tanks = Enumerable.Range(0, sim.State.UnitCount).Where(i => sim.Data.Units[sim.State.Units[i].Type].Id == "main_battle_tank").ToList();
        var ids = tanks.Select(i => sim.State.Units[i].Id).ToList();
        var far = sim.Map.Center(sim.Map.Nearest(sim.Map.Index(sim.Map.EnemyX, sim.Map.EnemyZ), 5, sim.Map.Passable));
        sim.MoveUnits(ids, far, Owners.Player);
        Run(sim, 300);
        // What is left would just bring them home.
        foreach (int i in tanks) sim.State.Units[i].Fuel *= 0.7f;
        sim.MoveUnits(ids, Hq(sim).Center + new Vector2(0, 40), Owners.Player);
        Run(sim, 200);
        Check(tanks.All(i => sim.IsOutOfFuel(sim.State.Units[i])), "a trip there and back didn't empty the tanks: "
            + string.Join(", ", tanks.Select(i => $"{sim.State.Units[i].Fuel:0.0}")));

        // A depot built where they are stranded, supplied over a road.
        Fill(sim);
        var depot = Place(sim, "depot", sim.Map.CellAt(sim.State.Units[tanks[0]].Pos), 60);
        sim.StopUnits(ids, Owners.Player);
        sim.BuildRoad(HqCell(sim) + 2 * sim.Map.Size, sim.Map.Index(depot.X + 1, depot.Z + depot.H), Owners.Player);
        sim.CreateRoute(Hq(sim).Id, depot.Id, fuel, 4, Owners.Player);
        Run(sim, 400);
        Check(sim.State.Routes[0].Delivered > 30, $"delivered {sim.State.Routes[0].Delivered}, route is {sim.State.Routes[0].Status}");
        var near = tanks.Where(i => Vector2.Distance(sim.State.Units[i].Pos, depot.Center) <= 72).ToList();
        Check(near.Count > 0, "no tank is in reach of the depot");
        Check(near.All(i => sim.FuelShare(sim.State.Units[i]) > 0.9f), "tanks at the depot didn't refuel: "
            + string.Join(", ", near.Select(i => $"{sim.State.Units[i].Fuel:0.0}")));
    }

    public static void ConvoyTrucksStayFueled()
    {
        var sim = Sandbox();
        var entry = sim.Hubs.First(h => h.EntryPoint == "west_road");
        entry.Stock[Data.Good("steel")] = 400;
        Hq(sim).Stock[Data.Good("steel")] = 0;
        sim.CreateRoute(entry.Id, Hq(sim).Id, Data.Good("steel"), 5, Owners.Player);
        for (int t = 0; t < 9000; t++)
        {
            sim.Tick();
            Check(sim.CountTrucks(Owners.Player, u => sim.IsLowOnFuel(u)) == 0, $"a truck ran low at tick {t}");
        }
        Check(sim.State.Routes[0].Delivered >= 200, $"delivered {sim.State.Routes[0].Delivered}");
    }

    // ---- Combat ----

    static Vector2 Open(BattleSim sim, Vector2 near) => sim.Map.Center(sim.Map.Nearest(sim.Map.CellAt(near), 20, sim.Map.Passable));
    static Vector2 FarSpot(BattleSim sim) => Open(sim, sim.Map.Center(sim.Map.Index(sim.Map.EnemyX, sim.Map.EnemyZ)));
    static int Add(BattleSim sim, string type, int owner, Vector2 at)
    {
        int i = sim.AddUnit(Data.Unit(type), owner, at, 0); // may grow the array, so index it afterwards
        return sim.State.Units[i].Id;
    }
    static Unit Get(BattleSim sim, int id) => sim.State.Units[sim.UnitIndex(id)];

    public static void TanksFightAndTheLoserIsRemoved()
    {
        var sim = Sandbox();
        var p = FarSpot(sim);
        int count = sim.State.UnitCount;
        int a = Add(sim, "main_battle_tank", Owners.Player, p), b = Add(sim, "main_battle_tank", Owners.Player, Open(sim, p + new Vector2(0, 24)));
        int enemy = Add(sim, "main_battle_tank", Owners.Enemy, Open(sim, p + new Vector2(-100, 0)));
        Run(sim, 40);
        Check(sim.UnitIndex(enemy) < 0, "the outnumbered tank survived");
        Check(sim.State.UnitCount == count + 2, "unit count is wrong after a death");
        Check(sim.UnitIndex(a) >= 0 && sim.UnitIndex(b) >= 0 && (Get(sim, a).Health < 1 || Get(sim, b).Health < 1), "no damage taken");
        for (int i = 0; i < sim.State.UnitCount; i++) Check(sim.UnitIndex(sim.State.Units[i].Id) == i, "unit lookup is stale");
        Check(Get(sim, a).Ammo < 12, "no ammunition used");
    }

    public static void EmptyRacksStopTheGunsAndDepotsRefillThem()
    {
        var sim = Sandbox();
        var p = FarSpot(sim);
        int tank = Add(sim, "main_battle_tank", Owners.Player, p), enemy = Add(sim, "cargo_truck", Owners.Enemy, Open(sim, p + new Vector2(-100, 0)));
        sim.State.Units[sim.UnitIndex(tank)].Ammo = 0;
        Run(sim, 20);
        Check(sim.UnitIndex(enemy) >= 0 && Get(sim, enemy).Health == 1, "fired without ammunition");
        int near = Add(sim, "main_battle_tank", Owners.Player, Open(sim, Hq(sim).Center + new Vector2(0, 48)));
        sim.State.Units[sim.UnitIndex(near)].Ammo = 0;
        float stock = Hq(sim).Stock[Data.Good("ammunition")];
        Run(sim, 20);
        Near(Get(sim, near).Ammo, 12, 0.01f, "ammunition after rearming");
        Near(stock - Hq(sim).Stock[Data.Good("ammunition")], 12, 0.01f, "ammunition leaving the store");
    }

    public static void AttackOrderChasesAndKills()
    {
        var sim = Sandbox();
        ClearTrees(sim);
        // Inside coverage, with a truck of our own beside the target to see it.
        var p = FromHq(sim, 40, 0);
        var there = FromHq(sim, 420, 0);
        int tank = Add(sim, "main_battle_tank", Owners.Player, p);
        int prey = Add(sim, "cargo_truck", Owners.Enemy, there);
        Add(sim, "cargo_truck", Owners.Player, FromHq(sim, 420, 100));
        Run(sim, 1);
        Check(sim.Attack(new[] { tank }, prey, Owners.Player) == null, "order refused");
        // Long enough to drive there the long way if it has to.
        Run(sim, 200);
        Check(sim.UnitIndex(prey) < 0, $"target alive, tank {Vector2.Distance(p, Get(sim, tank).Pos)} m from start");
        Check(Get(sim, tank).Order == UnitOrder.None, "order not finished");
    }

    public static void AttackMoveStopsToFightThenCarriesOn()
    {
        var sim = Sandbox();
        var p = FarSpot(sim);
        var goal = Open(sim, p + new Vector2(-500, 0));
        int tank = Add(sim, "main_battle_tank", Owners.Player, p);
        int enemy = Add(sim, "cargo_truck", Owners.Enemy, Open(sim, p + new Vector2(-300, 40)));
        sim.AttackMove(new[] { tank }, goal, Owners.Player);
        bool halted = false;
        for (int t = 0; t < 1200; t++) { sim.Tick(); halted |= Get(sim, tank).Engaged; }
        Check(halted, "never stopped to fight");
        Check(sim.UnitIndex(enemy) < 0, "enemy survived");
        Check(Vector2.Distance(Get(sim, tank).Pos, goal) < 40, "didn't carry on to the goal");
    }

    public static void DestroyedDepotsTakeTheirRoutes()
    {
        var sim = Sandbox();
        Fill(sim);
        var depot = Place(sim, "depot", HqCell(sim) + 30, 60);
        sim.CreateRoute(Hq(sim).Id, depot.Id, Data.Good("steel"), 3, Owners.Player);
        Run(sim, 30);
        for (int i = 0; i < 4; i++) Add(sim, "main_battle_tank", Owners.Enemy, Open(sim, depot.Center + new Vector2(120, i * 16)));
        Run(sim, 90);
        Check(sim.FindBuilding(depot.Id) == null, "the depot still stands");
        Check(sim.State.Routes.Count == 0, "its route still exists");
        Check(sim.Map.Occupant.All(o => o != depot.Id), "the map still shows it");
    }

    static void MoveTo(BattleSim sim, int id, Vector2 at)
    {
        int i = sim.UnitIndex(id);
        sim.State.Units[i].Pos = sim.State.Units[i].PrevPos = at;
        Run(sim, 0.6f); // until sight is worked out again
    }

    public static void FogOfWarRemembersWhatWasLastSeen()
    {
        var sim = BattleSim.New(Data, Setup("skirmish"));
        ClearTrees(sim);
        var depot = sim.State.Buildings.First(b => b.Owner == Owners.Enemy);
        for (int i = sim.State.UnitCount - 1; i >= 0; i--)
            if (sim.State.Units[i].Owner == Owners.Enemy) sim.State.Units[i].Health = 0;
        Run(sim, 0.6f);
        int far = sim.Map.CellAt(depot.Center);
        Check(!sim.CellExplored(far) && !sim.InSight(depot) && sim.State.Memories.Count == 0, "the far side is known from the start");
        var home = Hq(sim).Center + new Vector2(60, 0);
        var by = Open(sim, depot.Center + new Vector2(-90, 0));

        // A scout with no guns looks, and leaves.
        int scout = Add(sim, "engineering_vehicle", Owners.Player, by);
        int truck = Add(sim, "cargo_truck", Owners.Enemy, Open(sim, by + new Vector2(0, 30)));
        var stood = Get(sim, truck).Pos;
        Run(sim, 0.6f);
        Check(sim.InSight(depot) && sim.State.Memories.Count == 1 && sim.State.Ghosts.Count == 1,
            $"the scout sees too little: depot {sim.InSight(depot)}, {sim.State.Memories.Count} buildings, {sim.State.Ghosts.Count} vehicles");
        stood = sim.State.Ghosts.Single().Pos;
        MoveTo(sim, scout, home);
        Check(sim.CellExplored(far) && !sim.CellInSight(far), "ground once seen is still lit, or forgotten");

        // Out of sight, things change; what is remembered doesn't.
        depot.Health = 0.5f;
        MoveTo(sim, truck, Open(sim, stood + new Vector2(0, -250)));
        Check(sim.State.Memories[0].Health == 1, "damage out of sight is known");
        Check(sim.State.Ghosts.Single().Pos == stood, "an unseen vehicle's last known place moved");
        var loaded = SaveGame.Read(SaveGame.Write(sim), Data);
        Check(loaded.CellExplored(far) && loaded.State.Ghosts.Count == 1 && loaded.State.Memories.Count == 1, "the save forgets");

        MoveTo(sim, scout, by);
        Check(sim.State.Memories[0].Health == 0.5f, "a second look isn't noted");
        Check(sim.State.Ghosts.All(g => g.Pos != stood), "a vehicle is still remembered where there is none");
    }

    public static void FogOfWarIsThickerInWoods()
    {
        var sim = Bare();
        var from = FromHq(sim, 420, 0);
        var at = from + new Vector2(100, 0);
        Trees(sim, at);
        Add(sim, "main_battle_tank", Owners.Player, from);
        Run(sim, 0.6f);
        Check(!sim.InSight(at), "a wood is seen into as far as open ground");
        Check(sim.InSight(from + new Vector2(0, 100)), "open ground within sight is dark");
    }

    public static void SkirmishSetupPlacesTheEnemy()
    {
        var sim = BattleSim.New(Data, Setup("skirmish"));
        Check(sim.State.Buildings.Count(b => b.Owner == Owners.Enemy) == 1, "no enemy depot");
        Check(Enumerable.Range(0, sim.State.UnitCount).Count(i => sim.State.Units[i].Owner == Owners.Enemy) == 11, "wrong enemy force");
        Run(sim, 10);
        for (int i = 0; i < sim.State.UnitCount; i++) Check(sim.State.Units[i].Health == 1, "fighting started at the base");
    }

    public static void SaveAndLoadDuringAFight()
    {
        var sim = BattleSim.New(Data, Setup("skirmish"));
        var ids = Enumerable.Range(0, sim.State.UnitCount).Where(i => sim.State.Units[i].Owner == Owners.Player).Select(i => sim.State.Units[i].Id).ToList();
        sim.AttackMove(ids, FarSpot(sim), Owners.Player);
        Run(sim, 60);
        var loaded = SaveGame.Read(SaveGame.Write(sim), Data);
        Run(sim, 60);
        Run(loaded, 60);
        Check(SaveGame.Write(loaded).SequenceEqual(SaveGame.Write(sim)), "the loaded battle diverged");
    }

    // ---- Outposts and saving ----

    static int Count(BattleSim sim, Func<Unit, bool> test) => Enumerable.Range(0, sim.State.UnitCount).Count(i => test(sim.State.Units[i]));

    [Long]
    public static void OutpostsStandOnManyMaps()
    {
        var bad = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Parallel.For(1, 41, seed =>
        {
            var setup = Setup("skirmish");
            setup.Region.Seed = seed;
            // Three outposts out toward the enemy, as the old operation setup had them.
            setup.Buildings = new() { new() { Type = "depot", At = 0.6f }, new() { Type = "depot", At = 0.75f, Side = 0.32f }, new() { Type = "depot", At = 0.8f, Side = -0.3f } };
            try
            {
                var sim = BattleSim.New(Data, setup);
                var field = new FlowField();
                field.Build(sim.Map, sim.Map.Index(sim.Map.StartX, sim.Map.StartZ + 2));
                foreach (var b in sim.State.Buildings.Where(b => b.Owner == Owners.Enemy))
                {
                    if (!field.Reaches(sim.Map.Nearest(sim.Map.CellAt(b.Center), 6, sim.Map.Passable))) bad.Enqueue($"{seed}: outpost unreachable");
                    if (Vector2.Distance(b.Center, Hq(sim).Center) < 450) bad.Enqueue($"{seed}: outpost beside the base");
                }
            }
            catch (Exception e) { bad.Enqueue($"{seed}: {e.Message}"); }
        });
        Check(bad.Count == 0, $"{bad.Count} problems: " + string.Join("; ", bad.Take(10)));
    }

    public static void ADestroyedDepotLosesWhatWasInIt()
    {
        var sim = Sandbox();
        Fill(sim);
        var depot = Place(sim, "depot", HqCell(sim) + 30, 60);
        Run(sim, 30);
        depot.Stock[Data.Good("steel")] = 100;
        int truck = sim.AddUnit(Data.Unit("cargo_truck"), Owners.Player, depot.Center, 0);
        sim.State.Units[truck].Mode = UnitMode.Docked;
        sim.State.Units[truck].Dock = depot.Id;
        int id = sim.State.Units[truck].Id;
        depot.Health = 0;
        Run(sim, 0.2f);
        Check(sim.FindBuilding(depot.Id) == null, "still standing");
        Check(sim.UnitIndex(id) < 0, "the truck inside survived");
    }

    // ---- Control network and sight ----

    /// <summary>A point so far from the headquarters toward the middle of the map, and so far to one side.</summary>
    static Vector2 FromHq(BattleSim sim, float along, float side)
    {
        var out_ = Vector2.Normalize(new Vector2(sim.Map.WorldSize / 2) - Hq(sim).Center);
        return Open(sim, Hq(sim).Center + out_ * along + new Vector2(-out_.Y, out_.X) * side);
    }

    /// <summary>A point well outside the headquarters' coverage.</summary>
    static Vector2 FarAfield(BattleSim sim) => Open(sim, Hq(sim).Center + Vector2.Normalize(new Vector2(sim.Map.WorldSize / 2) - Hq(sim).Center) * 750);

    public static void EnemiesNobodySeesAreHidden()
    {
        var sim = Sandbox();
        ClearTrees(sim);
        var far = FarAfield(sim);
        int enemy = Add(sim, "main_battle_tank", Owners.Enemy, far);
        Run(sim, 1);
        Check(!sim.IsVisible(Get(sim, enemy)), "seen from nowhere");
        Check(sim.Attack(new[] { Add(sim, "main_battle_tank", Owners.Player, Hq(sim).Center + new Vector2(60, 60)) }, enemy, Owners.Player) != null, "attacked unseen");
        Add(sim, "recon_vehicle", Owners.Player, Open(sim, far + new Vector2(0, 300)));
        Run(sim, 1);
        Check(sim.IsVisible(Get(sim, enemy)), "the scout saw nothing");
    }

    public static void CoveredTanksFireOnWhatScoutsSee()
    {
        float Fight(bool scoutCovered)
        {
            var sim = Sandbox();
            float along = scoutCovered ? 330 : 750;
            var tankAt = FromHq(sim, along, 0);
            var enemyAt = FromHq(sim, along, 208);
            Add(sim, "main_battle_tank", Owners.Player, tankAt);
            int enemy = Add(sim, "cargo_truck", Owners.Enemy, enemyAt);
            // A truck of the player's beside the enemy does the spotting.
            Add(sim, "cargo_truck", Owners.Player, FromHq(sim, along + 100, 208));
            var u = Get(sim, enemy);
            Run(sim, 2);
            return sim.UnitIndex(enemy) < 0 ? 0 : Get(sim, enemy).Health;
        }
        Check(Fight(true) < 1, "no shot on a shared sighting");
        Check(Fight(false) == 1, "shot without the network at something beyond its own sight");
    }

    public static void RobotsOutOfCoverageTakeNoOrdersUntilACommandPostArrives()
    {
        var sim = Sandbox();
        var far = FarAfield(sim);
        int robot = Add(sim, "armed_robot", Owners.Player, far);
        Run(sim, 1);
        Check(sim.IsOutOfNetwork(Get(sim, robot)), "covered far from home");
        Check(sim.MoveUnits(new[] { robot }, Hq(sim).Center, Owners.Player) != null, "took an order");
        int tank = Add(sim, "main_battle_tank", Owners.Player, Open(sim, far + new Vector2(30, 0)));
        Check(sim.MoveUnits(new[] { tank }, Hq(sim).Center, Owners.Player) == null, "a crewed tank refused an order");
        Add(sim, "mobile_command_post", Owners.Player, Open(sim, far + new Vector2(0, 30)));
        Run(sim, 1);
        Check(!sim.IsOutOfNetwork(Get(sim, robot)), "the command post gives no coverage");
        Check(sim.MoveUnits(new[] { robot }, Hq(sim).Center, Owners.Player) == null, "still refuses");
    }

    public static void RobotsOutOfCoverageShootWorse()
    {
        float Damage(bool covered)
        {
            var sim = Sandbox();
            // Far enough from the starting army that only the robot shoots.
            float along = covered ? 420 : 750;
            var at = FromHq(sim, along, 0);
            Add(sim, "armed_robot", Owners.Player, at);
            int enemy = Add(sim, "cargo_truck", Owners.Enemy, FromHq(sim, along, 60));
            Run(sim, 4);
            return 1 - Get(sim, enemy).Health;
        }
        float near = Damage(true), far = Damage(false);
        Check(far > 0 && far < near * 0.7f, $"covered {near:0.00}, cut off {far:0.00}");
    }

    public static void EnemyBuildingsStayOnceFound()
    {
        var sim = BattleSim.New(Data, Setup("skirmish"));
        var outpost = sim.State.Buildings.First(b => b.Owner == Owners.Enemy);
        Check(!sim.IsVisible(outpost), "known from the start");
        int scout = Add(sim, "recon_vehicle", Owners.Player, Open(sim, outpost.Center + new Vector2(0, -250)));
        Run(sim, 1);
        Check(sim.IsVisible(outpost), "not found");
        sim.State.Units[sim.UnitIndex(scout)].Health = 0;
        Run(sim, 1);
        Check(sim.IsVisible(outpost), "forgotten");
    }

    // ---- Strike drones ----

    public static void ASalvoHuntsTheAreaItWasSentTo()
    {
        var sim = Sandbox();
        int launcher = Add(sim, "drone_launcher", Owners.Player, FromHq(sim, 100, 0));
        int near = Add(sim, "cargo_truck", Owners.Enemy, FromHq(sim, 430, 0));
        int outside = Add(sim, "cargo_truck", Owners.Enemy, FromHq(sim, 430, 260));
        Check(sim.LaunchStrike(new[] { launcher }, FromHq(sim, 420, 0), Owners.Player) == null, "refused");
        Run(sim, 60);
        Check(sim.UnitIndex(near) < 0, "the target in the area survived");
        Check(sim.UnitIndex(outside) >= 0 && Get(sim, outside).Health == 1, "hunted beyond its leash");
        Check(Get(sim, launcher).Drones == 8, $"{Get(sim, launcher).Drones} left of 12");
        Check(sim.State.Drones.Count == 0, "drones still flying after their battery ran out");
    }

    public static void ALauncherDrivesIntoRangeFirst()
    {
        var sim = Sandbox();
        var start = FromHq(sim, 60, 0);
        int launcher = Add(sim, "drone_launcher", Owners.Player, start);
        sim.LaunchStrike(new[] { launcher }, FromHq(sim, 760, 0), Owners.Player);
        Run(sim, 1);
        Check(sim.State.Drones.Count == 0, "launched from too far");
        Run(sim, 120);
        Check(Get(sim, launcher).Drones == 8, "never launched");
        Check(Vector2.Distance(Get(sim, launcher).Pos, start) > 100, "did not move up");
    }

    public static void ALauncherOnAnAttackMoveStaysOutOfGunRange()
    {
        var sim = Sandbox();
        DryLand(sim); // the way to the enemy is straight, and the scout sees them
        int launcher = Add(sim, "drone_launcher", Owners.Player, FromHq(sim, 40, 0));
        // It sees nothing that far itself: the scout beside the enemy's way does, and the command post passes it on.
        Add(sim, "recon_vehicle", Owners.Player, FromHq(sim, 660, -230));
        Add(sim, "mobile_command_post", Owners.Player, FromHq(sim, 500, -230));
        int enemy = Add(sim, "main_battle_tank", Owners.Enemy, FromHq(sim, 700, 0));
        int gun = Data.Unit("main_battle_tank");
        sim.AttackMove(new[] { launcher }, FromHq(sim, 700, 0), Owners.Player);
        float nearest = float.MaxValue;
        for (int s = 0; s < 90 && sim.UnitIndex(enemy) >= 0; s++)
        {
            Run(sim, 1);
            if (sim.UnitIndex(enemy) >= 0) nearest = MathF.Min(nearest, Vector2.Distance(Get(sim, launcher).Pos, Get(sim, enemy).Pos));
        }
        Check(sim.UnitIndex(enemy) < 0, "the tank was not destroyed");
        Check(nearest > Data.Units[gun].Weapon!.Range * 2, $"came within {nearest:0} m");
        Check(Get(sim, launcher).Health == 1, "was hit");
        Check(Get(sim, launcher).Drones == 8, $"{Get(sim, launcher).Drones} left: used more than it takes");
        Run(sim, 60);
        Check(Vector2.Distance(Get(sim, launcher).Pos, FromHq(sim, 700, 0)) < 40, "did not drive on afterwards");
    }

    public static void ACompanyFightsOnWhileItsLauncherHoldsBack()
    {
        var sim = Sandbox();
        DryLand(sim); // the way to the enemy is straight, and the scout sees them
        var tanks = Enumerable.Range(0, 3).Select(k => Add(sim, "main_battle_tank", Owners.Player, FromHq(sim, 60, k * 14))).ToList();
        int launcher = Add(sim, "drone_launcher", Owners.Player, FromHq(sim, 40, 14));
        sim.State.Units[sim.UnitIndex(launcher)].Drones = 0;
        int enemy = Add(sim, "main_battle_tank", Owners.Enemy, FromHq(sim, 700, 0));
        Add(sim, "recon_vehicle", Owners.Player, FromHq(sim, 660, -230));
        Add(sim, "mobile_command_post", Owners.Player, FromHq(sim, 500, -230));
        sim.AttackMove(tanks.Append(launcher).ToList(), FromHq(sim, 700, 0), Owners.Player);
        for (int s = 0; s < 120 && sim.UnitIndex(enemy) >= 0; s++)
        {
            Run(sim, 1);
            if (sim.UnitIndex(enemy) >= 0) Check(Vector2.Distance(Get(sim, launcher).Pos, Get(sim, enemy).Pos) > 400, "the empty launcher drove in among them");
        }
        Check(sim.UnitIndex(enemy) < 0, "the tanks waited for the launcher");
    }

    public static void EmptyRacksRefillFromADepotStock()
    {
        var sim = Sandbox();
        var hq = Hq(sim);
        int drones = Data.Good("strike_drones");
        int launcher = Add(sim, "drone_launcher", Owners.Player, hq.Center + new Vector2(60, 0));
        sim.State.Units[sim.UnitIndex(launcher)].Drones = 0;
        Run(sim, 2);
        Check(sim.LaunchStrike(new[] { launcher }, hq.Center, Owners.Player) != null, "launched nothing");
        hq.Stock[drones] = 5;
        Run(sim, 10);
        Check(MathF.Abs(Get(sim, launcher).Drones - 5) < 0.01f && hq.Stock[drones] < 0.01f, $"rack {Get(sim, launcher).Drones}, stock {hq.Stock[drones]}");
    }

    public static void SaveAndLoadWithDronesInTheAir()
    {
        var sim = Sandbox();
        int launcher = Add(sim, "drone_launcher", Owners.Player, FromHq(sim, 100, 0));
        Add(sim, "main_battle_tank", Owners.Enemy, FromHq(sim, 500, 0));
        sim.LaunchStrike(new[] { launcher }, FromHq(sim, 500, 0), Owners.Player);
        Run(sim, 4);
        Check(sim.State.Drones.Count > 0, "nothing in the air");
        var loaded = SaveGame.Read(SaveGame.Write(sim), Data);
        Run(sim, 30);
        Run(loaded, 30);
        Check(SaveGame.Write(loaded).SequenceEqual(SaveGame.Write(sim)), "the loaded battle diverged");
    }

    [Long]
    public static void TrucksDontSnagOnDiagonalRoads()
    {
        var sim = BattleSim.New(Data, Setup("stress_1000"));
        var driver = new StressDriver(sim);
        for (int t = 0; t < 2400; t++) { driver.Update(); sim.Tick(); }
        var driven = Enumerable.Range(0, sim.State.UnitCount).Where(i => sim.State.Units[i].Mode == UnitMode.Road)
            .ToDictionary(i => sim.State.Units[i].Id, _ => 0f);
        for (int t = 0; t < 600; t++)
        {
            driver.Update();
            sim.Tick();
            foreach (int id in driven.Keys)
                if (sim.UnitIndex(id) is >= 0 and var i) driven[id] += Vector2.Distance(sim.State.Units[i].PrevPos, sim.State.Units[i].Pos);
        }
        // One that parked at the end of its run is not stuck.
        int stuck = driven.Count(d => d.Value < 50 && sim.UnitIndex(d.Key) is >= 0 and var i && sim.State.Units[i].Mode == UnitMode.Road);
        Check(driven.Count > 20 && stuck == 0, $"{stuck} of {driven.Count} trucks barely moved in a minute");
    }

    // ---- Companies ----

    static List<int> OfType(BattleSim sim, string type) =>
        Enumerable.Range(0, sim.State.UnitCount).Where(i => sim.State.Units[i].Owner == Owners.Player && sim.State.Units[i].Type == Data.Unit(type))
            .Select(i => sim.State.Units[i].Id).ToList();

    public static void CompaniesAreFormedReplacedAndDisbanded()
    {
        var sim = Sandbox();
        var tanks = OfType(sim, "main_battle_tank");
        Check(sim.FormCompany(1, tanks.Take(3).ToList(), Owners.Player), "not formed");
        Check(sim.CompanyMembers(1, Owners.Player).SequenceEqual(tanks.Take(3)), "wrong members");
        sim.FormCompany(2, new[] { tanks[0] }, Owners.Player);
        Check(sim.CompanyMembers(1, Owners.Player).Count == 2, "a vehicle is in two companies");
        sim.FormCompany(1, new[] { tanks[3] }, Owners.Player);
        Check(sim.CompanyMembers(1, Owners.Player).SequenceEqual(new[] { tanks[3] }), "the old company kept its number");
        Check(!sim.FormCompany(1, new List<int>(), Owners.Player) && sim.CompanyMembers(1, Owners.Player).Count == 1, "an empty selection cleared it");
        sim.Disband(1, Owners.Player);
        Check(sim.CompanyMembers(1, Owners.Player).Count == 0, "not disbanded");
    }

    public static void VehiclesJoinAndLeaveAnExistingCompany()
    {
        var sim = Sandbox();
        var tanks = OfType(sim, "main_battle_tank");
        List<int> In(int number) => sim.CompanyMembers(number, Owners.Player);
        sim.FormCompany(1, tanks.Take(2).ToList(), Owners.Player);
        sim.FormCompany(2, tanks.Skip(2).Take(2).ToList(), Owners.Player);
        // One is in it already, one comes from another company.
        Check(sim.CanAddToCompany(tanks[2], 1, Owners.Player) && !sim.CanAddToCompany(tanks[1], 1, Owners.Player), "who can be added is wrong");
        Check(sim.AddToCompany(1, new[] { tanks[1], tanks[2] }, Owners.Player) == null, "they can't join");
        Check(In(1).Order().SequenceEqual(tanks.Take(3).Order()) && In(2).SequenceEqual(new[] { tanks[3] }), "adding replaced the company, or left one in two");
        Check(sim.AddToCompany(1, new[] { tanks[0] }, Owners.Player) != null && sim.AddToCompany(1, new List<int>(), Owners.Player) != null && In(1).Count == 3, "adding nobody new says nothing");
        sim.RemoveFromCompany(tanks[0], Owners.Player);
        Check(In(1).Count == 2 && !In(1).Contains(tanks[0]), "it didn't leave");

        // Over the limit of a type, the rest still join, and the player is told.
        var bare = Bare();
        int tank = Put(bare, "main_battle_tank", FromHq(bare, 60, 0));
        bare.FormCompany(1, new[] { tank }, Owners.Player);
        var tankers = Enumerable.Range(0, 4).Select(k => Put(bare, "fuel_tanker", FromHq(bare, 80, k * 14))).ToList();
        Check(bare.AddToCompany(1, tankers, Owners.Player)?.StartsWith("1 of 4 left out") == true && bare.CompanyMembers(1, Owners.Player).Count == 4, "the limit isn't kept or isn't told");
    }

    public static void ACompanyMovesAtTheSlowestPace()
    {
        var sim = Sandbox();
        int tank = OfType(sim, "main_battle_tank")[0], scout = OfType(sim, "recon_vehicle")[0];
        var both = new List<int> { tank, scout };
        float Driven(int id)
        {
            var from = Get(sim, id).Pos;
            sim.MoveUnits(both, FromHq(sim, 500, 0), Owners.Player);
            Run(sim, 15);
            return Vector2.Distance(from, Get(sim, id).Pos);
        }
        sim.FullCoverage = true;
        sim.FormCompany(1, both, Owners.Player);
        Driven(scout);
        Check(Get(sim, scout).Pace == Data.Units[Data.Unit("main_battle_tank")].Speed && Get(sim, scout).Speed <= Get(sim, scout).Pace + 0.01f, $"pace {Get(sim, scout).Pace}, speed {Get(sim, scout).Speed}");
        sim.Disband(1, Owners.Player);
        Driven(scout);
        Check(Get(sim, scout).Pace == 0, "still held back");
    }

    public static void ReinforcingTakesTheNearestUnassignedVehicle()
    {
        var sim = Sandbox();
        sim.FullCoverage = true;
        var tanks = OfType(sim, "main_battle_tank");
        int type = Data.Unit("main_battle_tank");
        sim.FormCompany(1, new[] { tanks[0] }, Owners.Player);
        var at = Get(sim, tanks[0]).Pos;
        int nearest = tanks.Skip(1).OrderBy(id => Vector2.Distance(Get(sim, id).Pos, at)).First();
        Check(sim.NearestUnassigned(1, type, Owners.Player) == nearest, "not the nearest");
        Check(sim.Reinforce(1, type, Owners.Player) == null && Get(sim, nearest).Company == 1, "didn't join");
        sim.FormCompany(2, tanks.Skip(1).Where(id => id != nearest).ToList(), Owners.Player);
        Check(sim.NearestUnassigned(1, type, Owners.Player) == 0 && sim.Reinforce(1, type, Owners.Player) != null, "took one from another company");
    }

    public static void EngineersInACompanyDontWanderOff()
    {
        var sim = Sandbox();
        Fill(sim);
        sim.FormCompany(1, Engineers(sim), Owners.Player);
        var site = Site(sim, "machine_shop", HqCell(sim) - 9);
        Run(sim, 10);
        Check(site.Status == BuildingStatus.WaitingForEngineer, $"{site.Status}");
        Check(sim.AssignBuild(Engineers(sim), site.Id, Owners.Player) == null, "can't be sent by hand");
    }

    // ---- Formation and support vehicles ----

    static int Put(BattleSim sim, string type, Vector2 at)
    {
        int cell = sim.Map.Nearest(sim.Map.CellAt(at), 20, sim.Map.Passable);
        return Add(sim, type, Owners.Player, sim.Map.Center(cell));
    }

    /// <summary>The sandbox with nothing on it but what a test puts there.</summary>
    static BattleSim Bare(params string[] tech)
    {
        var setup = Setup("sandbox");
        setup.Forces.Clear();
        setup.Tech = tech.ToList(); // what the test needs to build; the sandbox has none
        setup.Region.ExactDeposits = true; // nothing in the way close to the base
        var sim = BattleSim.New(Data, setup);
        sim.FullCoverage = true;
        ClearTrees(sim); // rules are tried on open ground unless a test plants its own
        return sim;
    }

    public static void ACompanyHaltsWithArmorInFrontAndSupportBehind()
    {
        var sim = Bare();
        var ids = new List<int>();
        // Put down the wrong way round: support in front, armor behind.
        foreach (var (type, x) in new[] { ("fuel_tanker", 120), ("recon_vehicle", 90), ("main_battle_tank", 60) })
            for (int k = 0; k < 3; k++) ids.Add(Put(sim, type, FromHq(sim, x, k * 14 - 14)));
        sim.FormCompany(1, ids, Owners.Player);
        var target = FromHq(sim, 230, 0); // open ground, with room for every row
        sim.MoveUnits(ids, target, Owners.Player);
        float face = Get(sim, ids[0]).Face;
        var forward = new Vector2(-MathF.Sin(face), -MathF.Cos(face));
        Run(sim, 160); // the way there goes round water
        Check(ids.All(id => Get(sim, id).Mode == UnitMode.Idle), "still driving");
        float Along(int id) => Vector2.Dot(Get(sim, id).Pos - target, forward);
        float tanks = ids.Skip(6).Min(Along), scouts = ids.Skip(3).Take(3).Max(Along), rear = ids.Take(3).Max(Along);
        Check(tanks > scouts && ids.Skip(3).Take(3).Min(Along) > rear, $"tanks from {tanks:0}, scouts to {scouts:0}, tankers to {rear:0}");
    }

    public static void FasterVehiclesWaitForStragglers()
    {
        var sim = Bare();
        int scout = Put(sim, "recon_vehicle", FromHq(sim, 200, 0));
        int tank = Put(sim, "main_battle_tank", FromHq(sim, 40, 0));
        sim.FormCompany(1, new[] { scout, tank }, Owners.Player);
        var from = Get(sim, scout).Pos;
        sim.MoveUnits(new[] { scout, tank }, FromHq(sim, 420, 0), Owners.Player);
        Run(sim, 6);
        float waited = Vector2.Distance(from, Get(sim, scout).Pos);
        Check(waited < 25, $"the scout drove {waited:0} m on ahead");
        Run(sim, 40);
        float apart = Vector2.Distance(Get(sim, scout).Pos, Get(sim, tank).Pos);
        Check(apart < 45, $"still {apart:0} m apart");
    }

    public static void StoppingACompanyDrawsItUp()
    {
        var sim = Bare();
        var ids = new List<int> { Put(sim, "main_battle_tank", FromHq(sim, 60, 0)), Put(sim, "recon_vehicle", FromHq(sim, 150, 30)) };
        sim.FormCompany(1, ids, Owners.Player);
        sim.MoveUnits(ids, FromHq(sim, 400, 0), Owners.Player);
        Run(sim, 2);
        sim.StopUnits(ids, Owners.Player);
        Check(ids.All(id => Get(sim, id).Mode == UnitMode.Moving), "didn't draw up");
        Run(sim, 40);
        Check(ids.All(id => Get(sim, id).Mode == UnitMode.Idle) && Vector2.Distance(Get(sim, ids[0]).Pos, Get(sim, ids[1]).Pos) < 45, "didn't close up");
    }

    public static void ATankerTopsUpVehiclesThatRunLow()
    {
        var sim = Bare();
        int tanker = Put(sim, "fuel_tanker", FromHq(sim, 400, 0));
        int low = Put(sim, "main_battle_tank", FromHq(sim, 415, 0)), half = Put(sim, "main_battle_tank", FromHq(sim, 385, 0));
        float capacity = sim.StatsFor(Owners.Player).Units[Data.Unit("main_battle_tank")].FuelCapacity;
        sim.State.Units[sim.UnitIndex(low)].Fuel = capacity * 0.45f; // it starts below half
        sim.State.Units[sim.UnitIndex(half)].Fuel = capacity * 0.55f;
        Run(sim, 10);
        Check(Get(sim, low).Fuel > capacity * 0.95f, $"low tank at {Get(sim, low).Fuel / capacity:0.00}");
        Check(Get(sim, half).Fuel < capacity * 0.55f, "topped up one that wasn't low");
        Check(Get(sim, tanker).Store < 140, "nothing came out of the tanker");
    }

    public static void ASupplyTruckRearmsVehiclesThatRunLow()
    {
        var sim = Bare();
        Put(sim, "supply_truck", FromHq(sim, 400, 0));
        int tank = Put(sim, "main_battle_tank", FromHq(sim, 415, 0));
        sim.State.Units[sim.UnitIndex(tank)].Ammo = 0;
        Run(sim, 10);
        Check(Get(sim, tank).Ammo > sim.StatsFor(Owners.Player).Units[Data.Unit("main_battle_tank")].AmmoCapacity - 0.01f, $"{Get(sim, tank).Ammo}");
    }

    public static void AnEmptyTankerRefillsAndComesBack()
    {
        var sim = Bare();
        Fill(sim);
        int tanker = Put(sim, "fuel_tanker", FromHq(sim, 400, 0)), tank = Put(sim, "main_battle_tank", FromHq(sim, 415, 0));
        sim.FormCompany(1, new[] { tanker, tank }, Owners.Player);
        sim.State.Units[sim.UnitIndex(tanker)].Store = 0;
        Run(sim, 1);
        Check(Get(sim, tanker).Resupplying, "didn't set off");
        Run(sim, 250);
        var u = Get(sim, tanker);
        Check(!u.Resupplying && u.Store > 140, $"resupplying {u.Resupplying}, store {u.Store:0}");
        Check(Vector2.Distance(u.Pos, Get(sim, tank).Pos) < 45, $"{Vector2.Distance(u.Pos, Get(sim, tank).Pos):0} m from its company");
    }

    public static void AnEmptyTankerNeverRefillsAtAnEntryPoint()
    {
        // The entry point is nearer and has fuel, but nothing is handed out there: the headquarters is where it goes.
        var sim = Bare();
        Fill(sim);
        var entry = sim.Hubs.First(h => h.EntryPoint == "west_road");
        Array.Fill(entry.Stock, 300);
        int tanker = Put(sim, "fuel_tanker", Open(sim, entry.Center + Vector2.Normalize(Hq(sim).Center - entry.Center) * 60));
        sim.State.Units[sim.UnitIndex(tanker)].Store = 0;
        Run(sim, 1);
        Check(Get(sim, tanker).Resupplying, "didn't set off");
        float before = Vector2.Distance(Get(sim, tanker).Pos, Hq(sim).Center);
        Run(sim, 30);
        Check(Vector2.Distance(Get(sim, tanker).Pos, Hq(sim).Center) < before - 100, "went for the entry point, not the headquarters");
    }

    public static void CompaniesLimitSupportVehicles()
    {
        var sim = Bare();
        var tankers = Enumerable.Range(0, 4).Select(k => Put(sim, "fuel_tanker", FromHq(sim, 80, k * 14))).ToList();
        var posts = Enumerable.Range(0, 2).Select(k => Put(sim, "mobile_command_post", FromHq(sim, 110, k * 14))).ToList();
        sim.FormCompany(1, tankers.Concat(posts).ToList(), Owners.Player);
        var members = sim.CompanyMembers(1, Owners.Player);
        Check(members.Count(tankers.Contains) == 3 && members.Count(posts.Contains) == 1, $"{members.Count} joined");
        Check(sim.Reinforce(1, Data.Unit("fuel_tanker"), Owners.Player) != null && sim.Reinforce(1, Data.Unit("mobile_command_post"), Owners.Player) != null, "went over the limit");
    }

    // ---- Armor ----

    public static void ArmorCutsTheDamageOfAHit()
    {
        var sim = Bare();
        Near(sim.ArmorFactor(10, 0), 0.5f, 0.001f, "armor 10 against no piercing");
        Near(sim.ArmorFactor(4, 5), 1, 0.001f, "piercing beyond the armor");
        // One shot each from a tank: into a tank's armor, and into an unarmored truck.
        foreach (var (target, expected) in new[] { ("main_battle_tank", 40f), ("supply_truck", 60f) })
        {
            var battle = Bare();
            int shooter = Put(battle, "main_battle_tank", FromHq(battle, 400, 0));
            int hit = Add(battle, target, Owners.Enemy, Get(battle, shooter).Pos + new Vector2(0, 30));
            float full = battle.StatsFor(Owners.Player).Units[Data.Unit(target)].MaxHealth;
            battle.Attack(new[] { shooter }, hit, Owners.Player);
            for (int i = 0; i < 100 && Get(battle, hit).Health >= 1; i++) battle.Tick();
            Near((1 - Get(battle, hit).Health) * full, expected, 0.5f, $"a tank's shot on a {target}");
        }
    }

    public static void EveryWeaponCanKillItsOwnKindBeforeArmorRunsItDry()
    {
        var sim = Bare();
        foreach (var def in Data.Units.Where(u => u.Weapon != null))
        {
            var s = sim.StatsFor(Owners.Player).Units[Data.Unit(def.Id)];
            float shots = MathF.Ceiling(s.MaxHealth / (s.Damage * sim.ArmorFactor(s.Armor, s.Piercing)));
            Check(shots <= s.AmmoCapacity / s.AmmoPerShot, $"{def.Id} needs {shots} shots and carries {s.AmmoCapacity / s.AmmoPerShot}");
        }
    }

    // ---- Bridges ----

    /// <summary>An empty map with a river dug across open ground and a road over it.</summary>
    static (BattleSim Sim, Bridge Bridge, int X, int Z) River()
    {
        var sim = Bare();
        var map = sim.Map;
        int x = map.StartX + 20, z = map.StartZ;
        for (int cz = z - 30; cz <= z + 30; cz++)
            for (int cx = x - 8; cx <= x + 8; cx++)
            {
                int i = map.Index(cx, cz);
                map.GroundCells[i] = (byte)(cx >= x - 2 && cx <= x + 2 ? Ground.Water : Ground.Grass);
                map.Blocked[i] = 0;
                map.SetRoad(i, RoadKind.None);
            }
        map.RebuildCosts();
        for (int cx = x - 8; cx <= x + 8; cx++) map.SetRoad(map.Index(cx, z), RoadKind.Existing);
        sim.Tick();
        return (sim, sim.BridgeAt(map.Index(x, z))!, x, z);
    }

    static void Shell(BattleSim sim, Bridge bridge, int owner)
    {
        var gun = Add(sim, "main_battle_tank", owner, sim.BridgeCenter(bridge) + new Vector2(-90, 30));
        sim.State.Units[sim.UnitIndex(gun)].Health = 100; // whatever shoots back
        bridge.Health = 0.25f; // one gun would need minutes for all of it
        Check(sim.Attack(new[] { gun }, bridge.Id, owner) == null, "the bridge can't be attacked");
        for (int i = 0; i < 1200 && !bridge.Down; i++)
        {
            sim.State.Units[sim.UnitIndex(gun)].Ammo = 12;
            sim.Tick();
        }
        Check(bridge.Down, "still standing");
        sim.State.Units[sim.UnitIndex(gun)].Health = 0; // out of the way
    }

    public static void ARoadOverWaterIsABridgeThatEitherSideCanShootDown()
    {
        foreach (int owner in new[] { Owners.Player, Owners.Enemy })
        {
            var (sim, bridge, x, z) = River();
            var map = sim.Map;
            int mid = map.Index(x, z), verge = map.Index(x, z + 1);
            Check(map.GroundAt(mid) == Ground.Water && map.Passable(mid) && map.Passable(verge), "the river isn't bridged");
            Check(sim.BridgeLength(bridge) == 5, $"{sim.BridgeLength(bridge)} cells of road on it");
            int caught = Add(sim, "recon_vehicle", owner == Owners.Player ? Owners.Enemy : Owners.Player, map.Center(mid));
            sim.State.Units[sim.UnitIndex(caught)].Health = 100; // only the fall should take it
            Shell(sim, bridge, owner);
            Check(!map.Passable(mid) && !map.Passable(verge), "still crossable");
            sim.Tick();
            Check(sim.UnitIndex(caught) < 0, "a vehicle on it stayed up in the air");
        }
    }

    public static void BridgesEndOnDryLand()
    {
        var setup = Setup("sandbox");
        int ends = 0;
        foreach (int seed in new[] { setup.Region.Seed, 11, 12, 13, 14 })
        {
            setup.Region.Seed = seed;
            var map = MapGenerator.Generate(setup.Region, Data);
            for (int c = 0; c < map.RoadCells.Length; c++)
            {
                if (map.RoadCells[c] == 0 || map.GroundAt(c) == Ground.Water) continue;
                int x = c % map.Size, z = c / map.Size;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (!map.InBounds(x + dx, z + dz)) continue;
                        int n = map.Index(x + dx, z + dz);
                        if (map.RoadCells[n] == 0 || map.GroundAt(n) != Ground.Water) continue;
                        ends++;
                        // Right across the width of the deck, where it comes ashore.
                        var across = Vector2.Normalize(new Vector2(-dz, dx));
                        for (float side = -10.5f; side <= 10.5f; side += 3.5f)
                            Check(map.HeightAt(map.Center(c) + across * side) > MapState.WaterLevel, $"seed {seed}: a bridge ends in water at {x},{z}");
                    }
            }
        }
        Check(ends > 0, "no bridges to look at");
    }

    public static void EngineersRepairAFallenBridgeWhenThereIsSteel()
    {
        var (sim, bridge, x, z) = River();
        Shell(sim, bridge, Owners.Enemy);
        int steel = Data.Good("steel");
        float cost = sim.RepairCost(bridge);
        Near(cost, 5 * Data.Rules.Bridge.RepairSteelPerCell, 0.01f, "the price of a fallen bridge");
        var hq = Hq(sim);
        hq.Stock[steel] = cost - 1;
        int engineer = Add(sim, "engineering_vehicle", Owners.Player, sim.Map.Center(sim.Map.Index(x - 4, z)));
        Check(sim.AssignBuild(new[] { engineer }, bridge.Id, Owners.Player) == null, "couldn't send an engineer");
        Run(sim, 5);
        Check(bridge.Health == 0 && sim.BridgeNeedsSteel(bridge) && hq.Stock[steel] == cost - 1, "repaired without the steel");
        hq.Stock[steel] = cost + 10;
        Run(sim, 10);
        Check(bridge.Down && bridge.Health is > 0 and < 1 && !sim.Map.Passable(sim.Map.Index(x, z)), "usable before it is finished");
        Near(hq.Stock[steel], 10, 0.01f, "steel left");
        // Saved half built, it carries on from there.
        sim = SaveGame.Read(SaveGame.Write(sim), Data);
        sim.FullCoverage = true;
        Run(sim, 15);
        bridge = sim.State.Bridges.Single(b => b.Id == bridge.Id);
        Check(!bridge.Down && bridge.Health == 1 && sim.Map.Passable(sim.Map.Index(x, z)), "not finished");
    }

    public static void ConvoysStopAtAFallenBridge()
    {
        var (sim, bridge, x, z) = River();
        var map = sim.Map;
        // A depot well beyond the river, with its road joined to the bridge and the bridge to the headquarters.
        var east = Place(sim, "depot", map.Index(x + 24, z), 40);
        sim.BuildRoad(map.Index(map.StartX, map.StartZ + 2), map.Index(x - 8, z), Owners.Player);
        sim.BuildRoad(map.Index(x + 8, z), map.Index(east.X + 1, east.Z + east.H), Owners.Player);
        foreach (int c in sim.PlannedRoad(Owners.Player)) map.SetRoad(c, RoadKind.Built);
        sim.CancelRoads(Owners.Player);
        Check(sim.RoadConnected(Hq(sim), east), "the depot isn't joined");
        Shell(sim, bridge, Owners.Enemy);
        // Another way round may exist on this map; if so it mustn't use the fallen span.
        var route = sim.RoadConnected(Hq(sim), east);
        Check(!route, "trucks can still get across");
    }

    // ---- Trees ----

    static void ClearTrees(BattleSim sim) => Array.ForEach(Enumerable.Range(0, sim.Map.GroundCells.Length).ToArray(), i =>
    {
        if (sim.Map.GroundAt(i) == Ground.Forest) sim.Map.GroundCells[i] = (byte)Ground.Grass;
    });

    /// <summary>No river, ford or woods anywhere, for what doesn't depend on where they happen to run.</summary>
    static void DryLand(BattleSim sim)
    {
        var map = sim.Map;
        ClearTrees(sim);
        for (int i = 0; i < map.GroundCells.Length; i++)
            if (map.GroundAt(i) is Ground.Water or Ground.Ford)
            {
                map.GroundCells[i] = (byte)Ground.Grass;
                map.Blocked[i] = 0;
            }
        map.RebuildCosts();
        sim.Tick();
    }

    /// <summary>Plants or clears one cell.</summary>
    static void Trees(BattleSim sim, Vector2 at, bool on = true) => sim.Map.GroundCells[sim.Map.CellAt(at)] = (byte)(on ? Ground.Forest : Ground.Grass);

    public static void TreesShortenTheDistanceAVehicleIsNoticedFrom()
    {
        var sim = Bare();
        var from = FromHq(sim, 400, 0);
        // Clear the ground along the line of sight, then add trees where each case wants them.
        for (float x = -16; x <= 260; x += 4) Trees(sim, from + new Vector2(x, 0), false);
        var target = from + new Vector2(150, 0);
        int scout = Put(sim, "main_battle_tank", from);
        int foe = Add(sim, "supply_truck", Owners.Enemy, target);
        float Share() => sim.CoverFactor(from, sim.StatsOf(Get(sim, scout)).Scouting, Get(sim, foe));
        Near(Share(), 1, 0.001f, "in the open");
        Trees(sim, from + new Vector2(80, 0));
        Near(Share(), Data.Rules.Cover.BehindTrees, 0.001f, "behind a tree line");
        Near(sim.CoverFactor(from, 1, Get(sim, foe), fromAbove: true), 1, 0.001f, "a drone looks over a tree line");
        Trees(sim, target);
        Near(Share(), Data.Rules.Cover.InTrees, 0.001f, "among trees");
        sim.StatsFor(Owners.Player).Units[Get(sim, scout).Type].Scouting = 2;
        Near(Share(), 1 - (1 - Data.Rules.Cover.InTrees) / 2, 0.001f, "with better scouting");
        sim.StatsFor(Owners.Player).Units[Get(sim, scout).Type].Scouting = 1;
        // And it matters: 150 m is inside its sight, but not when the truck is among trees.
        Check(sim.StatsOf(Get(sim, scout)).Sight is > 160 and < 300, "the case no longer fits the tank's sight");
        Run(sim, 1);
        Check(!Get(sim, foe).Spotted, "noticed among trees");
        Trees(sim, target, false);
        Trees(sim, from + new Vector2(80, 0), false);
        Run(sim, 1);
        Check(Get(sim, foe).Spotted, "not noticed in the open");
    }

    public static void MapsHaveTreeLinesAndOpenCountry()
    {
        var map = Sandbox().Map;
        int wooded = 0, thin = 0;
        for (int z = 1; z < map.Size - 1; z++)
            for (int x = 1; x < map.Size - 1; x++)
            {
                if (map.GroundAt(map.Index(x, z)) != Ground.Forest) continue;
                wooded++;
                int around = 0;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (map.GroundAt(map.Index(x + dx, z + dz)) == Ground.Forest) around++;
                if (around <= 4) thin++;
            }
        float share = wooded / (float)(map.Size * map.Size);
        Check(share is > 0.04f and < 0.25f, $"{share:P0} of the map is wooded");
        Check(thin > wooded / 4, $"only {thin} of {wooded} wooded cells are in lines or small groups");
    }

    // ---- Engineering vehicles ----

    static Building Site(BattleSim sim, string type, int nearCell)
    {
        int t = Data.Building(type);
        int spot = sim.Map.Nearest(nearCell, 40, i => sim.CheckPlacement(t, i % sim.Map.Size, i / sim.Map.Size, Owners.Player) == null);
        Check(sim.PlaceBuilding(t, spot % sim.Map.Size, spot / sim.Map.Size, Owners.Player) == null, "placing failed");
        return sim.State.Buildings[^1];
    }

    static List<int> Engineers(BattleSim sim) =>
        Enumerable.Range(0, sim.State.UnitCount).Where(i => sim.IsEngineer(sim.State.Units[i])).Select(i => sim.State.Units[i].Id).ToList();

    /// <summary>A straight road, so many cells to the south of the headquarters or east of it.</summary>
    static RoadWork Road(BattleSim sim, int x, int z, int dx, int dz)
    {
        int n = sim.Map.Size, from = HqCell(sim) + z * n + x;
        Check(sim.BuildRoad(from, from + dz * n + dx, Owners.Player) == null, "couldn't plan a road");
        return sim.Roads(Owners.Player).Last();
    }

    static int Left(BattleSim sim, RoadWork road) => sim.FindRoad(road.Id)?.Queue.Count ?? 0;

    public static void EngineersSentToOneRoadBuildThatRoadAndThenHelpWithTheNearest()
    {
        var sim = Bare();
        Fill(sim);
        var first = Road(sim, 3, 9, 12, 0);
        var second = Road(sim, 3, 15, 12, 0);
        Check(first.Id != second.Id && first.Length > 0, "not two roads of their own");
        int cells = second.Queue.Count, other = first.Queue.Count;
        int crew = Add(sim, "engineering_vehicle", Owners.Player, sim.Map.Center(second.Queue[0]));
        Check(sim.AssignBuild(new[] { crew }, second.Id, Owners.Player) == null, "couldn't send it to the second road");
        int atSecond = 0, atFirst = 0;
        for (int t = 0; t < 2.5f / BattleSim.TickSeconds; t++)
        {
            sim.Tick();
            atSecond = Math.Max(atSecond, sim.Builders(second.Id, Owners.Player));
            atFirst = Math.Max(atFirst, sim.Builders(first.Id, Owners.Player));
        }
        Check(Left(sim, second) > 0 && Left(sim, second) < cells && Left(sim, first) == other, $"second {Left(sim, second)} of {cells}, first {Left(sim, first)} of {other}");
        Check(atSecond == 1 && atFirst == 0, "counted on the wrong road");

        sim = SaveGame.Read(SaveGame.Write(sim), Data);
        Check(Get(sim, crew).BuildJob == second.Id && sim.FindRoad(second.Id) != null, "the road or the assignment was lost in the save");
        Run(sim, 60);
        Check(Left(sim, second) == 0 && Left(sim, first) == 0, $"left {Left(sim, second)} and {Left(sim, first)}");
        Check(Get(sim, crew).BuildJob == 0 && !sim.Roads(Owners.Player).Any(), "still on road work");
    }

    public static void TwoEngineersWorkOnTwoRoadsAtOnce()
    {
        var sim = Bare();
        Fill(sim);
        var first = Road(sim, 3, 9, 12, 0);
        var second = Road(sim, 3, 15, 12, 0);
        int cells = first.Queue.Count;
        int a = Add(sim, "engineering_vehicle", Owners.Player, sim.Map.Center(first.Queue[0]));
        int b = Add(sim, "engineering_vehicle", Owners.Player, sim.Map.Center(second.Queue[0]));
        // Free ones spread out by themselves, one to a road.
        Run(sim, 4);
        Check(Get(sim, a).BuildJob == first.Id && Get(sim, b).BuildJob == second.Id, $"jobs {Get(sim, a).BuildJob} and {Get(sim, b).BuildJob}");
        Check(Left(sim, first) < cells && Left(sim, second) < cells, "not both under way");

        // Calling one off leaves the other going, and its engineer goes to help there.
        int left = Left(sim, second);
        sim.CancelRoad(first.Id, Owners.Player);
        Check(sim.FindRoad(first.Id) == null && sim.FindRoad(second.Id) != null, "called off the wrong road");
        Run(sim, 3);
        Check(Left(sim, second) < left, "the other road stopped");
        Check(sim.RoadOf(Get(sim, a)) == sim.FindRoad(second.Id), "the freed engineer didn't go to the other road");
    }

    public static void ACellTwoRoadsCrossOnIsPaidForOnce()
    {
        var sim = Bare();
        Fill(sim);
        // East of the base's own road, which a plan would make use of.
        var across = Road(sim, 3, 10, 10, 0);
        var down = Road(sim, 8, 6, 0, 9);
        var shared = across.Queue.Intersect(down.Queue).ToList();
        Check(shared.Count == 1, $"{shared.Count} shared cells: each road keeps the crossing");
        var union = sim.PlannedRoad(Owners.Player);
        Check(union.Count == across.Queue.Count + down.Queue.Count - 1, "the crossing counted twice in the plan");
        Check(sim.RoadsAt(sim.Map.Center(shared[0]), Owners.Player).Count == 2, "both roads should be found at the crossing");

        float price = sim.RoadCost(across.Queue.ToArray())[Data.Good("steel")] / across.Queue.Count;
        float before = Hq(sim).Stock[Data.Good("steel")];
        foreach (var road in new[] { across, down })
            sim.AssignBuild(new[] { Add(sim, "engineering_vehicle", Owners.Player, sim.Map.Center(road.Queue[0])) }, road.Id, Owners.Player);
        int cells = union.Count;
        Run(sim, 60);
        Check(!sim.Roads(Owners.Player).Any() && union.All(c => sim.Map.RoadCells[c] != 0), "not finished");
        Near(before - Hq(sim).Stock[Data.Good("steel")], cells * price, 0.01f, "steel for the two roads");
    }

    public static void OneFreeEngineerDrivesToANewSiteAndBuildsIt()
    {
        var sim = Sandbox();
        Fill(sim);
        var site = Site(sim, "machine_shop", HqCell(sim) - 9);
        Run(sim, 1);
        Check(Engineers(sim).Count(id => Get(sim, id).BuildJob == site.Id) == 1, "not exactly one engineer sent");
        Run(sim, 90);
        Check(site.Complete, $"not built: {site.Status} {site.Progress:0.00}");
        Check(Engineers(sim).All(id => Get(sim, id).BuildJob == 0), "still on the job");
    }

    public static void ASiteWaitsForAnEngineer()
    {
        var sim = Sandbox();
        Fill(sim);
        sim.MoveUnits(Engineers(sim), FromHq(sim, 300, 0), Owners.Player);
        Run(sim, 60);
        // Ordered away, they pick up what is placed from now on, so hold them with a second order.
        var site = Site(sim, "machine_shop", HqCell(sim) - 9);
        var ids = Engineers(sim);
        sim.MoveUnits(ids, FromHq(sim, 300, 0), Owners.Player);
        Run(sim, 60);
        Check(site.Progress == 0 && site.Status == BuildingStatus.WaitingForEngineer, $"{site.Status} {site.Progress:0.00}");
        Check(sim.AssignBuild(ids, site.Id, Owners.Player) == null, "couldn't assign");
        Run(sim, 90);
        Check(site.Complete, $"not built: {site.Status} {site.Progress:0.00}");
    }

    public static void MoreEngineersBuildFaster()
    {
        float Progress(int engineers)
        {
            var sim = Sandbox();
            Fill(sim);
            var site = Site(sim, "vehicle_plant", HqCell(sim) - 9);
            sim.MoveUnits(Engineers(sim), FromHq(sim, 300, 0), Owners.Player);
            for (int i = 0; i < engineers; i++)
            {
                int id = Add(sim, "engineering_vehicle", Owners.Player, sim.Map.Center(sim.Map.Index(site.X - 1, site.Z + i)));
                sim.AssignBuild(new[] { id }, site.Id, Owners.Player);
            }
            Run(sim, 10);
            return site.Progress;
        }
        float one = Progress(1), two = Progress(2);
        Check(one > 0 && two > one * 1.8f, $"one {one}, two {two}");
    }

    public static void HeadquartersCanBuildAnEngineer()
    {
        var sim = Sandbox();
        Fill(sim);
        int before = Engineers(sim).Count;
        Check(sim.QueueUnit(Hq(sim).Id, Data.Unit("engineering_vehicle"), Owners.Player) == null, "couldn't queue");
        Run(sim, 30);
        Check(Engineers(sim).Count == before + 1, "not built");
    }

    // ---- Repairs ----

    /// <summary>A finished building that has been knocked about.</summary>
    static Building Damaged(BattleSim sim, string type, float health, int nearCell)
    {
        var b = Site(sim, type, nearCell);
        b.Complete = true;
        b.Progress = 1;
        b.Health = health;
        return b;
    }

    static int Repairer(BattleSim sim, Building b)
    {
        int id = Add(sim, "engineering_vehicle", Owners.Player, Beside(sim, b));
        Check(sim.AssignBuild(new[] { id }, b.Id, Owners.Player) == null, "couldn't send it to repair");
        return id;
    }

    // ---- Vehicle repairs ----

    /// <summary>A Vehicle Repair Depot beside the headquarters, already standing.</summary>
    static Building Depot(BattleSim sim) => Damaged(sim, "vehicle_repair_depot", 1, HqCell(sim) - 9);

    static int Damage(BattleSim sim, string type, float health, Vector2 at)
    {
        int id = Add(sim, type, Owners.Player, at);
        sim.State.Units[sim.UnitIndex(id)].Health = health;
        return id;
    }

    public static void AVehicleRepairDepotWorksOnTwoVehiclesAndAThirdWaits()
    {
        var sim = Bare();
        Fill(sim);
        var depot = Depot(sim);
        var tanks = Enumerable.Range(0, 3).Select(i => Damage(sim, "main_battle_tank", 0.5f, Beside(sim, depot) + new Vector2(0, i * 8 - 8))).ToList();
        Run(sim, 8);
        Check(tanks.All(id => Get(sim, id).RepairAt == depot.Id) && sim.AtDepot(depot).Count == 3, $"all three should have come: {sim.AtDepot(depot).Count}");
        var working = sim.AtDepot(depot).Take(2).ToList();
        int third = sim.AtDepot(depot)[2];
        Check(working.All(id => Get(sim, id).Health > 0.55f) && Get(sim, third).Health == 0.5f && depot.Status == BuildingStatus.Working,
            $"two at once: {string.Join(' ', tanks.Select(id => Get(sim, id).Health))}");
        sim = SaveGame.Read(SaveGame.Write(sim), Data);
        Check(sim.AtDepot(sim.FindBuilding(depot.Id)!).SequenceEqual(working.Append(third)), "the save forgot who was in the bays");
        Run(sim, 40);
        Check(tanks.All(id => Get(sim, id).Health == 1 && Get(sim, id).RepairAt == 0), "not all whole and gone");
    }

    public static void AVehicleRepairTakesHalfTheVehiclesPriceAndAThirdOfItsFieldTime()
    {
        foreach (var (type, health, seconds, steel, parts) in new[] { ("main_battle_tank", 0.25f, 30f, 15f, 7.5f), ("armed_robot", 0.5f, 6.7f, 1.25f, 1.5f) })
        {
            var sim = Bare();
            Fill(sim);
            var depot = Depot(sim);
            int st = Data.Good("steel"), pa = Data.Good("parts");
            (float, float) Stored() => (Hq(sim).Stock[st] + depot.Stock[st], Hq(sim).Stock[pa] + depot.Stock[pa]);
            var before = Stored();
            int id = Damage(sim, type, health, Beside(sim, depot));
            Run(sim, seconds - 1);
            Check(Get(sim, id).Health < 1, $"{type}: whole too soon");
            Run(sim, 2.5f);
            Check(Get(sim, id).Health == 1, $"{type}: not whole after {seconds} s: {Get(sim, id).Health}");
            var after = Stored();
            Near(before.Item1 - after.Item1, steel, 0.05f, $"{type}: steel");
            Near(before.Item2 - after.Item2, parts, 0.05f, $"{type}: parts");
        }
    }

    public static void AVehicleRepairStopsWithoutSteelOrPartsAndLeavesWhatTheBaseKeeps()
    {
        var sim = Bare();
        Fill(sim);
        int st = Data.Good("steel"), pa = Data.Good("parts");
        var depot = Depot(sim);
        Hq(sim).Stock[st] = 600;
        Hq(sim).Stock[pa] = 0;
        sim.SetMinimum(Hq(sim).Id, st, 580, Owners.Player);
        Run(sim, 30);
        Near(depot.Stock[st], 20, 0.01f, "it should draw only the steel above what the base keeps");
        Near(Hq(sim).Stock[st], 580, 0.01f, "the base's minimum");
        int tank = Damage(sim, "main_battle_tank", 0.5f, Beside(sim, depot));
        Check(sim.SendToRepair(new[] { tank }, depot.Id, Owners.Player) == null, "couldn't send it");
        Run(sim, 5);
        Check(Get(sim, tank).Health == 0.5f && depot.Status == BuildingStatus.MissingInputs, $"no parts: {Get(sim, tank).Health}, {depot.Status}");
        Hq(sim).Stock[pa] = 2;
        Run(sim, 20);
        float health = Get(sim, tank).Health;
        // 2 parts of the 10 a whole tank takes.
        Near(health, 0.7f, 0.01f, "repaired as far as the parts went");
        Check(depot.Status == BuildingStatus.MissingInputs, $"{depot.Status}");
    }

    public static void OnlyIdleVehiclesInTheBasesReachGoForRepairByThemselves()
    {
        var sim = Bare();
        Fill(sim);
        var depot = Depot(sim);
        var home = FromHq(sim, 60, 40);
        int near = Damage(sim, "recon_vehicle", 0.5f, home), far = Damage(sim, "recon_vehicle", 0.5f, FromHq(sim, 320, 0));
        int moving = Damage(sim, "recon_vehicle", 0.5f, FromHq(sim, 70, -40)), fought = Damage(sim, "recon_vehicle", 0.5f, FromHq(sim, 50, -50));
        sim.MoveUnits(new[] { moving }, FromHq(sim, 320, -80), Owners.Player);
        sim.State.Units[sim.UnitIndex(fought)].LastFight = sim.State.Tick + 1;
        Run(sim, 1);
        Check(Get(sim, near).RepairAt == depot.Id, "an idle one in reach should go");
        Check(Get(sim, far).RepairAt == 0 && Get(sim, moving).RepairAt == 0 && Get(sim, fought).RepairAt == 0, "one far off, one under orders and one just in a fight stay");
        Run(sim, 40);
        Check(Get(sim, near).Health == 1 && Vector2.Distance(Get(sim, near).Pos, home) < 12, $"it should be whole and back where it stood ({Vector2.Distance(Get(sim, near).Pos, home):0} m off)");

        // The player can send one from anywhere, and an order in the middle of a repair takes it away for good.
        Check(sim.SendToRepair(new[] { far }, depot.Id, Owners.Player) == null, "couldn't send the far one");
        Run(sim, 40);
        Check(Get(sim, far).Health > 0.5f && Get(sim, far).Health < 1 || Get(sim, far).Health == 1, $"the far one never arrived: {Get(sim, far).Health}");
        sim.State.Units[sim.UnitIndex(near)].Health = 0.5f;
        Run(sim, 4);
        Check(Get(sim, near).RepairAt == depot.Id, "damaged again, it should go again");
        var spot = FromHq(sim, 90, 50);
        sim.MoveUnits(new[] { near }, spot, Owners.Player);
        Run(sim, 30);
        Check(Get(sim, near) is { RepairAt: 0, Health: < 1 } && Vector2.Distance(Get(sim, near).Pos, spot) < 20, "it should stay where it was ordered");
    }

    public static void NobodyLeavesACompanyMarchForRepairAndItsVehiclesGoAfterIt()
    {
        var sim = Bare();
        Fill(sim);
        var depot = Depot(sim);
        int near = Damage(sim, "recon_vehicle", 0.5f, FromHq(sim, 100, 0)), far = Add(sim, "recon_vehicle", Owners.Player, FromHq(sim, 260, 0));
        Check(sim.AddToCompany(1, new[] { near, far }, Owners.Player) == null, "couldn't form a company");
        sim.MoveUnits(new[] { near, far }, FromHq(sim, 90, 20), Owners.Player);
        for (int t = 0; t < 600 && Get(sim, far).Mode == UnitMode.Moving; t++)
        {
            sim.Tick();
            Check(Get(sim, far).Mode != UnitMode.Moving || Get(sim, near).RepairAt == 0, "it left while the others were still on the march");
        }
        Run(sim, 2);
        Check(Get(sim, near).RepairAt == depot.Id, "once the march is over it should go");
    }

    public static void RepairDepotsLeaveTrucksOnSupplyLinesAloneAndRepairIdleOnes()
    {
        var sim = Bare();
        Fill(sim);
        var depot = Depot(sim);
        int idle = Data.Unit("cargo_truck");
        Check(sim.QueueUnit(Hq(sim).Id, idle, Owners.Player) == null && sim.QueueUnit(Hq(sim).Id, idle, Owners.Player) == null, "couldn't build trucks");
        Run(sim, 30);
        var trucks = Enumerable.Range(0, sim.State.UnitCount).Where(i => sim.State.Units[i].Type == idle).Select(i => sim.State.Units[i].Id).ToList();
        var mine = RemoteSite(sim, "iron_mine");
        Run(sim, 5);
        int busy = trucks.First(id => Get(sim, id).Route != 0), spare = trucks.FirstOrDefault(id => Get(sim, id).Route == 0);
        Check(spare != 0, "both trucks are on lines");
        sim.State.Units[sim.UnitIndex(busy)].Health = 0.5f;
        sim.State.Units[sim.UnitIndex(spare)].Health = 0.5f;
        Run(sim, 2);
        Check(Get(sim, spare) is { Mode: not UnitMode.Docked } && Get(sim, spare).RepairAt == depot.Id, "the idle truck should come out to be repaired");
        Check(Get(sim, busy).RepairAt == 0, "a truck on a line was taken off it");
        Check(sim.SendToRepair(new[] { busy }, depot.Id, Owners.Player) != null, "and it can't be sent either");
        Run(sim, 60);
        Check(Get(sim, spare) is { Health: 1, RepairAt: 0, Mode: UnitMode.Docked }, $"whole and back inside: {Get(sim, spare).Health} {Get(sim, spare).Mode}");
    }

    // ---- Field maintenance ----

    const string Fmv = "field_maintenance_vehicle";

    public static void FieldMaintenanceRepairsOneVehicleAtATimeTheWorstFirstAndStopsAtThreeQuarters()
    {
        var sim = Bare();
        var at = FromHq(sim, 400, 0);
        int fmv = Damage(sim, Fmv, 0.5f, at);
        int worst = Damage(sim, "main_battle_tank", 0.25f, at + new Vector2(20, 0)), other = Damage(sim, "main_battle_tank", 0.5f, at + new Vector2(-20, 0));
        int fine = Damage(sim, "main_battle_tank", 0.8f, at + new Vector2(0, 20)), far = Damage(sim, "main_battle_tank", 0.2f, at + new Vector2(0, -60));
        Run(sim, 10);
        Check(Get(sim, worst).Health > 0.3f && Get(sim, other).Health == 0.5f && Get(sim, fmv).Serving && Get(sim, fmv).Patient == worst,
            $"the worst first, one at a time: {Get(sim, worst).Health}, {Get(sim, other).Health}");
        sim = SaveGame.Read(SaveGame.Write(sim), Data);
        Check(Get(sim, fmv) is { Store2: > 0 } u && u.Patient == worst, "the save forgot the repair");
        // 60 s for half a tank, then 30 s for a quarter of one.
        Run(sim, 49);
        Check(Get(sim, worst).Health < 0.75f, "a tank was repaired too fast");
        Run(sim, 33);
        Check(Get(sim, worst).Health == 0.75f && Get(sim, other).Health == 0.75f, $"not to three quarters: {Get(sim, worst).Health}, {Get(sim, other).Health}");
        Run(sim, 5);
        Check(Get(sim, fine).Health == 0.8f && Get(sim, far).Health == 0.2f && Get(sim, fmv) is { Health: 0.5f, Serving: false },
            "it repaired one above the limit, one out of reach or itself");
        // Half the price of 75% of a tank: 15 steel and 7.5 parts.
        Near(Get(sim, fmv).Store, 15, 0.05f, "steel left");
        Near(Get(sim, fmv).Store2, 17.5f, 0.05f, "parts left");
    }

    public static void FieldMaintenanceTakesLongerOverATankThanARobotAndOnlyWhileBothStandStill()
    {
        float Gained(string type, Action<BattleSim, int, int>? then = null)
        {
            var sim = Bare();
            var at = FromHq(sim, 400, 0);
            int fmv = Put(sim, Fmv, at), id = Damage(sim, type, 0.25f, at + new Vector2(20, 0));
            then?.Invoke(sim, fmv, id);
            Run(sim, 2);
            return Get(sim, id).Health - 0.25f;
        }
        float tank = Gained("main_battle_tank"), robot = Gained("armed_robot");
        Near(tank, 2 / 120f, 0.001f, "a tank in 2 s");
        Near(robot, 2 / 40f, 0.001f, "a robot in 2 s");
        Near(Gained("main_battle_tank", (sim, fmv, id) => sim.MoveUnits(new[] { id }, FromHq(sim, 700, 0), Owners.Player)), 0, 0.001f, "the vehicle driving");
        Near(Gained("main_battle_tank", (sim, fmv, id) => sim.MoveUnits(new[] { fmv }, FromHq(sim, 700, 0), Owners.Player)), 0, 0.001f, "the maintenance vehicle driving");
        Near(Gained("main_battle_tank", (sim, fmv, id) => sim.State.Units[sim.UnitIndex(id)].LastFight = sim.State.Tick + 1), 0, 0.001f, "just in a fight");
        // One standing at a Vehicle Repair Depot is left to it, though this one has nothing to work with.
        var bay = Bare();
        var depot = Depot(bay);
        Array.Fill(Hq(bay).Stock, 0);
        int tankAt = Damage(bay, "main_battle_tank", 0.25f, Beside(bay, depot));
        Check(bay.SendToRepair(new[] { tankAt }, depot.Id, Owners.Player) == null, "couldn't send it");
        Put(bay, Fmv, Get(bay, tankAt).Pos + new Vector2(0, 15));
        Run(bay, 5);
        Check(Get(bay, tankAt) is { Health: 0.25f, RepairAt: > 0 }, $"it was taken from the depot: {Get(bay, tankAt).Health}");
    }

    public static void AFieldMaintenanceVehicleToldToRepairAVehicleStopsBesideItAndStaysUntilItIsDone()
    {
        var sim = Bare();
        var at = FromHq(sim, 580, 0); // open ground, past the water
        int fmv = Put(sim, Fmv, at), second = Put(sim, Fmv, at + new Vector2(-10, 60)), tank = Damage(sim, "main_battle_tank", 0.5f, at + new Vector2(80, 0));
        int worse = Damage(sim, "main_battle_tank", 0.2f, at + new Vector2(80, 20));
        var stood = Get(sim, tank).Pos;
        var other = Get(sim, second).Pos;
        Check(sim.RepairInField(new[] { second, fmv }, tank, Owners.Player) == null, "the order was refused");
        Check(Get(sim, fmv).RepairOrder == tank && Get(sim, second).RepairOrder == 0, "the nearest should go, and only that one");
        Until(sim, () => Get(sim, fmv).Serving, 60, "it never began");
        Check(Get(sim, fmv).Patient == tank && Get(sim, worse).Health == 0.2f, "it took another, worse damaged one");
        Check(Vector2.Distance(Get(sim, tank).Pos, stood) < 0.1f && Vector2.Distance(Get(sim, fmv).Pos, stood) > 15, "it drove into the tank");
        sim = SaveGame.Read(SaveGame.Write(sim), Data);
        // The tank drives off: it follows.
        sim.MoveUnits(new[] { tank }, stood + new Vector2(60, 60), Owners.Player);
        Run(sim, 5);
        Until(sim, () => Get(sim, tank).Health == 0.75f, 120, "it didn't follow and finish");
        Run(sim, 1);
        Check(Get(sim, fmv).RepairOrder == 0 && Vector2.Distance(Get(sim, second).Pos, other) < 1, "the order isn't over, or the other one went too");

        // After a fight it waits beside it, and any other order ends the repair.
        sim.State.Units[sim.UnitIndex(tank)].Health = 0.3f;
        sim.State.Units[sim.UnitIndex(tank)].LastFight = sim.State.Tick + 1;
        Check(sim.RepairInField(new[] { fmv }, tank, Owners.Player) == null, "refused after a fight");
        Run(sim, 5);
        Check(Get(sim, tank).Health == 0.3f && Get(sim, fmv).RepairOrder == tank, "it should wait for the fight to be over");
        Until(sim, () => Get(sim, fmv).Serving, 20, "it didn't begin after the fight");
        sim.MoveUnits(new[] { fmv }, at, Owners.Player);
        Check(Get(sim, fmv).RepairOrder == 0, "a move should end it");
        // Refusals say why.
        sim.State.Units[sim.UnitIndex(tank)].Health = 0.8f;
        Check(sim.RepairInField(new[] { fmv }, tank, Owners.Player) is { } high && high.Contains("75%"), "above the limit it should say so");
        Check(sim.RepairInField(new[] { fmv }, fmv, Owners.Player) != null, "it can't repair itself");
        // Empty, with nowhere to fill up.
        sim.State.Units[sim.UnitIndex(tank)].Health = 0.3f;
        Array.Fill(Hq(sim).Stock, 0);
        ref var empty = ref sim.State.Units[sim.UnitIndex(fmv)];
        empty.Store = empty.Store2 = 0;
        Check(sim.RepairInField(new[] { fmv }, tank, Owners.Player) is { } none && none.Contains("out of steel"), "without anything to work with it should say so");
    }

    public static void AnEmptyFieldMaintenanceVehicleToldToRepairFillsUpFirst()
    {
        var sim = Bare();
        var hq = Hq(sim);
        hq.Stock[Data.Good("steel")] = hq.Stock[Data.Good("parts")] = 200;
        var at = FromHq(sim, 400, 0);
        int fmv = Put(sim, Fmv, at), tank = Damage(sim, "main_battle_tank", 0.3f, at + new Vector2(150, 0));
        ref var u = ref sim.State.Units[sim.UnitIndex(fmv)];
        u.Store = u.Store2 = 0;
        Check(sim.RepairInField(new[] { fmv }, tank, Owners.Player) == null, "the order was refused");
        Until(sim, () => Get(sim, fmv).Resupplying, 10, "it didn't go to fill up");
        Until(sim, () => Get(sim, tank).Health == 0.75f, 400, "it didn't come back and repair it");
    }

    public static void AFieldMaintenanceVehicleOutOfPartsRefillsAtABaseWithBothAndGoesBack()
    {
        var sim = Bare();
        Fill(sim);
        int parts = Data.Good("parts"), steel = Data.Good("steel");
        var at = FromHq(sim, 400, 0);
        int fmv = Put(sim, Fmv, at);
        sim.State.Units[sim.UnitIndex(fmv)].Store2 = 0;
        Hq(sim).Stock[parts] = 0;
        Run(sim, 5);
        Check(Get(sim, fmv) is { Resupplying: false, Mode: UnitMode.Idle } && !sim.CanRefill(Get(sim, fmv)) && sim.TenderEmpty(Get(sim, fmv)),
            "no base has both, so it should wait where it is");
        Hq(sim).Stock[parts] = 100;
        Hq(sim).Stock[steel] = 100;
        Run(sim, 1);
        Check(Get(sim, fmv).Resupplying, "didn't set off");
        Run(sim, 150);
        var u = Get(sim, fmv);
        Check(!u.Resupplying && u.Store == 30 && u.Store2 == 25, $"resupplying {u.Resupplying}, {u.Store:0} steel and {u.Store2:0} parts");
        Check(Vector2.Distance(u.Pos, at) < 30, $"{Vector2.Distance(u.Pos, at):0} m from its place");
        Near(100 - Hq(sim).Stock[parts], 25, 0.05f, "parts taken from the base");
        Near(Hq(sim).Stock[steel], 100, 0.05f, "it had its steel already");
    }

    public static void ACompanyHasAtMostTwoFieldMaintenanceVehiclesAndTheyStayOffItsSupplyLine()
    {
        var sim = Bare();
        Fill(sim);
        var kits = Enumerable.Range(0, 3).Select(k => Put(sim, Fmv, FromHq(sim, 350, k * 14))).ToList();
        int tank = Put(sim, "main_battle_tank", FromHq(sim, 380, 0)), truck = Put(sim, "supply_truck", FromHq(sim, 380, 20));
        sim.FormCompany(1, kits.Append(tank).Append(truck).ToList(), Owners.Player);
        Check(sim.CompanyMembers(1, Owners.Player).Count(kits.Contains) == 2, "went over the limit");
        Check(sim.Reinforce(1, Data.Unit(Fmv), Owners.Player) != null, "a third joined");
        Run(sim, 2);
        var line = sim.CompanyLine(1)!;
        Check(!sim.Carries(line, Data.Unit(Fmv)) && !sim.ConvoyTypes(line).Contains(Data.Unit(Fmv)), "it was offered for the company's convoy");
        Check(sim.SetDesign(line.Id, Data.Unit(Fmv), 1, Owners.Player) != null, "and it can't be put there");
    }

    // ---- Fetching supplies ----

    /// <summary>A company far from any base: tanks in a row across, and a support vehicle some way behind them.</summary>
    static (BattleSim Sim, List<int> Tanks, int Tender) Front(string tender, int tanks = 4, float behind = 80)
    {
        var sim = Bare();
        var at = Field(sim);
        var ids = Enumerable.Range(0, tanks).Select(k => Add(sim, "main_battle_tank", Owners.Player, at + new Vector2(0, k * 16 - tanks * 8))).ToList();
        int support = Add(sim, tender, Owners.Player, at - new Vector2(behind, 0));
        sim.FormCompany(1, ids.Append(support).ToList(), Owners.Player);
        return (sim, ids, support);
    }

    /// <summary>The middle of a stretch of open, dry ground, clear of every base.</summary>
    static Vector2 Field(BattleSim sim)
    {
        bool Clear(int cell)
        {
            var p = sim.Map.Center(cell);
            if (sim.Hubs.Any(h => Vector2.Distance(h.Center, p) < 400)) return false;
            for (int x = -260; x <= 300; x += 20)
                for (int z = -100; z <= 100; z += 20)
                {
                    var q = p + new Vector2(x, z);
                    if (q.X < 8 || q.Y < 8 || q.X > sim.Map.WorldSize - 8 || q.Y > sim.Map.WorldSize - 8 || !sim.Map.PassableAt(q)) return false;
                }
            return true;
        }
        int spot = sim.Map.Nearest(sim.Map.CellAt(new Vector2(sim.Map.WorldSize / 2)), sim.Map.Size, Clear);
        Check(spot >= 0, "no open field on the map");
        return sim.Map.Center(spot);
    }

    static ref Unit Ref(BattleSim sim, int id) => ref sim.State.Units[sim.UnitIndex(id)];
    static void SetShare(BattleSim sim, int id, SupplyNeed need, float share)
    {
        ref var u = ref Ref(sim, id);
        if (need == SupplyNeed.Fuel) u.Fuel = share * sim.StatsOf(u).FuelCapacity;
        else if (need == SupplyNeed.Ammunition) u.Ammo = share * sim.StatsOf(u).AmmoCapacity;
        else u.Health = share;
    }

    public static void VehiclesFetchBelowHalfAndInAFightOnlyWhenNearlyOut()
    {
        foreach (var (tender, need, low) in new[] { ("fuel_tanker", SupplyNeed.Fuel, 0.25f), ("supply_truck", SupplyNeed.Ammunition, 0.25f), (Fmv, SupplyNeed.Repair, 0.35f) })
            foreach (var (fighting, below) in new[] { (false, 0.5f), (true, low) })
                foreach (float off in new[] { 0.03f, -0.03f })
                {
                    var (sim, tanks, support) = Front(tender);
                    SetShare(sim, tanks[1], need, below + off);
                    if (fighting) Ref(sim, tanks[1]).LastFight = sim.State.Tick + 1;
                    Run(sim, 1);
                    var u = Get(sim, tanks[1]);
                    bool goes = u.SupplyNeed == need && u.SupplyFrom == support && u.Mode == UnitMode.Moving;
                    Check(goes == off < 0, $"{need} at {below + off:0.00}, fighting {fighting}: {(goes ? "went" : "stayed")}");
                    Check(tanks.Where(t => t != tanks[1]).Append(support).All(t => Get(sim, t).Mode == UnitMode.Idle), "somebody else moved");
                }
    }

    public static void AVehicleFetchesWhatItIsShortOfAndGoesBackToItsPlace()
    {
        foreach (var (tender, need, full) in new[] { ("fuel_tanker", SupplyNeed.Fuel, 0.9f), ("supply_truck", SupplyNeed.Ammunition, 0.95f), (Fmv, SupplyNeed.Repair, 0.7499f) })
        {
            var (sim, tanks, support) = Front(tender);
            Vector2 place = Get(sim, tanks[0]).Pos, stands = Get(sim, support).Pos;
            SetShare(sim, tanks[0], need, 0.3f);
            Run(sim, 5);
            // In the middle of a trip, a save remembers all of it.
            sim = SaveGame.Read(SaveGame.Write(sim), Data);
            sim.FullCoverage = true;
            Check(Get(sim, tanks[0]).SupplyFrom == support, $"{need}: the save forgot the trip");
            Run(sim, 95);
            var u = Get(sim, tanks[0]);
            float share = need switch { SupplyNeed.Fuel => sim.FuelShare(u), SupplyNeed.Ammunition => sim.AmmoShare(u), _ => u.Health };
            Check(share >= full, $"{need}: only at {share:0.00}");
            Check(u.SupplyNeed == SupplyNeed.None && u.Mode == UnitMode.Idle && Vector2.Distance(u.Pos, place) < 5, $"{need}: {Vector2.Distance(u.Pos, place):0} m from its place, {u.Mode}");
            Check(Vector2.Distance(Get(sim, support).Pos, stands) < 5, $"{need}: the support vehicle moved");
        }

        // Short of two things, it gets both on the one trip.
        var (both, pair, tanker) = Front("fuel_tanker");
        int truck = Add(both, "supply_truck", Owners.Player, Get(both, tanker).Pos - new Vector2(60, 0));
        both.JoinCompany(truck, 1, Owners.Player);
        SetShare(both, pair[0], SupplyNeed.Fuel, 0.2f);
        SetShare(both, pair[0], SupplyNeed.Ammunition, 0.3f);
        var home = Get(both, pair[0]).Pos;
        bool returned = false;
        for (int t = 0; t < 900 && Get(both, pair[0]) is var u && (t < 10 || u.SupplyNeed != SupplyNeed.None); t++)
        {
            both.Tick();
            if (both.ReturnsFromSupply(Get(both, pair[0])))
            {
                if (!returned) Check(both.FuelShare(Get(both, pair[0])) > 0.9f && both.AmmoShare(Get(both, pair[0])) >= 0.95f, "it set off home with only one of the two");
                returned = true;
            }
        }
        Check(returned && Vector2.Distance(Get(both, pair[0]).Pos, home) < 5, "it never came back");
    }

    public static void AtMostAQuarterOfACompanyFetchesAtOnce()
    {
        // Eight tanks and four others: a quarter of the twelve would be three, but of the tanks no more than two.
        var (sim, tanks, tanker) = Front("fuel_tanker", 8);
        var others = Enumerable.Range(0, 3).Select(k => Add(sim, "engineering_vehicle", Owners.Player, Get(sim, tanker).Pos - new Vector2(30, k * 14))).ToList();
        foreach (int id in others) sim.JoinCompany(id, 1, Owners.Player);
        foreach (int id in tanks) SetShare(sim, id, SupplyNeed.Fuel, 0.3f + 0.01f * tanks.IndexOf(id));
        SetShare(sim, tanks[5], SupplyNeed.Fuel, 0.1f);
        int most = 0;
        for (int t = 0; t < 3000; t++)
        {
            sim.Tick();
            var away = tanks.Where(id => Get(sim, id).SupplyNeed != SupplyNeed.None).ToList();
            most = Math.Max(most, away.Count);
            Check(away.Count <= 2, $"{away.Count} of 8 tanks away at once");
            if (t == 10) Check(away.Order().SequenceEqual(new[] { tanks[0], tanks[5] }), "those worst off should go first");
        }
        Check(most == 2 && tanks.All(id => sim.FuelShare(Get(sim, id)) > 0.5f && Get(sim, id).SupplyNeed == SupplyNeed.None), "not everyone got their fuel in turn");

        // One of two may still go.
        var (small, pair, _) = Front("fuel_tanker", 2);
        foreach (int id in pair) SetShare(small, id, SupplyNeed.Fuel, 0.3f);
        Run(small, 1);
        Check(pair.Count(id => Get(small, id).SupplyNeed != SupplyNeed.None) == 1, "one at a time of a small company");
    }

    public static void AnOrderEndsAFetchAndASingleVehicleIsNotSentOutAgain()
    {
        var (sim, tanks, _) = Front("fuel_tanker");
        SetShare(sim, tanks[0], SupplyNeed.Fuel, 0.3f);
        Run(sim, 3);
        Check(Get(sim, tanks[0]).SupplyNeed == SupplyNeed.Fuel, "it didn't go");
        sim.StopUnits(new[] { tanks[0] }, Owners.Player);
        var at = Get(sim, tanks[0]).Pos;
        Run(sim, 10);
        Check(Get(sim, tanks[0]).SupplyNeed == SupplyNeed.None && Vector2.Distance(Get(sim, tanks[0]).Pos, at) < 10, "told to stop, it went on, or set off again");
        // Its company marches: from the next place it may go again.
        var target = at + new Vector2(150, 0);
        sim.MoveUnits(tanks, target, Owners.Player);
        for (int t = 0; t < 900 && tanks.Any(id => Get(sim, id).Mode == UnitMode.Moving && Get(sim, id).SupplyNeed == SupplyNeed.None); t++)
        {
            sim.Tick();
            Check(Get(sim, tanks[0]).SupplyNeed == SupplyNeed.None || tanks.Skip(1).All(id => Get(sim, id).Mode != UnitMode.Moving), "it left a march");
        }
        Run(sim, 2);
        Check(Get(sim, tanks[0]).SupplyNeed == SupplyNeed.Fuel, "after the march it should go");

        // An attack order takes it straight back into the fight.
        int foe = Add(sim, "main_battle_tank", Owners.Enemy, target + new Vector2(120, 0));
        Run(sim, 0.6f);
        Check(sim.Attack(new[] { tanks[0] }, foe, Owners.Player) == null && Get(sim, tanks[0]) is { SupplyNeed: SupplyNeed.None, Order: UnitOrder.Attack }, "the attack order didn't end the trip");
    }

    public static void NobodyFetchesOnAMarchOrDuringAnAttackMove()
    {
        var (sim, tanks, tanker) = Front("fuel_tanker");
        foreach (int id in tanks.Take(2)) SetShare(sim, id, SupplyNeed.Fuel, 0.2f);
        // The tanker is left behind, so that it can't reach them as they go.
        sim.AttackMove(tanks, Get(sim, tanks[0]).Pos + new Vector2(200, 0), Owners.Player);
        for (int t = 0; t < 900 && tanks.Any(id => Get(sim, id).Mode == UnitMode.Moving); t++)
        {
            Check(tanks.All(id => Get(sim, id).SupplyNeed == SupplyNeed.None), "one left the march");
            sim.Tick();
        }
        Run(sim, 1);
        Check(tanks.Count(id => Get(sim, id).SupplyNeed != SupplyNeed.None) == 1, "once it is over, one should go");
    }

    public static void NobodyDrivesToASupportVehicleThatIsEmptyOrAwayToRefill()
    {
        var (sim, tanks, tanker) = Front("fuel_tanker");
        Fill(sim);
        SetShare(sim, tanks[0], SupplyNeed.Fuel, 0.3f);
        Run(sim, 2);
        Check(Get(sim, tanks[0]).SupplyFrom == tanker, "it didn't go");
        Vector2 place = Get(sim, tanks[0]).Home, stands = Get(sim, tanker).Pos;
        // It runs dry with a vehicle on the way to it.
        Ref(sim, tanker).Store = 0;
        Run(sim, 1);
        Check(Get(sim, tanker).Resupplying && Get(sim, tanks[0]).SupplyFrom == 0, "the tank still follows a tanker that has gone to refill");
        Run(sim, 20);
        Check(Get(sim, tanker).Resupplying && Get(sim, tanks[0]) is { SupplyNeed: SupplyNeed.None, Mode: UnitMode.Idle } u && Vector2.Distance(u.Pos, place) < 5, "it should wait in its place");
        // Full again, the tanker takes up its own place behind the line, not one in the middle of it, and the tank comes.
        for (int t = 0; t < 6000 && (Get(sim, tanker).Resupplying || Get(sim, tanker).Mode != UnitMode.Idle); t++) sim.Tick();
        Check(Get(sim, tanker).Store > 100 && Vector2.Distance(Get(sim, tanker).Pos, stands) < 10, $"the tanker came back {Vector2.Distance(Get(sim, tanker).Pos, stands):0} m from its place with {Get(sim, tanker).Store:0}");
        Run(sim, 40);
        Check(sim.FuelShare(Get(sim, tanks[0])) > 0.9f, "the tank never got its fuel");
        // A support vehicle that needs something itself, with somebody coming to it, stays where it is.
        var (two, row, truck) = Front("supply_truck");
        int fuel = Add(two, "fuel_tanker", Owners.Player, Get(two, truck).Pos - new Vector2(90, 0));
        two.JoinCompany(fuel, 1, Owners.Player);
        SetShare(two, row[0], SupplyNeed.Ammunition, 0.3f);
        Run(two, 1);
        SetShare(two, truck, SupplyNeed.Fuel, 0.3f);
        for (int t = 0; t < 1200 && Get(two, row[0]).SupplyNeed != SupplyNeed.None; t++)
        {
            Check(Get(two, row[0]).SupplyFrom == 0 || Get(two, truck).SupplyNeed == SupplyNeed.None, "the supply truck drove off with a tank on its way to it");
            two.Tick();
        }
        Run(two, 60);
        Check(two.AmmoShare(Get(two, row[0])) >= 0.95f && two.FuelShare(Get(two, truck)) > 0.8f, "both should have what they needed in the end");
    }

    public static void ABadlyHitVehicleGoesBehindTheMaintenanceVehicleOutOfTheFight()
    {
        // The enemy's shots reach the tanks but not the ground behind the maintenance vehicle.
        var (sim, tanks, fmv) = Front(Fmv);
        var place = Get(sim, tanks[0]).Pos;
        int foe = Add(sim, "main_battle_tank", Owners.Enemy, place + new Vector2(190, 0));
        sim.NoDeaths = true;
        Ref(sim, foe).Health = 1;
        SetShare(sim, tanks[0], SupplyNeed.Repair, 0.3f);
        Ref(sim, tanks[0]).LastFight = sim.State.Tick + 1;
        Run(sim, 45);
        var u = Get(sim, tanks[0]);
        Check(u.SupplyFrom == fmv && u.Health > 0.36f, $"not being repaired: {u.Health:0.00}, {u.SupplyNeed} {u.Mode}");
        Check(Vector2.Distance(u.Pos, Get(sim, foe).Pos) > 240, $"still {Vector2.Distance(u.Pos, Get(sim, foe).Pos):0} m from the enemy");
        Check(Vector2.Distance(Get(sim, fmv).Pos, place) > 70, "the maintenance vehicle came into the fight");
        // The enemy comes on, until nowhere by the maintenance vehicle is out of its reach: back into line.
        Ref(sim, foe).Pos = place + new Vector2(60, 0);
        Run(sim, 4);
        Check(Get(sim, tanks[0]) is { SupplyFrom: 0 }, "it should have gone back into line");

        // Where the maintenance vehicle stands in the enemy's reach too, it would only be shot at there: it fights on.
        var (close, row, _) = Front(Fmv, 4, 46);
        int near = Add(close, "main_battle_tank", Owners.Enemy, Get(close, row[0]).Pos + new Vector2(120, 0));
        close.NoDeaths = true;
        Run(close, 1); // to see it
        SetShare(close, row[0], SupplyNeed.Repair, 0.3f);
        for (int t = 0; t < 100; t++) { close.Tick(); Check(Get(close, row[0]).SupplyNeed == SupplyNeed.None, "it left the fight for a place just as bad"); }
    }

    public static void AVehicleRepairDepotComesBeforeAMaintenanceVehicle()
    {
        var sim = Bare();
        Fill(sim);
        var depot = Depot(sim);
        var at = FromHq(sim, 60, 40);
        int tank = Damage(sim, "main_battle_tank", 0.3f, at), fmv = Put(sim, Fmv, at + new Vector2(70, 0));
        sim.FormCompany(1, new[] { tank, fmv }, Owners.Player);
        // In a fight the depot takes nobody, so it goes to the maintenance vehicle.
        Ref(sim, tank).LastFight = sim.State.Tick + 1;
        Run(sim, 5);
        Check(Get(sim, tank) is { RepairAt: 0, SupplyNeed: SupplyNeed.Repair }, "still in the fight, it should go to the maintenance vehicle");
        Run(sim, 7);
        Check(Get(sim, tank) is { SupplyNeed: SupplyNeed.None } u && u.RepairAt == depot.Id, "out of it, the depot should have it");
        Run(sim, 60);
        Check(Get(sim, tank).Health == 1 && Vector2.Distance(Get(sim, tank).Pos, at) < 12, $"{Get(sim, tank).Health:0.00}, {Vector2.Distance(Get(sim, tank).Pos, at):0} m from its place");
        // One with nothing to work with calls nobody.
        Array.Fill(Hq(sim).Stock, 0);
        Array.Fill(depot.Stock, 0);
        Ref(sim, tank).Health = 0.3f;
        Run(sim, 2);
        Check(Get(sim, tank) is { RepairAt: 0, SupplyNeed: SupplyNeed.Repair }, "without steel or parts there, it should go to the maintenance vehicle");
    }

    public static void AConvoysVehiclesKeepTheirPlacesAndFuelUpWhereTheyWait()
    {
        // From a mine, where there is no fuel: the convoy's tanker sees to those waiting there with it.
        var sim = Bare();
        Fill(sim);
        var hq = Hq(sim);
        var mine = RemoteSite(sim, "iron_mine");
        for (int k = 0; k < 2; k++) sim.AddUnit(Data.Unit("cargo_truck"), Owners.Player, Beside(sim, hq), 0);
        Put(sim, "main_battle_tank", Beside(sim, hq));
        Put(sim, "fuel_tanker", Beside(sim, hq));
        Run(sim, 10);
        var line = sim.State.Routes.Find(r => r.From == mine.Id)!;
        sim.SetRouteTrucks(line.Id, 1, Owners.Player);
        Check(sim.SetDesign(line.Id, Data.Unit("main_battle_tank"), 1, Owners.Player) == null && sim.SetSupport(line.Id, Data.Unit("fuel_tanker"), Owners.Player) == null, "couldn't make up the convoy");
        bool Waiting() => Members(sim, line).Count == 3 && Members(sim, line).All(u => u.Mode == UnitMode.Docked && u.Dock == mine.Id);
        for (int t = 0; t < 4000 && !Waiting(); t++)
        {
            sim.Tick();
            mine.Stock[Data.Good("iron_ore")] = 0; // so that it waits
        }
        Check(Waiting(), $"the convoy isn't waiting at the mine: {string.Join(", ", Members(sim, line).Select(u => $"{u.Mode} {u.Job}"))}");
        int escort = Members(sim, line).First(u => u.Type == Data.Unit("main_battle_tank")).Id;
        SetShare(sim, escort, SupplyNeed.Fuel, 0.4f);
        Run(sim, 6);
        Check(sim.FuelShare(Get(sim, escort)) > 0.9f, $"the escort is at {sim.FuelShare(Get(sim, escort)):0.00}");
        // On the road none leaves, however short.
        mine.Stock[Data.Good("iron_ore")] = 60;
        for (int t = 0; t < 1500 && !Members(sim, line).All(u => u.Mode == UnitMode.Road); t++) sim.Tick();
        foreach (var u in Members(sim, line)) Ref(sim, u.Id).Health = 0.2f;
        SetShare(sim, escort, SupplyNeed.Ammunition, 0.1f);
        for (int t = 0; t < 50; t++)
        {
            sim.Tick();
            Check(Members(sim, line).All(u => u.SupplyNeed == SupplyNeed.None && u.Mode == UnitMode.Road), "a vehicle left the moving convoy");
        }
    }

    public static void AConvoysFieldMaintenanceVehicleFillsUpAtABaseAndRepairsTheVehiclesWaitingThere()
    {
        var (sim, home, far, line) = CopperLine(2);
        int kit = Data.Unit(Fmv), steel = Data.Good("steel"), parts = Data.Good("parts");
        home.Stock[steel] = home.Stock[parts] = 100;
        int fmv = Put(sim, Fmv, far.Center + new Vector2(40, 40));
        sim.State.Units[sim.UnitIndex(fmv)].Store = sim.State.Units[sim.UnitIndex(fmv)].Store2 = 0;
        Check(sim.SetSupport(line.Id, kit, Owners.Player) == null && line.Places.Count == 3 && line.Escorted, "not in the support place");
        // Nothing to load at the start of the line, so the convoy waits there.
        for (int t = 0; t < 1500 && Members(sim, line).Count(u => u.Mode == UnitMode.Docked && u.Dock == home.Id) < 3; t++) sim.Tick();
        Check(Members(sim, line).Count == 3 && Members(sim, line).All(u => u.Mode == UnitMode.Docked), "the convoy isn't at its base");
        Run(sim, 6);
        Check(Get(sim, fmv) is { Store: > 25, Store2: > 20 }, $"not filled up: {Get(sim, fmv).Store:0} and {Get(sim, fmv).Store2:0}");
        int hurt = sim.UnitIndex(Members(sim, line).First(u => u.Type != kit).Id);
        sim.State.Units[hurt].Health = 0.5f;
        int id = sim.State.Units[hurt].Id;
        Run(sim, 5);
        Check(Get(sim, id).Health > 0.55f, $"the truck waiting beside it wasn't repaired: {Get(sim, id).Health}");
    }

    /// <summary>A line of copper with two trucks and an empty maintenance vehicle, and a third base with no road to it.
    /// Neither end of the line has any steel or parts.</summary>
    static (BattleSim Sim, Building Home, Building Far, Building Third, ConvoyRoute Line, int Fmv) DryLine(float copper = 200, float goods = 100)
    {
        var (sim, home, far, line) = CopperLine(2);
        var third = Place(sim, "depot", HqCell(sim) - 40, 60);
        third.Complete = true;
        Check(Vector2.Distance(third.Center, home.Center) > 150 && Vector2.Distance(third.Center, far.Center) > 150, "the third base is at an end of the line");
        home.Stock[Data.Good("copper")] = copper;
        int fmv = Put(sim, Fmv, home.Center + new Vector2(40, 40));
        foreach (string id in new[] { "steel", "parts" })
        {
            home.Stock[Data.Good(id)] = far.Stock[Data.Good(id)] = 0;
            third.Stock[Data.Good(id)] = goods;
        }
        sim.State.Units[sim.UnitIndex(fmv)].Store = sim.State.Units[sim.UnitIndex(fmv)].Store2 = 0;
        Check(sim.SetSupport(line.Id, Data.Unit(Fmv), Owners.Player) == null && Get(sim, fmv).Route == line.Id, "not in the support place");
        return (sim, home, far, third, line, fmv);
    }

    static bool Until(BattleSim sim, float seconds, Func<bool> done)
    {
        for (int t = 0; t < seconds * 10 && !done(); t++) sim.Tick();
        return done();
    }

    public static void AConvoysEmptyMaintenanceVehicleFillsUpAtTheNearestBaseWithBothGoodsAndRejoins()
    {
        var (sim, home, far, third, line, fmv) = DryLine();
        int steel = Data.Good("steel"), parts = Data.Good("parts");
        far.Stock[steel] = 100; // half of what it needs is no use to it
        // Out of parts alone is enough, and it only ever leaves from an end of the line.
        sim.State.Units[sim.UnitIndex(fmv)].Store = 20;
        Check(!Get(sim, fmv).Resupplying, "left from the open");
        Unit before = default;
        Check(Until(sim, 60, () => { if (Get(sim, fmv).Resupplying) return true; before = Get(sim, fmv); return false; }), "it never left to fill up");
        Check(before.Mode == UnitMode.Docked && before.Dock == home.Id, $"left from {before.Mode} at {before.Dock}");
        Check(Until(sim, 240, () => Get(sim, fmv).Job == TruckJob.ToOrigin), "it never filled up");
        Check(Get(sim, fmv) is { Store: > 29.9f, Store2: > 24.9f, Resupplying: true } && Vector2.Distance(Get(sim, fmv).Pos, third.Center) < 72, "not filled up at the third base");
        Near(third.Stock[steel], 90, 0.1f, "steel left there");
        Near(third.Stock[parts], 75, 0.1f, "parts left there");
        Check(Until(sim, 240, () => !Get(sim, fmv).Resupplying), "it never came back");
        Check(Get(sim, fmv) is { Mode: UnitMode.Docked } back && back.Dock == home.Id && back.Route == line.Id && back.Place == before.Place && back.Convoy == before.Convoy, "not back in its place");
        Near(Get(sim, fmv).Pace, before.Pace, 0.01f, "the convoy's pace");
        Check(Until(sim, 240, () => Get(sim, fmv) is { Mode: UnitMode.Docked } u && u.Dock == far.Id), "it doesn't travel with its convoy again");
        Check(!Get(sim, fmv).Resupplying, "off again although it is full");
    }

    public static void AConvoyKeepsRunningWhileItsMaintenanceVehicleIsAway()
    {
        var (sim, _, far, third, line, fmv) = DryLine();
        int copper = Data.Good("copper"), spare = Put(sim, Fmv, Hq(sim).Center + new Vector2(-40, 40));
        Check(Until(sim, 60, () => Get(sim, fmv).Resupplying), "it never left to fill up");
        // Kept away for as long as the test needs: never full, and always more to be had.
        void Hold()
        {
            ref var u = ref sim.State.Units[sim.UnitIndex(fmv)];
            u.Store = u.Store2 = 0;
            third.Stock[Data.Good("steel")] = third.Stock[Data.Good("parts")] = 100;
        }
        bool counted = true;
        Check(Until(sim, 400, () => { Hold(); counted &= !line.Short && sim.FullConvoys(line) == 1; return far.Stock[copper] >= 60; }), $"only {far.Stock[copper]} copper delivered without it");
        Check(Get(sim, fmv).Resupplying && counted, "the line counted as short");
        Check(Get(sim, spare).Route == 0, "its place was given away");
        // An enemy where it is going is no threat to the convoy.
        int gun = Add(sim, "main_battle_tank", Owners.Enemy, Get(sim, fmv).Pos + new Vector2(30, 0));
        Hold();
        sim.NoDeaths = true;
        Run(sim, 2);
        Check(sim.UnitIndex(gun) >= 0 && !line.Convoys[0].Threatened, "the convoy takes cover from an enemy that is nowhere near it");
    }

    public static void AConvoysMaintenanceVehicleStaysWithItWhenNoBaseHasBothGoods()
    {
        var (sim, home, far, third, line, fmv) = DryLine();
        int copper = Data.Good("copper");
        third.Stock[Data.Good("parts")] = 0;
        home.Stock[Data.Good("parts")] = 0;
        bool stayed = true;
        Until(sim, 400, () => { stayed &= !Get(sim, fmv).Resupplying; return far.Stock[copper] >= 60; });
        Check(stayed && far.Stock[copper] >= 60 && !line.Short, $"left its convoy for nothing, or held it up ({far.Stock[copper]} copper)");
        // The base it was bound for runs out: back to the convoy.
        third.Stock[Data.Good("parts")] = 100;
        Check(Until(sim, 240, () => Get(sim, fmv).Resupplying), "it never left once there was a base with both");
        Run(sim, 3);
        third.Stock[Data.Good("parts")] = 0;
        Check(Until(sim, 240, () => !Get(sim, fmv).Resupplying) && Get(sim, fmv) is { Mode: UnitMode.Docked } u && u.Dock == home.Id && u.Route == line.Id, "didn't go back to its convoy");
    }

    public static void AMaintenanceVehicleAwayFromALineThatIsGoneFillsUpAndStandsFree()
    {
        foreach (string how in new[] { "line deleted", "place removed", "convoy removed", "start lost" })
            foreach (bool returning in new[] { false, true })
            {
                var (sim, home, far, third, line, fmv) = DryLine();
                if (how == "start lost")
                {
                    // The headquarters can't go, so the line runs the other way.
                    sim.DeleteRoute(line.Id, Owners.Player);
                    far.Stock[Data.Good("copper")] = 100;
                    Check(sim.CreateRoute(far.Id, home.Id, Data.Good("copper"), 1, Owners.Player) == null, "no line back");
                    line = sim.State.Routes[^1];
                    ref var u = ref sim.State.Units[sim.UnitIndex(fmv)];
                    u.Store = u.Store2 = 0;
                    u.Resupplying = false;
                    Check(sim.SetSupport(line.Id, Data.Unit(Fmv), Owners.Player) == null && Get(sim, fmv).Route == line.Id, "not on the line back");
                }
                Check(Until(sim, 240, () => Get(sim, fmv).Resupplying && (!returning || Get(sim, fmv).Job == TruckJob.ToOrigin)), $"{how}: it never got that far");
                Run(sim, 1);
                switch (how)
                {
                    case "line deleted": sim.DeleteRoute(line.Id, Owners.Player); break;
                    case "place removed": Check(sim.SetSupport(line.Id, -1, Owners.Player) == null, "couldn't take it out"); break;
                    case "convoy removed": sim.RemoveConvoy(line.Id, Owners.Player); break;
                    default: Check(sim.Demolish(far.Id, Owners.Player) == null, "couldn't demolish"); break;
                }
                Check(Get(sim, fmv) is { Route: 0, Convoy: 0, Job: TruckJob.None }, $"{how}: still on the line");
                bool Free() => Get(sim, fmv) is { Resupplying: false, Mode: UnitMode.Idle, Store: > 29, Store2: > 24 } u && Vector2.Distance(u.Pos, third.Center) < 72;
                Check(Until(sim, 240, Free), $"{how}, {(returning ? "returning" : "going")}: not free and full at the base it went to");
                Check(sim.FreeCount(line, Data.Unit(Fmv)) == 1, $"{how}: can't join another convoy");
            }
    }

    public static void SaveAndLoadWhileAMaintenanceVehicleIsAwayFromItsConvoy()
    {
        var (sim, _, _, _, _, fmv) = DryLine();
        Check(Until(sim, 60, () => Get(sim, fmv).Resupplying), "it never left to fill up");
        Run(sim, 2);
        var loaded = SaveGame.Read(SaveGame.Write(sim), Data);
        Run(sim, 90);
        Run(loaded, 90);
        Check(SaveGame.Write(loaded).SequenceEqual(SaveGame.Write(sim)), "the loaded game diverged from the original");
    }

    public static void NoBuildingsRepairCostsMoreSteelThanDemolishingItReturns()
    {
        foreach (var def in Data.Buildings)
        {
            float price = def.Cost.GetValueOrDefault("steel");
            Check(def.RepairSteel <= price * Data.Rules.DemolishReturn, $"{def.Id}: repair takes {def.RepairSteel} steel of a price of {price}");
            // Only what can't be built, the headquarters among them, is beyond repair.
            Check(def.RepairSteel > 0 == def.Buildable, $"{def.Id}: repair steel {def.RepairSteel}");
        }
    }

    public static void RepairCostsSteelInProportionToTheDamage()
    {
        var sim = Bare();
        Fill(sim);
        int steel = Data.Good("steel");
        var plant = Damaged(sim, "vehicle_plant", 0.5f, HqCell(sim) - 9);
        var well = Damaged(sim, "warehouse", 0.75f, HqCell(sim) + 9);
        Near(sim.RepairCost(plant), 20, 0.01f, "half a vehicle plant");
        Near(sim.RepairCost(well), 3, 0.01f, "a quarter of a warehouse");
        float before = Hq(sim).Stock[steel];
        int a = Repairer(sim, plant), b = Repairer(sim, well);
        Run(sim, 3);
        Check(plant.Health is > 0.5f and < 0.6f && Get(sim, a).Store > 0, $"health should rise as steel is used: {plant.Health}");
        sim = SaveGame.Read(SaveGame.Write(sim), Data);
        Check(Get(sim, a) is { Repairing: true } && Get(sim, a).BuildJob == plant.Id, "the save forgot the repair");
        Run(sim, 40);
        plant = sim.FindBuilding(plant.Id)!;
        Check(plant.Health == 1 && sim.FindBuilding(well.Id)!.Health == 1, $"not whole: {plant.Health}");
        Check(Get(sim, a) is { BuildJob: 0, Repairing: false } && Get(sim, b).BuildJob == 0, "still on the job");
        float carried = Get(sim, a).Store + Get(sim, b).Store;
        Check(Get(sim, a).Store <= Data.Rules.Construction.CarrySteel, "carries more than it holds");
        Near(before - Hq(sim).Stock[steel] - carried, 23, 0.05f, "steel used");
    }

    public static void MoreEngineersRepairABuildingFaster()
    {
        float Repaired(int engineers)
        {
            var sim = Bare();
            Fill(sim);
            var plant = Damaged(sim, "vehicle_plant", 0.1f, HqCell(sim) - 9);
            for (int i = 0; i < engineers; i++) Repairer(sim, plant);
            Run(sim, 8);
            return plant.Health - 0.1f;
        }
        float one = Repaired(1), two = Repaired(2);
        Check(one > 0 && two > one * 1.8f, $"one {one}, two {two}");
    }

    public static void AnEngineerOutOfSteelRefillsAtABaseAndComesBackToRepair()
    {
        var sim = Bare();
        Fill(sim);
        var mine = RemoteSite(sim, "iron_mine");
        mine.Health = 0.2f;
        int id = Repairer(sim, mine);
        // A little aboard: enough to start with, not enough to finish (80% of a mine takes 6.4).
        sim.State.Units[sim.UnitIndex(id)].Store = 2;
        bool away = false;
        float left = 0;
        for (int t = 0; t < 400 / BattleSim.TickSeconds && mine.Health < 1; t++)
        {
            sim.Tick();
            if (!Get(sim, id).Fetching) continue;
            if (!away) left = mine.Health;
            away = true;
            Check(Get(sim, id).BuildJob == mine.Id, "gave up the job");
        }
        Check(away && left is > 0.4f and < 0.5f, $"didn't go for steel when it ran out: left at {left}");
        Check(mine.Health == 1, $"didn't come back to finish: {mine.Health}");

        // A move order takes it off the trip as off any job.
        mine.Health = 0.2f;
        sim.State.Units[sim.UnitIndex(id)].Store = 0;
        sim.AssignBuild(new[] { id }, mine.Id, Owners.Player);
        Run(sim, 0.5f);
        sim.MoveUnits(new[] { id }, Get(sim, id).Pos, Owners.Player);
        Check(Get(sim, id) is { BuildJob: 0, Repairing: false, Fetching: false }, "still repairing after a move order");
    }

    public static void RepairIsRefusedUnderFireWithoutSteelAndForTheHeadquarters()
    {
        var sim = Bare();
        Fill(sim);
        var shop = Damaged(sim, "machine_shop", 1, HqCell(sim) - 9);
        var ids = new[] { Add(sim, "engineering_vehicle", Owners.Player, Beside(sim, shop)) };
        Check(sim.AssignBuild(ids, shop.Id, Owners.Player) == "That building isn't damaged", "a whole building");
        Hq(sim).Health = 0.5f;
        Check(sim.AssignBuild(ids, Hq(sim).Id, Owners.Player) == "A headquarters can't be repaired", "the headquarters");

        // Shooting marks both the building hit and the vehicle that fired.
        var at = shop.Center + new Vector2(0, 30);
        int enemy = Add(sim, "armed_robot", Owners.Enemy, Open(sim, at));
        Run(sim, 12);
        Check(Get(sim, enemy).LastFight > 0, "a shot isn't noted");
        Check(shop.LastHit > 0 || sim.UnitIndex(ids[0]) >= 0 && Get(sim, ids[0]).LastFight > 0, "a hit isn't noted");
        sim.State.Units[sim.UnitIndex(enemy)].Health = 0;
        sim.Tick();
        // The first one has got out of the way, if it wasn't destroyed.
        if (sim.UnitIndex(ids[0]) is >= 0 and var first) sim.State.Units[first].Health = 0;
        sim.Tick();
        ids[0] = Add(sim, "engineering_vehicle", Owners.Player, Beside(sim, shop));

        shop.Health = 0.5f;
        shop.LastHit = sim.State.Tick;
        Check(sim.AssignBuild(ids, shop.Id, Owners.Player) == "Under fire", "just hit");
        Run(sim, 10);
        Check(sim.AssignBuild(ids, shop.Id, Owners.Player) == null, "ten seconds later");

        // Hit again while at work: it waits, and goes on once it is quiet.
        Run(sim, 2);
        float health = shop.Health;
        shop.LastHit = sim.State.Tick;
        Run(sim, 9);
        Check(shop.Health == health, "repaired under fire");
        Run(sim, 5);
        Check(shop.Health > health, "didn't go on afterwards");

        foreach (var hub in sim.Hubs) hub.Stock[Data.Good("steel")] = 0;
        int empty = Add(sim, "engineering_vehicle", Owners.Player, Beside(sim, shop));
        Check(sim.AssignBuild(new[] { empty }, shop.Id, Owners.Player) == "No steel at a base", "nothing to repair with");
    }

    public static void EngineersDontStartRepairingWhatTheyBuiltUnasked()
    {
        var sim = Bare();
        Fill(sim);
        var shop = Place(sim, "machine_shop", HqCell(sim) - 9);
        shop.Health = 0.5f;
        Run(sim, 40);
        Check(shop.Complete && shop.Health == 0.5f && Engineers(sim).All(id => Get(sim, id).BuildJob == 0), $"health {shop.Health}");
    }

    // ---- A whole session ----

    static BattleSim Skirmish() => BattleSim.New(Data, Setup("skirmish"));

    static void Destroy(BattleSim sim, Building b) { b.Health = 0; sim.Tick(); }

    public static void ClearingEveryOutpostWins()
    {
        var sim = Skirmish();
        Check(sim.State.Outposts == 1 && sim.OutpostsLeft == 1, $"{sim.State.Outposts} outposts");
        Destroy(sim, sim.State.Buildings.First(b => b.Owner == Owners.Enemy));
        Check(sim.State.Outcome == BattleOutcome.Victory, $"outcome {sim.State.Outcome}");
        long ended = sim.State.Tick;
        Run(sim, 5);
        Check(sim.State.Tick == ended, "a finished battle kept running");
        var result = sim.Result();
        Check(result.Outcome == "victory" && result.RegionControl == "held" && result.EnemyOutpostsDestroyed == 1, result.ToJson());
    }

    public static void LosingTheHeadquartersLoses()
    {
        var sim = Skirmish();
        Destroy(sim, Hq(sim));
        Check(sim.State.Outcome == BattleOutcome.Defeat, $"outcome {sim.State.Outcome}");
        var result = sim.Result();
        Check(result.RegionControl == "lost" && result.BuildingsLost.GetValueOrDefault("headquarters") == 1, result.ToJson());
    }

    public static void TheResultListsSurvivorsLossesGoodsAndBuildings()
    {
        var sim = Sandbox();
        Fill(sim, 100);
        var depot = Place(sim, "depot", HqCell(sim));
        Run(sim, 90);
        Check(depot.Complete, "depot not built");
        int units = sim.State.UnitCount;
        int lost = Add(sim, "cargo_truck", Owners.Player, FromHq(sim, 100, 0));
        sim.State.Units[sim.UnitIndex(lost)].Health = 0;
        int hurt = Add(sim, "recon_vehicle", Owners.Player, FromHq(sim, 100, 50));
        sim.State.Units[sim.UnitIndex(hurt)].Health = 0.5f;
        sim.Tick();
        sim.Withdraw();
        var result = sim.Result();
        Check(result.Outcome == "withdrawn" && result.RegionControl == "held", result.Outcome);
        Check(result.Survivors.Count == units + 1 && result.Survivors.Any(s => s.Unit == "recon_vehicle" && s.Health < 1), "survivors");
        Check(result.UnitsLost.GetValueOrDefault("cargo_truck") == 1, "losses");
        Check(result.BuildingsBuilt.Single().Type == "depot", "buildings built");
        Check(result.LeftoverGoods.GetValueOrDefault("steel") > 0, "leftover goods");
        var loaded = SaveGame.Read(SaveGame.Write(sim), Data);
        Check(loaded.State.Outcome == BattleOutcome.Withdrawn && loaded.Result().ToJson() == result.ToJson(), "lost in the save");
    }

    public static void AUnitShovedBackAsFastAsItDrivesGivesUp()
    {
        var sim = Sandbox();
        // Twelve sent to one spot through each other: nobody may still be straining at it a minute later.
        var ids = Enumerable.Range(0, 12).Select(n => Add(sim, "main_battle_tank", Owners.Player, FromHq(sim, 150 + n * 8, n % 3 * 8))).ToList();
        foreach (int id in ids) sim.MoveUnits(new[] { id }, FromHq(sim, 200, 0), Owners.Player);
        Run(sim, 60);
        Check(ids.All(id => Get(sim, id).Mode == UnitMode.Idle), $"{ids.Count(id => Get(sim, id).Mode == UnitMode.Moving)} still driving");
    }

    // ---- Save and load ----

    public static void SaveAndLoadContinueIdentically()
    {
        var sim = Sandbox();
        Fill(sim, 400);
        Place(sim, "iron_mine", HqCell(sim));
        Place(sim, "steel_mill", HqCell(sim));
        var entry = sim.Hubs.First(h => h.EntryPoint == "west_road");
        sim.CreateRoute(entry.Id, Hq(sim).Id, Data.Good("steel"), 5, Owners.Player);
        sim.BuildRoad(HqCell(sim) + 2 * sim.Map.Size, HqCell(sim) + 14, Owners.Player);
        Run(sim, 90);
        var ids = Enumerable.Range(0, sim.State.UnitCount).Select(i => sim.State.Units[i].Id).ToList();
        sim.MoveUnits(ids, sim.Map.Center(sim.Map.Index(sim.Map.EnemyX, sim.Map.EnemyZ)), Owners.Player);
        Run(sim, 5);

        var saved = SaveGame.Write(sim);
        var loaded = SaveGame.Read(saved, Data);
        Check(SaveGame.Write(loaded).SequenceEqual(saved), "saving a loaded game gives a different file");
        Run(sim, 60);
        Run(loaded, 60);
        Check(SaveGame.Write(loaded).SequenceEqual(SaveGame.Write(sim)), "the loaded game diverged from the original");
    }
}
