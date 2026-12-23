using System.Diagnostics;
using System.Numerics;
using LogRts.Sim;
using LogRts.Sim.Ai;

namespace LogRts.SimTests;

/// <summary>
/// Whole battles between two commanders, several seeds side by side (AI_OPPONENT.md, section 14):
///   -- duel [--seeds=1-8] [--minutes=90] [--a=normal] [--b=normal] [--openings=x,y] [--log=FOLDER] [--raids] [--tech=electric_drive,...] [--check=3]
/// --check=3 without --seeds or --minutes plays seeds 1 to 80 to minute 20, and the first 8 of them to minute 90: the opening is over
/// by minute 15 and needs many battles to judge, while rescues and refused orders need long ones.
/// </summary>
static class Duel
{
    /// <summary>How one commander did in one battle. Times are in minutes, 0 for never.</summary>
    sealed class Side
    {
        public string Opening = "", Refusal = "";
        public float OpeningAt, FirstRaid, FirstAssault;
        public int Buildings, Built, Lost, TrucksLost, Rescues, Refused;
        /// <summary>Vehicles built, lost and alive at each of the minutes in Marks that the battle reached.</summary>
        public List<(int Built, int Lost, int Alive)> At = new();
        /// <summary>For --tech: the ids of those with another drive or for charging, and the looks at electric ones, all and those with an empty battery.</summary>
        public Dictionary<string, HashSet<int>> Drives = new();
        public int Charged, Empty;
        /// <summary>When each step of the opening was first met, 0 for never, and which weren't met at minute 15.</summary>
        public float[] Steps = Array.Empty<float>();
        public string Missing = "";
        /// <summary>Steel and parts used: on vehicles, on buildings, on repairs at a depot, by a maintenance vehicle, and of buildings.</summary>
        public float[] Vehicles = new float[2], Sites = new float[2], Depot = new float[2], Field = new float[2], Walls = new float[2];
    }

    static readonly int[] Marks = { 20, 40, 60 };

    sealed class Battle
    {
        public int Seed;
        public Side[] Sides = { new(), new() };
        public BattleOutcome Outcome;
        public float Minutes;
        /// <summary>When to stop, in minutes.</summary>
        public float Limit;
        public string? Failed;
        public RaidReport[] Raids = Array.Empty<RaidReport>();
        /// <summary>For --log: each side's groups and wants every five minutes, with the tick they were taken at.</summary>
        public List<(long Tick, string Text)>[] Snapshots = { new(), new() };
    }

    public static int Run(string[] args)
    {
        string? Value(string name) => args.FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..];
        bool openingCheck = Value("check") == "3" && Value("seeds") == null && Value("minutes") == null;
        var range = (Value("seeds") ?? (openingCheck ? "1-80" : "1-8")).Split('-');
        int first = int.Parse(range[0]), last = int.Parse(range[^1]);
        float minutes = float.Parse(Value("minutes") ?? "90", System.Globalization.CultureInfo.InvariantCulture);
        string[] levels = { Value("a") ?? "normal", Value("b") ?? "normal" };
        string[]? openings = Value("openings")?.Split(',');
        string? logs = Value("log");
        if (logs != null) Directory.CreateDirectory(logs);

        var clock = Stopwatch.StartNew();
        var battles = Enumerable.Range(first, last - first + 1).Select(seed => new Battle { Seed = seed, Limit = openingCheck && seed > 8 ? 20 : minutes }).ToList();
        Parallel.ForEach(battles, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, battle =>
        {
            try { Play(battle, battle.Limit, levels, openings, logs, args.Contains("--raids"), Value("tech")?.Split(',') ?? Array.Empty<string>()); }
            catch (Exception e) { battle.Failed = e.ToString(); }
        });

