using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>An enemy building worth an assault, as the side knows it, and the defense it is thought to have.</summary>
public sealed record Target(int Building, int Type, Vector2 At, bool Headquarters, float Health, float Defense, bool Looked, float Value, string What);

/// <summary>
/// What to go for (AI_OPPONENT.md, sections 9 and 11): every enemy building it knows of, worth something by its kind,
/// less for distance, for the guard seen near it, for not having been looked at lately and for having beaten an
/// assault off before. Depots and mines on the way come first by that; the headquarters is worth most, but the
/// assault planner takes it only when the strength and ammunition for it are there.
/// </summary>
public sealed class Targets
{
    readonly CommanderState _state;
    readonly SideView _view;
    readonly Strength _strength;
    readonly Squads _squads;

    public Targets(CommanderState state, SideView view, Strength strength, Squads squads)
    {
        _state = state;
        _view = view;
        _strength = strength;
        _squads = squads;
    }

    AiRules.AssaultRules Rules => _view.Rules.Assaults;

    /// <summary>The armed enemies it knows of near a place, more if nobody has looked lately; their headquarters
    /// is always taken to have its guard. The error a difficulty adds to this belongs here (task 6.2).</summary>
    public float Defense(Vector2 at, bool headquarters, out bool looked)
    {
        looked = Looked(at);
        float seen = _strength.Of(_view.Contacts.Where(c => _squads.Armed(c.Type) && Vector2.Distance(c.Pos, at) <= Rules.DefenseReach));
        if (headquarters) seen = MathF.Max(seen, Rules.HomeGuard);
        return looked ? seen : seen * (1 + Rules.Unseen);
    }

    /// <summary>Whether it is in sight now or a scout has seen it within the last few minutes.</summary>
    public bool Looked(Vector2 at) => _view.InSight(_view.CellAt(at))
        || _state.Places.Exists(p => p.SeenAt > 0 && Vector2.Distance(p.At, at) < Rules.DefenseReach && _view.SecondsSince(p.SeenAt) < Rules.LookSeconds);

    /// <summary>Every target it knows of, valued as seen from a place, the best first.</summary>
    public List<Target> All(Vector2 from)
    {
        var targets = new List<Target>();
        foreach (var b in _view.EnemyBuildings)
        {
            var def = _view.Data.Buildings[b.Type];
            if (!def.Buildable && def.Id != "headquarters") continue;
            bool hq = def.Id == "headquarters";
            bool mine = def.Recipe != null && _view.Data.Recipe(def.Recipe).Deposit != null;
            float worth = hq ? Rules.HeadquartersValue : def.Hub != null ? Rules.DepotValue : mine ? Rules.MineValue : Rules.BuildingValue;
            float defense = Defense(b.Center, hq, out bool looked);
            int failed = _state.Assaults.Count(a => a.Outcome is AssaultOutcome.Failed or AssaultOutcome.CalledOff && Vector2.Distance(a.Target, b.Center) < Rules.DefenseReach);
            // One that would need a forward depot first comes after those nearer.
            bool far = _view.Bases.All(own => Vector2.Distance(own.Center, b.Center) > Rules.ForwardMeters);
            float value = worth - Vector2.Distance(from, b.Center) * Rules.PerMeter - defense * Rules.PerStrength - (looked ? 0 : Rules.StaleValue)
                - failed * Rules.FailedValue - (far ? Rules.FarValue : 0);
            float health = b.Health * _view.Stats.Buildings[b.Type].MaxHealth;
            targets.Add(new Target(b.Id, b.Type, b.Center, hq, health, defense, looked, value, $"their {def.Name.ToLowerInvariant()}"));
        }
        return targets.OrderByDescending(t => t.Value).ThenBy(t => t.Building).ToList();
    }

    /// <summary>The armed enemies it knows of near a place, for the damage it will take to get through them.</summary>
    public IEnumerable<Contact> Defenders(Vector2 at) => _view.Contacts.Where(c => _squads.Armed(c.Type) && _strength.Of(c) > 0 && Vector2.Distance(c.Pos, at) <= Rules.DefenseReach);
}
