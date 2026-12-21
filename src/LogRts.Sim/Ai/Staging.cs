using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>
/// Getting an assault ready (AI_OPPONENT.md, section 9, Supply check, and section 6, Attacking): whether a force may
/// leave its base, what it still lacks, which it asks the quartermaster for, how much damage it can do against what
/// the target will take, and where a forward depot goes for a target far away.
/// </summary>
public sealed class Staging
{
    readonly CommanderState _state;
    readonly SideView _view;
    readonly Orders _orders;
    readonly Squads _squads;
    readonly Quartermaster _quartermaster;
    readonly Func<MapAnalysis> _map;

    public Staging(CommanderState state, SideView view, Orders orders, Squads squads, Quartermaster quartermaster, Func<MapAnalysis> map)
    {
        _state = state;
        _view = view;
        _orders = orders;
        _squads = squads;
        _quartermaster = quartermaster;
        _map = map;
    }

    AiRules.AssaultRules Rules => _view.Rules.Assaults;
    int Fuel => _view.Data.Good("fuel");
    int Ammunition => _view.Data.Good("ammunition");
    bool Carries(in Unit u, string good) => _view.Data.Units[u.Type].Tender?.Good == good;
    int Have(int type) => _view.Own.Count(u => u.Type == type) + _view.OwnBuildings.Sum(b => b.Queue.Count(t => t == type));

    // ---- Damage ----

    float PerShot(int type) => _view.Stats.Units[type].AmmoPerShot > 0 ? _view.Stats.Units[type].Damage / _view.Stats.Units[type].AmmoPerShot : 0;

    /// <summary>What a force can do with what it carries, and its supply trucks with theirs.</summary>
    public float Damage(IReadOnlyList<Unit> force)
    {
        float damage = 0, perAmmo = 0;
        int shooting = 0;
        foreach (var u in force)
        {
            if (_view.Data.Units[u.Type].Drones is { } rack) damage += u.Drones * rack.Damage;
            else if (PerShot(u.Type) > 0)
            {
                damage += u.Ammo * PerShot(u.Type);
                perAmmo += PerShot(u.Type);
                shooting++;
            }
        }
        if (shooting == 0) return damage;
        float trucks = force.Where(u => Carries(u, "ammunition")).Sum(u => u.Store);
        return damage + trucks * perAmmo / shooting;
    }

    /// <summary>The damage a target and the defenders it is known to have will take, with a margin.</summary>
    public float Takes(Target target, IEnumerable<Contact> defenders)
    {
        float half = _view.Data.Rules.Combat.ArmorHalving;
        float health = target.Health + defenders.Sum(c => c.Health * _view.Stats.Units[c.Type].MaxHealth * (half + _view.Stats.Units[c.Type].Armor) / half);
        return health * Rules.AmmoMargin;
    }

    // ---- The supply check ----

    /// <summary>
    /// What keeps a force from setting out, or null when everything in the supply check holds: everyone nearly full,
    /// a tanker and a supply truck in every group with its supply line running (two supply trucks for their
    /// headquarters), and the base it draws on with enough left over. What it lacks it asks for.
    /// </summary>
    /// <summary>Whether a base could fill a force that drives there from where it is, and keep what it should.</summary>
    public bool Fills(Building hub, IReadOnlyList<Unit> force)
    {
        float fuelNeed = 0, ammoNeed = 0;
        foreach (var u in force)
        {
            ref readonly var s = ref _view.Stats.Units[u.Type];
            fuelNeed += MathF.Max(0, s.FuelCapacity - u.Fuel) + s.FuelPerKm * Vector2.Distance(u.Pos, hub.Center) / 1000;
            ammoNeed += MathF.Max(0, s.AmmoCapacity - u.Ammo);
        }
        var (fuelKeep, ammoKeep) = Keep(hub);
        return hub.Stock[Fuel] - fuelNeed >= fuelKeep && hub.Stock[Ammunition] - ammoNeed >= ammoKeep;
    }

    (float Fuel, float Ammunition) Keep(Building hub) => _view.Data.Buildings[hub.Type].Id == "headquarters"
        ? (Rules.BaseFuel, Rules.BaseAmmunition) : (Rules.DepotFuel, Rules.DepotAmmunition);

