using System.Diagnostics;
using LogRts.Sim;

namespace LogRts.SimTests;

static class Bench
{
    public static void Run()
    {
        var sim = BattleSim.New(Tests.Data, Tests.Setup("stress_1000"));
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
}
