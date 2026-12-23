using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>
/// Decides what to build and make next (AI_OPPONENT.md, section 7). It works down one list of wants, most important
/// first: the opening, then whatever the other parts ask for. If the first can't be paid for soon, it finds out
/// which good is holding it up and wants something that makes that, with whatever that needs, ahead of it.
///
/// For the tasks of milestone 3, what plugs in where:
/// - 3.4: BasePlanner takes the place of NearestSites, as an IBuildSites. Where things go is its business alone.
/// - 3.5: openings are data, in ai.json. They need no change here.
/// - 3.6: Logistics asks for trucks and tankers with <see cref="Ask"/>, and spends on roads to what it has built
///   only what <see cref="Unreserved"/> leaves. Wants of the kind Route are passed over here: they are for Logistics to carry out
///   and to remove. <see cref="Income"/> counts what home sends once a route has trucks on it.
/// - 3.7: expansion and rebuilding use <see cref="Ask"/> as well. The rescue looks at the first want and at
///   <see cref="Missing"/>.
/// - 5.1: the strategist asks for what its stance needs, also with <see cref="Ask"/>.
/// None of them should change the order of the steps in <see cref="Think"/>, let a later want use what the first is
/// saving up for, or make the search go on past its limit: those are what keep an economy from locking up.
/// </summary>
public sealed class Quartermaster
{
    readonly CommanderState _state;
    readonly SideView _view;
    readonly Orders _orders;
    readonly CommanderLog _log;
    readonly IBuildSites _sites;

    public Quartermaster(CommanderState state, SideView view, Orders orders, CommanderLog log, IBuildSites sites)
    {
        _state = state;
        _view = view;
        _orders = orders;
        _log = log;
        _sites = sites;
    }

    /// <summary>As of its last turn, for the debug view and the other parts.</summary>
    public Income? Income { get; private set; }

    AiRules.EconomyRules Rules => _view.Rules.Economy;
    BuildingDef Def(int type) => _view.Data.Buildings[type];
    string Good(int good) => _view.Data.Goods[good].Name.ToLowerInvariant();

    /// <summary>At the start of a battle: a side that is there for something else than building has no opening.</summary>
    public void Begin()
    {
        if (_view.Mission.Role.Builds) return;
        _state.Wants.Clear();
        _state.OpeningDoneAt = 1;
    }

    /// <summary>What it won't begin because of what it is there for: anything at all, or a building too late to be of use.</summary>
    bool Pointless(Want want) => want.Kind != WantKind.Route && (!_view.Mission.Role.Builds || want.Kind != WantKind.Unit && !_view.Mission.PaysOff);

    // ---- For the other parts ----

    /// <summary>Puts a want on the list, unless it is there already: last, or ahead of everything.</summary>
    public void Ask(Want want, bool first = false)
    {
        if (Pointless(want) || Locked(want) || Wanted(want) || Met(want)) return;
        _state.Wants.Insert(first ? 0 : _state.Wants.Count, want);
        _log.Write($"{Name(want)}: {want.Reason}", want.Near);
    }

    /// <summary>
    /// Asks for a building that is being rebuilt, and puts it ahead of any tanker already waiting in the queue: a tanker for
    /// a short fuel route waits behind a rebuilding, not the other way round. Other vehicles keep their place.
    /// </summary>
    public void AskForRebuilding(Want want)
    {
        Ask(want);
        int from = _state.Wants.FindIndex(w => ReferenceEquals(w, want));
        if (from < 0) return;
        int ahead = _state.Wants.FindIndex(w => w.Kind == WantKind.Unit && _view.Data.Units[w.Type].Role == "tanker");
        if (ahead < 0 || ahead > from) return;
        _state.Wants.RemoveAt(from);
        _state.Wants.Insert(ahead, want);
    }

