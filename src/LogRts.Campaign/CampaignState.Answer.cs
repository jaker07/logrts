namespace LogRts.Campaign;

public sealed partial class CampaignState
{
    /// <summary>What the operations of the last turn, or of this one so far, came to, in the order it happened.</summary>
    public List<TurnNews> News { get; set; } = new();
    /// <summary>How many of them the player has been shown.</summary>
    public int NewsTold { get; set; }
}

/// <summary>Help for a region that is attacked. Until the battle is settled nobody has left his place.</summary>
public sealed class HelpStore
{
    /// <summary>Whole forces from next door, by id.</summary>
    public List<int> Forces { get; set; } = new();
    /// <summary>From the pool, by unit type.</summary>
    public int[] Reserves { get; set; } = Array.Empty<int>();
}

public enum NewsKind
{
    /// <summary>The attacker took the region.</summary>
    Taken,
    /// <summary>The same, because the defender gave it up without a fight.</summary>
    GivenUp,
    /// <summary>An offensive was beaten off.</summary>
    Held,
    RaidThrough,
    RaidBeaten,
    /// <summary>The operation could no longer be carried out.</summary>
    CalledOff,
}

/// <summary>What one operation came to.</summary>
public sealed class TurnNews
{
    public NewsKind Kind { get; set; }
    public int Attacker { get; set; }
    /// <summary>Who held the region before.</summary>
    public int Defender { get; set; }
    public int Region { get; set; }
    public int From { get; set; }
    /// <summary>Nobody was there to fight.</summary>
    public bool Undefended { get; set; }
    public bool Raid { get; set; }
    /// <summary>One of the turn's smaller fights, in which a region gave way.</summary>
    public bool Minor { get; set; }
    /// <summary>The player fought it as a battle.</summary>
    public bool Played { get; set; }
    /// <summary>The defender was sent help that arrived.</summary>
    public bool Helped { get; set; }
}
