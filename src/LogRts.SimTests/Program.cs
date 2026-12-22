using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using LogRts.Sim;
using LogRts.SimTests;

// Minimal test runner: no packages to download. Runs the public methods of Tests, side by side.
//   dotnet run --project src/LogRts.SimTests               all tests
//   dotnet run --project src/LogRts.SimTests -- bench      headless 1,000-unit benchmark
//   dotnet run --project src/LogRts.SimTests -c Release -- duel   whole battles between two commanders (Duel.cs)
//   dotnet run --project src/LogRts.SimTests -- campaigns  whole campaigns without a player (Campaigns.cs)
//   dotnet run --project src/LogRts.SimTests -- <text>...  tests whose name contains any of the texts
if (args.Contains("bench")) { Bench.Run(); return 0; }
if (args.Contains("duel")) return Duel.Run(args);
if (args.Contains("campaigns") && args.Contains("--clash")) return Clash.Run(args);
if (args.Contains("campaigns")) return Campaigns.Run(args);

var tests = typeof(Tests).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
    .Where(t => args.Length == 0 || args.Any(a => t.Name.Contains(a, StringComparison.OrdinalIgnoreCase))).ToList();
if (tests.Count == 0) { Console.WriteLine("No test has a name like that."); return 1; }

// Each test builds its own battle, so they can run at once. Only failures are printed.
var failures = new ConcurrentQueue<string>();
var total = Stopwatch.StartNew();
Parallel.ForEach(Partitioner.Create(tests, loadBalance: true), test =>
{
    try { test.Invoke(null, null); }
    catch (TargetInvocationException e) { failures.Enqueue($"FAIL  {test.Name}: {e.InnerException!.Message}\n{e.InnerException.StackTrace}"); }
});
foreach (var f in failures) Console.WriteLine(f);
Console.WriteLine($"{tests.Count - failures.Count} of {tests.Count} tests passed in {total.Elapsed.TotalSeconds:0.0} s.");
return failures.IsEmpty ? 0 : 1;
