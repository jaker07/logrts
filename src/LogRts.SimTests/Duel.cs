using System.Diagnostics;
using System.Numerics;
using LogRts.Sim;
using LogRts.Sim.Ai;

namespace LogRts.SimTests;

/// <summary>
/// Whole battles between two commanders, several seeds side by side (AI_OPPONENT.md, section 14):
///   -- duel [--seeds=1-8] [--minutes=90] [--a=normal] [--b=normal] [--openings=x,y] [--log=FOLDER] [--raids] [--check=3]
/// </summary>
static class Duel
{
    /// <summary>How one commander did in one battle. Times are in minutes, 0 for never.</summary>
    sealed class Side
    {
        public string Opening = "", Refusal = "";
        public float OpeningAt, FirstRaid, FirstAssault;
        public int Buildings, Built, Lost, TrucksLost, Rescues, Refused;
    }

    sealed class Battle
    {
        public int Seed;
        public Side[] Sides = { new(), new() };
        public BattleOutcome Outcome;
        public float Minutes;
        public string? Failed;
        public RaidReport[] Raids = Array.Empty<RaidReport>();
        /// <summary>For --log: each side's groups and wants every five minutes, with the tick they were taken at.</summary>
        public List<(long Tick, string Text)>[] Snapshots = { new(), new() };
    }

    public static int Run(string[] args)
    {
        string? Value(string name) => args.FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..];
        var range = (Value("seeds") ?? "1-8").Split('-');
        int first = int.Parse(range[0]), last = int.Parse(range[^1]);
        float minutes = float.Parse(Value("minutes") ?? "90", System.Globalization.CultureInfo.InvariantCulture);
        string[] levels = { Value("a") ?? "normal", Value("b") ?? "normal" };
        string[]? openings = Value("openings")?.Split(',');
        string? logs = Value("log");
        if (logs != null) Directory.CreateDirectory(logs);

