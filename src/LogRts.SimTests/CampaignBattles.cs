using System.Diagnostics;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.SimTests;

/// <summary>
/// Battles that a campaign starts, with a commander on the player's side too:  -- campaigns --battles [--seeds=1-12] [--a=normal] [--turn=1] [--stop=50]
/// Shows how long they take, and whether the side auto-resolve expects to win does.
/// </summary>
static class CampaignBattles
{
    public static int Run(string[] args)
    {
        string? Value(string name) => args.FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..];
        var range = (Value("seeds") ?? "1-12").Split('-').Select(int.Parse).ToArray();
        var clock = Stopwatch.StartNew();
        // Real seconds after which battles still going are left where they are.
        int stop = int.Parse(Value("stop") ?? "50");
        var lines = Enumerable.Range(range[0], range[^1] - range[0] + 1).AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Max(1, Environment.ProcessorCount - 2)).Select(seed =>
        {
            var sim = Find(seed, int.Parse(Value("turn") ?? "1"));
            if (sim == null) return $"{seed,3} no battle";
            var op = sim.BattleOperation!;
            var (a, d) = sim.BattleForces();
            var setup = sim.BattleSetup();
            setup.Commanders.Add(new CommanderSpec { Owner = Owners.Player, Difficulty = Value("a") ?? "normal" });
            var battle = BattleSim.New(Tests.Data, setup);
            while (battle.State.Outcome == BattleOutcome.None && clock.Elapsed.TotalSeconds < stop) battle.Tick();
            var result = battle.Result();
            string text = $"{seed,3} turn {sim.State.Turn + 1,2} {setup.Name,-28} attackers {a.Sum(),3} defenders {d.Sum(),3}  {result.Outcome,-8} after {result.Seconds / 60,3} min";
            if (battle.State.Outcome == BattleOutcome.None)
                return $"{text}  units {battle.State.UnitCount}, lost {result.UnitsLost.Values.Sum()} and {result.EnemyUnitsDestroyed.Values.Sum()}";
            sim.EndBattle(result);
            var told = sim.State.Results.First(r => r.Played);
            return text + $"  {told.Outcome,-12} lost {told.Attacker.UnitsLost.Sum(),3} and {told.Defenders.Sum(s => s.UnitsLost.Sum()),3}{(told.Captured ? "  taken" : "")}";
        }).ToList();
        foreach (string line in lines) Console.WriteLine(line);
        Console.WriteLine($"{lines.Count} battles in {clock.Elapsed.TotalSeconds:0} s");
        return 0;
    }

    /// <summary>Plays a campaign between two computers until the player's side comes to a battle in or after a turn.</summary>
    public static CampaignSim? Find(int seed, int turn)
    {
        var sim = CampaignSim.New(Tests.Campaign, (ulong)seed, "west", "normal");
        sim.State.Nations[sim.State.PlayerNation].Level = "normal";
        while (!sim.State.Over && sim.State.Turn < 40)
        {
            sim.PlayBattles = sim.State.Turn + 1 >= turn;
            sim.EndTurn();
            if (sim.State.Battle != null) return sim;
        }
        return null;
    }
}
