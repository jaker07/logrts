using System.Diagnostics;
using System.Reflection;
using LogRts.Sim;
using LogRts.SimTests;

// Minimal test runner: no packages to download. Runs every public method of Tests.
//   dotnet run --project src/LogRts.SimTests            all tests
//   dotnet run --project src/LogRts.SimTests -- bench   headless 1,000-unit benchmark
//   dotnet run --project src/LogRts.SimTests -- <text>  tests whose name contains the text
if (args.Contains("bench")) { Bench.Run(); return 0; }

int failed = 0;
foreach (var test in typeof(Tests).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
{
    if (args.Length > 0 && !test.Name.Contains(args[0], StringComparison.OrdinalIgnoreCase)) continue;
    var clock = Stopwatch.StartNew();
    try
    {
        test.Invoke(null, null);
        Console.WriteLine($"ok    {test.Name} ({clock.ElapsedMilliseconds} ms)");
    }
    catch (TargetInvocationException e)
    {
        failed++;
        Console.WriteLine($"FAIL  {test.Name}: {e.InnerException!.Message}\n{e.InnerException.StackTrace}");
    }
}
Console.WriteLine(failed == 0 ? "All tests passed." : $"{failed} test(s) failed.");
return failed == 0 ? 0 : 1;
