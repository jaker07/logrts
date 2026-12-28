using System.Numerics;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.SimTests;

public static partial class Tests
{
    static string DataFile(string file) => File.ReadAllText(Path.Combine(DataDir, file));

    public static void CampaignDataLoadsAndRefusesUnknownIds()
    {
        var data = CampaignData.Load(DataFile, Data);
        Check(data.Nations.Where(n => n.Def.Major).Select(n => n.Def.Id).SequenceEqual(new[] { "west", "east" }), "the two sides are west and east");
        Check(data.Nations.Where(n => !n.Def.Major).Select(n => n.Def.Id).SequenceEqual(new[] { "local_a", "local_b", "local_c" }), "there are three local nations");
        int west = data.Nation("west"), east = data.Nation("east"), local = data.Nation("local_a");
        Check(data.Relations[east, west] < 0 && data.Relations[local, west] == data.Relations[west, local] && data.Relations[local, west] != 0, "relations go both ways");
        Check(data.Nations[west].Facilities[Data.Building("refinery")] > 0 && data.Nations[west].Goods[Data.Good("fuel")] > 0, "the home economy wasn't read");
        Check(data.Rules.TurnDays == 14, "a turn is two weeks");

        void Refused(string file, string from, string to, params string[] expected)
        {
            string text = DataFile(file);
            Check(text.Contains(from), $"{file} has no {from}");
            try { CampaignData.Load(f => f == file ? text.Replace(from, to) : DataFile(f), Data); }
            catch (InvalidDataException e) { Check(expected.Prepend(file).All(e.Message.Contains), $"unclear error: {e.Message}"); return; }
            Check(false, $"accepted {to}");
        }
        const string nations = "campaign/nations.json", rules = "campaign/rules.json";
        Refused(nations, "\"fuel\":", "\"fule\":", "west", "fule");
        Refused(nations, "\"oil_well\"", "\"oil_wall\"", "west", "oil_wall");
        Refused(nations, "\"crude_oil\":", "\"crude_gold\":", "west", "crude_gold");
        Refused(nations, "\"local_c\": 0", "\"local_z\": 0", "west", "local_z");
        Refused(nations, "\"traits\": [ \"networked_command\"", "\"traits\": [ \"warp_drive\"", "west", "warp_drive");
        Refused(nations, "\"iron_mine\": 2", "\"iron_mine\": 3", "west", "iron_mine", "iron_ore");
        Refused(nations, "\"refinery\": 2", "\"refinery\": 0", "west", "refinery");
        Refused(nations, "\"refinery\": 2", "\"depot\": 2", "west", "depot");
        Refused(nations, "\"fuel\": 3000", "\"fuel\": -1", "west", "fuel");
        Refused(nations, "\"east\": -100", "\"east\": -300", "west", "east");
        Refused(nations, "\"local_a\": -10", "\"west\": -50, \"local_a\": -10", "east", "west");
        Refused(nations, "\"id\": \"local_b\"", "\"id\": \"local_a\"", "local_a");
        Refused(rules, "\"turnDays\": 14", "\"turnDays\": 0", "turnDays");
        Refused(rules, "\"turnDays\"", "\"turnDay\"", "turnDay");
    }

    public static void TheBattleKnowsNothingOfTheCampaign()
    {
        var references = typeof(BattleSim).Assembly.GetReferencedAssemblies().Select(a => a.Name);
        Check(!references.Contains(typeof(CampaignData).Assembly.GetName().Name), "LogRts.Sim refers to the campaign");
    }

    static CampaignData? _campaign;
    /// <summary>The campaign's data as shipped. Nothing changes it, so tests can share it.</summary>
    internal static CampaignData Campaign => LazyInitializer.EnsureInitialized(ref _campaign, () => CampaignData.Load(DataFile, Data));