        Console.WriteLine("seed side opening      done  blds built lost trucks  raid assault resc  most refused");
        foreach (var battle in battles)
        {
            if (battle.Failed != null) { Console.WriteLine($"{battle.Seed,4} FAILED {battle.Failed}"); continue; }
            for (int i = 0; i < 2; i++)
            {
                var s = battle.Sides[i];
                Console.WriteLine($"{battle.Seed,4} {(i == 0 ? "A" : "B"),4} {s.Opening,-11} {Minute(s.OpeningAt),5} {s.Buildings,5} {s.Built,5} {s.Lost,4} {s.TrucksLost,6} {Minute(s.FirstRaid),5} {Minute(s.FirstAssault),7} {s.Rescues,4}  {(s.Refused > 0 ? $"{s.Refused}x {s.Refusal}" : "")}");
            }
            string winner = battle.Outcome == BattleOutcome.None ? "nobody" : battle.Outcome == BattleOutcome.Victory ? "A" : "B";
            Console.WriteLine($"     winner: {winner} at {battle.Minutes:0} min");
        }
        // A late opening either wasn't built in time or lost something again before all of it stood at once.
        foreach (var battle in battles.Where(b => b.Failed == null))
            foreach (var s in battle.Sides.Where(s => s.Missing != ""))
                Console.WriteLine($"seed {battle.Seed} {(s == battle.Sides[0] ? "A" : "B")} at minute 15 lacks {s.Missing}; {(s.Steps.All(t => t > 0) ? $"had each part once by {s.Steps.Max():0.0}" : "never had every part")}");
        if (Value("tech") != null)
            foreach (var battle in battles)
                foreach (var side in battle.Sides)
                    Console.WriteLine($"{battle.Seed,4} drives: {string.Join(", ", side.Drives.OrderBy(d => d.Key).Select(d => $"{d.Value.Count} {d.Key}"))}; electric ones stood empty {(side.Charged == 0 ? 0 : (float)side.Empty / side.Charged):P1} of the time");
        if (args.Contains("--raids"))
            foreach (var battle in battles.Where(b => b.Failed == null))
                for (int s = 0; s < 2; s++) battle.Raids[s].Print($"{battle.Seed}-{(s == 0 ? "A" : "B")}");
        var sides = battles.Where(b => b.Failed == null).SelectMany(b => b.Sides).ToList();
        if (sides.Count > 0)
        {
            var done = sides.Where(s => s.OpeningAt > 0).ToList();
            Console.WriteLine($"openings done: {(done.Count == 0 ? 0 : done.Average(s => s.OpeningAt)):0.0} min on average ({done.Count} of {sides.Count})");
            // What a battle adds up to only compares between battles of the same length.
            sides = battles.Where(b => b.Failed == null && b.Limit == minutes).SelectMany(b => b.Sides).ToList();
        }
        if (sides.Count > 0)
        {
            Console.WriteLine($"averages of {sides.Count} sides: "
                + $"buildings {sides.Average(s => s.Buildings):0.0}, vehicles built {sides.Average(s => s.Built):0.0}, lost {sides.Average(s => s.Lost):0.0}, "
                + $"trucks lost {sides.Average(s => s.TrucksLost):0.0}, rescues {sides.Average(s => s.Rescues):0.0}");
            for (int m = 0; m < Marks.Length; m++)
                if (sides.Where(s => s.At.Count > m).Select(s => s.At[m]).ToList() is { Count: > 0 } at)
                    Console.WriteLine($"minute {Marks[m]} ({at.Count} sides): built {Spread(at.Select(a => a.Built))}, lost {Spread(at.Select(a => a.Lost))}, alive {Spread(at.Select(a => a.Alive))}");
            for (int g = 0; g < 2; g++)
            {
                float vehicles = sides.Average(s => s.Vehicles[g]), sites = sides.Average(s => s.Sites[g]);
                float depot = sides.Average(s => s.Depot[g]), field = sides.Average(s => s.Field[g]), walls = sides.Average(s => s.Walls[g]);
                Console.WriteLine($"{(g == 0 ? "steel" : "parts")} a side: vehicles {vehicles:0}, buildings {sites:0}, repairs {depot + field + walls:0} "
                    + $"(depots {depot:0}, in the field {field:0}, buildings {walls:0}): {(depot + field + walls) / MathF.Max(1, vehicles + sites + depot + field + walls):P1} of these");
            }
        }
        Console.WriteLine($"{battles.Count} battles of up to {minutes:0} min in {clock.Elapsed.TotalSeconds:0} s of real time");

