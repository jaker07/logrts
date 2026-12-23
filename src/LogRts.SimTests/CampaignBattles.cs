using System.Diagnostics;
using System.Numerics;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.SimTests;

/// <summary>
/// Battles that a campaign starts, with a commander on the player's side too:
///   -- campaigns --battles [--seeds=1-12] [--a=normal] [--turn=1] [--stop=50] [--kind=attack|defense|raid|raided] [--log=FOLDER]
/// Shows how long they take, whether the side auto-resolve expects to win does, and whether the attacker got to the enemy's base.
/// With --kind, only battles of that kind: the player's attacks and raids, or the enemy's (defense, raided). Each seed then looks for
/// one from another turn on, 1 to 12, so that the battles differ. --log writes what each side's commander did.
/// </summary>
static class CampaignBattles
{
    /// <summary>An attacker has got to a base with this many armed vehicles this near to it: the reach within which the AI counts a target's defense.</summary>
    const int ReachedWith = 3;
    const float ReachedMeters = 300;

    public static int Run(string[] args)
    {
        string? Value(string name) => args.FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..];
        string? kind = Value("kind"), logs = Value("log");
        if (kind is not (null or "attack" or "defense" or "raid" or "raided")) { Console.WriteLine("--kind is attack, defense, raid or raided"); return 1; }
        if (logs != null) Directory.CreateDirectory(logs);
        var range = (Value("seeds") ?? "1-12").Split('-').Select(int.Parse).ToArray();
        var clock = Stopwatch.StartNew();
        // Real seconds after which battles still going are left where they are.
        int stop = int.Parse(Value("stop") ?? "50");
        int played = 0, reached = 0, won = 0, cut = 0, bases = 0;
        var lines = Enumerable.Range(range[0], range[^1] - range[0] + 1).AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Max(1, Environment.ProcessorCount - 2)).Select(seed =>
        {
            var sim = Find(seed, int.Parse(Value("turn") ?? (kind == null ? "1" : $"{1 + (seed - 1) % 12}")), kind);
            if (sim == null) return $"{seed,3} no battle";
            var (a, d) = sim.BattleForces();
            var setup = sim.BattleSetup();
            setup.Commanders.Add(new CommanderSpec { Owner = Owners.Player, Difficulty = Value("a") ?? "normal" });
            var battle = BattleSim.New(Tests.Data, setup);
            var attack = new Attack(battle);
            while (battle.State.Outcome == BattleOutcome.None && clock.Elapsed.TotalSeconds < stop)
            {
                battle.Tick();
                if (battle.State.Tick % 10 == 0) attack.Look();
            }
            var result = battle.Result();
            if (logs != null) attack.Log(Path.Combine(logs, $"{kind ?? "battle"}-{seed}.txt"));
            string text = $"{seed,3} turn {sim.State.Turn + 1,2} {setup.Name,-28} attackers {a.Sum(),3} defenders {d.Sum(),3}  {result.Outcome,-8} after {result.Seconds / 60,3} min";
            Interlocked.Increment(ref played);
            if (battle.State.Outcome == BattleOutcome.None)
            {
                Interlocked.Increment(ref cut);
                return $"{text}  units {battle.State.UnitCount}, lost {result.UnitsLost.Values.Sum()} and {result.EnemyUnitsDestroyed.Values.Sum()}";
            }
            if (attack.ReachedAt > 0) Interlocked.Increment(ref reached);
            Interlocked.Add(ref bases, attack.Destroyed);
            if (battle.State.Outcome == BattleOutcome.Victory == (setup.Goal!.Attacker == Owners.Player)) Interlocked.Increment(ref won);
            sim.EndBattle(result);
            var told = sim.State.Results.First(r => r.Played);
            return text + $"  {told.Outcome,-12} lost {told.Attacker.UnitsLost.Sum(),3} and {told.Defenders.Sum(s => s.UnitsLost.Sum()),3}  {attack}{(told.Captured ? "  taken" : "")}";
        }).ToList();
        foreach (string line in lines) Console.WriteLine(line);
        Console.WriteLine($"{kind ?? "all"}: the attacker reached the enemy's base in {reached} of {played} and won {won}{(kind is "raid" or "raided" ? $", with {bases} bases destroyed" : "")}{(cut > 0 ? $"; {cut} cut off by --stop" : "")}");
        Console.WriteLine($"{lines.Count} battles in {clock.Elapsed.TotalSeconds:0} s");
        return 0;
    }

    /// <summary>How near the attacker gets to what it is there for: the headquarters, or the bases a raid counts.</summary>
    sealed class Attack
    {
        readonly BattleSim _battle;
        readonly int _owner;
        readonly bool _raid;
        float _nearest = float.MaxValue;
        /// <summary>In minutes, 0 for never.</summary>
        public float ReachedAt { get; private set; }

        public Attack(BattleSim battle)
        {
            _battle = battle;
            _owner = battle.State.Setup.Goal!.Attacker;
            _raid = battle.State.Setup.Goal.Raid > 0;
        }

        /// <summary>Bases a raid has destroyed of those that count.</summary>
        public int Destroyed => _raid ? _battle.State.RaidTargets - _battle.RaidTargetsLeft : 0;
        /// <summary>What is left of the headquarters it attacks, 0 to 1.</summary>
        float Headquarters => _battle.State.Buildings.Find(b => b.Owner != _owner && _battle.Data.Buildings[b.Type].Id == "headquarters")?.Health ?? 0;

        /// <summary>Armed vehicles of the attacker and the defender at minute 10.</summary>
        (int Attacker, int Defender) _armed;

        public void Look()
        {
            if (_battle.State.Tick * BattleSim.TickSeconds <= 600)
            {
                _armed = default;
                for (int i = 0; i < _battle.State.UnitCount; i++)
                    if (!_battle.IsArmed(_battle.State.Units[i])) continue;
                    else if (_battle.State.Units[i].Owner == _owner) _armed.Attacker++;
                    else _armed.Defender++;
            }
            if (ReachedAt > 0) return;
            foreach (var b in _battle.State.Buildings)
            {
                if (b.Owner == _owner || b.EntryPoint != null || b.Id >= _battle.State.FirstBuiltId) continue;
                if (_battle.Data.Buildings[b.Type].Id != (_raid ? "depot" : "headquarters") || _battle.NoRaidTarget(b)) continue;
                var near = new List<float>();
                for (int i = 0; i < _battle.State.UnitCount; i++)
                    if (_battle.State.Units[i] is var u && u.Owner == _owner && _battle.IsArmed(u)) near.Add(Vector2.Distance(u.Pos, b.Center));
                if (near.Count < ReachedWith) continue;
                near.Sort();
                _nearest = MathF.Min(_nearest, near[ReachedWith - 1]);
                if (_nearest <= ReachedMeters) ReachedAt = _battle.State.Tick * BattleSim.TickSeconds / 60;
            }
        }

        public void Log(string path)
        {
            using var file = File.CreateText(path);
            foreach (var c in _battle.State.Commanders)
            {
                file.WriteLine($"== {(c.Owner == _owner ? "attacker" : "defender")}, side {c.Owner}, {c.Difficulty}, opening {c.Opening}");
                foreach (var e in c.Log) file.WriteLine($"{e.Tick / 600f,6:0.0} {e.Part,-13} {e.Text}");
            }
        }

        public override string ToString() => $"armed at 10 min {_armed.Attacker} v {_armed.Defender}, " + Reached() + (_raid ? $", {Destroyed} bases destroyed" : $", headquarters at {Headquarters:P0}");
        string Reached() => ReachedAt > 0 ? $"reached at {ReachedAt:0.0}" : _nearest < float.MaxValue ? $"no nearer than {_nearest:0} m" : "never set out";
    }

    /// <summary>Plays a campaign between two computers until the player's side comes to a battle in or after a turn, of a kind if one is named.</summary>
    public static CampaignSim? Find(int seed, int turn, string? kind = null)
    {
        var sim = CampaignSim.New(Tests.Campaign, (ulong)seed, "west", "normal");
        sim.State.Nations[sim.State.PlayerNation].Level = "normal";
        while (!sim.State.Over && sim.State.Turn < 40)
        {
            sim.PlayBattles = sim.State.Turn + 1 >= turn;
            sim.EndTurn();
            while (sim.State.Battle != null)
            {
                bool raid = sim.BattleOperation!.Kind == OperationKind.Raid;
                if (kind == null || kind == (raid ? sim.PlayerAttacks ? "raid" : "raided" : sim.PlayerAttacks ? "attack" : "defense")) return sim;
                sim.EndBattle(null);
            }
        }
        return null;
    }
}
