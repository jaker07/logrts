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