        var clock = Stopwatch.StartNew();
        var battles = Enumerable.Range(first, last - first + 1).Select(seed => new Battle { Seed = seed }).ToList();
        Parallel.ForEach(battles, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, battle =>
        {
            try { Play(battle, minutes, levels, openings, logs, args.Contains("--raids")); }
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
        if (args.Contains("--raids"))
            foreach (var battle in battles.Where(b => b.Failed == null))
                for (int s = 0; s < 2; s++) battle.Raids[s].Print($"{battle.Seed}-{(s == 0 ? "A" : "B")}");
        var sides = battles.Where(b => b.Failed == null).SelectMany(b => b.Sides).ToList();
        if (sides.Count > 0)
        {
            var done = sides.Where(s => s.OpeningAt > 0).ToList();
            Console.WriteLine($"averages: opening done {(done.Count == 0 ? 0 : done.Average(s => s.OpeningAt)):0.0} min ({done.Count} of {sides.Count}), "
                + $"buildings {sides.Average(s => s.Buildings):0.0}, vehicles built {sides.Average(s => s.Built):0.0}, lost {sides.Average(s => s.Lost):0.0}, "
                + $"trucks lost {sides.Average(s => s.TrucksLost):0.0}, rescues {sides.Average(s => s.Rescues):0.0}");
        }
        Console.WriteLine($"{battles.Count} battles of up to {minutes:0} min in {clock.Elapsed.TotalSeconds:0} s of real time");

        if (battles.Any(b => b.Failed != null)) return 1;
        if (Value("check") is not { } check) return 0;
        var failures = Check(int.Parse(check), battles);
        foreach (string f in failures) Console.WriteLine("FAIL  " + f);
        Console.WriteLine(failures.Count == 0 ? $"The limits for milestone {check} hold." : $"{failures.Count} limit(s) not met.");
        return failures.Count == 0 ? 0 : 1;
    }

    static string Minute(float at) => at <= 0 ? "-" : at.ToString("0.0");

    static void Play(Battle battle, float minutes, string[] levels, string[]? openings, string? logs, bool raids)
    {
        var setup = Tests.Setup("base_vs_base");
        setup.Region.Seed = battle.Seed;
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

        // Watching the raids takes time: only when asked for, or for the whole commander logs.
        if (raids || logs != null) battle.Raids = sim.State.Commanders.Select(c => new RaidReport(sim, c)).ToArray();

        long end = (long)(minutes * 60 / BattleSim.TickSeconds);
        while (sim.State.Outcome == BattleOutcome.None && sim.State.Tick < end)
        {
            sim.Tick();
            // Operations are cleared away as they end, so the reports look right after each commander's turn.
            for (int s = 0; s < battle.Raids.Length; s++)
                if (sim.State.Tick % 10 == s * 5 + 1) battle.Raids[s].Look();
            if (sim.State.Tick % 10 != 0) continue;
            Count();
            if (logs != null && sim.State.Tick % 3000 == 0)
                for (int s = 0; s < 2; s++) battle.Snapshots[s].AddRange(Snapshot(sim, sim.State.Commanders[s]).Select(t => (sim.State.Tick, t)));
            float now = sim.State.Tick * BattleSim.TickSeconds / 60;
            for (int s = 0; s < 2; s++)
                if (battle.Sides[s].OpeningAt == 0 && Stands(sim, sim.State.Commanders[s])) battle.Sides[s].OpeningAt = now;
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
            float fuel = Share(u => u.Fuel, t => sim.Stats.Units[t].FuelCapacity), ammo = Share(u => u.Ammo, t => sim.Stats.Units[t].AmmoCapacity);
            var centre = members.Aggregate(Vector2.Zero, (a, u) => a + u.Pos) / members.Count;
            var line = sim.State.Routes.Find(r => r.Owner == state.Owner && r.Company == group.Company);
            string kinds = string.Join(" ", members.GroupBy(u => u.Type).OrderBy(g => g.Key).Select(g => $"{g.Count()} {Tests.Data.Units[g.Key].Id}"));
            int moving = members.Count(u => u.Mode == UnitMode.Moving), stuck = members.Count(u => u.Stuck > 0);
            string ops = string.Join(",", state.Operations.Where(o => o.Company == group.Company || o.Companies.Contains(group.Company)).Select(o => $"{o.Kind}/{o.Phase}"));
            yield return $"group {group.Company}: {kinds}; fuel {fuel:P0} ammo {ammo:P0}; {Vector2.Distance(centre, home):0} m from home; "
                + $"{moving} moving {stuck} stuck; line {(line == null ? "none" : $"{line.Design.Count} in design, {line.Convoys.Count} convoys")}; {(ops == "" ? "idle" : ops)}";
        }
        var loose = units.Where(u => u.Company == 0 && u.Route == 0 && (sim.Stats.Units[u.Type].Range > 0)).GroupBy(u => u.Type).Select(g => $"{g.Count()} {Tests.Data.Units[g.Key].Id}");
        yield return "not in groups: " + string.Join(", ", loose);
        int tanker = Tests.Data.Unit("fuel_tanker");
        yield return "tankers outside groups: " + string.Join("; ", units.Where(u => u.Type == tanker && u.Company == 0).Select(u =>
            $"route {(sim.State.Routes.Find(r => r.Id == u.Route) is { } r ? Tests.Data.Goods[Math.Max(0, r.Good)].Id : "-")} {u.Mode} {u.Job} cargo {u.Cargo:0} {(u.Cargo > 0 ? Tests.Data.Goods[u.CargoGood].Id : "")} store {u.Store:0} fuel {u.Fuel:0} at {u.Pos.X:0},{u.Pos.Y:0} home {u.Home.X:0},{u.Home.Y:0} stuck {u.Stuck:0.0} speed {u.Speed:0.0} hub {(sim.Hubs.Any(h => h.Owner == u.Owner && Vector2.Distance(h.Center, u.Pos) <= sim.Stats.Buildings[h.Type].HubRadius) ? "yes" : "no")}{(u.Resupplying ? " resupplying" : "")}{(u.Resupplying && sim.Hubs.Where(h => h.Owner == u.Owner && h.Complete && h.Stock[Tests.Data.Good("fuel")] > 0.5f).MinBy(h => Vector2.Distance(h.Center, u.Pos)) is { } to ? $" to {sim.Def(to).Id} {to.Center.X:0},{to.Center.Y:0} r {sim.Stats.Buildings[to.Type].HubRadius:0} fuel {to.Stock[Tests.Data.Good("fuel")]:0.0}" : "")}{(u.Serving ? " serving" : "")}"));
        yield return "crude routes: " + string.Join("; ", sim.State.Routes.Where(r => r.Owner == state.Owner && r.Good == Tests.Data.Good("crude_oil")).Select(r => $"{r.Trucks} set {r.Status} auto {r.Auto}"));
        yield return "wants: " + string.Join("; ", state.Wants.Take(4).Select(w => $"{w.Kind} {(w.Kind == WantKind.Unit ? Tests.Data.Units[w.Type].Id : w.Kind == WantKind.Route ? "" : Tests.Data.Buildings[w.Type].Id)} x{w.Count} ({w.Reason})"));
        yield return "buildings: " + string.Join(", ", sim.State.Buildings.Where(b => b.Owner == state.Owner && sim.Def(b).Buildable)
            .GroupBy(b => $"{sim.Def(b).Id} {(b.Complete ? b.Status.ToString() : "building")}").Select(g => $"{g.Count()} {g.Key}"));
        int driving = units.Count(u => u.Mode != UnitMode.Docked && sim.Stats.Units[u.Type].FuelCapacity > 0 && u.Speed > 0.5f);
        int running = units.Count(u => u.Mode != UnitMode.Docked && sim.Stats.Units[u.Type].FuelCapacity > 0);
        float burn = units.Where(u => u.Mode != UnitMode.Docked && sim.Stats.Units[u.Type].FuelCapacity > 0)
            .Sum(u => MathF.Max(sim.Stats.Units[u.Type].FuelPerKm * u.Speed / 1000, sim.Stats.Units[u.Type].FuelIdle)) * 60;
        yield return $"engines running {running}, moving {driving}, burning {burn:0} fuel a minute just now";
        if (hq != null) yield return "stock: " + string.Join(", ", new[] { "fuel", "ammunition", "steel", "parts", "electronics" }.Select(g => $"{g} {hq.Stock[Tests.Data.Good(g)]:0}"));
    }

    /// <summary>Everything its opening asks for is built and there, not merely ordered.</summary>
    static bool Stands(BattleSim sim, CommanderState state) => Tests.Data.AiRules.Openings[state.Opening].Steps.All(step =>
    {
        if (step.Building != null)
        {
            int type = Tests.Data.Building(step.Building);
            return sim.State.Buildings.Count(b => b.Owner == state.Owner && b.Type == type && b.Complete) >= step.Count;
        }
        int unit = Tests.Data.Unit(step.Unit!), have = 0;
        for (int i = 0; i < sim.State.UnitCount; i++)
            if (sim.State.Units[i].Owner == state.Owner && sim.State.Units[i].Type == unit) have++;
        return have >= step.Count;
    });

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
        float rescues = sides.Count == 0 ? 0 : (float)sides.Average(s => s.Rescues);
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