    /// <summary>
    /// Wants whatever it takes to get more of a good that is made: another maker, or if those there are stand idle for
    /// want of something, a maker of that. At most so many makers, and so many mines of a kind that aren't running out.
    /// Nothing that waits to be rebuilt: that is put back where it stood, once it is safe.
    /// </summary>
    public void AskForMore(int good, int most, int mines, IReadOnlySet<int> awaited)
    {
        if (Income == null || !_view.Mission.Role.Builds || !_view.Mission.PaysOff) return;
        var makers = _view.OwnBuildings.Where(b => _view.StatsOf(b).Outputs[good] > 0).ToList();
        if (makers.Count >= most && makers.All(b => b.Complete && Income.Work(b).Short < 0)) return;
        var plan = new List<(int Building, string Reason)>();
        FindMaker(good, $"short of {Good(good)}", plan, new List<int>());
        foreach (var (type, reason) in plan)
        {
            if (awaited.Contains(type)) return;
            bool digs = _view.OwnStats.Buildings[type].Recipe?.Deposit != null;
            if (digs && _view.OwnBuildings.Count(b => b.Type == type && _view.DepositShare(b) >= _view.Rules.Expansion.EmptyShare) >= mines) return;
            Ask(new Want { Kind = WantKind.Building, Type = type, Count = Have(type) + 1, Reason = reason });
        }
    }

    /// <summary>What a base has of a good beyond the reserve and what the first want is saving up there.</summary>
    public float Spare(Building hub, int good)
    {
        float spare = hub.Stock[good] - Kept(good, -1);
        if (_state.Wants.Count > 0 && Cost(_state.Wants[0]) is { } cost && Payer(_state.Wants[0]) == hub) spare -= cost[good];
        return MathF.Max(0, spare);
    }

    /// <summary>What a base has of a good beyond the reserve alone, for finishing what is already built: the road to a
    /// mine that stands unconnected wastes everything it cost, so it comes before what the first want is saving for.</summary>
    public float Unreserved(Building hub, int good) => MathF.Max(0, hub.Stock[good] - Kept(good, -1));

    /// <summary>What the first want still lacks, per good, at the base that comes closest to paying for it.</summary>
    public float[] Missing() => _state.Wants.Count == 0 ? new float[_view.Data.Goods.Count] : Missing(_state.Wants[0]);

    // ---- Its turn ----

    public void Think()
    {
        Income = new Income(_view);
        DropPointless();
        DropMet();
        // What has to come first is put first, and then looked at in its turn. Each time adds at least one want, and
        // never one that is there already, so a few rounds are plenty.
        for (int round = 0; round < Rules.ChainSteps && _view.Mission.PaysOff && First() is { } first; round++)
            if (!PutPowerFirst(first) && !PutMakersFirst(first)) break;
        Start();
    }

    void DropPointless()
    {
        bool opening = _state.Wants.Exists(w => w.Opening);
        int dropped = _state.Wants.RemoveAll(Pointless);
        if (dropped == 0) return;
        _log.Write($"Begins no more buildings: they would be of no use before the time is up ({dropped} left out)");
        if (opening && !_state.Wants.Exists(w => w.Opening)) _state.OpeningDoneAt = _view.Tick;
    }

    Want? First() => _state.Wants.Find(w => w.Kind != WantKind.Route);

    void DropMet()
    {
        bool opening = _state.Wants.Exists(w => w.Opening);
        foreach (var locked in _state.Wants.Where(Locked).ToList())
        {
            _state.Wants.Remove(locked);
            _log.Write($"{Name(locked)}: left out, it takes a technology this side doesn't have");
        }
        _state.Wants.RemoveAll(Met);
        if (!opening || _state.Wants.Exists(w => w.Opening)) return;
        _state.OpeningDoneAt = _view.Tick;
        _log.Write($"The opening '{_state.Opening}' is done");
        _log.Moment("Finished building its base");
    }

    /// <summary>Its technologies don't let it have this. They don't change during a battle, so it never will.</summary>
    bool Locked(Want want) => want.Kind switch
    {
        WantKind.Route => false,
        WantKind.Unit => !_view.CanMake(want.Type),
        _ => !_view.CanBuild(want.Type),
    };

    /// <summary>It has it, or has it under way.</summary>
    bool Met(Want want) => want.Kind switch
    {
        WantKind.Building => Have(want.Type) >= want.Count,
        WantKind.Unit => _view.Data.BaseOf(want.Type) is var kind && _view.Own.Count(u => _view.KindOf(u) == kind) + _view.OwnBuildings.Sum(b => b.Queue.Count(t => _view.Data.BaseOf(t) == kind)) >= want.Count,
        WantKind.Depot => _view.OwnBuildings.Any(b => b.Type == want.Type && Vector2.Distance(b.Center, want.Near ?? _view.Home) <= _view.StatsOf(b).HubRadius),
        _ => false,
    };

