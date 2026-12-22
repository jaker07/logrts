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
        Refused(nations, "\"traits\": []", "\"traits\": [\"warp_drive\"]", "west", "warp_drive");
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

    static CampaignSim NewCampaign(ulong seed = 1) => CampaignSim.New(Campaign, seed, "west", "normal");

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
        return sim;
    }

    static int West => Campaign.Nation("west");
    static int East => Campaign.Nation("east");
    static int At(string region) => Campaign.Theater.Region(region);
    static int Good(string id) => Data.Good(id);
    static float Home(CampaignSim sim, string good, int? nation = null) => sim.State.Nations[nation ?? West].Goods[Good(good)];

    static void Give(CampaignSim sim, int region, params (string Good, float Amount)[] goods)
    {
        var stock = region == CampaignSim.Home ? sim.State.Nations[West].Goods : sim.State.Regions[region].Stock;
        foreach (var (good, amount) in goods) stock[Good(good)] = amount;
    }

    static void Build(CampaignSim sim, string building, int level = 1) => sim.State.Nations[West].Facilities[Data.Building(building)] = level;

    public static void AFacilityLevelMakesATurnsWorthOfItsBattleBuilding()
    {
        // The table in PHASE4.md: steel 1,080, fuel 1,440, parts 720, electronics 480.
        foreach (var (building, good, made, level) in new[]
        {
            ("steel_mill", "steel", 1080f, 1), ("refinery", "fuel", 1440f, 1), ("machine_shop", "parts", 720f, 1), ("electronics_plant", "electronics", 480f, 1),
            ("steel_mill", "steel", 2160f, 2), ("oil_well", "crude_oil", 1800f, 1),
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
        Near(Home(chain, "parts"), 720, 0.5f, "parts from ore dug this turn");
        Near(Home(chain, "steel"), 1080 - 960, 0.5f, "what the machine shop left");
        Near(Home(chain, "iron_ore"), 0, 0.5f, "all the ore went into steel");

        // There is room for only so much.
        var full = Quiet();
        Build(full, "steel_mill");
        Give(full, CampaignSim.Home, ("fuel", 1000), ("iron_ore", 1800), ("steel", Campaign.Rules.Storage.Home - 80));
        full.Produce();
        Near(Home(full, "steel"), Campaign.Rules.Storage.Home, 0.5f, "stores are full");
        Check(full.State.Reports.Any(r => r.Kind == ReportKind.Lost && r.Good == Good("steel") && Math.Abs(r.Amount - 1000) < 1), "what didn't fit is reported");
    }

    public static void ShortInputsGoToHighPriorityFirst()
    {
        // The machine shop wants 960 steel and the munitions factory 600. There is 600.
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
        Near(even.Parts, 720 * 600f / 1560, 0.5f, "even priority shares in proportion");
        Near(even.Ammunition, 1200 * 600f / 1560, 0.5f, "even priority shares in proportion");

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
        Near(sim.State.Regions[ironmoor].Stock[Good("steel")], 540, 0.5f, "half damaged makes half");
        Near(sim.State.Regions[ironmoor].Stock[Good("iron_ore")], 900, 0.5f, "from half the ore");
    }

    /// <summary>Gives the west these regions and a neutral that lets nobody through all the others.</summary>
    static void OnlyHolds(CampaignSim sim, params string[] regions)
    {
        int neutral = Campaign.Nation("local_c"), west = West;
        foreach (var r in sim.State.Regions) r.Controller = neutral;
        foreach (string name in regions) sim.State.Regions[At(name)].Controller = west;
    }

    static float Stock(CampaignSim sim, string region, string good) => sim.State.Regions[At(region)].Stock[Good(good)];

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
        OnlyHolds(sim, "cadmere", "norvale");
        Give(sim, CampaignSim.Home, ("fuel", 9000));
        Want(sim, "norvale", "fuel", 4000);
        // Home to Cadmere takes 7,000; on to Norvale, a level 1 road and rail take 1,000 and 1,500.
        sim.Supply();
        Near(Stock(sim, "norvale", "fuel"), 2500, 0.5f, "the narrowest link sets what gets through");
        Near(Home(sim, "fuel"), 9000 - 2500, 0.5f, "and the rest stays at home");
        Near(Carried(sim, CampaignSim.Home, At("cadmere")), 2500, 0.5f, "what went through each link is kept");
        Near(Carried(sim, At("cadmere"), At("norvale")), 2500, 0.5f, "what went through each link is kept");

        sim.State.Regions[At("norvale")].Stock[Good("fuel")] = 0;
        sim.State.Regions[At("norvale")].TransportDamage = 0.5f;
        sim.Supply();
        Near(Stock(sim, "norvale", "fuel"), 1250, 0.5f, "wrecked roads carry less");
    }

    public static void AFullRouteSpillsIntoTheNextShortest()
    {
        var sim = Quiet();
        OnlyHolds(sim, "cadmere", "norvale", "brackenford", "stonefell");
        Give(sim, CampaignSim.Home, ("fuel", 9000));
        // Every way into Stonefell is a level 1 road, for 1,000 a turn. Two ways are as short as each other.
        Want(sim, "stonefell", "fuel", 1500);
        sim.Supply();
        Near(Stock(sim, "stonefell", "fuel"), 1500, 0.5f, "a second route makes up what the first couldn't");
        Near(Carried(sim, At("norvale"), At("stonefell")), 1000, 0.5f, "ties go by region index");
        Near(Carried(sim, At("brackenford"), At("stonefell")), 500, 0.5f, "the rest goes the other way");
    }

    public static void ACutRegionGetsNothing()
    {
        var sim = Quiet();
        OnlyHolds(sim, "cadmere", "ironmoor");
        Give(sim, CampaignSim.Home, ("fuel", 9000));
        Want(sim, "ironmoor", "fuel", 500);
        sim.Supply();
        Near(Stock(sim, "ironmoor", "fuel"), 0, 0.01f, "there is no way to it");
        sim.State.Regions[At("brackenford")].Controller = West;
        sim.Supply();
        Near(Stock(sim, "ironmoor", "fuel"), 500, 0.5f, "with the way open it arrives");
    }

    public static void AnOperationIsSuppliedBeforeAFactory()
    {
        var sim = Quiet();
        OnlyHolds(sim, "cadmere", "norvale");
        sim.State.Regions[At("norvale")].Facilities[Data.Building("steel_mill")] = 1;
        Give(sim, CampaignSim.Home, ("fuel", 9000), ("iron_ore", 9000));
        Want(sim, "norvale", "parts", 2000);
        sim.State.Nations[West].Goods[Good("parts")] = 9000;
        sim.Supply();
        Near(Stock(sim, "norvale", "parts"), 2000, 0.5f, "the operation gets all it asks for");
        Near(Stock(sim, "norvale", "iron_ore") + Stock(sim, "norvale", "fuel"), 500, 0.5f, "and the steel mill what room is left");
    }

    public static void VehiclesTravelByTheirSteelWeight()
    {
        int tank = Data.Unit("main_battle_tank"), steel = Data.Good("steel");
        CampaignSim Pooled(int count, params string[] held)
        {
            var sim = Quiet();
            OnlyHolds(sim, held);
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

        // The road and rail into Norvale take 2,500 a turn, and a tank weighs its 40 steel.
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

        var cut = Pooled(10, "cadmere", "ironmoor");
        Order(cut, "ironmoor", 10);
        Check(Arrived(cut) == 0 && cut.State.Nations[West].Pool[tank] == 10 && cut.State.Deployments.Count == 0, "with no way there they stay at home");
        Check(cut.Give(West, new SendVehicles { Region = At("cadmere"), Unit = tank, Count = 11 }) != null, "more than the pool holds");
    }

    public static void NothingIsMadeOrLostInTransport()
    {
        var sim = NewCampaign();
        var goods = Enumerable.Range(0, Data.Goods.Count).ToList();
        float Total(int g) => sim.State.Nations.Sum(n => n.Goods[g]) + sim.State.Regions.Sum(r => r.Stock[g]);
        Want(sim, "tarn", "ammunition", 1500);
        Check(sim.Give(West, new Send { To = At("merrow"), Good = Good("steel"), Amount = 700, Repeat = true }) == null, "a send order is refused");
        Check(sim.Give(West, new Keep { Good = Good("parts"), Amount = 900 }) == null, "a keep order is refused");
        Check(sim.Give(West, new Send { To = At("corvin"), Good = Good("steel"), Amount = 1 }) != null, "goods were sent into the enemy's region");
        foreach (var pending in sim.State.Orders) pending.Order.Apply(sim, pending.Nation);
        for (int turn = 0; turn < 3; turn++)
        {
            sim.Produce();
            var before = goods.Select(Total).ToList();
            sim.Supply();
            foreach (int g in goods) Near(Total(g), before[g], Math.Max(0.5f, before[g] * 1e-5f), $"{Data.Goods[g].Id} changed in transport");
            Check(sim.State.Regions.All(r => r.Stock.All(v => v >= -0.01f && v <= Campaign.Rules.Storage.Region + 0.5f))
                && sim.State.Nations.All(n => n.Goods.All(v => v >= -0.01f && v <= Campaign.Rules.Storage.Home + 0.5f)), "a place holds more than it can, or less than nothing");
        }
        Check(Stock(sim, "merrow", "steel") >= 2099, $"a standing order sends every turn ({Stock(sim, "merrow", "steel")})");
        Check(Home(sim, "parts") >= 899, "what is to be kept at home stays there");
        sim.Give(West, new Send { To = At("merrow"), Good = Good("steel"), Amount = 0, Repeat = true });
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
        OnlyHolds(fed, "cadmere");
        fed.State.Forces.Add(new Force { Nation = West, Region = At("cadmere"), Units = units });
        Give(fed, CampaignSim.Home, ("fuel", 500), ("ammunition", 500));
        fed.Supply();
        Near(Stock(fed, "cadmere", "fuel"), 120, 0.5f, "a turn's fuel is brought up");
        Near(Stock(fed, "cadmere", "ammunition"), 30, 0.5f, "and a turn's ammunition");
    }

    static int Tech(string id) => Data.Techs.FindIndex(t => t.Id == id);

    /// <summary>The shared definitions with one data file changed.</summary>
    static GameData DataWith(string file, string from, string to) => GameData.Load(f =>
    {
        string text = File.ReadAllText(Path.Combine(DataDir, f));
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

        sim.ChangeRelations(West, leon, 30);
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
        var fed = Quiet();
        OnlyHolds(fed, "cadmere", "averil");
        Give(fed, CampaignSim.Home, ("steel", 3000), ("parts", 3000));
        Check(fed.Give(West, new Build { Region = At("cadmere"), Kind = ProjectKind.Road }) == null, "a road refused");
        Carry(fed);
        int road = fed.State.Regions[At("cadmere")].Road;
        for (int turn = 0; turn < 2; turn++) { fed.Supply(); fed.Upkeep(); }
        Check(fed.State.Regions[At("cadmere")].Road == road + 1, "the road wasn't built from shipped goods");

        Check(fed.Give(West, new Build { Region = At("cadmere"), Building = Data.Building("oil_well") }) != null, "drilled where there is no oil");
        Check(fed.Give(West, new Build { Region = At("cadmere"), Kind = ProjectKind.Port }) != null, "a port inland");
        Check(fed.Give(West, new Build { Kind = ProjectKind.Rail }) != null, "a railway at home");
        Check(fed.Give(West, new Build { Building = Data.Building("headquarters") }) != null, "a headquarters as a facility");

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
        Near(Home(sim, "steel"), 2160, 0.5f, "and worked");

        Give(sim, CampaignSim.Home, ("fuel", 75), ("steel", 0));
        sim.Produce();
        Near(Home(sim, "steel"), 1080, 0.5f, "with half the fuel they do half the work");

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
}
