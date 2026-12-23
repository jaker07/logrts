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
        float seen = _strength.Of(_view.Reacted.Where(c => _squads.Armed(c.Type) && Vector2.Distance(c.Pos, at) <= Rules.DefenseReach));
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
        foreach (var b in _view.ReactedBuildings)
        {
            var def = _view.Data.Buildings[b.Type];
            if (!def.Buildable && def.Id != "headquarters") continue;
            bool hq = def.Id == "headquarters";
            if (_view.Mission.Raids && (hq || def.Hub == null || _view.NoRaidTarget(b.Id))) continue; // nothing else counts for a raid
            bool mine = def.Recipe != null && _view.Data.Recipe(def.Recipe).Deposit != null;
            float worth = hq ? Rules.HeadquartersValue : def.Hub != null ? Rules.DepotValue : mine ? Rules.MineValue : Rules.BuildingValue;
            float defense = Defense(b.Center, hq, out bool looked);
            int failed = _state.Assaults.Count(a => a.Outcome is AssaultOutcome.Failed or AssaultOutcome.CalledOff && Vector2.Distance(a.Target, b.Center) < Rules.DefenseReach);
            // One that would need a forward depot first comes after those nearer.
            bool far = _view.Bases.All(own => Vector2.Distance(own.Center, b.Center) > Rules.ForwardMeters);
            float value = worth - Vector2.Distance(from, b.Center) * Rules.PerMeter - defense * Rules.PerStrength - (looked ? 0 : Rules.StaleValue)
                - failed * Rules.FailedValue - (far ? Rules.FarValue : 0);
            float health = b.Health * _view.StatsOf(b).MaxHealth;
            targets.Add(new Target(b.Id, b.Type, b.Center, hq, health, defense, looked, value, $"their {def.Name.ToLowerInvariant()}"));
        }
        if (_view.Mission.Attacks && !targets.Exists(t => t.Headquarters)) targets.Add(Unseen(from));
        if (_view.Mission.Raids && targets.Count == 0) targets.AddRange(Searches(from));
        return targets.OrderByDescending(t => t.Value).ThenBy(t => t.Building).ToList();
    }

    /// <summary>Their headquarters before anyone has seen it: where they started is no secret.</summary>
    Target Unseen(Vector2 from)
    {
        int type = _view.Data.Building("headquarters");
        float defense = Defense(_view.EnemyHome, true, out bool looked);
        float value = Rules.HeadquartersValue - Vector2.Distance(from, _view.EnemyHome) * Rules.PerMeter - defense * Rules.PerStrength - Rules.StaleValue;
        return new Target(0, type, _view.EnemyHome, true, _view.EnemyStats.Buildings[type].MaxHealth, defense, looked, value, "their headquarters");
    }

    /// <summary>Where a raider that knows of no base of theirs goes to look for one: the places nobody has seen yet, the nearest first.</summary>
    IEnumerable<Target> Searches(Vector2 from)
    {
        int type = _view.Data.Building("depot");
        foreach (var p in _state.Places.Where(p => p.Search && p.SeenAt == 0))
        {
            float defense = Defense(p.At, false, out bool looked);
            yield return new Target(0, type, p.At, false, _view.EnemyStats.Buildings[type].MaxHealth, defense, looked,
                -Vector2.Distance(from, p.At) * Rules.PerMeter - defense * Rules.PerStrength, "a base of theirs to be found");
        }
    }

    /// <summary>The armed enemies it knows of near a place, for the damage it will take to get through them.</summary>
    public IEnumerable<Contact> Defenders(Vector2 at) => _view.Reacted.Where(c => _squads.Armed(c.Type) && _strength.Of(c) > 0 && Vector2.Distance(c.Pos, at) <= Rules.DefenseReach);
}