    /// <summary>Buildings of a type, finished or not. The region's own industry doesn't count: it works for its own base, often
    /// far off and short of power, and a side that took it for its own would leave half its opening out.</summary>
    int Have(int type) => _view.OwnBuildings.Count(b => b.Type == type && !_view.OfTheSite(b.Id));

    bool Wanted(Want want) => _state.Wants.Exists(w => w.Kind == want.Kind && w.Type == want.Type && w.Count >= want.Count
        && (want.Kind != WantKind.Depot || w.Near == want.Near));
    bool Wanted(int building) => _state.Wants.Exists(w => w.Kind == WantKind.Building && w.Type == building && w.Count > Have(building));

    string Name(Want want) => want.Kind switch
    {
        WantKind.Unit => _view.Data.Units[want.Type].Name,
        WantKind.Route => $"Route for {Good(want.Type)}",
        _ => Def(want.Type).Name,
    };

    // ---- Goods ----

    /// <summary>What it costs, or null for something that isn't paid for.</summary>
    float[]? Cost(Want want) => want.Kind switch
    {
        WantKind.Route => null,
        WantKind.Unit => _view.OwnStats.UnitCosts[want.Type],
        _ => _view.OwnStats.Buildings[want.Type].Cost,
    };

    /// <summary>What every base keeps back of a good, unless it is for one of the buildings that may use that too.</summary>
    /// <param name="building">The building type it would be spent on, or -1.</param>
    float Kept(int good, int building)
    {
        if (_view.Seconds < Rules.ReserveFromMinute * 60) return 0;
        if (building >= 0 && Rules.ReserveExempt.Contains(Def(building).Id)) return 0;
        return Rules.Reserve.GetValueOrDefault(_view.Data.Goods[good].Id);
    }

    float Kept(int good, Want want) => Kept(good, want.Kind == WantKind.Unit ? -1 : want.Type);

    float[] Missing(Want want, Building? hub)
    {
        var cost = Cost(want) ?? new float[_view.Data.Goods.Count];
        return cost.Select((need, g) => need <= 0 ? 0 : MathF.Max(0, need + Kept(g, want) - (hub?.Stock[g] ?? 0))).ToArray();
    }

    float[] Missing(Want want) => Missing(want, Payer(want));

    /// <summary>The base that can pay for it or comes closest. A vehicle is paid for where it is made.</summary>
    Building? Payer(Want want)
    {
        var bases = want.Kind == WantKind.Unit && Plants(want.Type).Select(p => p.Hub).OfType<Building>().ToList() is { Count: > 0 } making ? making : _view.Bases;
        var near = want.Near ?? _view.Home;
        return bases.OrderBy(b => Missing(want, b).Sum()).ThenBy(b => Vector2.DistanceSquared(b.Center, near)).FirstOrDefault();
    }

    IEnumerable<Building> Plants(int unit) =>
        _view.OwnBuildings.Where(b => b.Complete && b.Hub != null && Def(b.Type).Produces.Contains(_view.Data.Units[unit].Id));

    // ---- What has to come first ----

    /// <summary>A generator goes ahead of whatever would use up nearly all of a base's power.</summary>
    bool PutPowerFirst(Want want)
    {
        if (want.Kind != WantKind.Building || PowerFor(want)) return false;
        int best = -1;
        for (int t = 0; t < _view.Data.Buildings.Count; t++)
            if (_view.CanBuild(t) && Def(t).Hub == null && _view.OwnStats.Buildings[t].PowerOutput > 0
                && (best < 0 || _view.OwnStats.Buildings[t].PowerOutput > _view.OwnStats.Buildings[best].PowerOutput)) best = t;
        if (SolarInstead(want) is { } solar) best = solar;
        if (best < 0 || _state.Wants[0].Type == best && _state.Wants[0].Kind == WantKind.Building) return false;
        var hub = HubFor(want)!;
        var power = new Power(_view, hub, planned: true);
        // It may be on the list already, for later: it is needed now.
        _state.Wants.RemoveAll(w => w.Kind == WantKind.Building && w.Type == best && w.Count <= Have(best) + 1);
        Insert(0, best, $"the {Name(want).ToLowerInvariant()} would bring power use to {power.Use + _view.OwnStats.Buildings[want.Type].PowerUse:0} of {power.Supply:0}", want.Near);
        return true;
    }

