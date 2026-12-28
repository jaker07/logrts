using System.Diagnostics;
using System.Globalization;
using LogRts.Campaign;

namespace LogRts.SimTests;

/// <summary>
/// Whole campaigns between two computer players, several seeds side by side (PHASE4.md, A4 and C6):
///   -- campaigns [--seeds=1-8] [--turns=80] [--a=normal] [--b=normal] [--log=FOLDER]
///   --nohelp        nobody is sent help when attacked, and nobody reckons with it: what the rule changes
///   -- campaigns --check    the limits of C6: 400 seeds at equal levels and 400 of hard against easy, about a minute; use -c Release;
///                           (--played plays the west's battles in real time: PlayedWars.cs)
///                           --even leaves out the second half, and fewer --seeds try something quickly
/// The levels are the west's and the east's; "none" leaves a nation without orders.
/// </summary>
static class Campaigns
{
    /// <summary>What the checks look at in one campaign.</summary>
    sealed class Played
    {
        public int Seed;
        public string A = "", B = "";
        public CampaignSim? Sim;
        public string? Failed;
        public double Seconds;
        /// <summary>The longest run of turns that an essential good was at nothing at home, and that one was piled up.</summary>
        public int Empty, Piled;
        /// <summary>The longest run of turns that one was at nothing while forces, factories or works went short of it, and not only the vehicle plants.</summary>
        public int Starved;
        public string EmptyGood = "", PiledGood = "";
        /// <summary>The turn in which a force first had a kind of new vehicle.</summary>
        public Dictionary<string, int> FirstSeen = new();
        /// <summary>The longest run piled up of every good that was, for more turns than the check allows.</summary>
        public Dictionary<string, int> AllPiled = new();
        /// <summary>Goods that left home in the first ten turns.</summary>
        public float[] Shipped = Array.Empty<float>();
        public int Clashes, Taken, Offensives, Raids, Buildups, Won;
        /// <summary>Of the attacks on a major nation's land: how many there were, how many were beaten off, and the same of those where help came.</summary>
        public int[] Attacks = new int[2], Beaten = new int[2], Helped = new int[2], HelpedBeaten = new int[2];
        public int Undefended;
        public int[] LongestIdle = new int[2];
    }

    static readonly string[] Essential = { "fuel", "steel", "parts", "electronics", "ammunition" };

    public static int Run(string[] args)
    {
        string? Value(string name) => args.FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..];
        bool check = args.Contains("--check");
        var range = (Value("seeds") ?? (check ? "1-400" : "1-8")).Split('-');
        int first = int.Parse(range[0]), last = int.Parse(range[^1]);
        int turns = int.Parse(Value("turns") ?? "80");
        string a = Value("a") ?? "normal", b = Value("b") ?? "normal";
        string? logs = Value("log");
        if (args.Contains("--nohelp")) (Tests.Campaign.Ai.Answer.Gain, Tests.Campaign.Ai.Answer.Expect) = (2, 0);
        if (logs != null) Directory.CreateDirectory(logs);

        var clock = Stopwatch.StartNew();
        var games = Enumerable.Range(first, last - first + 1).Select(seed => new Played { Seed = seed, A = a, B = b }).ToList();
        int even = games.Count;
        // Each side is the hard one half of the time, so that the map can't decide it.
        bool uneven = check && !args.Contains("--even");
        if (uneven) games.AddRange(Enumerable.Range(first, even).Select(seed => new Played { Seed = seed, A = seed % 2 == 0 ? "hard" : "easy", B = seed % 2 == 0 ? "easy" : "hard" }));
        // No more at once than there are cores, or each takes longer the more there are to play.
        Parallel.ForEach(games, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, game =>
        {
            try { Play(game, turns, logs); }
            catch (Exception e) { game.Failed = e.ToString(); }
        });

