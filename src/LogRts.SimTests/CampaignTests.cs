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
}