    /// <summary>Power without fuel, for a base that is short of fuel and has what a solar field costs.</summary>
    int? SolarInstead(Want want)
    {
        if (HubFor(want) is not { } hub || hub.Stock[_view.Data.Good("fuel")] >= _view.Rules.Drives.SolarBelowFuel) return null;
        for (int t = 0; t < _view.Data.Buildings.Count; t++)
            if (Def(t).Power.Source == "solar" && _view.CanBuild(t) && Missing(new Want { Kind = WantKind.Building, Type = t }, hub).Sum() <= 0) return t;
        return null;
    }

    /// <summary>The base a building would belong to.</summary>
    Building? HubFor(Want want) => _view.BaseNear(want.Near ?? _view.Home);

    bool PowerFor(Want want)
    {
        float use = _view.OwnStats.Buildings[want.Type].PowerUse;
        if (use <= 0 || HubFor(want) is not { } hub) return true;
        var power = new Power(_view, hub, planned: true);
        return power.Use + use <= power.Supply * Rules.PowerShare;
    }

    void Insert(int at, int building, string reason, Vector2? near = null)
    {
        var want = new Want { Kind = WantKind.Building, Type = building, Count = Have(building) + 1, Reason = reason, Near = near };
        _state.Wants.Insert(at, want);
        _log.Write($"{Name(want)}: {reason}", near);
    }

    /// <summary>If a want can't be paid for soon, puts something ahead of it that makes the good it lacks longest.</summary>
    bool PutMakersFirst(Want want)
    {
        if (want.Kind == WantKind.Unit && !Plants(want.Type).Any()) return PutPlantFirst(want);
        var missing = Missing(want);
        int worst = -1;
        float longest = Rules.CollectSeconds;
        for (int g = 0; g < missing.Length; g++)
        {
            if (missing[g] <= 0) continue;
            float seconds = Income!.Net(g) <= 0 ? float.MaxValue : missing[g] / Income.Net(g) * 60;
            if (seconds <= longest) continue;
            longest = seconds;
            worst = g;
        }
        if (worst < 0) return false;
        string lack = $"{Good(worst)} is {missing[worst]:0} short and income is {Income!.Net(worst):0} a minute";
        var plan = new List<(int Building, string Reason)>();
        if (!FindMaker(worst, lack, plan, new List<int>()))
        {
            _log.Again($"{Name(want)} has to wait: {lack}, and nothing that makes it can be built");
            return false;
        }
        int at = _state.Wants.IndexOf(want);
        foreach (var (building, reason) in plan) Insert(at++, building, reason);
        return plan.Count > 0;
    }

    bool PutPlantFirst(Want want)
    {
        string id = _view.Data.Units[want.Type].Id;
        var plants = Enumerable.Range(0, _view.Data.Buildings.Count).Where(t => _view.CanBuild(t) && Def(t).Produces.Contains(id)).ToList();
        if (plants.Exists(t => _view.OwnBuildings.Any(b => b.Type == t && !b.Complete))) return false;
        int plant = plants.FindIndex(t => !Wanted(t) && _sites.Site(t, null) != null);
        if (plant < 0) return false;
        Insert(_state.Wants.IndexOf(want), plants[plant], $"nothing here can make a {_view.Data.Units[want.Type].Name.ToLowerInvariant()}");
        return true;
    }

