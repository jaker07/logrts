using System.Diagnostics;
using System.Globalization;
using LogRts.Campaign;

namespace LogRts.SimTests;

/// <summary>
/// Whole campaigns without a player, several seeds side by side (PHASE4.md, A4):
///   -- campaigns [--seeds=1-8] [--turns=60] [--log=FOLDER]
/// </summary>
static class Campaigns
{
    public static int Run(string[] args)
    {
        string? Value(string name) => args.FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..];
        var range = (Value("seeds") ?? "1-8").Split('-');
        int first = int.Parse(range[0]), last = int.Parse(range[^1]);
        int turns = int.Parse(Value("turns") ?? "60");
        string? logs = Value("log");
        if (logs != null) Directory.CreateDirectory(logs);
        var data = Tests.Campaign;

        var clock = Stopwatch.StartNew();
        var seeds = Enumerable.Range(first, last - first + 1).ToList();
        var results = new (CampaignSim? Sim, string? Failed)[seeds.Count];
        Parallel.For(0, seeds.Count, i =>
        {
            try
            {
                var sim = CampaignSim.New(data, (ulong)seeds[i], "west", "normal");
                using var log = logs == null ? null : new StreamWriter(Path.Combine(logs, $"campaign-{seeds[i]}.log"));
                for (int t = 0; t < turns; t++)
                {
                    string date = sim.DateText;
                    sim.EndTurn();
                    if (log == null) continue;
                    foreach (var report in sim.State.Reports) log.WriteLine(Line(data, report, date));
                }
                results[i] = (sim, null);
            }
            catch (Exception e) { results[i] = (null, e.ToString()); }
        });

        Console.WriteLine("seed nation   turns regions  key    goods at home  goods in theater    money  vehicles  techs");
        for (int i = 0; i < seeds.Count; i++)
        {
            if (results[i].Sim is not { } sim) { Console.WriteLine($"{seeds[i],4} FAILED {results[i].Failed}"); continue; }
            for (int n = 0; n < data.Nations.Count; n++)
            {
                var held = Enumerable.Range(0, sim.State.Regions.Count).Where(r => sim.State.Regions[r].Controller == n).ToList();
                Console.WriteLine($"{seeds[i],4} {data.Nations[n].Def.Id,-8} {sim.State.Turn,5} {held.Count,7} {held.Count(r => data.Theater.Regions[r].Def.Key),4} "
                    + $"{sim.State.Nations[n].Goods.Sum(),16:0} {held.Sum(r => sim.State.Regions[r].Stock.Sum()),17:0} "
                    + $"{sim.State.Nations[n].Money,8:0} {sim.State.Nations[n].Pool.Sum(),9} {sim.State.Nations[n].Techs.Count,6}");
            }
        }
        Console.WriteLine($"{seeds.Count} campaigns of {turns} turns in {clock.Elapsed.TotalSeconds:0.0} s of real time");
        return results.Any(r => r.Failed != null) ? 1 : 0;
    }

    /// <summary>One report as one line of the log.</summary>
    static string Line(CampaignData data, TurnReport r, string date)
    {
        var parts = new List<string> { $"turn {r.Turn + 1,3}", date, r.Kind.ToString() };
        if (r.Nation >= 0) parts.Add(data.Nations[r.Nation].Def.Name);
        if (r.Region >= 0) parts.Add(data.Theater.Regions[r.Region].Def.Name);
        else if (r.Kind is ReportKind.Short or ReportKind.Built or ReportKind.Completed or ReportKind.ProjectWaits or ReportKind.NoCrews) parts.Add("home");
        if (r.Item >= 0)
            parts.Add(r.Kind switch
            {
                ReportKind.Researched => data.Game.Techs[r.Item].Name,
                ReportKind.Built or ReportKind.NoCrews or ReportKind.ArmsOffered or ReportKind.ArmsBought or ReportKind.VehiclesSent or ReportKind.VehiclesLeft
                    => data.Game.Units[r.Item].Name,
                _ => data.Game.Buildings[r.Item].Name,
            });
        if (r.Good >= 0) parts.Add(data.Game.Goods[r.Good].Name);
        if (r.Amount != 0) parts.Add(r.Amount.ToString("0.#", CultureInfo.InvariantCulture));
        if (r.Note != null) parts.Add(r.Note);
        return string.Join("  ", parts);
    }
}
