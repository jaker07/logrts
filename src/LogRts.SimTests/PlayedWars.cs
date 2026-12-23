using System.Diagnostics;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.SimTests;

/// <summary>
/// Whole wars in which the west fights its battles in real time, with a commander in the player's place, beside the same wars
/// with every battle worked out (PHASE5.md, D4 and G1):
///   -- campaigns --played [--seeds=1-6] [--turns=20]
/// Takes many minutes. A battle still going after the time its goal gives it ends as the rules say.
/// </summary>
static class PlayedWars
{
    static readonly string[] Shown = { "fuel", "steel", "parts", "ammunition" };

    public static int Run(string[] args)
    {
        string? Value(string name) => args.FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..];
        var range = (Value("seeds") ?? "1-6").Split('-').Select(int.Parse).ToArray();
        int turns = int.Parse(Value("turns") ?? "20");
        var clock = Stopwatch.StartNew();
        var wars = Enumerable.Range(range[0], range[^1] - range[0] + 1).SelectMany(seed => new[] { (seed, played: false), (seed, played: true) }).ToList();
        var lines = wars.AsParallel().AsOrdered().WithDegreeOfParallelism(Environment.ProcessorCount)
            .WithExecutionMode(ParallelExecutionMode.ForceParallelism).Select(war => Play(war.seed, war.played, turns)).ToList();
        foreach (string line in lines) Console.WriteLine(line);
        Console.WriteLine($"{range[^1] - range[0] + 1} wars of up to {turns} turns, each worked out and played, in {clock.Elapsed.TotalSeconds:0} s");
        return 0;
    }

    static string Play(int seed, bool played, int turns)
    {
        var data = Tests.Campaign;
        int west = data.Nation("west"), east = data.Nation("east");
        var sim = CampaignSim.New(data, (ulong)seed, "west", "normal");
        sim.State.Nations[west].Level = "normal";
        sim.PlayBattles = played;
        int fought = 0, won = 0, empty = 0;
        while (!sim.State.Over && sim.State.Turn < turns)
        {
            sim.EndTurn();
            while (sim.State.Battle != null)
            {
                var setup = sim.BattleSetup();
                setup.Commanders.Add(new CommanderSpec { Owner = Owners.Player, Difficulty = "normal" });
                var battle = BattleSim.New(Tests.Data, setup);
                while (battle.State.Outcome == BattleOutcome.None) battle.Tick();
                fought++;
                if (battle.State.Outcome == BattleOutcome.Victory) won++;
                sim.EndBattle(battle.Result());
            }
            empty += Shown.Count(g => sim.State.Nations[west].Goods[data.Game.Good(g)] < 1);
        }
        string Side(int n)
        {
            var held = Enumerable.Range(0, sim.State.Regions.Count).Where(r => sim.State.Regions[r].Controller == n).ToList();
            var nation = sim.State.Nations[n];
            string goods = string.Join(" ", Shown.Select(g => $"{g} {nation.Goods[data.Game.Good(g)] + held.Sum(r => sim.State.Regions[r].Stock[data.Game.Good(g)]):0}"));
            return $"regions {held.Count,2} keys {sim.KeyRegions(n)} vehicles {sim.VehiclesOf(n),4} lost {nation.Casualties,4:0} support {nation.WarSupport,3:0} money {nation.Money,6:0} {goods}";
        }
        string winner = sim.State.Winner < 0 ? "goes on" : $"{data.Nations[sim.State.Winner].Def.Id} won";
        return $"{seed,3} {(played ? "played    " : "worked out")} turn {sim.State.Turn,2} {winner,-9} {(played ? $"{fought} battles, {won} won; " : "")}west short of a good {empty} times"
            + $"\n      west {Side(west)}\n      east {Side(east)}";
    }
}