    /// <summary>
    /// Looks for a way to get more of a good, adding what has to be built to the plan in the order to build it.
    /// True if there is one, which may already be on the list or going up. Goes down the chain of inputs no farther
    /// than the rules say, and never comes back to a kind of building it is on the way down from.
    /// </summary>
    bool FindMaker(int good, string why, List<(int Building, string Reason)> plan, List<int> above)
    {
        var makers = Enumerable.Range(0, _view.Data.Buildings.Count).Where(t => _view.CanBuild(t) && _view.OwnStats.Buildings[t].Outputs[good] > 0)
            .OrderByDescending(t => _view.OwnStats.Buildings[t].Outputs[good] / _view.OwnStats.Buildings[t].Recipe!.Seconds).ToList();
        foreach (int type in makers)
        {
            if (above.Contains(type) || above.Count >= Rules.ChainSteps) continue;
            if (plan.Exists(p => p.Building == type) || Wanted(type) || _view.OwnBuildings.Any(b => b.Type == type && !b.Complete)) return true;
            var below = above.Append(type).ToList();
            // One that stands idle for want of an input isn't helped by a second.
            if (_view.OwnBuildings.Where(b => b.Type == type && !_view.OfTheSite(b.Id)).Select(b => Income!.Work(b).Short).Where(g => g >= 0).ToList() is { Count: > 0 } starved)
            {
                if (FindMaker(starved[0], $"the {Def(type).Name.ToLowerInvariant()} is short of {Good(starved[0])}", plan, below)) return true;
                continue;
            }
            if (_sites.Site(type, null) == null) continue;
            var stats = _view.OwnStats.Buildings[type];
            int had = plan.Count;
            bool fed = true;
            for (int g = 0; g < stats.Inputs.Length && fed; g++)
            {
                if (stats.Inputs[g] <= 0) continue;
                float need = stats.Inputs[g] * 60 / stats.Recipe!.Seconds * stats.ProductionSpeed;
                float come = Income!.Net(g) + _view.Stock(g) * 60 / Rules.CollectSeconds;
                if (come < need) fed = FindMaker(g, $"the {Def(type).Name.ToLowerInvariant()} needs {need:0} {Good(g)} a minute and {MathF.Max(0, Income.Net(g)):0} come in", plan, below);
            }
            if (fed)
            {
                plan.Add((type, why));
                return true;
            }
            plan.RemoveRange(had, plan.Count - had);
        }
        return false;
    }

    // ---- Doing it ----

    /// <summary>
    /// Goes down the list and starts what can be paid for: at most one building a turn. The first want that can't be
    /// started keeps its goods to itself; those after it may only use what is left over.
    /// </summary>
    void Start()
    {
        Building? saving = null;
        float[]? saved = null;
        foreach (var want in _state.Wants.ToArray())
        {
            if (want.Kind == WantKind.Route) continue;
            bool CanPay(Building hub) => !Cost(want)!.Where((need, g) =>
                need > 0 && hub.Stock[g] - (hub == saving ? saved![g] : 0) < need + Kept(g, want)).Any();

            bool started = want.Kind == WantKind.Unit ? StartUnit(want, CanPay) : StartBuilding(want, CanPay);
            if (started && want.Kind != WantKind.Unit) return;
            if (started || saving != null) continue;
            saving = Payer(want);
            saved = Cost(want);
        }
    }

    bool StartUnit(Want want, Func<Building, bool> canPay)
    {
        var plant = Plants(want.Type).Where(p => p.Queue.Count < Rules.QueueAhead && canPay(p.Hub!)).OrderBy(p => p.Queue.Count).FirstOrDefault();
        if (plant == null || _orders.QueueUnit(plant.Id, want.Type) != null) return false;
        _log.Write($"Orders one {Name(want).ToLowerInvariant()}: {want.Reason}", plant.Center);
        return true;
    }

    bool StartBuilding(Want want, Func<Building, bool> canPay)
    {
        if (!_view.Bases.Any(canPay) || want.Kind == WantKind.Building && !PowerFor(want)) return false;
        if (_sites.Site(want.Type, want.Near) is not { } site)
        {
            _log.Again($"{Name(want)} has to wait: there is no place for it", want.Near);
            return false;
        }
        // Who pays depends on where it stands: the base it will belong to, or for a base or a remote site the
        // nearest that has the goods. That must not be one that is saving up.
        var size = Def(want.Type).Size;
        var at = new Vector2(site.X + size[0] * 0.5f, site.Z + size[1] * 0.5f) * _view.CellSize;
        var cost = Cost(want)!;
        var payer = Def(want.Type).Hub == null && _view.BaseCovering(at) is { } own ? own
            : _view.Bases.Where(b => !cost.Where((need, g) => b.Stock[g] < need).Any()).MinBy(b => Vector2.DistanceSquared(b.Center, at));
        if (payer == null || !canPay(payer) || _orders.PlaceBuilding(want.Type, site.X, site.Z) != null) return false;
        _log.Write($"Begins the {Name(want).ToLowerInvariant()}: {want.Reason}", at);
        return true;
    }
}
