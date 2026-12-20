using System.Diagnostics;
using LogRts.Sim;

namespace LogRts.SimTests;

static class Bench
{
    public static void Run() { Run(false); Run(true); Commanders(); }

    /// <param name="equal">The enemy follows the player's rules too, so that both sides need fog and a network.</param>
    static void Run(bool equal)
    {
        var sim = BattleSim.New(Tests.Data, Tests.Setup("stress_1000"));
        sim.State.Setup.EqualSides = equal;
        Console.WriteLine(equal ? "equal sides:" : "scripted enemy:");
        var driver = new StressDriver(sim);
        var times = new List<double>();
        for (int t = 0; t < 3000; t++)
        {
            var clock = Stopwatch.StartNew();
            driver.Update();
            sim.Tick();
            times.Add(clock.Elapsed.TotalMilliseconds);
        }
        var slowest = times.Select((ms, t) => (ms, t)).OrderByDescending(x => x.ms).Take(6);
        Console.WriteLine("slowest ticks: " + string.Join(", ", slowest.Select(x => $"#{x.t} {x.ms:0.0} ms")));
        int moving = 0, road = 0;
        for (int i = 0; i < sim.State.UnitCount; i++)
        {
            if (sim.State.Units[i].Mode == UnitMode.Moving) moving++;
            if (sim.State.Units[i].Mode == UnitMode.Road) road++;
        }
        var steady = times.Skip(20).Order().ToList();
        Console.WriteLine($"{sim.State.UnitCount} units, {times.Count} ticks ({BattleSim.TickSeconds * 1000:0} ms each)");
        Console.WriteLine($"tick ms: average {steady.Average():0.00}, median {steady[steady.Count / 2]:0.00}, 99% {steady[steady.Count * 99 / 100]:0.00}, worst {steady[^1]:0.00}; first ticks' worst {times.Take(20).Max():0.00}");
        Console.WriteLine($"at the end: {moving} moving cross-country, {road} trucks on roads, delivered {sim.State.Routes.Sum(r => r.Delivered):0}");
    }

    /// <summary>What two commanders' thinking adds to a tick, which should stay under half a millisecond for each
    /// (AI_OPPONENT.md, section 2).</summary>
    static void Commanders()
    {
        var setup = Tests.Setup("base_vs_base");
        setup.Commanders = new() { new() { Owner = Owners.Player }, new() { Owner = Owners.Enemy } };
        foreach (var f in setup.Forces) if (f.Unit is "main_battle_tank" or "armed_robot") f.Count = 90;
        var sim = BattleSim.New(Tests.Data, setup);
        var times = new List<double>();
        for (int t = 0; t < 4000; t++)
        {
            sim.Tick();
            // The same turn again, timed: the first has had its effect, and this one finds little left to order.
            sim.State.Tick--;
            var clock = Stopwatch.StartNew();
            foreach (var c in sim.Commanders) c.Think();
            times.Add(clock.Elapsed.TotalMilliseconds / sim.Commanders.Count);
            sim.State.Tick++;
        }
        Console.WriteLine($"a commander's thinking, {sim.State.UnitCount} units: average {times.Skip(20).Average():0.000} ms a tick, worst {times.Skip(20).Max():0.0}");
        if (Environment.GetCommandLineArgs().Contains("log"))
            foreach (var e in sim.Commanders[1].State.Log) Console.WriteLine($"{e.Tick / 10f,6:0.0} {e.Part,-13} {e.Text}{(e.Count > 1 ? $" (x{e.Count})" : "")}");
    }
}
