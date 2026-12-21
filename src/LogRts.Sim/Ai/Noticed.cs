using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>An enemy vehicle or building it has newly seen, and the tick from which the strategist and the
/// operations may act on it (AI_OPPONENT.md, section 12: the delay before reacting to something new).</summary>
public sealed class Noticed
{
    public int Id { get; set; }
    public long ReactAt { get; set; }
}

/// <summary>How far off it takes a group of enemies to be, as a factor on their strength. Drawn once and kept for a
/// while, so that its judgment doesn't jitter.</summary>
public sealed class Judgment
{
    public Vector2 At { get; set; }
    public float Factor { get; set; } = 1;
    public long Until { get; set; }
}

/// <summary>One of the commander's main moves, in plain words, for the result screen.</summary>
public sealed class Moment
{
    public long Tick { get; set; }
    public string Text { get; set; } = "";
}
