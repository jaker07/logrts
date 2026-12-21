namespace LogRts.Sim.Ai;

/// <summary>
/// How much a vehicle counts for in a fight (AI_OPPONENT.md, section 9): the square root of damage a second times
/// health, more for armor, times the share of health left. A group's strength is the sum. These are honest figures;
/// the error a difficulty level adds to its view of the enemy belongs where the two are compared (task 6.2).
/// </summary>
public sealed class Strength
{
    readonly SideView _view;

    public Strength(SideView view) => _view = view;

    /// <summary>A vehicle of a type, undamaged and loaded.</summary>
    public float Full(int type)
    {
        ref readonly var s = ref _view.Stats.Units[type];
        if (s.DroneCapacity > 0) return _view.Rules.Strength.LoadedLauncher;
        return s.Range <= 0 ? 0 : MathF.Sqrt(s.Damage / s.Cooldown * s.MaxHealth * (1 + s.Armor / _view.Data.Rules.Combat.ArmorHalving));
    }

    /// <summary>One of its own. Out of ammunition or drones it counts for nothing.</summary>
    public float Of(in Unit u)
    {
        ref readonly var s = ref _view.Stats.Units[u.Type];
        bool loaded = s.DroneCapacity > 0 ? u.Drones >= 1 : u.Ammo >= s.AmmoPerShot;
        return loaded ? Full(u.Type) * u.Health : 0;
    }

    /// <summary>An enemy, taken to be loaded. One not seen for a while may have gone, so it counts for less and less.</summary>
    public float Of(in Contact c)
    {
        var rules = _view.Rules.Strength;
        float age = c.Live ? 0 : _view.SecondsSince(c.SeenAt);
        float sure = Math.Clamp((rules.ContactGoneSeconds - age) / (rules.ContactGoneSeconds - rules.ContactFullSeconds), 0, 1);
        return Full(c.Type) * c.Health * sure;
    }

    public float Of(IEnumerable<Unit> units) => units.Sum(u => Of(u));
    public float Of(IEnumerable<Contact> contacts) => contacts.Sum(c => Of(c));
}