    public string? Lacks(Operation op, IReadOnlyList<Unit> going, bool headquarters)
    {
        if (_view.OwnBuildings.FirstOrDefault(b => b.Id == op.Base && _view.IsBase(b)) is not { } hub) return "the base it draws on is gone";
        int fuel = Fuel, ammunition = Ammunition;
        float fuelNeed = 0, ammoNeed = 0;
        int empty = 0;
        foreach (var u in going)
        {
            ref readonly var s = ref _view.Stats.Units[u.Type];
            bool lowFuel = s.FuelCapacity > 0 && u.Fuel < s.FuelCapacity * Rules.FullShare;
            bool lowAmmo = s.AmmoCapacity > 0 && u.Ammo < s.AmmoCapacity * Rules.FullShare;
            // Only those still to fill up draw on the base: the rest top up as they go, or not at all.
            if (lowFuel) fuelNeed += s.FuelCapacity - u.Fuel;
            if (lowAmmo) ammoNeed += s.AmmoCapacity - u.Ammo;
            if (lowFuel || lowAmmo || s.DroneCapacity > 0 && u.Drones < s.DroneCapacity * Rules.FullShare) empty++;
        }
        // The base first: nobody fills up from one that has nothing. A forward depot only keeps a reserve, to fall back
        // on: the groups' own tankers and supply trucks fill them on the way there.
        bool home = _view.Data.Buildings[hub.Type].Id == "headquarters";
        if (!home) fuelNeed = ammoNeed = 0;
        float fuelLeft = hub.Stock[fuel] - fuelNeed, ammoLeft = hub.Stock[ammunition] - ammoNeed;
        var (fuelKeep, ammoKeep) = Keep(hub);
        if (fuelLeft < fuelKeep || ammoLeft < ammoKeep)
        {
            AskForMore(fuelLeft < fuelKeep ? fuel : ammunition);
            return $"its base would have {fuelLeft:0} fuel and {ammoLeft:0} ammunition left after filling everyone, and needs {fuelKeep:0} and {ammoKeep:0}";
        }
        foreach (int company in op.Companies)
        {
            var members = _squads.Members(company);
            foreach (string id in new[] { "fuel_tanker", "supply_truck" })
                if (!members.Exists(u => _view.Data.Units[u.Type].Id == id))
                {
                    int type = _view.Data.Unit(id);
                    _quartermaster.Ask(new Want { Kind = WantKind.Unit, Type = type, Count = Have(type) + 1, Reason = $"for group {company}" });
                    return $"group {company} has no {_view.Data.Units[type].Name.ToLowerInvariant()}";
                }
            if (!_squads.Supplied(company)) return $"group {company}'s supply line isn't running";
        }
        if (headquarters && SupplyTrucks(op) < Rules.HeadquartersSupplyTrucks) return "their headquarters wants another supply truck along";
        if (empty > 0) return $"{empty} of {going.Count} are under {Rules.FullShare:P0} of their fuel or ammunition";
        return null;
    }

    int SupplyTrucks(Operation op) => op.Companies.Sum(c => _squads.Members(c).Count(u => Carries(u, "ammunition")));

    /// <summary>Puts a spare supply truck at a base into the force, or asks for one.</summary>
    void MoreSupplyTrucks(Operation op)
    {
        int type = _view.Data.Unit("supply_truck");
        var spare = _view.Own.Where(u => u.Type == type && u.Company == 0 && u.Route == 0 && !u.Resupplying && _view.BaseCovering(u.Pos) != null)
            .OrderBy(u => u.Id).Take(1).ToList();
        if (spare.Count == 1 && _orders.JoinCompany(spare[0].Id, op.Company) == null) _view.Joined(spare[0].Id, op.Company);
        else if (!_view.OwnBuildings.Any(b => b.Queue.Contains(type)))
            _quartermaster.Ask(new Want { Kind = WantKind.Unit, Type = type, Count = Have(type) + 1, Reason = "to carry ammunition for an assault" });
    }

    /// <summary>Called while it waits: fetches what it can for what is missing.</summary>
    public void Fetch(Operation op, bool headquarters)
    {
        if (headquarters && SupplyTrucks(op) < Rules.HeadquartersSupplyTrucks) MoreSupplyTrucks(op);
    }

    /// <summary>A force that carries too little for a target: another supply truck along.</summary>
    public void WantsMoreAmmunition(Operation op) => MoreSupplyTrucks(op);

    void AskForMore(int good)
    {
        if (!_view.Rules.Expansion.Made.TryGetValue(_view.Data.Goods[good].Id, out var made)) return;
        var awaited = _state.Standing.Where(s => s.LostAt > 0).Select(s => s.Type).ToHashSet();
        _quartermaster.AskForMore(good, made.Most, made.Mines ?? _view.Rules.Expansion.MinesPerGood, awaited);
    }

    // ---- A forward depot ----

    public static float Length(IReadOnlyList<Vector2> way)
    {
        float length = 0;
        for (int i = 1; i < way.Count; i++) length += Vector2.Distance(way[i - 1], way[i]);
        return length;
    }

    /// <summary>
    /// Where a depot goes for a target far off: on the way, or at one of the map's staging points beside it, about
    /// so far short of the target and well clear of anything of the enemy's it knows; where the enemy has built all
    /// round, somewhat less clear and farther back. Null if there is no such place.
    /// </summary>
    public Vector2? ForwardSite(IReadOnlyList<Vector2> way, Vector2 target)
    {
        var places = way.Select(p => (At: p, Bonus: 0f)).Concat(_map().Routes.SelectMany(r => r.Staging).Select(p => (At: p, Bonus: 50f))).ToList();
        foreach (var (near, far, safe) in new[] { (0.6f, 1.5f, 1f), (0.5f, 2f, 0.6f) })
        {
            Vector2? best = null;
            float bestScore = float.MaxValue, clear = Rules.DepotSafe * safe;
            foreach (var (at, bonus) in places)
            {
                float d = Vector2.Distance(at, target);
                if (d < Rules.DepotShort * near || d > Rules.DepotShort * far || !_view.Crossable(_view.CellAt(at))) continue;
                if (_view.EnemyBuildings.Any(b => Vector2.Distance(b.Center, at) < clear)) continue;
                if (_view.Contacts.Any(c => _squads.Armed(c.Type) && _view.SecondsSince(c.SeenAt) < 120 && Vector2.Distance(c.Pos, at) < clear)) continue;
                float off = way.Count == 0 ? 0 : way.Min(p => Vector2.Distance(p, at));
                float score = MathF.Abs(d - Rules.DepotShort) + off - bonus;
                if (score < bestScore) { bestScore = score; best = at; }
            }
            if (best != null) return best;
        }
        return null;
    }
}