        if (battles.Any(b => b.Failed != null)) return 1;
        if (Value("check") is not { } check) return 0;
        var failures = Check(int.Parse(check), battles);
        foreach (string f in failures) Console.WriteLine("FAIL  " + f);
        Console.WriteLine(failures.Count == 0 ? $"The limits for milestone {check} hold." : $"{failures.Count} limit(s) not met.");
        return failures.Count == 0 ? 0 : 1;
    }

    /// <summary>The average, and how uncertain it is: two figures closer together than about twice this are the same.</summary>
    static string Spread(IEnumerable<int> of)
    {
        var all = of.Select(n => (double)n).ToList();
        double mean = all.Average();
        return $"{mean:0.0} ±{Math.Sqrt(all.Sum(n => (n - mean) * (n - mean)) / Math.Max(1, all.Count - 1) / all.Count):0.0}";
    }

    static void Drives(BattleSim sim, Side[] sides)
    {
        for (int i = 0; i < sim.State.UnitCount; i++)
        {
            ref var u = ref sim.State.Units[i];
            var def = sim.Data.Units[u.Type];
            if (def.VariantOf == null && def.Role != "battery") continue;
            var side = sides[u.Owner - 1];
            if (!side.Drives.TryGetValue(def.Id, out var ids)) side.Drives[def.Id] = ids = new();
            ids.Add(u.Id);
            if (def.Drive.Supply != BattleSim.ChargeId) continue;
            side.Charged++;
            if (sim.ChargeShare(u) <= 0.01f) side.Empty++;
        }
    }

    static string Minute(float at) => at <= 0 ? "-" : at.ToString("0.0");

    static void Play(Battle battle, float minutes, string[] levels, string[]? openings, string? logs, bool raids, string[] tech)
    {
        var setup = Tests.Setup("base_vs_base");
        setup.Region.Seed = battle.Seed;
        (setup.Tech, setup.EnemyTech) = (tech.ToList(), tech.ToList());
        setup.Commanders = new[] { Owners.Player, Owners.Enemy }.Select((owner, i) => new CommanderSpec
        {
            Owner = owner, Difficulty = levels[i], Opening = openings?[i % openings.Length],
        }).ToList();
        var sim = BattleSim.New(Tests.Data, setup);
        var truck = Tests.Data.Unit("cargo_truck");
        var had = new[] { new HashSet<int>(), new HashSet<int>() };
        var starting = new int[2];
        void Count()
        {
            for (int i = 0; i < sim.State.UnitCount; i++) had[sim.State.Units[i].Owner - 1].Add(sim.State.Units[i].Id);
        }
        Count();
        for (int s = 0; s < 2; s++) starting[s] = had[s].Count;
        var spending = new Spending(sim, battle.Sides);

        // Watching the raids takes time: only when asked for, or for the whole commander logs.
        if (raids || logs != null) battle.Raids = sim.State.Commanders.Select(c => new RaidReport(sim, c)).ToArray();

        long end = (long)(minutes * 60 / BattleSim.TickSeconds);
        while (sim.State.Outcome == BattleOutcome.None && sim.State.Tick < end)
        {
            sim.Tick();
            // Operations are cleared away as they end, so the reports look right after each commander's turn.
            for (int s = 0; s < battle.Raids.Length; s++)
                if (sim.State.Tick % 10 == s * 5 + 1) battle.Raids[s].Look();
            if (tech.Length > 0 && sim.State.Tick % 100 == 0) Drives(sim, battle.Sides);
            if (sim.State.Tick % 10 != 0) continue;
            Count();
            spending.Look();
            if (Marks.Contains((int)(sim.State.Tick / 600)) && sim.State.Tick % 600 == 0)
                for (int s = 0; s < 2; s++)
                    battle.Sides[s].At.Add((had[s].Count - starting[s], (s == 0 ? sim.State.UnitsLost : sim.State.EnemyUnitsLost).Sum(),
                        Enumerable.Range(0, sim.State.UnitCount).Count(i => sim.State.Units[i].Owner == s + 1)));
            if (logs != null && sim.State.Tick % 3000 == 0)
                for (int s = 0; s < 2; s++) battle.Snapshots[s].AddRange(Snapshot(sim, sim.State.Commanders[s]).Select(t => (sim.State.Tick, t)));
            float now = sim.State.Tick * BattleSim.TickSeconds / 60;
            for (int s = 0; s < 2; s++)
            {
                var side = battle.Sides[s];
                if (side.OpeningAt > 0) continue;
                var met = Steps(sim, sim.State.Commanders[s]);
                if (side.Steps.Length == 0) side.Steps = new float[met.Count];
                for (int i = 0; i < met.Count; i++)
                    if (side.Steps[i] == 0 && met[i].Have >= met[i].Need) side.Steps[i] = now;
                if (met.All(m => m.Have >= m.Need)) side.OpeningAt = now;
                else if (sim.State.Tick == 9000) side.Missing = string.Join(", ", met.Where(m => m.Have < m.Need).Select(m => $"{m.Need - m.Have} of {m.Need} {m.What}"));
            }
            for (int s = 0; s < 2; s++)
            {
                foreach (var op in sim.State.Commanders[s].Operations)
                    if (op.Kind == OperationKind.Raid && battle.Sides[s].FirstRaid == 0) battle.Sides[s].FirstRaid = now;
                // When the first assault set out from where it gathered, not when it began getting ready.
                if (battle.Sides[s].FirstAssault == 0 && sim.State.Commanders[s].AssaultAt > 0)
                    battle.Sides[s].FirstAssault = sim.State.Commanders[s].AssaultAt * BattleSim.TickSeconds / 60;
            }
        }

        battle.Outcome = sim.State.Outcome;
        battle.Minutes = sim.State.Tick * BattleSim.TickSeconds / 60;
        for (int s = 0; s < 2; s++)
        {
            var side = battle.Sides[s];
            var state = sim.State.Commanders[s];
            var lost = s == 0 ? sim.State.UnitsLost : sim.State.EnemyUnitsLost;
            side.Opening = state.Opening;
            side.Buildings = sim.State.Buildings.Count(b => b.Owner == state.Owner && b.Complete && sim.Def(b).Buildable);
            side.Built = had[s].Count - starting[s];
            side.Lost = lost.Sum();
            side.TrucksLost = lost[truck];
            side.Rescues = state.Rescues.Select(r => r.Tick).Distinct().Count();
            if (state.Log.Where(e => e.Refused).MaxBy(e => e.Count) is { } worst) (side.Refused, side.Refusal) = (worst.Count, worst.Text);
            if (logs == null) continue;
            var lines = battle.Raids[s].Log.Select(e => (e.Tick, Text: $"{e.Tick / 600f,6:0.0} {e.Part,-13} {e.Text}{(e.Count > 1 ? $" (x{e.Count}, last {e.LastTick / 600f:0.0})" : "")}"))
                .Concat(battle.Snapshots[s].Select(t => (t.Tick, Text: $"{t.Tick / 600f,6:0.0} {"==",-13} {t.Text}")))
                .OrderBy(l => l.Tick).Select(l => l.Text).ToList();
            lines.Add("wants: " + string.Join("; ", state.Wants.Select(w => $"{w.Kind} {(w.Kind == WantKind.Unit ? Tests.Data.Units[w.Type].Id : w.Kind == WantKind.Route ? "" : Tests.Data.Buildings[w.Type].Id)} x{w.Count} ({w.Reason})")));
            var hq = sim.State.Buildings.Find(b => b.Owner == state.Owner && sim.Def(b).Id == "headquarters");
            if (hq != null) lines.Add("stock: " + string.Join(", ", Tests.Data.Goods.Select((g, k) => $"{g.Id} {hq.Stock[k]:0}")));
            lines.Add("buildings: " + string.Join(", ", sim.State.Buildings.Where(b => b.Owner == state.Owner && sim.Def(b).Buildable)
                .Select(b => $"{sim.Def(b).Id}{(b.Complete ? $" {b.Status}" : " building")}")));
            lines.Add("units: " + string.Join(", ", Enumerable.Range(0, sim.State.UnitCount).Select(i => sim.State.Units[i]).Where(u => u.Owner == state.Owner)
                .GroupBy(u => u.Type).Select(g => $"{g.Count()} {Tests.Data.Units[g.Key].Id}")));
            lines.Add("routes: " + string.Join("; ", sim.State.Routes.Where(r => r.Owner == state.Owner)
                .Select(r => r.Company > 0 ? $"company {r.Company}: {r.Convoys.Count} convoys" : $"{Tests.Data.Goods[r.Good].Id} {r.Trucks} trucks {r.Status} delivered {r.Delivered:0}")));
            File.WriteAllLines(Path.Combine(logs, $"seed{battle.Seed}-{(s == 0 ? "A" : "B")}.log"), lines);
        }
    }

    /// <summary>What each side uses steel and parts for, worked out from what appears and what gets whole again.</summary>
    sealed class Spending
    {
        readonly BattleSim _sim;
        readonly Side[] _sides;
        readonly int[] _goods = { Tests.Data.Good("steel"), Tests.Data.Good("parts") };
        readonly Dictionary<int, float> _vehicles = new(), _buildings = new();

        public Spending(BattleSim sim, Side[] sides) { _sim = sim; _sides = sides; Look(first: true); }

        /// <summary>Once a second: nothing is repaired within ten seconds of a hit, so any gain in health is a repair.</summary>
        public void Look(bool first = false)
        {
            for (int i = 0; i < _sim.State.UnitCount; i++)
            {
                ref var u = ref _sim.State.Units[i];
                var side = _sides[u.Owner - 1];
                if (!_vehicles.TryGetValue(u.Id, out float before))
                {
                    if (!first) for (int g = 0; g < 2; g++) side.Vehicles[g] += _sim.StatsFor(u.Owner).UnitCosts[u.Type][_goods[g]];
                }
                else if (u.Health > before)
                {
                    var (steel, parts) = _sim.VehicleRepairCost(u, u.Health - before);
                    var into = u.RepairAt != 0 ? side.Depot : side.Field;
                    into[0] += steel;
                    into[1] += parts;
                }
                _vehicles[u.Id] = u.Health;
            }
            foreach (var b in _sim.State.Buildings)
            {
                if (b.Owner is not (Owners.Player or Owners.Enemy) || b.EntryPoint != null) continue;
                var side = _sides[b.Owner - 1];
                if (!_buildings.TryGetValue(b.Id, out float before))
                {
                    if (!first) for (int g = 0; g < 2; g++) side.Sites[g] += _sim.StatsOf(b).Cost[_goods[g]];
                }
                else if (b.Complete && before > 0 && b.Health > before) side.Walls[0] += (b.Health - before) * _sim.RepairSteel(b);
                // While it goes up its health may rise with it: that is no repair.
                _buildings[b.Id] = b.Complete ? b.Health : -1;
            }
        }
    }

    /// <summary>For the logs: each group's vehicles, how full they are, how far from home, whether its supply line runs,
    /// and the first wants.</summary>
    static IEnumerable<string> Snapshot(BattleSim sim, CommanderState state)
    {
        var units = Enumerable.Range(0, sim.State.UnitCount).Select(i => sim.State.Units[i]).Where(u => u.Owner == state.Owner).ToList();
        var hq = sim.State.Buildings.Find(b => b.Owner == state.Owner && sim.Def(b).Id == "headquarters");
        var home = hq?.Center ?? Vector2.Zero;
        foreach (var group in Tests.Data.AiRules.Forces.Groups)
        {
            var members = units.Where(u => u.Company == group.Company).ToList();
            if (members.Count == 0) { yield return $"group {group.Company}: empty"; continue; }
            float Share(Func<Unit, float> have, Func<int, float> cap)
            {
                var some = members.Where(u => cap(u.Type) > 0).ToList();
                return some.Count == 0 ? 1 : some.Average(u => have(u) / cap(u.Type));
            }
            float fuel = Share(u => u.Fuel, t => sim.StatsFor(Owners.Player).Units[t].FuelCapacity), ammo = Share(u => u.Ammo, t => sim.StatsFor(Owners.Player).Units[t].AmmoCapacity);
            var centre = members.Aggregate(Vector2.Zero, (a, u) => a + u.Pos) / members.Count;
            var line = sim.State.Routes.Find(r => r.Owner == state.Owner && r.Company == group.Company);
            string kinds = string.Join(" ", members.GroupBy(u => u.Type).OrderBy(g => g.Key).Select(g => $"{g.Count()} {Tests.Data.Units[g.Key].Id}"));
            int moving = members.Count(u => u.Mode == UnitMode.Moving), stuck = members.Count(u => u.Stuck > 0);
            string ops = string.Join(",", state.Operations.Where(o => o.Company == group.Company || o.Companies.Contains(group.Company)).Select(o => $"{o.Kind}/{o.Phase}"));
            yield return $"group {group.Company}: {kinds}; fuel {fuel:P0} ammo {ammo:P0}; {Vector2.Distance(centre, home):0} m from home; "
                + $"{moving} moving {stuck} stuck; line {(line == null ? "none" : $"{line.Design.Count} in design, {line.Convoys.Count} convoys")}; {(ops == "" ? "idle" : ops)}";
        }
        var loose = units.Where(u => u.Company == 0 && u.Route == 0 && (sim.StatsOf(u).Range > 0)).GroupBy(u => u.Type).Select(g => $"{g.Count()} {Tests.Data.Units[g.Key].Id}");
        yield return "not in groups: " + string.Join(", ", loose);
        int tanker = Tests.Data.Unit("fuel_tanker");
        yield return "tankers outside groups: " + string.Join("; ", units.Where(u => u.Type == tanker && u.Company == 0).Select(u =>
            $"route {(sim.State.Routes.Find(r => r.Id == u.Route) is { } r ? Tests.Data.Goods[Math.Max(0, r.Good)].Id : "-")} {u.Mode} {u.Job} cargo {u.Cargo:0} {(u.Cargo > 0 ? Tests.Data.Goods[u.CargoGood].Id : "")} store {u.Store:0} fuel {u.Fuel:0} at {u.Pos.X:0},{u.Pos.Y:0} home {u.Home.X:0},{u.Home.Y:0} stuck {u.Stuck:0.0} speed {u.Speed:0.0} hub {(sim.Hubs.Any(h => h.Owner == u.Owner && Vector2.Distance(h.Center, u.Pos) <= sim.StatsOf(h).HubRadius) ? "yes" : "no")}{(u.Resupplying ? " resupplying" : "")}{(u.Resupplying && sim.Hubs.Where(h => h.Owner == u.Owner && h.Complete && h.Stock[Tests.Data.Good("fuel")] > 0.5f).MinBy(h => Vector2.Distance(h.Center, u.Pos)) is { } to ? $" to {sim.Def(to).Id} {to.Center.X:0},{to.Center.Y:0} r {sim.StatsOf(to).HubRadius:0} fuel {to.Stock[Tests.Data.Good("fuel")]:0.0}" : "")}{(u.Serving ? " serving" : "")}"));
        yield return "crude routes: " + string.Join("; ", sim.State.Routes.Where(r => r.Owner == state.Owner && r.Good == Tests.Data.Good("crude_oil")).Select(r => $"{r.Trucks} set {r.Status} auto {r.Auto}"));
        yield return "wants: " + string.Join("; ", state.Wants.Take(4).Select(w => $"{w.Kind} {(w.Kind == WantKind.Unit ? Tests.Data.Units[w.Type].Id : w.Kind == WantKind.Route ? "" : Tests.Data.Buildings[w.Type].Id)} x{w.Count} ({w.Reason})"));
        yield return "buildings: " + string.Join(", ", sim.State.Buildings.Where(b => b.Owner == state.Owner && sim.Def(b).Buildable)
            .GroupBy(b => $"{sim.Def(b).Id} {(b.Complete ? b.Status.ToString() : "building")}").Select(g => $"{g.Count()} {g.Key}"));
        int driving = units.Count(u => u.Mode != UnitMode.Docked && sim.StatsOf(u).FuelCapacity > 0 && u.Speed > 0.5f);
        int running = units.Count(u => u.Mode != UnitMode.Docked && sim.StatsOf(u).FuelCapacity > 0);
        float burn = units.Where(u => u.Mode != UnitMode.Docked && sim.StatsOf(u).FuelCapacity > 0)
            .Sum(u => MathF.Max(sim.StatsOf(u).FuelPerKm * u.Speed / 1000, sim.StatsOf(u).FuelIdle)) * 60;
        yield return $"engines running {running}, moving {driving}, burning {burn:0} fuel a minute just now";
        if (hq != null) yield return "stock: " + string.Join(", ", new[] { "fuel", "ammunition", "steel", "parts", "electronics" }.Select(g => $"{g} {hq.Stock[Tests.Data.Good(g)]:0}"));
    }

    /// <summary>What its opening asks for, and how many of each are built and there, not merely ordered.</summary>
    static List<(string What, int Have, int Need)> Steps(BattleSim sim, CommanderState state) => Tests.Data.AiRules.Openings[state.Opening].Steps.Select(step =>
    {
        if (step.Building != null)
        {
            int type = Tests.Data.Building(step.Building);
            return (step.Building, sim.State.Buildings.Count(b => b.Owner == state.Owner && b.Type == type && b.Complete), step.Count);
        }
        int unit = Tests.Data.Unit(step.Unit!), have = 0;
        for (int i = 0; i < sim.State.UnitCount; i++)
            if (sim.State.Units[i].Owner == state.Owner && sim.State.Units[i].Type == unit) have++;
        return (step.Unit!, have, step.Count);
    }).ToList();

    /// <summary>The limits of AI_OPPONENT.md, section 14.</summary>
    static List<string> Check(int milestone, List<Battle> battles)
    {
        var failures = new List<string>();
        var sides = battles.SelectMany(b => b.Sides).ToList();
        int eighths(int n) => (int)Math.Ceiling(battles.Count * n / 8.0);
        void Need(int have, int need, string what)
        {
            if (have < need) failures.Add($"{what}: {have} of {battles.Count} battles, needs {need}");
        }
        // Over the long battles only: the short ones have had less time to need one.
        float longest = battles.Max(b => b.Limit);
        float rescues = (float)battles.Where(b => b.Limit == longest).SelectMany(b => b.Sides).Average(s => s.Rescues);
        switch (milestone)
        {
            case 3:
                Need(battles.Count(b => b.Sides.All(s => s.OpeningAt > 0 && s.OpeningAt <= 15)), eighths(7), "the opening finished by minute 15");
                if (rescues > 1) failures.Add($"rescues a side: {rescues:0.00}, at most 1");
                foreach (var b in battles)
                    foreach (var s in b.Sides)
                        if (s.Refused > 20) failures.Add($"seed {b.Seed}: a refused order repeated {s.Refused} times: {s.Refusal}");
                break;
            case 4:
                Need(battles.Count(b => b.Sides.All(s => s.TrucksLost > 0)), eighths(6), "both sides lost trucks");
                break;
            case 5:
                Need(battles.Count(b => b.Sides.Select(s => s.FirstAssault).Where(t => t > 0).DefaultIfEmpty().Min() is >= 18 and <= 28), eighths(6), "the first assault left between minutes 18 and 28");
                Need(battles.Count(b => b.Outcome != BattleOutcome.None && b.Minutes <= 120), eighths(6), "a headquarters destroyed by minute 120");
                break;
            case 6:
                Need(battles.Count(b => b.Minutes is >= 55 and <= 95 && b.Outcome != BattleOutcome.None), eighths(4), "the battle lasted 55 to 95 minutes");
                Need(battles.Count(b => b.Outcome == BattleOutcome.Victory), eighths(7), "side A won (run with --a=hard --b=easy)");
                break;
            default:
                failures.Add($"there are no limits for milestone {milestone}");
                break;
        }
        return failures;
    }
}
