using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using LogRts.Sim;
using LogRts.SimTests;

// Minimal test runner: no packages to download. Runs the public methods of Tests, side by side.
//   dotnet run --project src/LogRts.SimTests               all tests
//   dotnet run --project src/LogRts.SimTests -- bench      headless 1,000-unit benchmark
//   dotnet run --project src/LogRts.SimTests -c Release -- duel   whole battles between two commanders (Duel.cs)
//   dotnet run --project src/LogRts.SimTests -- campaigns  whole campaigns without a player (Campaigns.cs); --battles plays the battles they lead to (CampaignBattles.cs), --played whole wars with them (PlayedWars.cs)
//   dotnet run --project src/LogRts.SimTests -- <text>...  tests whose name contains any of the texts
//   dotnet run --project src/LogRts.SimTests -- --times    the same, and which tests took longest (with or without names)
if (args.Contains("bench")) { Bench.Run(); return 0; }
if (args.Contains("duel")) return Duel.Run(args);
if (args.Contains("campaigns") && args.Contains("--clash")) return Clash.Run(args);
if (args.Contains("campaigns") && args.Contains("--battles")) return CampaignBattles.Run(args);
if (args.Contains("campaigns") && args.Contains("--played")) return PlayedWars.Run(args);
if (args.Contains("campaigns")) return Campaigns.Run(args);

BattleSim.MapSource = Tests.MapOfItsOwn;
bool times = args.Contains("--times");
args = args.Where(a => a != "--times").ToArray();
var tests = typeof(Tests).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
    .Where(t => args.Length == 0 || args.Any(a => t.Name.Contains(a, StringComparison.OrdinalIgnoreCase)))
    .OrderByDescending(t => t.IsDefined(typeof(LongAttribute))).ToList();
if (tests.Count == 0) { Console.WriteLine("No test has a name like that."); return 1; }

// Each test builds its own battle, so they can run at once. Only failures are printed.
var failures = new ConcurrentQueue<string>();
var total = Stopwatch.StartNew();
var took = new ConcurrentBag<(string Name, double From, double Seconds)>();
Parallel.ForEach(Partitioner.Create(tests, EnumerablePartitionerOptions.NoBuffering), test =>
{
    double from = total.Elapsed.TotalSeconds;
    try { test.Invoke(null, null); }
    catch (TargetInvocationException e) { failures.Enqueue($"FAIL  {test.Name}: {e.InnerException!.Message}\n{e.InnerException.StackTrace}"); }
    took.Add((test.Name, from, total.Elapsed.TotalSeconds - from));
});
if (times)
{
    foreach (var (name, from, seconds) in took.OrderByDescending(t => t.Seconds).Take(40)) Console.WriteLine($"{seconds,6:0.00} s from {from,5:0.0}  {name}");
    Console.WriteLine($"{took.Sum(t => t.Seconds):0.0} s of work on {Environment.ProcessorCount} processors.");
}
foreach (var f in failures) Console.WriteLine(f);
Console.WriteLine($"{tests.Count - failures.Count} of {tests.Count} tests passed in {total.Elapsed.TotalSeconds:0.0} s.");
return failures.IsEmpty ? 0 : 1;

/// <summary>For a test of several seconds that can't be split: it starts first, so that the others don't end up waiting for it.</summary>
[AttributeUsage(AttributeTargets.Method)]
sealed class LongAttribute : Attribute { }
