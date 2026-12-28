using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>What the commander is mainly after just now (AI_OPPONENT.md, section 11). Set by the strategist.</summary>
public enum Stance : byte { Open, Expand, Harass, BuildUp, Assault, Defend, Recover }

/// <summary>
/// Everything a commander remembers. Plain data, saved with the battle: a loaded battle goes on exactly as the
/// original would have. Each part of the commander keeps its own fields here and leaves the others' alone.
/// </summary>
public sealed class CommanderState
{
    public int Owner { get; set; }
    public string Difficulty { get; set; } = "normal";
    /// <summary>Which of the openings in ai.json it follows.</summary>
    public string Opening { get; set; } = "";
    /// <summary>The only source of chance for anything it decides.</summary>
    public Rng Rng { get; set; } = new();
    public Stance Stance { get; set; }
    public long StanceSince { get; set; }

    // OperationRunner
    public List<Operation> Operations { get; set; } = new();
    public int NextOperation { get; set; } = 1;

    // CommanderLog: newest last, at most 400
    public List<LogEntry> Log { get; set; } = new();

    // The rescue rule (section 7)
    public List<Rescue> Rescues { get; set; } = new();

    // Orders: group orders waiting their turn, and the ticks the latest ones went out
    public List<GroupOrder> Waiting { get; set; } = new();
    public List<long> Sent { get; set; } = new();

    // Quartermaster: most important first
    public List<Want> Wants { get; set; } = new();
    /// <summary>The tick the last thing in the opening was finished with, or 0.</summary>
    public long OpeningDoneAt { get; set; }

    // Logistics
    public List<RouteNote> Routes { get; set; } = new();
    public long RoutesAdjustedAt { get; set; }
    /// <summary>Vehicles it wants left out of companies, to escort convoys.</summary>
    public int EscortsWanted { get; set; }

    // Expansion
    public List<Standing> Standing { get; set; } = new();
    public List<int> Rebuilding { get; set; } = new();
    public List<int> Replaced { get; set; } = new();
    public long ExpandedAt { get; set; }

    // RescueRule: the last time it got anything done, and how much it had then
    public long ProgressAt { get; set; }
    public int Sites { get; set; }
    public int Done { get; set; }
    public int Ordered { get; set; }
    public int NewestUnit { get; set; }

    // Repairs: the groups of the main force kept back until they are repaired
    public List<Mending> Mending { get; set; } = new();

    // Scouts: the vehicles that scout
    public List<int> ScoutIds { get; set; } = new();
    public List<PlaceSeen> Places { get; set; } = new();
    public long LastSightAt { get; set; }
    public long HintAt { get; set; }

    // Forces: the most each group has had, by its number
    public List<int> Peak { get; set; } = new();

    // Raids
    public List<TargetSeen> Trucks { get; set; } = new();
    public List<TargetSeen> Raided { get; set; } = new();
    public long NextRaidAt { get; set; }

    // ElectronicWarfare: what it has decided for its jammers, when it was last jammed, and when it last sent drones at
    // something its detectors had located
    public List<JammerNote> Jammers { get; set; } = new();
    public long JammedAt { get; set; }
    public long LocatedStruckAt { get; set; }

    // Strategist: its vehicles as last looked at, those it has lost lately (the danger map is drawn from them too),
    // how its assaults went, newest last, and when the last one set out
    public List<Vehicle> Army { get; set; } = new();
    public List<Loss> Losses { get; set; } = new();
    public List<AssaultNote> Assaults { get; set; } = new();
    public long AssaultAt { get; set; }
    public long NextAssaultAt { get; set; }
    // Only where the battle has a goal: the strength it came with, and the most it has seen of the enemy's lately
    public float Began { get; set; }
    public float EnemyMost { get; set; }
    public long EnemyMostAt { get; set; }
    /// <summary>Forward depot sites that couldn't be begun, and when: chosen again only after a while.</summary>
    public List<FailedSite> FailedSites { get; set; } = new();

    // Crossings: places where a pontoon bridge couldn't be laid or was shot down
    public List<FailedSite> FailedCrossings { get; set; } = new();

    // Reaction: what it has noticed, and when it will have had time to react to it; and the errors it makes in
    // judging enemy groups (section 12)
    public List<Noticed> Noticed { get; set; } = new();
    public List<Judgment> Judgments { get; set; } = new();

    // The result screen's account of what it did, oldest first; and when heavy losses were last put in it
    public List<Moment> Timeline { get; set; } = new();
    public long LossNotedAt { get; set; }

    /// <summary>The state a commander begins a battle with.</summary>
    public static CommanderState New(CommanderSpec spec, GameData data, int mapSeed)
    {
        var rules = data.AiRules;
        // Two commanders on one map shouldn't make the same draws.
        var rng = new Rng((ulong)(spec.Seed ?? mapSeed) * 2 + (ulong)spec.Owner);
        string opening = spec.Opening ?? rules.DrawOpening(rng);
        if (!rules.Difficulties.ContainsKey(spec.Difficulty)) throw new InvalidDataException($"Commander: unknown difficulty '{spec.Difficulty}'");
        if (!rules.Openings.TryGetValue(opening, out var chosen)) throw new InvalidDataException($"Commander: unknown opening '{opening}'");
        return new CommanderState
        {
            Owner = spec.Owner, Difficulty = spec.Difficulty, Opening = opening, Rng = rng,
            Wants = chosen.Steps.Select(s => new Want
            {
                Kind = s.Building != null ? WantKind.Building : WantKind.Unit,
                Type = s.Building != null ? data.Building(s.Building) : data.Unit(s.Unit!),
                Count = s.Count, Reason = "next in the opening", Opening = true,
            }).ToList(),
        };
    }
}