    public static void EveryRegionIsOnePieceAndReachable()
    {
        var theater = Campaign.Theater;
        Check(theater.Regions.Count == 28, $"there are 28 regions, not {theater.Regions.Count}");
        // Loading has already refused regions in pieces; here: that one can get from any region to any other.
        var seen = new HashSet<int> { 0 };
        var open = new Queue<int>(seen);
        while (open.TryDequeue(out int i))
            foreach (int n in theater.Regions[i].Neighbors.Concat(theater.Regions[i].SeaLinks))
                if (seen.Add(n)) open.Enqueue(n);
        Check(seen.Count == theater.Regions.Count, "can't be reached: " + string.Join(", ", theater.Regions.Where(r => !seen.Contains(r.Index)).Select(r => r.Def.Id)));

        foreach (var r in theater.Regions)
        {
            Check(r.Neighbors.All(n => theater.Regions[n].Neighbors.Contains(r.Index)), $"{r.Def.Id}: neighbors go one way only");
            Check(theater.At((int)r.Center.X, (int)r.Center.Y) == r.Index, $"{r.Def.Id}: its center is outside it");
            // Its smoothed shape must not cross itself, or the map can't fill it.
            var ring = r.Outline;
            Check(ring.Length > 8 && ring.Distinct().Count() == ring.Length, $"{r.Def.Id}: its outline repeats a point");
            static float Side(Vector2 a, Vector2 b, Vector2 p) => (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
            for (int i = 0; i < ring.Length; i++)
                for (int k = i + 2; k < ring.Length; k++)
                {
                    Vector2 a = ring[i], b = ring[i + 1], c = ring[k], d = ring[(k + 1) % ring.Length];
                    if (d == a) continue;
                    Check(!(Side(a, b, c) * Side(a, b, d) < 0 && Side(c, d, a) * Side(c, d, b) < 0), $"{r.Def.Id}: its outline crosses itself at {a}");
                }
        }

        // A map written wrong is refused, saying where.
        void Refused(string from, string to, string expected)
        {
            const string file = "campaign/theater.json";
            string text = DataFile(file);
            Check(text.Contains(from), $"{file} has no {from}");
            try { CampaignData.Load(f => f == file ? text.Replace(from, to) : DataFile(f), Data); }
            catch (InvalidDataException e) { Check(e.Message.Contains(file) && e.Message.Contains(expected), $"unclear error: {e.Message}"); return; }
            Check(false, $"accepted {to}");
        }
        Refused("\"cell\": \"A\"", "\"cell\": \"%\"", "no region has the cell 'A'");
        Refused("\"terrain\": \"plains\"", "\"terrain\": \"swamp\"", "swamp");
        Refused("\"owner\": \"west\"", "\"owner\": \"north\"", "north");
        Refused("\"seed\": 101", "\"sead\": 101", "sead");
        Refused("\"crude_oil\": 3", "\"crude_oil\": 1", "oil_well");
    }

    public static void BothSidesStartEvenOnTheTheater()
    {
        var data = Campaign;
        var regions = data.Theater.Regions;
        int west = data.Nation("west"), east = data.Nation("east");
        void Even(string what, Func<Region, int> count)
        {
            int a = regions.Where(r => r.Owner == west).Sum(count), b = regions.Where(r => r.Owner == east).Sum(count);
            Check(Math.Abs(a - b) <= 0.1f * Math.Max(a, b), $"{what}: west has {a}, east has {b}");
        }
        Even("regions", _ => 1);
        Even("key regions", r => r.Def.Key ? 1 : 0);
        for (int g = 0; g < Data.Goods.Count; g++) Even($"deposits of {Data.Goods[g].Id}", r => r.Deposits[g]);
        Even("road", r => r.Def.Road);
        Even("rail", r => r.Def.Rail);
        Even("port", r => r.Def.Port);
        Even("facility levels", r => r.Facilities.Sum());
        Even("population", r => r.Def.Population);
        Check(regions.Count(r => r.Def.Key) == 7, "there are 7 key regions");
        // Three of them are in reach of both: the city between them, and one of each side's on the front.
        bool Touches(Region r, int nation) => r.Owner == nation || r.Neighbors.Any(n => regions[n].Owner == nation);
        Check(regions.Count(r => r.Def.Key && Touches(r, west) && Touches(r, east)) == 3, "three key regions are contested");
        foreach (int major in new[] { west, east })
            Check(regions.Count(r => r.Entry == major) == 2, $"{data.Nations[major].Def.Id} has two entry regions");
    }

    public static void EntryRegionsHaveARouteToTheFront()
    {
        var data = Campaign;
        var regions = data.Theater.Regions;
        int west = data.Nation("west"), east = data.Nation("east");
        foreach (var entry in regions.Where(r => r.Entry >= 0))
        {
            int own = entry.Entry, enemy = own == west ? east : west;
            // By land, through its own regions, to one that borders the enemy.
            var seen = new HashSet<int> { entry.Index };
            var open = new Queue<int>(seen);
            bool arrived = false;
            while (open.TryDequeue(out int i) && !arrived)
            {
                arrived = regions[i].Neighbors.Any(n => regions[n].Owner == enemy);
                foreach (int n in regions[i].Neighbors)
                    if (regions[n].Owner == own && regions[n].Def.Road > 0 && seen.Add(n)) open.Enqueue(n);
            }
            Check(arrived, $"nothing from {entry.Def.Id} reaches the front");
        }
    }

    /// <summary>A campaign that nobody plays unless the test does: the computer gives no orders.</summary>
    static CampaignSim NewCampaign(ulong seed = 1)
    {
        var sim = CampaignSim.New(Campaign, seed, "west", "normal");
        foreach (var nation in sim.State.Nations) nation.Level = null;
        return sim;
    }

    public static void ATurnRunsItsStepsInOrder()
    {
        var sim = NewCampaign();
        Check(sim.State.Turn == 0 && sim.DateText == "5 March 2035", $"a campaign starts on the first day ({sim.DateText})");
        sim.EndTurn();
        Check(sim.StepsRun.SequenceEqual(Enum.GetValues<TurnStep>()), $"the steps ran as {string.Join(", ", sim.StepsRun)}");
        Check(sim.State.Turn == 1 && sim.DateText == "19 March 2035", $"a turn is two weeks ({sim.DateText})");
        Check(sim.State.Reports.Count(r => r.Kind == ReportKind.NewTurn) == 1, "the turn reports that it ended");
        sim.EndTurn();
        Check(sim.State.Reports.All(r => r.Turn == 1), "only the last turn's reports are kept");

        // An order waits for the end of the turn, and is asked about again then.
        int west = Campaign.Nation("west"), ironmoor = Campaign.Theater.Region("ironmoor"), mill = Data.Building("steel_mill");
        Check(sim.Give(west, new SetPriority { Region = ironmoor, Building = mill, Priority = Priority.High }) == null, "the order is refused");
        Check(sim.State.Regions[ironmoor].Priorities[mill] == Priority.Normal && sim.State.Orders.Count == 1, "it waits for the end of the turn");
        sim.EndTurn();
        Check(sim.State.Regions[ironmoor].Priorities[mill] == Priority.High && sim.State.Orders.Count == 0, "and is carried out then");
        sim.Give(west, new SetPriority { Region = ironmoor, Building = mill, Priority = Priority.Off });
        sim.State.Regions[ironmoor].Controller = Campaign.Nation("east");
        sim.EndTurn();
        Check(sim.State.Regions[ironmoor].Priorities[mill] == Priority.High && sim.State.Reports.Any(r => r.Kind == ReportKind.OrderDropped && r.Nation == west),
            "an order that no longer holds is dropped, and reported");
    }

    public static void AnOrderForAnotherNationsRegionIsRefused()
    {
        var sim = NewCampaign();
        int west = Campaign.Nation("west"), east = Campaign.Nation("east");
        int corvin = Campaign.Theater.Region("corvin"), mill = Data.Building("steel_mill");
        var order = new SetPriority { Region = corvin, Building = mill, Priority = Priority.High };
        Check(sim.Give(west, order) == "Corvin Works isn't yours" && sim.State.Orders.Count == 0, "west set something in east's region");
        Check(sim.Give(east, order) == null, "east can't set something in its own region");
        Check(sim.Give(west, new SetPriority { Building = mill, Priority = Priority.High }) == null, "home has no steel mill to set");
        Check(sim.Give(west, new SetPriority { Building = Data.Building("warehouse") }) != null, "a facility that isn't there was set");
        Check(sim.Give(west, new SetPriority { Region = 99, Building = mill }) != null && sim.Give(9, order) != null, "a place or nation that doesn't exist was taken");
    }

    /// <summary>Some turns with orders along the way, so that there is something to carry over.</summary>
    static void Play(CampaignSim sim, int turns)
    {
        int west = Campaign.Nation("west"), east = Campaign.Nation("east");
        int ironmoor = Campaign.Theater.Region("ironmoor"), corvin = Campaign.Theater.Region("corvin"), mill = Data.Building("steel_mill");
        for (int t = 0; t < turns; t++)
        {
            var priority = (Priority)(sim.State.Turn % 4);
            sim.Give(west, new SetPriority { Region = ironmoor, Building = mill, Priority = priority });
            sim.Give(east, new SetPriority { Region = corvin, Building = mill, Priority = priority });
            // Some of everything else, so that all of it is played, saved and loaded. Refusals don't matter here.
            sim.Give(west, new StartResearch { Tech = Data.Techs.FindIndex(x => x.Id == (t < 10 ? "tactical_solar" : "port_handling")) });
            sim.Give(west, new Build { Region = ironmoor, Kind = ProjectKind.Road });
            sim.Give(west, new Send { To = ironmoor, Good = Data.Good("ammunition"), Amount = 100, Repeat = true });
            sim.Give(east, new BuyGoods { Good = Data.Good("steel"), Amount = 50 });
            sim.Give(east, new SetLine { Unit = Data.Unit("armed_robot"), Share = 1 + t % 3 });
            sim.Give(east, new SendVehicles { Region = corvin, Unit = Data.Unit("armed_robot"), Count = 2 });
            if (sim.State.Offers.Find(o => o.Buyer == west) is { } offer) sim.Give(west, new AcceptOffer { Offer = offer.Id });
            sim.EndTurn();
        }
    }

    public static void TheSameSeedAndOrdersGiveTheSameCampaign()
    {
        CampaignSim a = NewCampaign(7), b = NewCampaign(7);
        Play(a, 20);
        Play(b, 20);
        Check(CampaignSave.Write(a).SequenceEqual(CampaignSave.Write(b)), "two campaigns from one start differ");
        Check(!CampaignSave.Write(a).SequenceEqual(CampaignSave.Write(NewCampaign(8))), "the seed isn't saved");
    }

    public static void ACampaignContinuesTheSameAfterSavingAndLoading()
    {
        var first = NewCampaign(3);
        Play(first, 5);
        // An order still waiting has to come through the save too.
        int west = Campaign.Nation("west"), ironmoor = Campaign.Theater.Region("ironmoor");
        first.Give(west, new SetPriority { Region = ironmoor, Building = Data.Building("iron_mine"), Priority = Priority.Low });
        var straight = NewCampaign(3);
        Play(straight, 5);
        straight.Give(west, new SetPriority { Region = ironmoor, Building = Data.Building("iron_mine"), Priority = Priority.Low });
        var loaded = CampaignSave.Read(CampaignSave.Write(first), Campaign);
        Check(loaded.State.Orders.Count == 1 && loaded.State.Orders[0].Order is SetPriority { Priority: Priority.Low }, "the waiting order was lost");
        Play(loaded, 5);
        Play(straight, 5);
        Check(CampaignSave.Write(loaded).SequenceEqual(CampaignSave.Write(straight)), "a loaded campaign went its own way");
    }

    /// <summary>A campaign with nothing in it: no stock, no facilities. A test puts back what it is about.</summary>
    static CampaignSim Quiet()
    {
        var sim = NewCampaign();
        foreach (var n in sim.State.Nations) { Array.Clear(n.Goods); Array.Clear(n.Facilities); Array.Clear(n.Keep); }
        foreach (var r in sim.State.Regions) { Array.Clear(r.Stock); Array.Clear(r.Facilities); }
        sim.State.Lines.Clear();
        sim.State.Forces.Clear();
        return sim;
    }

    static int West => Campaign.Nation("west");
    static int East => Campaign.Nation("east");
    static int At(string region) => Campaign.Theater.Region(region);
    static int Good(string id) => Data.Good(id);
    static float Home(CampaignSim sim, string good, int? nation = null) => sim.State.Nations[nation ?? West].Goods[Good(good)];

    static void Give(CampaignSim sim, int region, params (string Good, float Amount)[] goods)
    {
        var stock = sim.StockAt(West, region);
        foreach (var (good, amount) in goods) stock[Good(good)] = amount;
    }

    /// <summary>Takes the rail out of regions, and what was in them. They get their goods by road then, a turn later.</summary>
    static void ByRoad(CampaignSim sim, params string[] regions)
    {
        foreach (string r in regions) sim.State.Regions[At(r)].Rail = 0;
        sim.Settle();
        foreach (string r in regions) Array.Clear(sim.State.Regions[At(r)].Stock);
    }

    static void Build(CampaignSim sim, string building, int level = 1) => sim.State.Nations[West].Facilities[Data.Building(building)] = level;

    public static void AFacilityLevelMakesATurnsWorthOfItsBattleBuilding()
    {
        // The table in PHASE4.md: steel 1,350, fuel 1,440, parts 900, electronics 480.
        foreach (var (building, good, made, level) in new[]
        {
            ("steel_mill", "steel", 1350f, 1), ("refinery", "fuel", 1440f, 1), ("machine_shop", "parts", 900f, 1), ("electronics_plant", "electronics", 480f, 1),
            ("steel_mill", "steel", 2700f, 2), ("oil_well", "crude_oil", 1800f, 1),
        })
        {
            var sim = Quiet();
            Build(sim, building, level);
            Give(sim, CampaignSim.Home, ("fuel", 1000), ("iron_ore", 9000), ("crude_oil", building == "oil_well" ? 0 : 9000), ("steel", building == "machine_shop" ? 3000 : 0),
                ("copper", 3000), ("rare_earths", 3000));
            float before = Home(sim, good);
            sim.Produce();
            float burned = level * sim.PowerFuel(West, Data.Building(building));
            Near(Home(sim, good) - before, good == "fuel" ? made - burned : made, 0.5f, $"{level} x {building} makes {good}");
            Check(!sim.State.Reports.Any(r => r.Kind == ReportKind.Short), $"{building} ran short with everything it needs");
        }

        // Ore becomes steel and steel becomes parts in the same turn.
        var chain = Quiet();
        foreach (string b in new[] { "iron_mine", "steel_mill", "machine_shop" }) Build(chain, b);
        Give(chain, CampaignSim.Home, ("fuel", 1000));
        chain.Produce();
        Near(Home(chain, "parts"), 900, 0.5f, "parts from ore dug this turn");
        Near(Home(chain, "steel"), 1350 - 1200, 0.5f, "what the machine shop left");
        Near(Home(chain, "iron_ore"), 0, 0.5f, "all the ore went into steel");

        // There is room for only so much.
        var full = Quiet();
        Build(full, "steel_mill");
        Give(full, CampaignSim.Home, ("fuel", 1000), ("iron_ore", 1800), ("steel", full.Storage(West, CampaignSim.Home) - 80));
        full.Produce();
        Near(Home(full, "steel"), full.Storage(West, CampaignSim.Home), 0.5f, "stores are full");
        Check(full.State.Reports.Any(r => r.Kind == ReportKind.Lost && r.Good == Good("steel") && Math.Abs(r.Amount - 1000) < 1), "what didn't fit is reported");
    }

    public static void ShortInputsGoToHighPriorityFirst()
    {
        // The machine shop wants 1,200 steel and the munitions factory 600. There is 600.
        (float Parts, float Ammunition, CampaignSim Sim) Run(Priority shop, Priority munitions, float explosives = 3000)
        {
            var sim = Quiet();
            Build(sim, "machine_shop");
            Build(sim, "munitions_factory");
            Give(sim, CampaignSim.Home, ("fuel", 1000), ("steel", 600), ("explosives", explosives));
            sim.State.Nations[West].Priorities[Data.Building("machine_shop")] = shop;
            sim.State.Nations[West].Priorities[Data.Building("munitions_factory")] = munitions;
            sim.Produce();
            return (Home(sim, "parts"), Home(sim, "ammunition"), sim);
        }

        var high = Run(Priority.Normal, Priority.High);
        Near(high.Ammunition, 1200, 0.5f, "the munitions factory, served first, makes all it can");
        Near(high.Parts, 0, 0.5f, "and the machine shop gets nothing");
        var shortage = high.Sim.State.Reports.Single(r => r.Kind == ReportKind.Short);
        Check(shortage.Item == Data.Building("machine_shop") && shortage.Good == Good("steel"), "the report names who was short of what");

        var even = Run(Priority.Normal, Priority.Normal);
        Near(even.Parts, 900 * 600f / 1800, 0.5f, "even priority shares in proportion");
        Near(even.Ammunition, 1200 * 600f / 1800, 0.5f, "even priority shares in proportion");

        var low = Run(Priority.Low, Priority.High);
        Near(low.Parts, 0, 0.5f, "low comes after high");

        // One that can't work anyway, for want of its other input, doesn't hold goods back.
        var idle = Run(Priority.Normal, Priority.High, explosives: 0);
        Near(idle.Parts, 450, 0.5f, "the machine shop gets the steel the munitions factory can't use");
        Near(Home(idle.Sim, "steel"), 0, 0.5f, "and none is left lying");

        var off = Run(Priority.Normal, Priority.Off);
        Near(off.Ammunition, 0, 0.5f, "a facility switched off makes nothing");
        Near(off.Parts, 450, 0.5f, "and takes nothing");
    }

    public static void ADamagedFacilityMakesLess()
    {
        var sim = Quiet();
        int ironmoor = At("ironmoor"), mill = Data.Building("steel_mill");
        sim.State.Regions[ironmoor].Facilities[mill] = 1;
        sim.State.Regions[ironmoor].Damage[mill] = 0.5f;
        Give(sim, ironmoor, ("fuel", 1000), ("iron_ore", 1800));
        sim.Produce();
        Near(Stock(sim, "ironmoor", "steel"), 675, 0.5f, "half damaged makes half");
        Near(Stock(sim, "ironmoor", "iron_ore"), 675, 0.5f, "from half the ore");
    }

    /// <summary>Gives the west these regions and a neutral that lets nobody through all the others.</summary>
    static void OnlyHolds(CampaignSim sim, params string[] regions)
    {
        int neutral = Campaign.Nation("local_c"), west = West;
        foreach (var r in sim.State.Regions) r.Controller = neutral;
        foreach (string name in regions) sim.State.Regions[At(name)].Controller = west;
        sim.Settle();
    }

    /// <summary>What there is of a good for a region: on the rail grid, that of the whole grid.</summary>
    static float Stock(CampaignSim sim, string region, string good) => sim.StockAt(sim.State.Regions[At(region)].Controller, At(region))[Good(good)];
    /// <summary>What is on its way to a region of the west's.</summary>
    static float Coming(CampaignSim sim, string region, string good) => sim.Coming(West, At(region), Good(good));

    static void Mill(CampaignSim sim, string region) => sim.State.Regions[At(region)].Facilities[Data.Building("steel_mill")] = 1;

    static void Want(CampaignSim sim, string region, string good, float amount)
    {
        var goods = new float[Data.Goods.Count];
        goods[Good(good)] = amount;
        sim.State.Nations[West].Operation = new OperationStore { Region = At(region), Goods = goods };
    }

    static float Carried(CampaignSim sim, int from, int to) => sim.State.Flows.Where(f => f.From == from && f.To == to).Sum(f => f.Amount);

    public static void GoodsStopAtTheNarrowestLink()
    {
        var sim = Quiet();
        OnlyHolds(sim, "cadmere", "brackenford", "stonefell");
        ByRoad(sim, "brackenford");
        Mill(sim, "stonefell");
        Give(sim, CampaignSim.Home, ("fuel", 9000), ("iron_ore", 9000));
        // Cadmere is on the grid. On to Brackenford a level 2 road takes 2,500, and from there to Stonefell a level 1 road 1,000.
        sim.Supply();
        float Sent() => Coming(sim, "stonefell", "fuel") + Coming(sim, "stonefell", "iron_ore");
        Near(Sent(), 1000, 0.5f, "the narrowest link sets what gets through");
        Near(Home(sim, "fuel") + Home(sim, "iron_ore"), 18000 - 1000, 0.5f, "and the rest stays at home");
        Near(Carried(sim, At("cadmere"), At("brackenford")), 1000, 0.5f, "what went through each link is kept");
        Near(Carried(sim, At("brackenford"), At("stonefell")), 1000, 0.5f, "what went through each link is kept");
        Near(Stock(sim, "stonefell", "iron_ore"), 0, 0, "it is a turn on the way");
        sim.Arrive();
        Check(Stock(sim, "stonefell", "iron_ore") > 0 && sim.State.OnTheWay.Count == 0, "and then it is there");

        sim.State.Regions[At("stonefell")].TransportDamage = 0.5f;
        Array.Clear(sim.State.Regions[At("stonefell")].Stock);
        sim.Supply();
        Near(Sent(), 500, 0.5f, "wrecked roads carry less");
    }

    public static void AFullRouteSpillsIntoTheNextShortest()
    {
        var sim = Quiet();
        OnlyHolds(sim, "cadmere", "norvale", "brackenford", "stonefell");
        // A mill takes more ore than that, and fuel for its power.
        Give(sim, CampaignSim.Home, ("fuel", 9000), ("iron_ore", 1500));
        float all = 1500 + sim.PowerFuel(West, Data.Building("steel_mill"));
        // Every way into Stonefell is a level 1 road, for 1,000 a turn. Two ways are as short as each other.
        Mill(sim, "stonefell");
        sim.Supply();
        Near(Coming(sim, "stonefell", "fuel") + Coming(sim, "stonefell", "iron_ore"), all, 0.5f, "a second route makes up what the first couldn't");
        Near(Carried(sim, At("norvale"), At("stonefell")), 1000, 0.5f, "ties go by region index");
        Near(Carried(sim, At("brackenford"), At("stonefell")), all - 1000, 0.5f, "the rest goes the other way");
    }

    public static void ACutRegionGetsNothing()
    {
        var sim = Quiet();
        OnlyHolds(sim, "cadmere", "ironmoor");
        ByRoad(sim, "ironmoor");
        Mill(sim, "ironmoor");
        Give(sim, CampaignSim.Home, ("fuel", 9000));
        float needs = sim.PowerFuel(West, Data.Building("steel_mill"));
        sim.Supply();
        Near(Coming(sim, "ironmoor", "fuel"), 0, 0.01f, "there is no way to it");
        sim.State.Regions[At("brackenford")].Controller = West;
        sim.Supply();
        sim.Arrive();
        Near(Stock(sim, "ironmoor", "fuel"), needs, 0.5f, "with the way open it arrives");
    }

    public static void ForcesAreSuppliedBeforeAFactory()
    {
        var sim = Quiet();
        OnlyHolds(sim, "cadmere", "norvale");
        ByRoad(sim, "norvale");
        Mill(sim, "norvale");
        Give(sim, CampaignSim.Home, ("fuel", 9000), ("iron_ore", 9000), ("ammunition", 9000));
        var force = Army(sim, West, "norvale", 10);
        float[] upkeep = sim.NeedsOf(force), attack = sim.OperationNeeds(West, force.Units, force.Region);
        float fighting = upkeep.Sum() + attack.Sum();
        Check(fighting is > 100 and < 900, $"the case takes {fighting}");
        sim.Supply();
        Near(Coming(sim, "norvale", "ammunition"), upkeep[Good("ammunition")] + attack[Good("ammunition")], 0.5f, "the force gets its next turn's, and what an attack would take");
        Near(Coming(sim, "norvale", "iron_ore") + Coming(sim, "norvale", "fuel"), 1000 - Coming(sim, "norvale", "ammunition"), 0.5f, "and the steel mill what room is left");
        Check(Coming(sim, "norvale", "fuel") >= upkeep[Good("fuel")] + attack[Good("fuel")] - 0.5f && Coming(sim, "norvale", "iron_ore") > 0, "in that order");

        // What an operation takes is kept for it: on the grid a mill gets only the rest.
        var pool = Quiet();
        Mill(pool, "ironmoor");
        Give(pool, CampaignSim.Home, ("steel", 1000), ("parts", 1000));
        pool.State.Regions[At("ironmoor")].Damage[Data.Building("steel_mill")] = 0.5f;
        Want(pool, "merrow", "steel", 1000);
        pool.Upkeep();
        Near(pool.State.Regions[At("ironmoor")].Damage[Data.Building("steel_mill")], 0.5f, 0.001f, "repairs took the operation's goods");
        pool.State.Nations[West].Operation = null;
        pool.Upkeep();
        Near(pool.State.Regions[At("ironmoor")].Damage[Data.Building("steel_mill")], 0.25f, 0.001f, "without it they go on");
    }

    public static void VehiclesTravelByTheirSteelWeight()
    {
        int tank = Data.Unit("main_battle_tank"), steel = Data.Good("steel");
        CampaignSim Pooled(int count, params string[] held)
        {
            var sim = Quiet();
            OnlyHolds(sim, held);
            foreach (string r in held.Where(r => r != "cadmere")) { ByRoad(sim, r); sim.State.Regions[At(r)].Road = 2; }
            sim.State.Nations[West].Pool[tank] = count;
            return sim;
        }
        int Arrived(CampaignSim sim) => sim.State.Forces.Sum(f => f.Units[tank]);
        void Order(CampaignSim sim, string region, int count)
        {
            Check(sim.Give(West, new SendVehicles { Region = At(region), Unit = tank, Count = count }) == null, "sending was refused");
            Carry(sim);
            sim.Supply();
        }

        // The road into Norvale takes 2,500 a turn, and a tank weighs its 40 steel.
        var sim = Pooled(100, "cadmere", "norvale");
        Check(sim.WeightOf(West, tank) == Data.Units[tank].Cost[Data.Goods[steel].Id], "a vehicle weighs its steel");
        Order(sim, "norvale", 100);
        Check(Arrived(sim) == 62 && sim.State.Nations[West].Pool[tank] == 38, $"62 fit and the rest wait, not {Arrived(sim)}");
        Check(sim.State.Forces.Single().Region == At("norvale"), "they are a force where they were sent");
        Check(sim.State.Reports.Single(r => r.Kind == ReportKind.VehiclesLeft).Amount == 38, "those left behind are reported");
        Order(sim, "norvale", 38);
        Check(Arrived(sim) == 100 && sim.State.Forces.Count == 1, "the next turn the rest join them");

        // Goods sent first take their room, and the vehicles bring their fuel with them.
        var shared = Pooled(100, "cadmere", "norvale");
        Give(shared, CampaignSim.Home, ("parts", 500), ("fuel", 1000));
        shared.State.Shipments.Add(new Shipment { Nation = West, From = CampaignSim.Home, To = At("norvale"), Good = Data.Good("parts"), Amount = 500 });
        Order(shared, "norvale", 10);
        Check(Arrived(shared) == 10, "ten tanks fit beside the parts");
        Near(Stock(shared, "norvale", "fuel"), 240, 0.5f, "a turn's fuel for ten tanks comes with them");
        Order(shared, "norvale", 90);
        Check(Arrived(shared) < 100, "a full link took more");

        // By rail along the grid all of them go.
        var rail = Quiet();
        rail.State.Nations[West].Pool[tank] = 400;
        Order(rail, "merrow", 400);
        Check(Arrived(rail) == 400, $"{Arrived(rail)} of 400 went by rail");

        var cut = Pooled(10, "cadmere", "ironmoor");
        Order(cut, "ironmoor", 10);
        Check(Arrived(cut) == 0 && cut.State.Nations[West].Pool[tank] == 10 && cut.State.Deployments.Count == 0, "with no way there they stay at home");
        Check(cut.Give(West, new SendVehicles { Region = At("cadmere"), Unit = tank, Count = 11 }) != null, "more than the pool holds");
    }

    public static void NothingIsMadeOrLostInTransport()
    {
        var sim = NewCampaign();
        var goods = Enumerable.Range(0, Data.Goods.Count).ToList();
        float Total(int g) => sim.State.Nations.Sum(n => n.Goods[g]) + sim.State.Regions.Sum(r => r.Stock[g]) + sim.State.OnTheWay.Where(t => t.Good == g).Sum(t => t.Amount);
        Want(sim, "tarn", "ammunition", 1500);
        Check(sim.Give(West, new Send { To = At("stonefell"), Good = Good("steel"), Amount = 700, Repeat = true }) == null, "a send order is refused");
        Check(sim.Give(West, new Send { To = At("merrow"), Good = Good("steel"), Amount = 700 }) != null, "goods were sent from the grid to the grid");
        Check(sim.Give(West, new Keep { Good = Good("parts"), Amount = 900 }) == null, "a keep order is refused");
        Check(sim.Give(West, new Send { To = At("corvin"), Good = Good("steel"), Amount = 1 }) != null, "goods were sent into the enemy's region");
        foreach (var pending in sim.State.Orders) pending.Order.Apply(sim, pending.Nation);
        for (int turn = 0; turn < 3; turn++)
        {
            sim.Produce();
            var before = goods.Select(Total).ToList();
            sim.Supply();
            foreach (int g in goods) Near(Total(g), before[g], Math.Max(0.5f, before[g] * 1e-5f), $"{Data.Goods[g].Id} changed in transport");
            sim.Arrive();
            foreach (int g in goods) Near(Total(g), before[g], Math.Max(0.5f, before[g] * 1e-5f), $"{Data.Goods[g].Id} changed on arrival");
            Check(sim.State.Regions.All(r => r.Stock.All(v => v >= -0.01f && v <= Campaign.Rules.Storage.Region + 0.5f))
                && Enumerable.Range(0, sim.State.Nations.Count).All(n => sim.State.Nations[n].Goods.All(v => v >= -0.01f && v <= sim.Storage(n, CampaignSim.Home) + 0.5f)),
                "a place holds more than it can, or less than nothing");
        }
        Check(Stock(sim, "stonefell", "steel") >= 2099, $"a standing order sends every turn ({Stock(sim, "stonefell", "steel")})");
        Check(Home(sim, "parts") >= 899, "what is to be kept at home stays there");
        sim.Give(West, new Send { To = At("stonefell"), Good = Good("steel"), Amount = 0, Repeat = true });
        sim.EndTurn();
        Check(sim.State.Shipments.Count == 0, "zero stops a standing order");
    }

    static int Unit(string id) => Data.Unit(id);

    static ProductionLine Line(CampaignSim sim, string unit, float share = 1)
    {
        var line = new ProductionLine { Nation = West, Place = CampaignSim.Home, Unit = Unit(unit), Share = share };
        sim.State.Lines.Add(line);
        return line;
    }

    static CampaignSim Plant(float manpower)
    {
        var sim = Quiet();
        Build(sim, "vehicle_plant");
        Give(sim, CampaignSim.Home, ("fuel", 1000));
        sim.State.Nations[West].Manpower = manpower;
        return sim;
    }

    public static void ALineTurnsGoodsAndCrewsIntoVehicles()
    {
        int tank = Unit("main_battle_tank");
        var sim = Plant(1000);
        var line = Line(sim, "main_battle_tank");
        // A tank takes 40 steel, 20 parts and 8 electronics, and four people. There is enough for two and a half.
        Give(sim, CampaignSim.Home, ("steel", 100), ("parts", 50), ("electronics", 20));
        sim.Upkeep();
        Near(sim.State.Nations[West].Pool[tank], 2, 0, "two tanks finished");
        Near(line.Progress, 0.5f, 0.001f, "and half of one carried over");
        Near(Home(sim, "steel"), 0, 0.01f, "the goods went into them");
        Near(sim.State.Nations[West].Manpower, 1000 - 8, 0.01f, "and eight people to crew them");

        Give(sim, CampaignSim.Home, ("steel", 20), ("parts", 10), ("electronics", 4));
        sim.Upkeep();
        Near(sim.State.Nations[West].Pool[tank], 3, 0, "the half is finished");

        // With goods to spare, the plant's capacity is the limit: an hour of 35 second tanks.
        var full = Plant(10000);
        Line(full, "main_battle_tank");
        Give(full, CampaignSim.Home, ("steel", 14000), ("parts", 9000), ("electronics", 4000));
        full.Upkeep();
        Near(full.State.Nations[West].Pool[tank], 102, 0, "as many as an hour in battle would make");

        // Two lines share by their shares, and without the people for them crewed vehicles wait.
        var few = Plant(10);
        Line(few, "main_battle_tank");
        Give(few, CampaignSim.Home, ("steel", 4000), ("parts", 2000), ("electronics", 800));
        few.Upkeep();
        Near(few.State.Nations[West].Pool[tank], 2, 0, "ten people crew two tanks");
        Near(Home(few, "steel"), 4000 - 80, 0.01f, "and nothing is used on more");
        Check(few.State.Reports.Any(r => r.Kind == ReportKind.NoCrews), "idle lines are reported");

        var grown = Quiet();
        grown.State.Nations[West].Manpower = 0;
        grown.Produce();
        float people = Campaign.Theater.Regions.Where(r => r.Owner == West).Sum(r => r.Def.Population);
        Near(grown.State.Nations[West].Manpower, Campaign.Rules.Manpower.Home + Campaign.Rules.Manpower.PerPopulation * people, 0.01f,
            "people come from home and from the regions held");

        var order = NewCampaign();
        Check(order.Give(West, new SetLine { Unit = tank, Share = 2 }) == null, "a line is refused");
        Check(order.Give(West, new SetLine { Region = At("tarn"), Unit = tank, Share = 1 }) != null, "a line without a plant is accepted");
    }

    public static void RobotsNeedNoCrew()
    {
        var sim = Plant(0);
        Line(sim, "armed_robot");
        Line(sim, "main_battle_tank");
        Give(sim, CampaignSim.Home, ("steel", 2000), ("parts", 2000), ("electronics", 2000));
        sim.Upkeep();
        Check(sim.State.Nations[West].Pool[Unit("armed_robot")] > 100, "robots are built with nobody to spare");
        Check(sim.State.Nations[West].Pool[Unit("main_battle_tank")] == 0, "tanks are not");
    }

    public static void AForceWithoutFuelIsReportedAsUnsupplied()
    {
        var sim = Quiet();
        var units = new int[Data.Units.Count];
        units[Unit("main_battle_tank")] = 5;
        var force = new Force { Nation = West, Region = At("tarn"), Units = units };
        sim.State.Forces.Add(force);
        // Five tanks: a full tank of 24 each, and half of 12 rounds.
        var needs = sim.NeedsOf(force);
        Near(needs[Good("fuel")], 120, 0.01f, "fuel for a turn");
        Near(needs[Good("ammunition")], 30, 0.01f, "ammunition for a turn");

        Give(sim, At("tarn"), ("fuel", 200), ("ammunition", 200));
        sim.Upkeep();
        Near(Stock(sim, "tarn", "fuel"), 80, 0.01f, "the fuel is used");
        Check(force.Fuel == 1 && force.Ammunition == 1 && !sim.State.Reports.Any(r => r.Kind == ReportKind.Unsupplied), "a supplied force is reported short");

        Give(sim, At("tarn"), ("fuel", 30), ("ammunition", 200));
        sim.Upkeep();
        Near(force.Fuel, 0.25f, 0.001f, "it got a quarter of its fuel");
        Check(sim.State.Reports.Single(r => r.Kind == ReportKind.Unsupplied) is { } report && report.Good == Good("fuel") && report.Region == At("tarn"),
            "the shortage isn't reported");

        // Supply brings what the force will use.
        var fed = Quiet();
        ByRoad(fed, "averil"); // with no enemy next to it
        fed.State.Forces.Add(new Force { Nation = West, Region = At("averil"), Units = units });
        Give(fed, CampaignSim.Home, ("fuel", 500), ("ammunition", 500));
        fed.Supply();
        fed.Arrive();
        Near(Stock(fed, "averil", "fuel"), 120, 0.5f, "a turn's fuel is brought up");
        Near(Stock(fed, "averil", "ammunition"), 30, 0.5f, "and a turn's ammunition");
    }

    static int Tech(string id) => Data.Techs.FindIndex(t => t.Id == id);

    /// <summary>The shared definitions with one data file changed.</summary>
    static GameData DataWith(string file, string from, string to) => GameData.Load(f =>
    {
        // Git may have written the file with either kind of line ending.
        string text = File.ReadAllText(Path.Combine(DataDir, f)).ReplaceLineEndings("\n");
        if (f != file) return text;
        Check(text.Contains(from), $"{file} has no {from}");
        return text.Replace(from, to);
    });

    static void Turns(CampaignSim sim, int count)
    {
        for (int i = 0; i < count; i++) sim.EndTurn();
    }

    public static void ATechNeedsItsPrerequisites()
    {
        var sim = NewCampaign();
        int freight = Tech("freight_scheduling"), trucks = Tech("improved_trucks"), ports = Tech("port_handling"), armor = Tech("composite_armor");
        Check(sim.Give(West, new StartResearch { Tech = freight }) is { } no && no.Contains("Improved trucks"), "it was begun without what it needs");
        Check(sim.Give(West, new StartResearch { Tech = trucks }) == null, "trucks refused");
        Check(sim.Give(West, new StartResearch { Tech = ports }) == null, "ports refused");
        sim.EndTurn();
        Check(sim.Give(West, new StartResearch { Tech = armor }) != null, "a third thing at once was accepted");
        Near(sim.State.Nations[West].Progress[trucks], 50, 0.01f, "the points are split between the two");

        Turns(sim, 7);
        Check(sim.State.Nations[West].Techs.Contains(trucks) && sim.State.Nations[West].Techs.Contains(ports), "eight turns finish two of the first tier");
        Check(sim.State.Nations[West].Researching.Count == 0, "and leave room");
        Check(sim.State.Reports.Count(r => r.Kind == ReportKind.Researched && r.Nation == West) == 2, "both are reported");
        Check(sim.Give(West, new StartResearch { Tech = freight }) == null, "now it can be begun");
        sim.EndTurn();
        Near(sim.State.Nations[West].Progress[freight], 100, 0.01f, "alone it gets everything");
        Check(sim.Give(West, new StopResearch { Tech = freight }) == null, "stopping refused");
        sim.EndTurn();
        Near(sim.State.Nations[West].Progress[freight], 100, 0.01f, "what was spent is kept");

        // A technology can hold a vehicle back until it is researched.
        var game = DataWith("tech.json", "\"text\": \"Cargo trucks carry", "\"unlocks\": { \"units\": [ \"armed_robot\" ] }, \"text\": \"Cargo trucks carry");
        var locked = CampaignSim.New(CampaignData.Load(DataFile, game), 1, "west", "normal");
        var line = new SetLine { Unit = Unit("armed_robot"), Share = 1 };
        Check(locked.Give(West, line) != null, "a vehicle not yet developed was ordered");
        locked.State.Nations[West].Techs.Add(trucks);
        Check(locked.Give(West, line) == null, "a developed vehicle is refused");
    }

    public static void ATechChangesOnlyItsOwnNation()
    {
        var sim = Quiet();
        int refinery = Data.Building("refinery");
        foreach (int n in new[] { West, East })
        {
            sim.State.Nations[n].Facilities[refinery] = 1;
            sim.State.Nations[n].Goods[Good("crude_oil")] = 9000;
            sim.State.Nations[n].Goods[Good("fuel")] = 1000;
        }
        sim.State.Nations[West].Progress[Tech("efficient_refining")] = 390;
        sim.Give(West, new StartResearch { Tech = Tech("efficient_refining") });
        sim.EndTurn(); // production comes before research, so this turn's is still at the old rate
        float burned = sim.PowerFuel(West, refinery);
        Near(Home(sim, "fuel", West), 1000 + 1440 - burned, 1, "before it is finished");
        sim.EndTurn();
        Near(Home(sim, "fuel", West), 1000 + 1440 * 2.2f - burned * 2, 1, "the finished technology makes the west's refinery faster");
        Near(Home(sim, "fuel", East), 1000 + (1440 - burned) * 2, 1, "and the east's no faster");
        Check(sim.Stats(West).Buildings[refinery].ProductionSpeed > 1.19f && sim.Stats(East).Buildings[refinery].ProductionSpeed == 1, "each has its own figures");

        var copy = CampaignSave.Read(CampaignSave.Write(sim), Campaign);
        Near(copy.Stats(West).Buildings[refinery].ProductionSpeed, 1.2f, 0.001f, "a loaded campaign has them too");
    }

    public static void EveryTechModifierNamesARealStat()
    {
        // Every name that is listed changes something, so the list can't go stale.
        float[] Figures(GameData game, params string[] techs)
        {
            var stats = new ResolvedStats(game, techs);
            var all = new List<float>();
            void Read(object o)
            {
                foreach (var field in o.GetType().GetFields())
                    if (field.GetValue(o) is float v) all.Add(v);
                    else if (field.GetValue(o) is bool b) all.Add(b ? 1 : 0);
            }
            foreach (var u in stats.Units) Read(u);
            foreach (var b in stats.Buildings) Read(b);
            Read(stats.Campaign);
            return all.ToArray();
        }
        var targets = ResolvedStats.UnitStatNames.Select(s => ("unit:*", s))
            .Concat(ResolvedStats.BuildingStatNames.Select(s => ("building:*", s)))
            .Concat(ResolvedStats.CampaignStatNames.Select(c => ("campaign:" + c.Subject, c.Stat))).ToList();
        var plain = Figures(Data);
        foreach (var (target, stat) in targets)
        {
            var game = DataWith("tech.json", "[\n  {", $"[\n  {{ \"id\": \"probe\", \"name\": \"Probe\", \"modifiers\": [ {{ \"target\": \"{target}\", \"stat\": \"{stat}\", \"multiply\": 3, \"add\": 1 }} ] }},\n  {{");
            Check(!Figures(game, "probe").SequenceEqual(plain), $"{target} {stat} is listed and changes nothing");
        }

        // A misspelled one is refused when the data is read.
        foreach (var (from, to) in new[] { ("\"stat\": \"cargo\"", "\"stat\": \"crago\""), ("unit:cargo_truck", "unit:cargo_lorry"),
            ("campaign:port", "campaign:harbor"), ("\"needs\": [ \"tactical_solar\" ]", "\"needs\": [ \"lunar\" ]") })
        {
            try { DataWith("tech.json", from, to); Check(false, $"accepted {to}"); }
            catch (InvalidDataException) { }
        }
    }

    public static void TheTechTreeHasNoLoops()
    {
        try
        {
            DataWith("tech.json", "\"id\": \"tactical_solar\",", "\"id\": \"tactical_solar\", \"needs\": [ \"efficient_motors\" ],");
            Check(false, "a loop was accepted");
        }
        catch (InvalidDataException e) { Check(e.Message.Contains("needs itself"), e.Message); }
        // In the real tree everything can be reached from nothing.
        var known = new HashSet<string>(Data.Techs.Where(t => t.Tier == 0).Select(t => t.Id));
        while (Data.Techs.Find(t => !known.Contains(t.Id) && t.Needs.All(known.Contains)) is { } next) known.Add(next.Id);
        Check(known.Count == Data.Techs.Count, "a technology can't be reached");
    }

    public static void TheTechTreeHasItsShape()
    {
        var tree = Data.Techs.Where(t => t.Tier > 0).ToList();
        int Count(int tier, string branch) => tree.Count(t => t.Tier == tier && t.Branch == branch);
        int InTier(int tier) => tree.Count(t => t.Tier == tier);
        // Twelve in the first tier, twelve in the second and six in the third: two, two and one in each of the six branches.
        Check(InTier(1) == 12 && InTier(2) == 12 && InTier(3) == 6, $"the tiers hold {InTier(1)}, {InTier(2)} and {InTier(3)}");
        foreach (string branch in TechDef.Branches)
            Check(Count(1, branch) == 2 && Count(2, branch) == 2 && Count(3, branch) == 1, $"{branch} holds {Count(1, branch)}, {Count(2, branch)} and {Count(3, branch)}");

        // Within a tier the costs are close, and each tier costs about double the one before.
        foreach (int tier in new[] { 1, 2, 3 })
        {
            var costs = tree.Where(t => t.Tier == tier).Select(t => t.Cost).ToList();
            Check(costs.Max() <= costs.Min() * 1.3f, $"tier {tier} costs {costs.Min()} to {costs.Max()}");
        }
        float Average(int tier) => tree.Where(t => t.Tier == tier).Average(t => t.Cost);
        foreach (int tier in new[] { 2, 3 })
        {
            float ratio = Average(tier) / Average(tier - 1);
            Check(ratio is >= 1.6f and <= 2.4f, $"tier {tier} costs {ratio:0.00} times the one before");
        }

        foreach (var tech in tree)
        {
            // Tier 1 needs nothing or one technology; later ones need one or two.
            int needs = tech.Needs.Count;
            Check(tech.Tier == 1 ? needs <= 1 : needs is >= 1 and <= 2, $"{tech.Id} needs {needs}");
            Check(tech.Text.Length > 0, $"{tech.Id} has no text");
            // One or two stats, each changed by a tenth to a quarter.
            Check(tech.Modifiers.Select(m => (m.Target, m.Stat)).Distinct().Count() is 1 or 2, $"{tech.Id} changes more than two stats");
            Check(tech.Modifiers.All(m => m.Multiply is (>= 0.75f and <= 0.9f) or (>= 1.1f and <= 1.25f)), $"{tech.Id} changes a stat by less than a tenth or more than a quarter");
        }

        // Each major nation starts with three bonuses, and each bonus has a cost as well as a gain.
        foreach (var nation in Campaign.Nations.Where(n => n.Def.Major))
        {
            var traits = nation.Def.Traits.Select(id => Data.Techs.Single(t => t.Id == id)).ToList();
            Check(traits.Count == 3 && traits.All(t => t.Tier == 0 && t.Modifiers.Count == 2), $"{nation.Def.Id} has {traits.Count} traits");
        }
    }

    public static void EveryLocalNationHasSomethingToOffer()
    {
        // A local nation offers what its regions make: a region it holds needs a working facility to make anything.
        foreach (var nation in Campaign.Nations.Where(n => !n.Def.Major))
        {
            int index = Campaign.Nation(nation.Def.Id);
            var held = Campaign.Theater.Regions.Where(r => r.Owner == index).ToList();
            Check(held.Any(r => r.Facilities.Any(level => level > 0)), $"{nation.Def.Id} has no facility to offer anything from");
        }
    }

    public static void NoGoodCanBeBoughtMadeAndSoldForAProfitWithoutLimit()
    {
        // Making a good from bought inputs adds value, but no more than doubles it: the price is in line with what it takes.
        float Value(Dictionary<string, float> goods) => goods.Sum(kv => kv.Value * Campaign.BasePrice[Data.Good(kv.Key)]);
        foreach (var recipe in Data.Recipes.Where(r => r.Inputs.Count > 0))
        {
            float ratio = Value(recipe.Outputs) / Value(recipe.Inputs);
            Check(ratio is >= 1 and <= 2, $"{recipe.Id} is worth {ratio:0.00} times its inputs");
        }
        // Nothing is made from nothing: every good comes from a deposit through recipes that come before it, so no loop makes
        // goods without limit. The deposits themselves are finite.
        var known = new HashSet<string>(Data.Recipes.Where(r => r.Inputs.Count == 0).SelectMany(r => r.Outputs.Keys));
        bool grew = true;
        while (grew)
        {
            grew = false;
            foreach (var recipe in Data.Recipes.Where(r => r.Inputs.Count > 0 && r.Inputs.Keys.All(known.Contains)))
                foreach (string good in recipe.Outputs.Keys) grew |= known.Add(good);
        }
        var unmade = Data.Goods.Select(g => g.Id).Where(id => !known.Contains(id)).ToList();
        Check(unmade.Count == 0, $"no way to make {string.Join(", ", unmade)} from deposits");
    }

    /// <summary>Carries out the orders given, without the rest of a turn.</summary>
    static void Carry(CampaignSim sim)
    {
        foreach (var pending in sim.State.Orders) pending.Order.Apply(sim, pending.Nation);
        sim.State.Orders.Clear();
    }

    static int LocalA => Campaign.Nation("local_a");

    public static void PricesRiseWithBuying()
    {
        var sim = Quiet();
        int fuel = Good("fuel");
        var west = sim.State.Nations[West];
        float price = sim.PriceOf(fuel), money = west.Money;
        Check(sim.Give(West, new BuyGoods { Good = fuel, Amount = 2000 }) == null, "buying refused");
        Carry(sim);
        Check(sim.PriceOf(fuel) > price * 1.15f, "buying didn't raise the price");
        Near(west.Goods[fuel], 2000, 0.01f, "the goods are at home");
        Near(money - west.Money, 2000 * (price + sim.PriceOf(fuel)) / 2, 1, "paid for at the price as it rose");
        Check(sim.Give(West, new SellGoods { Good = fuel, Amount = 2000 }) == null, "selling refused");
        Carry(sim);
        Near(sim.PriceOf(fuel), price, 0.001f, "selling lowers it again");
        Check(west.Money < money, "buying and selling straight back made money");
        Check(sim.Give(West, new BuyGoods { Good = Good("electronics"), Amount = 14000 }) != null, "bought without the money");
        Check(sim.Give(West, new SellGoods { Good = fuel, Amount = 1 }) != null, "sold what isn't there");

        sim.State.Prices[fuel] = 2;
        sim.Trade();
        Near(sim.State.Prices[fuel], 1.75f, 0.001f, "prices settle back");
    }

    /// <summary>The west holds Cadmere; local_a holds Stonefell, two steps inland, with fuel to sell.</summary>
    static (CampaignSim Sim, Agreement Agreement) Trading(params string[] west)
    {
        var sim = Quiet();
        OnlyHolds(sim, west);
        sim.State.Regions[At("stonefell")].Controller = LocalA;
        sim.State.Regions[At("stonefell")].Stock[Good("fuel")] = 4000;
        var agreement = new Agreement { Id = 9000, Seller = LocalA, Buyer = West, Good = Good("fuel"), Amount = 500, Price = 2, TurnsLeft = 3 };
        sim.State.Agreements.Add(agreement);
        return (sim, agreement);
    }

    public static void AnAgreementDeliversUntilItEnds()
    {
        var (sim, agreement) = Trading("cadmere", "norvale");
        float money = sim.State.Nations[West].Money;
        for (int turn = 0; turn < 4; turn++) sim.Trade();
        Near(Home(sim, "fuel"), 1500, 0.5f, "three turns of 500");
        Near(money - sim.State.Nations[West].Money, 3000, 1, "paid as it arrived");
        Near(Stock(sim, "stonefell", "fuel"), 2500, 0.5f, "taken from the seller");
        Check(sim.State.Agreements.Count == 0 && sim.State.Reports.Any(r => r.Kind == ReportKind.AgreementEnded), "it ends, and that is reported");

        // Offered by a local nation, taken up by order.
        var real = NewCampaign();
        var offer = real.State.Offers.First(o => o.Buyer == West && o.Unit < 0);
        Check(offer.Seller == LocalA || offer.Seller == Campaign.Nation("local_c"), "only those on good terms offer");
        Check(real.Give(West, new AcceptOffer { Offer = offer.Id }) == null, "accepting refused");
        real.EndTurn();
        Check(real.State.Agreements.Single(a => a.Buyer == West).TurnsLeft == offer.Turns - 1, "it begins the same turn");
        Check(real.Give(West, new CancelAgreement { Agreement = offer.Id }) == null, "cancelling refused");
        Carry(real);
        Check(real.State.Agreements.Count == 0, "cancelled");
        Check(real.Give(West, new Embargo { Nation = offer.Seller }) == null, "an embargo refused");
        Carry(real);
        real.MakeOffers();
        Check(!real.State.Offers.Any(o => o.Buyer == West && o.Seller == offer.Seller), "there are no offers across an embargo");

        // Vehicles go to the pool when they are paid for.
        var arms = NewCampaign();
        arms.State.Offers.Add(new Offer { Id = 9001, Buyer = West, Seller = LocalA, Unit = Unit("main_battle_tank"), Amount = 5, Price = 100, Expires = 3 });
        arms.State.Regions[At("norvale")].Controller = LocalA;
        float had = arms.State.Nations[West].Money;
        Check(arms.Give(West, new AcceptOffer { Offer = 9001 }) == null, "arms refused");
        Carry(arms);
        Check(arms.State.Nations[West].Pool[Unit("main_battle_tank")] == 5, "the tanks didn't arrive");
        Near(had - arms.State.Nations[West].Money, 500, 0.01f, "and weren't paid for");
        Near(arms.State.Nations[West].Manpower, Campaign.Rules.Manpower.Start - 20, 0.01f, "and need crews");
    }

    public static void ACutRouteStopsADelivery()
    {
        var (sim, agreement) = Trading("cadmere");
        float money = sim.State.Nations[West].Money;
        sim.Trade();
        Near(Home(sim, "fuel"), 0, 0.01f, "it came through a region that lets nothing through");
        Near(sim.State.Nations[West].Money, money, 0.01f, "and was paid for");
        Check(sim.State.Reports.Single(r => r.Kind == ReportKind.DeliveryShort).Note!.Contains("no way"), "the cut route isn't reported");
        Check(agreement.TurnsLeft == 2, "the turn still counts");

        sim.State.Regions[At("norvale")].Controller = West;
        sim.Trade();
        Near(Home(sim, "fuel"), 500, 0.5f, "with the way open it arrives");

        // Over a shared border it needs no way home: here into the region next door.
        sim.State.Regions[At("norvale")].Controller = Campaign.Nation("local_c");
        // Merrow touches the seller, and has no way home.
        sim.State.Regions[At("merrow")].Controller = West;
        sim.Trade();
        Near(Stock(sim, "merrow", "fuel"), 500, 0.5f, "over the border");
    }

    public static void AnUnfriendlyNationDeniesTransit()
    {
        var (sim, _) = Trading("cadmere");
        int leon = Campaign.Nation("local_c");
        Check(!sim.CanUse(leon, West), "a nation on middling terms lets goods through");
        sim.Trade();
        Near(Home(sim, "fuel"), 0, 0.01f, "it came through");

        sim.ChangeRelations(West, leon, 30, RelationCause.Event);
        sim.Trade();
        Near(Home(sim, "fuel"), 500, 0.5f, "on good terms it lets them through");

        sim.State.Nations[leon].Embargoes[West] = true;
        sim.Trade();
        Near(Home(sim, "fuel"), 500, 0.5f, "an embargo closes its lands");
    }

    public static void AProjectWaitsForItsGoods()
    {
        var sim = Quiet();
        int mill = Data.Building("steel_mill"), ironmoor = At("ironmoor");
        Check(sim.Give(West, new Build { Region = ironmoor, Building = mill }) == null, "building refused");
        Carry(sim);
        // A steel mill costs 50 steel and 20 parts in battle: 500 and 200 here, over four turns.
        sim.Upkeep();
        Check(sim.State.Projects.Single().TurnsLeft == 4 && sim.State.Reports.Any(r => r.Kind == ReportKind.ProjectWaits), "it went on without goods");
        Give(sim, ironmoor, ("steel", 500), ("parts", 200));
        for (int turn = 0; turn < 3; turn++) sim.Upkeep();
        Check(sim.State.Regions[ironmoor].Facilities[mill] == 0, "it was done too soon");
        sim.Upkeep();
        Check(sim.State.Regions[ironmoor].Facilities[mill] == 1 && sim.State.Projects.Count == 0, "the mill isn't there");
        Near(Stock(sim, "ironmoor", "steel") + Stock(sim, "ironmoor", "parts"), 0, 0.5f, "and its goods are used");

        // Its goods are brought to it, and a road or a port can be built too.
        foreach (bool grid in new[] { true, false })
        {
            var fed = Quiet();
            OnlyHolds(fed, "cadmere", "averil");
            if (!grid) ByRoad(fed, "averil");
            Give(fed, CampaignSim.Home, ("steel", 3000), ("parts", 3000));
            Check(fed.Give(West, new Build { Region = At("averil"), Kind = ProjectKind.Road }) == null, "a road refused");
            Carry(fed);
            int road = fed.State.Regions[At("averil")].Road;
            // By road its first goods come at the end of the first turn.
            for (int turn = 0; turn < (grid ? 2 : 3); turn++)
            {
                Check(fed.State.Regions[At("averil")].Road == road, "the road was done too soon");
                fed.Supply();
                fed.Upkeep();
                fed.Arrive();
            }
            Check(fed.State.Regions[At("averil")].Road == road + 1, $"the road wasn't built from {(grid ? "the grid's" : "shipped")} goods");
        }

        Check(sim.Give(West, new Build { Region = At("cadmere"), Building = Data.Building("oil_well") }) != null, "drilled where there is no oil");
        Check(sim.Give(West, new Build { Region = At("cadmere"), Kind = ProjectKind.Port }) != null, "a port inland");
        Check(sim.Give(West, new Build { Kind = ProjectKind.Rail }) != null, "a railway at home");
        Check(sim.Give(West, new Build { Building = Data.Building("headquarters") }) != null, "a headquarters as a facility");

        // Damage is mended for goods, a part each turn.
        var hurt = Quiet();
        hurt.State.Regions[ironmoor].Facilities[mill] = 1;
        hurt.State.Regions[ironmoor].Damage[mill] = 0.5f;
        hurt.State.Regions[ironmoor].TransportDamage = 0.25f;
        hurt.Upkeep();
        Near(hurt.State.Regions[ironmoor].Damage[mill], 0.5f, 0.001f, "mended without goods");
        Give(hurt, ironmoor, ("steel", 1000), ("parts", 1000));
        hurt.Upkeep();
        Near(hurt.State.Regions[ironmoor].Damage[mill], 0.25f, 0.001f, "a quarter a turn");
        Near(hurt.State.Regions[ironmoor].TransportDamage, 0, 0.001f, "roads too");
        Near(Stock(hurt, "ironmoor", "steel"), 1000 - 125 - 100, 0.5f, "for goods");
    }

    public static void FacilitiesBurnFuelForPower()
    {
        // A steel mill draws 5. A diesel generator makes 12 from 0.05 fuel a second: 75 fuel an hour for the mill.
        var sim = Quiet();
        int mill = Data.Building("steel_mill");
        Near(sim.PowerFuel(West, mill), 5f / 12 * 0.05f * 3600, 0.01f, "what a level burns");
        Build(sim, "steel_mill", 2);
        Give(sim, CampaignSim.Home, ("fuel", 1000), ("iron_ore", 9000));
        sim.Produce();
        Near(Home(sim, "fuel"), 850, 0.5f, "two levels burned fuel for their power");
        Near(Home(sim, "steel"), 2700, 0.5f, "and worked");

        Give(sim, CampaignSim.Home, ("fuel", 75), ("steel", 0));
        sim.Produce();
        Near(Home(sim, "steel"), 1350, 0.5f, "with half the fuel they do half the work");

        // The refinery goes on whatever there is, or nothing could ever start again.
        var dry = Quiet();
        Build(dry, "refinery");
        Build(dry, "oil_well");
        dry.Produce();
        Near(Home(dry, "fuel"), 1440, 0.5f, "fuel is made without fuel to start with");
    }

    public static void SolarTechLowersFuelForPower()
    {
        var sim = Quiet();
        int mill = Data.Building("steel_mill");
        float before = sim.PowerFuel(West, mill);
        sim.State.Nations[West].Progress[Tech("tactical_solar")] = 390;
        sim.Give(West, new StartResearch { Tech = Tech("tactical_solar") });
        sim.EndTurn();
        Near(sim.PowerFuel(West, mill), before * 0.75f, 0.01f, "a quarter less with solar");
        Near(sim.PowerFuel(East, mill), before, 0.01f, "and no less for the other side");
    }

    public static void TwoNationsLeftAloneForThirtyTurnsKeepProducing()
    {
        var sim = NewCampaign();
        string[] essential = { "fuel", "steel", "parts", "electronics", "ammunition" };
        var empty = new Dictionary<string, int>();
        var majors = new[] { West, East };
        for (int turn = 0; turn < 30; turn++)
        {
            sim.EndTurn();
            foreach (int n in majors)
                foreach (string good in essential)
                {
                    string key = $"{Campaign.Nations[n].Def.Id} {good}";
                    empty[key] = sim.State.Nations[n].Goods[Good(good)] < 1 ? empty.GetValueOrDefault(key) + 1 : 0;
                    Check(empty[key] <= 3, $"{key} has been at nothing for {empty[key]} turns, at turn {turn + 1}");
                }
        }
        foreach (int n in majors)
        {
            Check(sim.State.Nations[n].Pool.Sum() > 100, "vehicles aren't being built");
            foreach (var region in sim.State.Regions.Where(r => r.Controller == n))
                Check(region.Stock.All(v => v >= 0), "a stock went below nothing");
        }
    }

    // ---- War and the opponent (PHASE4.md, 4C) ----

    static Force Army(CampaignSim sim, int nation, string region, int tanks, string unit = "main_battle_tank")
    {
        var units = new int[Data.Units.Count];
        units[Unit(unit)] = tanks;
        var force = new Force { Id = ++sim.State.LastId, Nation = nation, Region = At(region), Units = units };
        sim.State.Forces.Add(force);
        return force;
    }

    /// <summary>Goods enough in a region for whatever stands there, without roads having to bring them.</summary>
    static void Stocked(CampaignSim sim, params string[] regions)
    {
        foreach (string r in regions) Give(sim, At(r), ("fuel", 5000), ("ammunition", 5000), ("strike_drones", 1000));
    }

    static PlanOperation Plan(OperationKind kind, Force force, string target) =>
        new() { Kind = kind, From = force.Region, Target = At(target), Forces = new[] { force.Id } };

    static bool Told(CampaignSim sim, ReportKind kind, int nation) => sim.State.Reports.Any(r => r.Kind == kind && r.Nation == nation);

    public static void AForceMovesOneRegionOrThreeByRail()
    {
        var sim = Quiet();
        var regions = Campaign.Theater.Regions;
        foreach (var r in sim.State.Regions) r.Rail = 0;
        // The longest way through land of its own from an entry region: no shorter way there.
        int start = At("cadmere");
        var steps = new Dictionary<int, int> { [start] = 0 };
        var from = new Dictionary<int, int>();
        var open = new Queue<int>(steps.Keys);
        while (open.TryDequeue(out int r))
            foreach (int n in regions[r].Neighbors)
                if (sim.State.Regions[n].Controller == West && steps.TryAdd(n, steps[r] + 1)) { from[n] = r; open.Enqueue(n); }
        int far = steps.First(s => s.Value == 3).Key;
        var way = new List<int> { far };
        while (way[^1] != start) way.Add(from[way[^1]]);
        way.Reverse();

        var force = Army(sim, West, "cadmere", 5);
        Check(sim.Give(West, new MoveForce { Force = force.Id, To = way[2] }) == "That is too far for one turn", "it went two regions without rail");
        Check(sim.Give(West, new MoveForce { Force = force.Id, To = far }) != null, "it went three regions without rail");
        Check(sim.Give(East, new MoveForce { Force = force.Id, To = way[1] }) != null, "the enemy moved it");
        Check(sim.Give(West, new MoveForce { Force = force.Id, To = way[1] }) == null, "it can't go to the next region");
        sim.EndTurn();
        Check(force.Region == way[1] && Told(sim, ReportKind.Moved, West), "it didn't arrive");

        force.Region = start;
        foreach (int r in way) sim.State.Regions[r].Rail = 1;
        Check(sim.Give(West, new MoveForce { Force = force.Id, To = far }) == null, "it can't go three regions along rail");
        sim.EndTurn();
        Check(force.Region == far, "it didn't arrive by rail");
        force.Region = start;
        sim.State.Regions[way[1]].TransportDamage = 1;
        sim.State.Regions[way[2]].TransportDamage = 1;
        Check(sim.MarchRoute(West, start, far) == null, "it rides on wrecked rail");
        Check(sim.Give(West, new MoveForce { Force = force.Id, To = At("mallow") }) != null, "it marched into the enemy's land");
    }

    public static void TheViewHidesDistantForces()
    {
        var sim = Quiet();
        Army(sim, East, "ashfields", 10); // next to the west's land
        Army(sim, East, "dunmarrow", 10); // the east's way in, far behind
        sim.EndTurn();
        var view = sim.View(West);
        Check(view.Seen(At("ashfields")).Strength > 0 && view.Age(At("ashfields")) == 0, "it doesn't see the force next door");
        Check(view.Seen(At("dunmarrow")) is { Turn: -1, Strength: 0 } && view.Age(At("dunmarrow")) == -1, "it sees far behind the front");
        Check(view.Region(At("ashfields")) == null && view.Forces.All(f => f.Nation == West) && view.ForcesIn(At("ashfields")).Count() == 0, "it hands out the enemy's own figures");

        // What it saw once stays, and gets older.
        float seen = view.Seen(At("ashfields")).Strength;
        foreach (var r in sim.State.Regions.Where(r => r.Controller == West)) r.Controller = East;
        sim.State.Regions[At("cadmere")].Controller = West;
        Army(sim, East, "ashfields", 50);
        sim.EndTurn();
        sim.EndTurn();
        Check(sim.View(West).Seen(At("ashfields")).Strength == seen && sim.View(West).Age(At("ashfields")) == 2, "an old sighting changed, or doesn't say how old it is");
    }

    public static void ReconMakesTheEstimateBetter()
    {
        float Wrong(int scouts, out float error)
        {
            var sim = Quiet();
            var enemy = Army(sim, East, "ashfields", 10);
            if (scouts > 0) Army(sim, West, "merrow", scouts, "recon_vehicle");
            float off = 0;
            for (int i = 0; i < 100; i++)
            {
                sim.Look();
                off += Math.Abs(sim.View(West).Seen(At("ashfields")).Strength / sim.StrengthOf(enemy) - 1) / 100;
            }
            error = sim.View(West).Seen(At("ashfields")).Error;
            return off;
        }
        float blind = Wrong(0, out float blindError), scouted = Wrong(10, out float scoutedError);
        Near(blindError, 0.3f, 0.001f, "the error without scouts");
        Near(scoutedError, 0.15f, 0.001f, "ten scouts halve it");
        Check(scouted < blind * 0.7f && blind is > 0.1f and < 0.2f, $"the counts are off by {blind:0.00} without scouts and {scouted:0.00} with");
    }

    public static void BothLayersCountStrengthAlike()
    {
        var battle = OpenGround();
        var strength = new LogRts.Sim.Ai.Strength(new LogRts.Sim.Ai.SideView(battle, Owners.Enemy));
        // The battle has no technology, so East's bonuses are left out of this campaign: the test is about the one formula.
        const string file = "campaign/nations.json";
        string plain = DataFile(file).Replace("\"traits\": [ \"mass_firepower\", \"cheap_relays\", \"swarm_drones\" ]", "\"traits\": []");
        var sim = CampaignSim.New(CampaignData.Load(f => f == file ? plain : DataFile(f), Data), 1, "west", "normal");
        sim.State.Forces.Clear();
        for (int u = 0; u < Data.Units.Count; u++)
            Near(sim.StrengthOf(East, u), strength.Full(u), 0.001f, $"{Data.Units[u].Id} counts differently in the campaign");
        var force = Army(sim, East, "ashfields", 4);
        force.SetHealth(Unit("main_battle_tank"), 0.5f);
        Near(sim.StrengthOf(force), 2 * sim.StrengthOf(East, Unit("main_battle_tank")), 0.01f, "half its health is half its strength");
    }

    static float WinsOf(FightSide a, FightSide b, int fights = 1000)
    {
        var rng = new Rng(5);
        return (float)Enumerable.Range(0, fights).Count(_ => AutoResolve.Fight(Campaign.Rules.Combat, a, b, rng).Outcome <= FightOutcome.Win) / fights;
    }

    public static void EqualForcesWinAboutHalfTheTime()
    {
        float wins = WinsOf(new(1000, 1), new(1000, 1));
        Check(wins is > 0.45f and < 0.55f, $"equal forces win {wins:0%}");
    }

    public static void TwiceTheStrengthUsuallyWins()
    {
        float wins = WinsOf(new(2000, 1), new(1000, 1)), losses = WinsOf(new(1000, 1), new(2000, 1));
        Check(wins > 0.9f && losses < 0.1f, $"twice the strength wins {wins:0%}, half of it {losses:0%}");
    }

    public static void AnUnsuppliedForceFightsPoorly()
    {
        float with = WinsOf(new(2000, 1), new(1000, 1)), without = WinsOf(new(2000, 0), new(1000, 1));
        Check(without < 0.05f && with > 0.9f, $"twice the strength wins {with:0%} supplied and {without:0%} with nothing");
        float half = WinsOf(new(1000, 1), new(1000, 0.5f));
        Check(half > 0.6f, $"against half supply an equal force wins {half:0%}");

        // The same in an operation, where the least supply of a battle is free (G1): with nothing brought, the attack fails that would have won.
        FightOutcome Attack(bool stocked)
        {
            var sim = Quiet();
            var force = Army(sim, West, "merrow", 20);
            Army(sim, East, "ashfields", 10);
            Stocked(sim, "ashfields");
            if (stocked) Stocked(sim, "merrow");
            Near(sim.View(West).SupplyExpected(OperationKind.Offensive, At("merrow"), new[] { force }), stocked ? 1 : 0, 0.001f, "the supply it can expect");
            Check(sim.Give(West, Plan(OperationKind.Offensive, force, "ashfields")) == null, "the attack is refused");
            sim.EndTurn();
            return sim.State.Results.Single(r => !r.Minor).Outcome;
        }
        Check(Attack(true) <= FightOutcome.Win, "a supplied attack at two to one failed");
        Check(Attack(false) >= FightOutcome.Loss, "an attack without fuel or ammunition got through");
    }

    public static void FortificationHelpsTheDefender()
    {
        var sim = Quiet();
        float open = sim.CoverOf(At("ashfields"), 0), forts = sim.CoverOf(At("ashfields"), 3);
        float before = WinsOf(new(1200, 1), new(1000, 1, open)), after = WinsOf(new(1200, 1), new(1000, 1, forts));
        Check(after < before - 0.2f, $"three levels of fortification take the attacker from {before:0%} to {after:0%}");
        Check(sim.CoverOf(At("valdoro"), 0) > open, "a city is no better to defend than a plain");
    }

    public static void ForecastsAreHonest()
    {
        var rules = Campaign.Rules.Combat;
        const float error = 0.25f;
        // The odds, against what is seen, at which the forecast says 70%.
        float low = 0.8f, high = 3;
        for (int i = 0; i < 12; i++)
        {
            float middle = (low + high) / 2;
            var rng = new Rng(11);
            float chance = Enumerable.Range(0, 10).Average(_ => AutoResolve.Forecast(rules, new(1000 * middle, 1), new(1000, 1), error, rng).Chance);
            if (chance < 0.7f) low = middle; else high = middle;
        }
        // Then 500 fights against enemies that were counted that much wrong.
        var dice = new Rng(12);
        int won = 0;
        for (int i = 0; i < 500; i++)
        {
            float there = 1000, seen = there * (1 + dice.Range(-error, error));
            if (AutoResolve.Fight(rules, new(low * seen, 1), new(there, 1), dice).Outcome <= FightOutcome.Win) won++;
        }
        Check(won is >= 325 and <= 375, $"of 500 fights forecast at 70%, {won / 5f:0.0}% were won");

        // Asking changes nothing, and the answer goes by what was seen, not by what is there.
        var sim = Quiet();
        var force = Army(sim, West, "merrow", 20);
        var enemy = Army(sim, East, "ashfields", 10);
        sim.EndTurn();
        var before = CampaignSave.Write(sim);
        var forecast = sim.View(West).Forecast(OperationKind.Offensive, At("ashfields"), new[] { force });
        sim.View(West).SupplyExpected(OperationKind.Offensive, At("merrow"), new[] { force });
        Check(CampaignSave.Write(sim).SequenceEqual(before), "a forecast changed the campaign");
        enemy.Units[Unit("main_battle_tank")] = 500;
        Check(sim.View(West).Forecast(OperationKind.Offensive, At("ashfields"), new[] { force }).Chance == forecast.Chance, "the forecast knows what nobody saw");
    }

    public static void AutoResolveAgreesWithTheClashFigures()
    {
        // From campaigns --clash --seeds=1-16: strength ratio, and what each side had lost when one had lost 0.4.
        (float Ratio, float A, float B)[] real = { (0.52f, 0.41f, 0.12f), (0.77f, 0.41f, 0.27f), (1.00f, 0.39f, 0.39f), (1.46f, 0.22f, 0.41f), (1.93f, 0.11f, 0.41f), (2.89f, 0.07f, 0.42f) };
        var data = CampaignData.Load(f => f == "campaign/rules.json" ? DataFile(f).Replace("\"luck\": 0.18", "\"luck\": 0").Replace("\"pursuit\": 0.4", "\"pursuit\": 0")
            .Replace("\"breakAt\": 0.7", "\"breakAt\": 0.4") : DataFile(f), Data); // looked at when one side had lost 0.4, as the clashes were
        var rules = data.Rules.Combat;
        Check(rules is { Luck: 0, Pursuit: 0, BreakAt: 0.4f }, "luck is still in it");
        foreach (var (ratio, a, b) in real)
        {
            var fight = AutoResolve.Fight(rules, new(ratio * 1000, 1), new(1000, 1), new Rng(1));
            Near(fight.LossA, a, 0.08f, $"at {ratio} to 1 the attacker loses");
            Near(fight.LossB, b, 0.08f, $"at {ratio} to 1 the defender loses");
        }
        // Without ammunition, at equal strength, the enemy lost 0.05 times as much.
        var dry = AutoResolve.Fight(rules, new(1000, 0), new(1000, 1), new Rng(1));
        Near(dry.LossB / dry.LossA, 0.05f, 0.03f, "what a side without ammunition does");
    }

    public static void AWonOffensiveTakesTheRegion()
    {
        var sim = Quiet();
        var force = Army(sim, West, "merrow", 60);
        var enemy = Army(sim, East, "ashfields", 10);
        Stocked(sim, "merrow", "ashfields");
        int mine = Array.FindIndex(Campaign.Theater.Regions[At("ashfields")].Facilities, l => l > 0);
        sim.State.Regions[At("ashfields")].Facilities[mine] = 2;
        var order = Plan(OperationKind.Offensive, force, "ashfields");
        order.Leave = 0.25f;
        Check(sim.Give(West, order) == null, "the offensive is refused");
        float pool = sim.State.Nations[East].WarSupport;
        sim.EndTurn();
        var result = sim.State.Results.Single(r => !r.Minor);
        var region = sim.State.Regions[At("ashfields")];
        Check(result is { Captured: true, Outcome: <= FightOutcome.Win } && region.Controller == West && region.Owner == East, "six to one didn't take the region");
        Check(sim.State.Forces.Where(f => f.Nation == West && f.Region == At("merrow")).Sum(f => f.Units.Sum()) == 15, "a quarter was to stay behind");
        Check(sim.State.Forces.Any(f => f.Nation == West && f.Region == At("ashfields")), "nobody went in");
        Check(sim.State.Forces.All(f => f.Nation != East || f.Region != At("ashfields")) && sim.State.Forces.Contains(enemy), "the beaten force didn't fall back");
        Check(result.Attacker.GoodsUsed[Good("fuel")] > 0 && result.Defenders.Single().UnitsLost.Sum() > 0, "a fight without losses or fuel");
        Check(region.Facilities[mine] == 2 && region.Damage[mine] > 0 && region.Unsettled > 0, "it was taken whole");
        Check(Told(sim, ReportKind.Taken, West) && sim.State.Nations[East].WarSupport < pool, "nobody heard of it");
    }

    public static void ATakenRegionIsNoSpringboardAtOnce()
    {
        var sim = Quiet();
        var force = Army(sim, West, "merrow", 60);
        Army(sim, East, "ashfields", 5);
        Stocked(sim, "merrow", "ashfields");
        Check(sim.Give(West, Plan(OperationKind.Offensive, force, "ashfields")) == null, "the offensive is refused");
        sim.EndTurn();
        int ashfields = At("ashfields"), hold = Campaign.Rules.Operations.Capture.Hold;
        int onward = Campaign.Theater.Regions[ashfields].Neighbors.First(r => sim.State.Regions[r].Controller == East);
        Army(sim, East, Campaign.Theater.Regions[onward].Def.Id, 60); // no clash breaks through to it meanwhile
        var next = Plan(OperationKind.Offensive, force, Campaign.Theater.Regions[onward].Def.Id);
        Check(hold > 0 && force.Region == ashfields && sim.View(West).TurnsToLaunch(ashfields) == hold, "the wait isn't what the rules say");
        for (int left = hold; left > 0; left--)
        {
            string? no = sim.Give(West, next);
            Check(no?.Contains($"in {left} turn") == true, $"with {left} turns to wait it is told: {no ?? "nothing"}");
            sim.EndTurn();
        }
        Check(sim.State.Regions[ashfields].Controller == West && sim.Give(West, next) == null, "it can never go on");

        // Land of its own that it takes back, and raids, need no wait.
        Check(sim.View(West).TurnsToLaunch(At("merrow")) == 0, "its own land holds it up");
        sim.State.Regions[ashfields].Unsettled = Campaign.Rules.Operations.Capture.Turns - 1;
        Check(sim.Give(West, new CancelOperation()) == null && sim.Give(West, Plan(OperationKind.Raid, force, Campaign.Theater.Regions[onward].Def.Id)) == null, "a raid has to wait");
    }

    public static void ANationHasOneMainOperationATurn()
    {
        var sim = Quiet();
        Force a = Army(sim, West, "merrow", 20), b = Army(sim, West, "tarn", 20);
        Stocked(sim, "merrow", "tarn");
        Check(sim.Give(West, Plan(OperationKind.Offensive, a, "ashfields")) == null, "the first is refused");
        Check(sim.Give(West, Plan(OperationKind.Raid, b, "mallow")) == "There is an operation planned already", "a second was taken");
        Check(sim.Give(West, new PlanOperation { Kind = OperationKind.Buildup, From = At("tarn") }) != null, "a buildup on top was taken");
        Check(sim.Give(West, new CancelOperation()) == null && sim.Give(West, Plan(OperationKind.Raid, b, "mallow")) == null, "it can't change its mind");
        sim.State.Projects.Add(new Project { Id = ++sim.State.LastId, Nation = East, Place = At("vantor"), Kind = ProjectKind.Road, TurnsLeft = 2 });
        Check(sim.Give(East, new PlanOperation { Kind = OperationKind.Buildup, From = At("vantor") }) == null, "the other side has one of its own");
        sim.EndTurn();
        Check(sim.State.Results.Count(r => !r.Minor && r.Attacker.Nation == West) == 1 && sim.State.Results.Any(r => r.Kind == OperationKind.Raid), "it had more than one, or the wrong one");
        Check(sim.State.Nations[West].Operation == null && sim.Give(West, Plan(OperationKind.Raid, b, "mallow")) == null, "there is none next turn");
    }

    public static void ARaidDamagesIndustryAndTakesNothing()
    {
        var sim = Quiet();
        var force = Army(sim, West, "merrow", 50);
        Army(sim, East, "ashfields", 2);
        Stocked(sim, "merrow", "ashfields");
        int plant = Array.FindIndex(Campaign.Theater.Regions[At("ashfields")].Facilities, l => l > 0);
        var region = sim.State.Regions[At("ashfields")];
        region.Facilities[plant] = 2;
        Check(sim.Give(West, Plan(OperationKind.Raid, force, "ashfields")) == null, "the raid is refused");
        sim.EndTurn();
        var result = sim.State.Results.Single(r => !r.Minor);
        Check(result is { Kind: OperationKind.Raid, Captured: false, Outcome: <= FightOutcome.Win }, "the raid failed");
        Check(region.Damage[plant] > 0.3f && region.TransportDamage > 0, "it did no damage");
        Check(region.Controller == East && sim.State.Forces.Where(f => f.Nation == West).All(f => f.Region == At("merrow")), "it stayed there");
        Check(result.Attacker.UnitsLost.Sum() <= Campaign.Rules.Operations.Raid.Vehicles, "more than a small force went");
    }

    public static void ACutOffForceIsLostWhenBeaten()
    {
        var sim = Quiet();
        var force = Army(sim, West, "merrow", 80);
        var enemy = Army(sim, East, "ashfields", 10);
        Stocked(sim, "merrow", "ashfields");
        foreach (int n in Campaign.Theater.Regions[At("ashfields")].Neighbors) sim.State.Regions[n].Controller = West;
        sim.Give(West, Plan(OperationKind.Offensive, force, "ashfields"));
        sim.EndTurn();
        Check(sim.State.Regions[At("ashfields")].Controller == West, "eight to one failed");
        Check(!sim.State.Forces.Contains(enemy) && Told(sim, ReportKind.ForceLost, East), "it got away with nowhere to go");
    }

    public static void ALongFrontHasTwoOrThreeOtherFights()
    {
        var sim = Quiet();
        // The west holds land on past the start, and both sides stand everywhere, so there is a long front to draw from.
        sim.State.Regions[At("ashfields")].Controller = West;
        int front = Enumerable.Range(0, sim.State.Regions.Count).Sum(r => Campaign.Theater.Regions[r].Neighbors.Count(n => n > r && sim.AtWar(sim.State.Regions[r].Controller, sim.State.Regions[n].Controller)));
        Check(front >= 3, $"the front is only {front} borders long");
        foreach (int major in new[] { West, East })
            for (int r = 0; r < sim.State.Regions.Count; r++)
                if (sim.State.Regions[r].Controller == major)
                {
                    Army(sim, major, Campaign.Theater.Regions[r].Def.Id, 20);
                    Stocked(sim, Campaign.Theater.Regions[r].Def.Id);
                }
        var counts = new HashSet<int>();
        for (int turn = 0; turn < 12; turn++)
        {
            for (int r = 0; r < sim.State.Regions.Count; r++) Stocked(sim, Campaign.Theater.Regions[r].Def.Id);
            sim.EndTurn();
            var fights = sim.State.Results;
            Check(fights.All(f => f.Minor) && fights.Select(f => (Math.Min(f.From, f.Target), Math.Max(f.From, f.Target))).Distinct().Count() == fights.Count, "two fights in one place");
            Check(fights.Sum(f => f.Attacker.UnitsLost.Sum() + f.Defenders.Sum(d => d.UnitsLost.Sum())) <= 40, "a clash cost as much as a battle");
            counts.Add(fights.Count);
        }
        Check(counts.SetEquals(new[] { 2, 3 }), $"there were {string.Join(" or ", counts.Order())} a turn");
    }

    public static void HoldingTheKeyRegionsWins()
    {
        var keys = Campaign.Theater.Regions.Where(r => r.Def.Key).Select(r => r.Index).ToList();
        var sim = Quiet();
        foreach (int r in keys.Take(5)) sim.State.Regions[r].Controller = West;
        foreach (int r in keys.Skip(5)) sim.State.Regions[r].Controller = East;
        sim.EndTurn();
        sim.EndTurn();
        Check(!sim.State.Over && sim.State.Nations[West].KeyTurns == 2, "it ended early");
        // Losing one starts the count again.
        sim.State.Regions[keys[0]].Controller = East;
        sim.EndTurn();
        Check(sim.State.Nations[West].KeyTurns == 0, "the count went on without them");
        sim.State.Regions[keys[0]].Controller = West;
        int needed = Campaign.Rules.Victory.Turns;
        Turns(sim, needed - 1);
        Check(!sim.State.Over && sim.State.Nations[West].KeyTurns == needed - 1, "it ended a turn early");
        sim.EndTurn();
        Check(sim.State is { Over: true, End: WarEnd.KeyRegions } && sim.State.Winner == West, "holding five key regions long enough didn't win");
        int turn = sim.State.Turn;
        sim.EndTurn();
        Check(sim.State.Turn == turn && sim.State.Winner == West, "the war went on after it ended");

        var tired = Quiet();
        tired.State.Nations[West].WarSupport = 0.1f;
        tired.State.Nations[West].TurnCasualties = 1000;
        tired.EndTurn();
        Check(tired.State is { Over: true, End: WarEnd.WarSupport } && tired.State.Winner == East, "a nation without war support fights on");

        var last = Quiet();
        last.State.Turn = Campaign.Rules.Victory.LastTurn - 1;
        foreach (int r in keys) last.State.Regions[r].Controller = r == keys[0] || r == keys[1] || r == keys[2] || r == keys[3] ? East : West;
        last.EndTurn();
        Check(last.State is { Over: true, End: WarEnd.Armistice } && last.State.Winner == East, "the armistice isn't decided by key regions");
    }

    public static void HeavyLossesWearDownWarSupport()
    {
        float After(float casualties, bool supplied = true)
        {
            var sim = Quiet();
            foreach (string g in Campaign.Rules.WarSupport.Goods) if (supplied) Give(sim, CampaignSim.Home, (g, 1000));
            Check(sim.State.Nations[West].WarSupport == 70, "it starts at 70");
            sim.State.Nations[West].TurnCasualties = casualties;
            sim.EndTurn();
            return sim.State.Nations[West].WarSupport;
        }
        float quiet = After(0), bloody = After(1000);
        Check(quiet is > 69 and < 70, $"a quiet turn drifts a little to the middle, not to {quiet}");
        Near(quiet - bloody, -10 * Campaign.Rules.WarSupport.Casualties, 0.01f, "a thousand lost");
        Check(After(0, supplied: false) < quiet - 1, "shortages at home go unnoticed");
    }

    public static void ANeutralCanJoinASide()
    {
        var sim = Quiet();
        int local = Campaign.Nation("local_c"), help = Campaign.Events.ToList().FindIndex(e => e.Id == "call_for_help");
        Check(!sim.Fits(Campaign.Events[help], West, local), "it asks for help before anyone attacked it");
        sim.State.Nations[local].AttackedBy[East] = true;
        sim.State.Nations[local].Relations[West] = sim.State.Nations[West].Relations[local] = 10;
        Check(sim.Fits(Campaign.Events[help], West, local) && !sim.Fits(Campaign.Events[help], East, local), "it asks the wrong side");
        sim.State.Regions[At("valdoro")].Controller = local;
        var pending = sim.Happen(help, West, local);
        Check(sim.TextOf(pending).StartsWith(Campaign.Nations[local].Def.Name), "the text doesn't say who");
        Check(sim.Give(East, new ChooseEvent { Event = pending.Id, Choice = 0 }) != null && sim.Give(West, new ChooseEvent { Event = pending.Id, Choice = 7 }) != null, "a wrong choice was taken");
        int keys = sim.KeyRegions(West);
        Check(sim.Give(West, new ChooseEvent { Event = pending.Id, Choice = 0 }) == null, "the choice is refused");
        sim.EndTurn();
        Check(sim.SideOf(local) == West && sim.Friendly(local, West) && sim.AtWar(local, East), "it joined nobody");
        Check(sim.CanUse(local, West) && !sim.CanUse(local, East) && sim.KeyRegions(West) == keys + 1, "its land isn't open to its side only");
        Check(sim.State.Events.Count == 0 && Told(sim, ReportKind.Joined, local), "it isn't reported");
        var force = Army(sim, local, "valdoro", 5);
        Check(sim.Give(local, Plan(OperationKind.Offensive, force, "ashfields")) != null && sim.Give(local, new MoveForce { Force = force.Id, To = At("castrel") }) != null, "an ally goes to war on its own");
    }

    public static void EveryEventEffectIsKnown()
    {
        // Each kind is carried out, so that one added to the list alone is found here.
        foreach (var kind in Enum.GetValues<EventEffectKind>())
        {
            var sim = Quiet();
            int local = Campaign.Nation("local_a");
            sim.State.Nations[West].Money = 1000;
            string before = System.Text.Json.JsonSerializer.Serialize(sim.State.Nations);
            sim.Affect(West, local, new EventEffectDef { Does = kind, Kind = kind.ToString(), Good = kind == EventEffectKind.Goods ? "fuel" : null, Amount = kind == EventEffectKind.Trade ? -1 : 1 });
            Check(System.Text.Json.JsonSerializer.Serialize(sim.State.Nations) != before, $"{kind} does nothing");
        }
        foreach (var kind in Enum.GetValues<EventConditionKind>())
            Quiet().Fits(new EventDef { Conditions = { new EventConditionDef { Is = kind, Good = "fuel" } } }, West, Campaign.Nation("local_a"));

        void Refused(string from, string to, string expected)
        {
            const string file = "campaign/events.json";
            string text = DataFile(file);
            Check(text.Contains(from), $"{file} has no {from}");
            try { CampaignData.Load(f => f == file ? text.Replace(from, to) : DataFile(f), Data); }
            catch (InvalidDataException e) { Check(e.Message.Contains(file) && e.Message.Contains(expected), $"unclear error: {e.Message}"); return; }
            Check(false, $"accepted {to}");
        }
        Refused("\"kind\": \"join\"", "\"kind\": \"conquer\"", "conquer");
        Refused("\"kind\": \"neutral\"", "\"kind\": \"asleep\"", "asleep");
        Refused("\"good\": \"fuel\"", "\"good\": \"cake\"", "cake");
    }

    public static void EveryEventCanHappen()
    {
        // Sixteen campaigns with the computer on both sides, as the check plays them: each event must come up in at least one.
        var came = new System.Collections.Concurrent.ConcurrentDictionary<int, bool>();
        Parallel.For(1, 17, seed =>
        {
            var sim = CampaignSim.New(Campaign, (ulong)seed, "west", "normal");
            sim.State.Nations[Campaign.Nation("west")].Level = "normal";
            sim.State.Nations[Campaign.Nation("east")].Level = "normal";
            for (int t = 0; t < 80 && !sim.State.Over; t++)
            {
                sim.EndTurn();
                foreach (var r in sim.State.Reports)
                    if (r.Kind == ReportKind.Event) came[r.Item] = true;
                if (came.Count == Campaign.Events.Count) break; // every event has come up: no need to play on
            }
        });
        var missing = Enumerable.Range(0, Campaign.Events.Count).Where(e => !came.ContainsKey(e)).Select(e => Campaign.Events[e].Id).ToList();
        Check(missing.Count == 0, $"never came up in 16 campaigns: {string.Join(", ", missing)}");
    }

    /// <summary>The orders the computer would give for a nation now, and why, without giving them.</summary>
    static (List<CampaignOrder> Orders, List<string> Reasons) Thoughts(CampaignSim sim, int nation, string level = "normal")
    {
        var orders = new List<CampaignOrder>();
        var reasons = new List<string>();
        new StrategicAi(sim.View(nation), Campaign.Ai.Levels[level], order =>
        {
            // Checked as they would be if they were given one after another.
            if (sim.Give(nation, order) is { } no) return no;
            orders.Add(order);
            return null;
        }, reasons.Add).Think();
        sim.State.Orders.RemoveAll(o => o.Nation == nation);
        return (orders, reasons);
    }

    public static void TheAiKnowsOnlyItsView()
    {
        // It has no way to the rest of the campaign but the view.
        const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        foreach (var field in typeof(StrategicAi).GetFields(any))
            Check(field.FieldType != typeof(CampaignSim) && field.FieldType != typeof(CampaignState), $"the AI holds the campaign in {field.Name}");

        var sim = CampaignSim.New(Campaign, 4, "west", "normal");
        sim.State.Nations[West].Level = "normal";
        for (int i = 0; i < 10; i++) sim.EndTurn();
        string Decided()
        {
            var copy = CampaignSave.Read(CampaignSave.Write(sim), Campaign);
            var (orders, reasons) = Thoughts(copy, West);
            return string.Join("\n", orders.Select(o => System.Text.Json.JsonSerializer.Serialize(o))) + "\n" + string.Join("\n", reasons);
        }
        string before = Decided();
        Check(before.Length > 100, "it decided nothing");
        // Everything about the enemy that nobody told the west: forces, stock, money, plans.
        foreach (var f in sim.State.Forces.Where(f => f.Nation == East))
            for (int u = 0; u < f.Units.Length; u++) f.Units[u] *= 7;
        var enemy = sim.State.Nations[East];
        enemy.Money += 100000;
        enemy.WarSupport = 3;
        for (int g = 0; g < enemy.Goods.Length; g++) enemy.Goods[g] += 5000;
        for (int u = 0; u < enemy.Pool.Length; u++) enemy.Pool[u] += 100;
        foreach (var r in sim.State.Regions.Where(r => r.Controller == East))
        {
            r.Fortification = 3;
            for (int g = 0; g < r.Stock.Length; g++) r.Stock[g] += 1000;
        }
        Check(Decided() == before, "it decides otherwise for what it can't know");
    }

    public static void TheAiFixesItsWorstShortage()
    {
        var sim = NewCampaign();
        for (int i = 0; i < 2; i++) sim.EndTurn();
        // No steel, and nobody to make it but one mill that works like any other.
        var nation = sim.State.Nations[West];
        int steel = Good("steel"), mill = Data.Building("steel_mill");
        nation.Goods[steel] = 0;
        nation.Money = 20000;
        sim.State.Reports.RemoveAll(r => r.Good >= 0);
        sim.State.Reports.Add(new TurnReport { Turn = sim.State.Turn - 1, Kind = ReportKind.Short, Nation = West, Region = CampaignSim.Home, Good = steel, Item = Data.Building("machine_shop"), Amount = 0 });
        sim.State.Reports.Add(new TurnReport { Turn = sim.State.Turn - 1, Kind = ReportKind.Short, Nation = West, Region = CampaignSim.Home, Good = steel, Item = Data.Building("vehicle_plant"), Amount = 0 });
        var (orders, reasons) = Thoughts(sim, West);
        Check(reasons.Any(r => r.StartsWith("Short of steel")), $"it says: {string.Join("; ", reasons)}");
        Check(orders.OfType<SetPriority>().Any(o => o.Building == mill && o.Priority == Priority.High), "its mills don't go first");
        Check(orders.OfType<BuyGoods>().Any(o => o.Good == steel) || orders.OfType<AcceptOffer>().Any(o => sim.State.Offers.Any(x => x.Id == o.Offer && x.Good == steel)), "it buys none");
    }

    public static void TheAiAttacksAWeakNeighbor()
    {
        var sim = Quiet();
        var force = Army(sim, West, "merrow", 60);
        Army(sim, East, "ashfields", 3);
        Army(sim, Campaign.Nation("local_c"), "valdoro", 30);
        foreach (string r in new[] { "corvin", "mallow", "greyhorn", "vantor" }) Army(sim, East, r, 5);
        Stocked(sim, "merrow");
        sim.EndTurn();
        Stocked(sim, "merrow");
        foreach (string level in new[] { "easy", "normal", "hard" })
        {
            var attack = Thoughts(sim, West, level).Orders.OfType<PlanOperation>().SingleOrDefault();
            Check(attack is { Kind: OperationKind.Offensive } && attack.From == At("merrow") && attack.Forces.Contains(force.Id), $"{level} lets a weak neighbor be");
        }
        // But not when it can't feed the attack, and not a strong one. (Land that nobody holds, it may still walk into.)
        Army(sim, East, "ashfields", 17);
        sim.Look();
        Check(Thoughts(sim, West).Orders.OfType<PlanOperation>().Any(o => o.Kind == OperationKind.Offensive && o.Target == At("ashfields")), "three to one isn't enough for it");
        Array.Clear(sim.State.Nations[West].Goods);
        Check(Thoughts(sim, West).Orders.OfType<PlanOperation>().All(o => o.Kind != OperationKind.Offensive || o.Target != At("ashfields")), "it attacks with nothing in its tanks");
        Stocked(sim, "merrow");
        foreach (int r in Campaign.Theater.Regions[At("merrow")].Neighbors)
            if (sim.State.Regions[r].Controller != West) Army(sim, sim.State.Regions[r].Controller, Campaign.Theater.Regions[r].Def.Id, 400);
        sim.Look();
        Check(Thoughts(sim, West).Orders.OfType<PlanOperation>().All(o => o.Kind != OperationKind.Offensive), "it throws itself at a strong one");
    }

    public static void TheAiGuardsItsEntryRegions()
    {
        var sim = NewCampaign();
        sim.State.Forces.Clear();
        var entries = Campaign.Theater.Regions.Where(r => r.Entry == West).Select(r => r.Index).ToList();
        sim.State.Nations[West].Pool[Unit("main_battle_tank")] = 60;
        for (int turn = 0; turn < 4; turn++)
        {
            var (orders, _) = Thoughts(sim, West);
            foreach (var order in orders) sim.Give(West, order);
            sim.EndTurn();
        }
        foreach (int r in entries)
            Check(sim.View(West).StrengthIn(r) >= Campaign.Ai.Army.Least * 0.6f, $"{Campaign.Theater.Regions[r].Def.Name} has no guard ({sim.View(West).StrengthIn(r):0})");
        // One that is there already isn't taken away for an attack.
        for (int turn = 0; turn < 6; turn++)
        {
            foreach (var order in Thoughts(sim, West).Orders) sim.Give(West, order);
            sim.EndTurn();
        }
        Check(entries.All(r => sim.View(West).StrengthIn(r) >= Campaign.Ai.Army.Least * 0.6f), "the guard left");
    }

    public static void LocalNationsNeverAttack()
    {
        var sim = CampaignSim.New(Campaign, 2, "west", "normal");
        sim.State.Nations[West].Level = "normal";
        var locals = Enumerable.Range(0, Campaign.Nations.Count).Where(n => !Campaign.Nations[n].Def.Major).ToList();
        sim.Join(locals[0], West); // an ally doesn't either
        for (int turn = 0; turn < 25 && !sim.State.Over; turn++)
        {
            sim.EndTurn();
            Check(sim.State.Results.All(r => !locals.Contains(r.Attacker.Nation)), "a local nation attacked");
            Check(sim.State.Forces.Where(f => locals.Contains(f.Nation)).All(f => sim.State.Regions[f.Region].Owner == f.Nation), "a local nation's force left its land");
            Check(!sim.State.Reports.Any(r => r.Kind == ReportKind.Reason && locals.Contains(r.Nation)), "a local nation has plans");
        }
        Check(sim.Give(locals[1], new PlanOperation { Kind = OperationKind.Buildup, From = At("vessle") }) != null, "it may plan an operation");
    }

    public static void AWarBetweenComputersSurvivesSavingAndLoading()
    {
        CampaignSim War()
        {
            var sim = CampaignSim.New(Campaign, 6, "west", "normal");
            sim.State.Nations[West].Level = "hard";
            for (int i = 0; i < 8; i++) sim.EndTurn();
            return sim;
        }
        var straight = War();
        var loaded = CampaignSave.Read(CampaignSave.Write(War()), Campaign);
        for (int i = 0; i < 8; i++)
        {
            straight.EndTurn();
            loaded.EndTurn();
        }
        Check(CampaignSave.Write(loaded).SequenceEqual(CampaignSave.Write(straight)), "a loaded war went its own way");
    }

    public static void EveryRegionFacilityAndOrderHasADescription()
    {
        var data = Campaign;
        var texts = data.Descriptions;
        void Each(string what, IEnumerable<string> ids, Dictionary<string, string> written)
        {
            var wanted = ids.ToList();
            foreach (string id in wanted)
                Check(written.TryGetValue(id, out var text) && text.Trim().EndsWith('.'), $"{what} '{id}' has no sentence in descriptions.json");
            foreach (string id in written.Keys) Check(wanted.Contains(id), $"descriptions.json describes an unknown {what}, '{id}'");
        }
        Each("region", data.Theater.Regions.Select(r => r.Def.Id), texts.Regions);
        Each("facility", Data.Buildings.Where((_, b) => data.IsFacility(b)).Select(b => b.Id), texts.Facilities);
        Each("infrastructure", Enum.GetValues<ProjectKind>().Where(k => k != ProjectKind.Facility).Select(k => k.ToString().ToLowerInvariant()), texts.Infrastructure);
        var orders = typeof(CampaignOrder).GetCustomAttributes(typeof(System.Text.Json.Serialization.JsonDerivedTypeAttribute), false)
            .Cast<System.Text.Json.Serialization.JsonDerivedTypeAttribute>().Select(a => (string)a.TypeDiscriminator!);
        Each("order", orders, texts.Orders);
    }

    // ---- Battles the player fights ----

    /// <summary>A campaign that has stopped for the player's attack from Merrow Plain on Ashfields, or for a raid.</summary>
    static CampaignSim AtBattle(OperationKind kind = OperationKind.Offensive, ulong seed = 1)
    {
        var sim = NewCampaign(seed);
        sim.PlayBattles = true;
        int from = Campaign.Theater.Region("merrow"), target = Campaign.Theater.Region("ashfields");
        Check(sim.Give(West, new PlanOperation { Kind = kind, From = from, Target = target, Forces = sim.View(West).ForcesIn(from).Select(f => f.Id).ToArray() }) == null, "refused");
        sim.EndTurn();
        return sim;
    }

    public static void TheTurnStopsForThePlayersBattle()
    {
        var sim = AtBattle();
        Check(sim.State.Battle != null && sim.PlayerAttacks && sim.State.Turn == 0, "the turn went on without the battle");
        Check(sim.Give(West, new BuyGoods { Good = 0, Amount = 10 }) != null, "orders are taken in the middle of a turn");
        sim.EndTurn();
        Check(sim.State.Battle != null && sim.State.Turn == 0, "ending the turn again skips the battle");

        // Saved and loaded there, and left to the computer: the same as a turn that never stopped.
        var loaded = CampaignSave.Read(CampaignSave.Write(sim), Campaign);
        loaded.PlayBattles = true;
        loaded.EndBattle(null);
        Check(loaded.State.Battle == null && loaded.State.Turn == 1, "the turn doesn't go on after the battle");
        var never = NewCampaign();
        int from = Campaign.Theater.Region("merrow");
        never.Give(West, new PlanOperation { Kind = OperationKind.Offensive, From = from, Target = Campaign.Theater.Region("ashfields"), Forces = never.View(West).ForcesIn(from).Select(f => f.Id).ToArray() });
        never.EndTurn();
        Check(CampaignSave.Write(loaded).SequenceEqual(CampaignSave.Write(never)), "stopping for a battle changes what is worked out");
    }

    public static void ABattleGoesBackIntoTheCampaign()
    {
        int tank = Data.Unit("main_battle_tank"), target = Campaign.Theater.Region("ashfields"), from = Campaign.Theater.Region("merrow");
        foreach (bool won in new[] { true, false })
        {
            var sim = AtBattle();
            var (sent, met) = sim.BattleForces();
            var setup = sim.BattleSetup();
            Check(setup.Forces.Where(f => f.Owner == Owners.Player && f.Unit == "main_battle_tank").Sum(f => f.Count) == sent[tank], "other tanks fight than were sent");
            // Two tanks come back, one of them badly hurt, with ten robots built on the way; the enemy keeps one tank.
            var result = new BattleResult { Outcome = won ? "victory" : "withdrawn", Seconds = 1200 };
            result.Survivors.Add(new SurvivorResult { Unit = "main_battle_tank", Health = 1 });
            result.Survivors.Add(new SurvivorResult { Unit = "main_battle_tank", Health = 0.2f });
            for (int i = 0; i < 10; i++) result.Survivors.Add(new SurvivorResult { Unit = "armed_robot", Health = 1 });
            result.EnemySurvivors.Add(new SurvivorResult { Unit = "main_battle_tank", Health = 1 });
            sim.EndBattle(result);
            var told = sim.State.Results.Single(r => r.Played);
            Check(told.Captured == won && sim.View(West).IsFriendly(target) == won, $"won {won}, but the region says otherwise");
            Check(told.Attacker.UnitsLost[tank] == sent[tank] - 2, $"{told.Attacker.UnitsLost[tank]} tanks lost of {sent[tank]}");
            Check(told.Defenders.Sum(d => d.UnitsLost[tank]) == met[tank] - 1, "the enemy's losses are wrong");
            var force = sim.State.Forces.Where(f => f.Nation == West && f.Region == (won ? target : from)).ToList();
            Check(force.Sum(f => f.Units[tank]) is > 0 and <= 2, $"{force.Sum(f => f.Units[tank])} tanks are left");
            Check(force.Sum(f => f.Units[Data.Unit("armed_robot")]) <= sent[Data.Unit("armed_robot")], "more came back than were sent");
            Check(force.All(f => f.HealthOf(tank) < 0.9f), "the damage is forgotten");
        }
    }

    [Long]
    public static void EveryRegionCanBeFoughtOver()
    {
        var failed = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(Enumerable.Range(0, Campaign.Theater.Regions.Count), region =>
        {
            var sim = AtBattle();
            // The same battle, moved: only the ground is another.
            sim.BattleOperation!.Target = region;
            sim.State.Regions[region].Controller = East;
            foreach (var f in sim.State.Forces.Where(f => f.Nation == East).ToList()) f.Region = region;
            try { BattleSim.New(Data, sim.BattleSetup()); }
            catch (InvalidDataException e) { failed.Add($"{Campaign.Theater.Regions[region].Def.Name}: {e.Message}"); }
        });
        Check(failed.IsEmpty, string.Join("; ", failed));
    }

    public static void ARaidIsWonByDestroyingDepots()
    {
        var sim = AtBattle(OperationKind.Raid);
        var setup = sim.BattleSetup();
        var battle = BattleSim.New(Data, setup);
        Check(battle.State.RaidTargets == Campaign.Rules.Operations.Battle.Depots && battle.RaidLeft == setup.Goal!.Raid, $"{battle.State.RaidTargets} depots, {battle.RaidLeft} to go");
        // Everything armed goes from depot to depot.
        var units = Enumerable.Range(0, battle.State.UnitCount).Where(i => battle.State.Units[i].Owner == Owners.Player && battle.StatsOf(battle.State.Units[i]).Range > 0)
            .Select(i => battle.State.Units[i].Id).ToList();
        while (battle.State.Outcome == BattleOutcome.None)
        {
            if (battle.State.Tick % 100 == 0 && battle.State.Buildings.Where(b => b.Owner == Owners.Enemy && Data.Buildings[b.Type].Id == "depot"
                    && !battle.State.Structures.Exists(s => s.Id == b.Id)) // the base of the region's own industry doesn't count
                .OrderBy(b => (b.Center - battle.Hubs[0].Center).Length()).FirstOrDefault() is { } depot
                && battle.Attack(units, depot.Id, Owners.Player) != null) battle.AttackMove(units, depot.Center, Owners.Player);
            battle.Tick();
        }
        Check(battle.State.Outcome == BattleOutcome.Victory && battle.SecondsLeft > 0, $"{battle.State.Outcome} with {battle.RaidLeft} depots to go");
    }

    public static void TimeRunsOutForTheAttacker()
    {
        foreach (int attacker in new[] { Owners.Player, Owners.Enemy })
        {
            var setup = AtBattle().BattleSetup();
            setup.Commanders.Clear();
            setup.Goal = new GoalSpec { Attacker = attacker, Minutes = 0.1f };
            var battle = BattleSim.New(Data, setup);
            for (int i = 0; i < 70; i++) battle.Tick();
            Check(battle.State.Outcome == (attacker == Owners.Player ? BattleOutcome.Defeat : BattleOutcome.Victory), $"{battle.State.Outcome}");
        }
    }

    public static void WaitingOrdersHoldBackThePoolAndCanBeTakenBack()
    {
        var sim = CampaignSim.New(Campaign, 1, "west", "normal");
        int west = Campaign.Nation("west"), tank = Data.Unit("main_battle_tank"), region = Campaign.Theater.Region("cadmere");
        var view = sim.View(west);
        sim.State.Nations[west].Pool[tank] = 5;
        var units = new int[Data.Units.Count];
        units[tank] = 3;
        Check(sim.Give(west, new FormForce { Region = region, Units = units }) == null, "the force is ordered");
        Check(sim.View(west).PoolFree(tank) == 2, "three of the five are spoken for");
        int tech = Data.Techs.FindIndex(t => t.Id == "improved_trucks");
        sim.Give(west, new StartResearch { Tech = tech });
        Check(sim.View(west).Researching.Contains(tech) && !sim.View(west).ResearchIdle, "what is waiting counts");
        foreach (var order in sim.View(west).Waiting.ToList()) sim.Withdraw(west, order);
        Check(sim.View(west).PoolFree(tank) == 5 && sim.View(west).Researching.Count == 0 && sim.View(west).ResearchIdle, "taking an order back undoes it");
        var possible = Enumerable.Range(0, Data.Techs.Count).Where(t => sim.View(west).Refusal(new StartResearch { Tech = t }) == null).Take(3).ToList();
        foreach (int t in possible.Take(2)) Check(sim.Give(west, new StartResearch { Tech = t }) == null, "two can be started");
        Check(sim.Give(west, new StartResearch { Tech = possible[2] }) != null, "a third can't, though none has begun yet");
        sim.Give(west, new StopResearch { Tech = possible[0] });
        Check(sim.Give(west, new StartResearch { Tech = possible[2] }) == null, "stopping one makes room in the same turn");
        foreach (var order in sim.View(west).Waiting.ToList()) sim.Withdraw(west, order);
        Check(view.History.Count == 0 && sim.State.History.Count == 1, "the course of the war is kept, and not told while it goes on");
        sim.EndTurn();
        Check(sim.State.History.Count == 2 && sim.State.History[1].Regions[west] > 0, "each turn is recorded");
    }

    public static void AShortageSaysWhy()
    {
        var sim = CampaignSim.New(Campaign, 1, "west", "normal");
        int west = Campaign.Nation("west"), region = Campaign.Theater.Region("stonefell"); // off the rail grid
        int parts = Data.Good("parts"), steel = Data.Good("steel"), drones = Data.Good("strike_drones");
        void Short(int good, int building = -1) =>
            sim.State.Reports.Add(new TurnReport { Kind = ReportKind.Short, Nation = west, Region = region, Good = good, Amount = 0.5f, Item = building });
        void Empty(int good)
        {
            sim.State.Nations[west].Goods[good] = 0;
            foreach (var r in sim.State.Regions) r.Stock[good] = 0;
        }
        ShortWhy Why(int good) => sim.View(west).Shortages().First(s => s.Good == good && s.Place == region).Why;

        Short(parts);
        sim.State.Nations[west].Goods[parts] = 1000;
        Check(Why(parts) == ShortWhy.NoWay, "there is plenty at home, so it didn't get through");
        sim.State.Regions[region].Stock[parts] = 100;
        sim.State.Regions[region].Keep[parts] = 100;
        Short(parts, Data.Building("vehicle_plant"));
        Check(Why(parts) == ShortWhy.Kept, "what is there is kept back from the plant");
        sim.State.Reports.RemoveAt(sim.State.Reports.Count - 1);
        sim.State.Regions[region].Stock[parts] = sim.State.Regions[region].Keep[parts] = 0;
        Empty(parts);
        Check(Why(parts) == ShortWhy.TooLittle, "the machine shops run, and it isn't enough");
        Short(steel, Data.Building("machine_shop"));
        Check(Why(parts) == ShortWhy.NoInput, "the machine shop went short of steel");
        Empty(drones);
        sim.State.Nations[west].Facilities[Data.Building("drone_factory")] = 0;
        Short(drones);
        Check(Why(drones) == ShortWhy.NoFacility, "nothing makes drones");
    }
}