        var data = Tests.Campaign;
        Console.WriteLine("seed nation level   turns regions  key support  people lost  goods at home  in theater    money   pool  forces  techs");
        foreach (var game in games)
        {
            if (game.Sim is not { } sim) { Console.WriteLine($"{game.Seed,4} FAILED {game.Failed}"); continue; }
            for (int n = 0; n < data.Nations.Count; n++)
            {
                if (!data.Nations[n].Def.Major) continue;
                var nation = sim.State.Nations[n];
                var held = Enumerable.Range(0, sim.State.Regions.Count).Where(r => sim.State.Regions[r].Controller == n).ToList();
                Console.WriteLine($"{game.Seed,4} {data.Nations[n].Def.Id,-6} {nation.Level ?? "none",-6} {sim.State.Turn,6} {held.Count,7} {sim.KeyRegions(n),4} {nation.WarSupport,7:0} {nation.Casualties,12:0} "
                    + $"{nation.Goods.Sum(),14:0} {held.Sum(r => sim.State.Regions[r].Stock.Sum()),11:0} {nation.Money,8:0} {nation.Pool.Sum(),6} "
                    + $"{sim.State.Forces.Where(f => f.Nation == n).Sum(f => f.Units.Sum()),7} {nation.Techs.Count,6}");
            }
            string winner = sim.State.Winner < 0 ? "nobody" : data.Nations[sim.State.Winner].Def.Id;
            Console.WriteLine($"     {winner} won ({sim.State.End}); offensives {game.Offensives} ({game.Won} won), raids {game.Raids}, buildups {game.Buildups}, regions taken {game.Taken}, "
                + $"longest without an offensive {game.LongestIdle[0]} and {game.LongestIdle[1]}, none left: {game.EmptyGood} {game.Empty}, piled up: {string.Join(", ", game.AllPiled.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}"))}");
        }
        var late = games.Where(g => g.Sim != null && g.Sim.State.Turn > 30).ToList();
        foreach (string kind in new[] { "hybrid", "electric", "battery", "jammer", "signals" })
        {
            var seen = games.Where(g => g.FirstSeen.ContainsKey(kind)).Select(g => g.FirstSeen[kind]).Order().ToList();
            Console.WriteLine($"{kind,-8} vehicles in {seen.Count} of {games.Count} wars, {late.Count(g => g.FirstSeen.ContainsKey(kind))} of the {late.Count} past turn 30"
                + (seen.Count > 0 ? $"; first in turn {seen[0]}, half of them by {seen[seen.Count / 2]}" : ""));
        }
        Console.WriteLine($"{games.Count} campaigns of up to {turns} turns in {clock.Elapsed.TotalSeconds:0.0} s of real time");
        if (games.Any(g => g.Failed != null)) return 1;
        for (int raid = 0; raid < 2; raid++)
        {
            int Sum(Func<Played, int[]> of) => games.Sum(g => of(g)[raid]);
            int all = Sum(g => g.Attacks), beaten = Sum(g => g.Beaten), helped = Sum(g => g.Helped), held = Sum(g => g.HelpedBeaten);
            Console.WriteLine($"{(raid == 1 ? "raids" : "offensives")} on a major nation: {(float)all / games.Count:0.0} a war, {(float)beaten / Math.Max(1, all):P0} beaten off; help came to {(float)helped / Math.Max(1, all):P0} of them, which beat off {(float)held / Math.Max(1, helped):P0}");
        }
        Console.WriteLine($"a war takes {games.Average(g => g.Sim!.State.Turn):0.0} turns; {games.Average(g => g.Offensives):0.0} offensives, {games.Average(g => g.Won):0.0} won, {games.Average(g => g.Raids):0.0} raids, {games.Average(g => g.Buildups):0.0} buildups; {games.Average(g => g.Undefended):0.0} regions fell with nobody there");
        return check ? Check(games.Take(even).ToList(), games.Skip(even).ToList()) : 0;
    }

    /// <summary>Prints each limit of PHASE4.md, C6, with its figure.</summary>
    static int Check(List<Played> even, List<Played> uneven)
    {
        int missed = 0;
        void Line(string what, string figure, bool ok)
        {
            if (!ok) missed++;
            Console.WriteLine($"{(ok ? "ok  " : "MISS")}  {what,-72} {figure}");
        }
        // The limits are written as shares of 16, but 16 wars are mostly luck: one run of them can be several off.
        int Of(int limit) => (int)MathF.Ceiling(limit * even.Count / 16f);
        int Count(Func<Played, bool> match) => even.Count(match);
        string Share(int count, int limit, string word = "needs") => $"{count} of {even.Count} ({word} {Of(limit)})";

        int timely = Count(g => g.Sim!.State.Winner >= 0 && g.Sim.State.End != WarEnd.Armistice && g.Sim.State.Turn is >= 25 and <= 60);
        Line("Ends with a winner between turns 25 and 60", Share(timely, 12), timely >= Of(12));
        int west = Tests.Campaign.Nation("west"), wins = Math.Max(Count(g => g.Sim!.State.Winner == west), Count(g => g.Sim!.State.Winner >= 0 && g.Sim.State.Winner != west));
        Line("Neither nation wins too often at equal levels", Share(wins, 11, "at most"), wins <= Of(11));
        int hard = uneven.Count(g => g.Sim!.State.Winner >= 0 && g.Sim.State.Nations[g.Sim.State.Winner].Level == "hard");
        if (uneven.Count > 0) Line("Hard beats easy", Share(hard, 12), hard >= Of(12));
        int stocked = Count(g => g.Empty <= 5);
        Line("No essential good at nothing for more than 5 turns running", Share(stocked, 14), stocked >= Of(14));
        Console.WriteLine($"      of these, not counting turns when only the vehicle plants went short: {Count(g => g.Starved <= 5)} of {even.Count}");
        int lean = Count(g => g.Piled <= 5);
        Line("No good piled up beyond 10 turns of use for more than 5 turns", Share(lean, 12), lean >= Of(12));
        int fuel = Tests.Data.Good("fuel"), fueled = Count(g => g.Shipped[fuel] > 0 && g.Shipped.Max() == g.Shipped[fuel]);
        Line("Fuel is the largest good shipped into the theater in turns 1 to 10", Share(fueled, 12), fueled >= Of(12));
        float clashes = even.Average(g => (float)g.Clashes / g.Sim!.State.Turn);
        Line("Other fights per turn, on average", $"{clashes:0.0} (needs 1.5 to 3.5)", clashes is >= 1.5f and <= 3.5f);
        int moving = Count(g => g.Taken >= 10);
        Line("At least 10 regions change hands", $"{Share(moving, 14)}; {even.Average(g => g.Taken):0.0} on average, {even.Min(g => g.Taken)} at least", moving >= Of(14));
        double slowest = even.Concat(uneven).Max(g => g.Seconds);
        Line("Time for one campaign", $"{slowest:0.0} s at most (under 5)", slowest < 5);
        Console.WriteLine(missed == 0 ? "All limits hold." : $"{missed} limit(s) not met.");
        return missed == 0 ? 0 : 1;
    }

    static void Play(Played game, int turns, string? logs)
    {
        var data = Tests.Campaign;
        var sim = CampaignSim.New(data, (ulong)game.Seed, "west", "normal");
        int[] majors = { data.Nation("west"), data.Nation("east") };
        sim.State.Nations[majors[0]].Level = game.A == "none" ? null : game.A;
        sim.State.Nations[majors[1]].Level = game.B == "none" ? null : game.B;
        using var log = logs == null ? null : new StreamWriter(Path.Combine(logs, $"campaign-{game.Seed}{(game.A == game.B ? "" : $"-{game.A}-{game.B}")}.log"));
        var clock = Stopwatch.StartNew();
        var empty = new Dictionary<(int, string), int>();
        var starved = new Dictionary<(int, string), int>();
        var piled = new Dictionary<(int, int), int>();
        var idle = new int[2];
        game.Shipped = new float[data.Game.Goods.Count];
        for (int t = 0; t < turns && !sim.State.Over; t++)
        {
            string date = sim.DateText;
            sim.EndTurn();
            var reports = sim.State.Reports;
            if (t < 10)
                for (int g = 0; g < game.Shipped.Length; g++) game.Shipped[g] += sim.Shipped[g];
            game.Clashes += reports.Count(r => r.Kind == ReportKind.Clash);
            game.Taken += reports.Count(r => r.Kind == ReportKind.Taken);
            game.Buildups += reports.Count(r => r.Kind == ReportKind.Buildup);
            game.Raids += sim.State.Results.Count(r => !r.Minor && r.Kind == OperationKind.Raid);
            game.Offensives += sim.State.Results.Count(r => !r.Minor && r.Kind == OperationKind.Offensive);
            game.Won += sim.State.Results.Count(r => !r.Minor && r.Kind == OperationKind.Offensive && r.Outcome <= FightOutcome.Win);
            foreach (var news in sim.State.News.Where(n => !n.Minor && n.Kind != NewsKind.CalledOff && majors.Contains(n.Defender)))
            {
                int kind = news.Raid ? 1 : 0;
                bool held = news.Kind is NewsKind.Held or NewsKind.RaidBeaten;
                game.Attacks[kind]++;
                if (held) game.Beaten[kind]++;
                if (news.Helped) game.Helped[kind]++;
                if (news.Helped && held) game.HelpedBeaten[kind]++;
                if (news.Undefended && !news.Raid) game.Undefended++;
            }
            for (int s = 0; s < 2; s++)
            {
                int n = majors[s];
                idle[s] = sim.State.Results.Any(r => !r.Minor && r.Kind == OperationKind.Offensive && r.Attacker.Nation == n) ? 0 : idle[s] + 1;
                game.LongestIdle[s] = Math.Max(game.LongestIdle[s], idle[s]);
                var goods = sim.State.Nations[n].Goods;
                foreach (string good in Essential)
                {
                    int run = empty[(n, good)] = goods[data.Game.Good(good)] < 1 ? empty.GetValueOrDefault((n, good)) + 1 : 0;
                    if (run > game.Empty) (game.Empty, game.EmptyGood) = (run, good);
                    bool hurts = run > 0 && reports.Any(r => r.Nation == n && r.Good == data.Game.Good(good) && (r.Kind is ReportKind.Unsupplied or ReportKind.ProjectWaits
                        || r.Kind == ReportKind.Short && r.Item >= 0 && data.Game.Buildings[r.Item].Produces.Count == 0));
                    int lasting = starved[(n, good)] = hurts ? starved.GetValueOrDefault((n, good)) + 1 : 0;
                    game.Starved = Math.Max(game.Starved, lasting);
                }
                var view = sim.View(n);
                var (_, takes) = view.Industry();
                foreach (var force in view.Forces)
                {
                    var upkeep = view.Upkeep(force.Units);
                    for (int g = 0; g < takes.Length; g++) takes[g] += upkeep[g];
                }
                foreach (var line in view.Lines.Where(l => l.Place == CampaignSim.Home && l.Share > 0))
                {
                    // About what the plants would take: a turn of one plant's time, by the shares.
                    float made = data.Rules.TurnMinutes * 60 / data.Game.Units[line.Unit].BuildSeconds * line.Share / view.Lines.Where(l => l.Place == CampaignSim.Home).Sum(l => l.Share);
                    for (int g = 0; g < takes.Length; g++) takes[g] += view.Stats.UnitCosts[line.Unit][g] * made;
                }
                for (int g = 0; g < goods.Length; g++)
                {
                    int run = piled[(n, g)] = goods[g] > 10 * takes[g] && goods[g] > 1000 ? piled.GetValueOrDefault((n, g)) + 1 : 0;
                    if (run > game.Piled) (game.Piled, game.PiledGood) = (run, data.Game.Goods[g].Id);
                    if (run > 5) game.AllPiled[data.Game.Goods[g].Id] = Math.Max(run, game.AllPiled.GetValueOrDefault(data.Game.Goods[g].Id));
                }
            }
            foreach (var force in sim.State.Forces.Where(f => majors.Contains(f.Nation)))
                for (int u = 0; u < force.Units.Length; u++)
                    if (force.Units[u] > 0 && data.Game.Units[u] is var unit && (unit.Drive.Type is "hybrid" or "electric" && unit.Role != "battery" || unit.Role is "jammer" or "signals" or "battery"))
                        game.FirstSeen.TryAdd(unit.Role is "jammer" or "signals" or "battery" ? unit.Role : unit.Drive.Type, sim.State.Turn);
            if (log == null) continue;
            foreach (var report in reports) log.WriteLine(Line(data, report, date));
            if (t % 10 == 9)
                foreach (int n in majors) Position(log, sim, n);
        }
        game.Seconds = clock.Elapsed.TotalSeconds;
        game.Sim = sim;
    }

    /// <summary>Where a nation stands: each region with its strength there, how well that is supplied, and its roads.</summary>
    static void Position(StreamWriter log, CampaignSim sim, int nation)
    {
        var view = sim.View(nation);
        log.WriteLine($"  == {sim.Data.Nations[nation].Def.Name} after turn {sim.State.Turn}: pool {view.Own.Pool.Sum()}, money {view.Own.Money:0}, war support {view.Own.WarSupport:0}, fuel at home {view.Own.Goods[sim.Data.FuelGood]:0}");
        foreach (int r in view.Regions)
        {
            var forces = view.ForcesIn(r).ToList();
            var region = view.Region(r)!;
            string enemy = string.Join(", ", view.Map(r).Neighbors.Where(view.IsEnemy).Select(e => $"{view.Map(e).Def.Name} {view.Seen(e).Strength:0}"));
            log.WriteLine($"     {view.Map(r).Def.Name,-16} strength {view.StrengthIn(r),6:0}  fuel {(forces.Count == 0 ? 1 : forces.Min(f => f.Fuel)):0.0}  ammunition {(forces.Count == 0 ? 1 : forces.Min(f => f.Ammunition)):0.0}"
                + $"  road {region.Road} rail {region.Rail} port {region.Port} forts {region.Fortification} wrecked {region.TransportDamage:0.0}  {(enemy == "" ? "" : "faces " + enemy)}");
        }
    }

    /// <summary>One report as one line of the log.</summary>
    static string Line(CampaignData data, TurnReport r, string date)
    {
        var parts = new List<string> { $"turn {r.Turn + 1,3}", date, r.Kind.ToString() };
        if (r.Nation >= 0) parts.Add(data.Nations[r.Nation].Def.Name);
        if (r.Region >= 0) parts.Add(data.Theater.Regions[r.Region].Def.Name);
        else if (r.Kind is ReportKind.Short or ReportKind.Built or ReportKind.Completed or ReportKind.ProjectWaits or ReportKind.NoCrews) parts.Add("home");
        if (r.Item >= 0 && r.Kind is not (ReportKind.Event or ReportKind.EventChoice)) // the note says it all
            parts.Add(r.Kind switch
            {
                ReportKind.Researched => data.Game.Techs[r.Item].Name,
                ReportKind.Built or ReportKind.NoCrews or ReportKind.ArmsOffered or ReportKind.ArmsBought or ReportKind.VehiclesSent or ReportKind.VehiclesLeft
                    or ReportKind.Destroyed => data.Game.Units[r.Item].Name,
                _ => data.Game.Buildings[r.Item].Name,
            });
        if (r.Good >= 0) parts.Add(data.Game.Goods[r.Good].Name);
        if (r.Amount != 0) parts.Add(r.Amount.ToString("0.#", CultureInfo.InvariantCulture));
        if (r.Note != null) parts.Add(r.Note);
        return string.Join("  ", parts);
    }
}
