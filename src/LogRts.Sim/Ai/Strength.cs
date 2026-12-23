namespace LogRts.Sim.Ai;

/// <summary>
/// How much a vehicle counts for in a fight (AI_OPPONENT.md, section 9): the square root of damage a second times
/// health, more for armor, times the share of health left. A group's strength is the sum. Its own vehicles are
/// counted honestly; an enemy is taken to be as strong as the level's error makes it look (section 12): one factor
/// for each group of enemies, drawn once and kept for a while so that it doesn't jitter.
/// </summary>
public sealed class Strength
{
    readonly SideView _view;
    readonly CommanderState? _state;

    /// <param name="state">Where its errors are kept. Without it, enemies are counted honestly.</param>
    public Strength(SideView view, CommanderState? state = null)
    {
        _view = view;
        _state = state;
    }

    /// <summary>One of its own of a type, undamaged and loaded.</summary>
    public float Full(int type) => Full(_view.OwnStats.Units[type], _view.Data);

    /// <summary>The same from its stats alone. The campaign counts forces with this too, so that both layers agree.</summary>
    public static float Full(in ResolvedStats.UnitStats s, GameData data)
    {
        if (s.DroneCapacity > 0) return data.AiRules.Strength.LoadedLauncher;
        return s.Range <= 0 ? 0 : MathF.Sqrt(s.Damage / s.Cooldown * s.MaxHealth * (1 + s.Armor / data.Rules.Combat.ArmorHalving));
    }

    /// <summary>One of its own. Out of ammunition or drones it counts for nothing.</summary>
    public float Of(in Unit u)
    {
        ref readonly var s = ref _view.StatsOf(u);
        bool loaded = s.DroneCapacity > 0 ? u.Drones >= 1 : u.Ammo >= s.AmmoPerShot;
        return loaded ? Full(u.Type) * u.Health : 0;
    }

    /// <summary>An enemy, taken to be loaded. One not seen for a while may have gone, so it counts for less and less.</summary>
    public float Of(in Contact c)
    {
        var rules = _view.Rules.Strength;
        float age = c.Live ? 0 : _view.SecondsSince(c.SeenAt);
        float sure = Math.Clamp((rules.ContactGoneSeconds - age) / (rules.ContactGoneSeconds - rules.ContactFullSeconds), 0, 1);
        return Full(_view.StatsOf(c), _view.Data) * c.Health * sure * Error(c.Pos);
    }

    /// <summary>How much stronger or weaker than it is the group of enemies at a place is taken to be.</summary>
    float Error(System.Numerics.Vector2 at)
    {
        if (_state == null || _view.Rules.Difficulties[_state.Difficulty].StrengthError is not (> 0 and var error)) return 1;
        var rules = _view.Rules.Judgment;
        long now = _view.Tick;
        foreach (var j in _state.Judgments)
            if (j.Until > now && System.Numerics.Vector2.Distance(j.At, at) <= rules.GroupMeters) return j.Factor;
        _state.Judgments.RemoveAll(j => j.Until <= now);
        var made = new Judgment { At = at, Factor = 1 + _state.Rng.Range(-error, error), Until = now + (long)(rules.KeepSeconds * 10) };
        _state.Judgments.Add(made);
        return made.Factor;
    }

    public float Of(IEnumerable<Unit> units) => units.Sum(u => Of(u));
    public float Of(IEnumerable<Contact> contacts) => contacts.Sum(c => Of(c));
}
