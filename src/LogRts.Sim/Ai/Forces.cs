using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>
/// The groups (AI_OPPONENT.md, section 9): puts every fighting vehicle in one, asks for what they lack, gives their
/// supply lines convoys, joins up what is left of a beaten one, and has the idle ones wait by the base.
/// </summary>
public sealed class Forces
{
    const int Numbers = 11; // companies go from 1 to 10

    readonly CommanderState _state;
    readonly SideView _view;
    readonly Orders _orders;
    readonly CommanderLog _log;
    readonly Squads _squads;
    readonly Quartermaster _quartermaster;
    readonly Scouts _scouts;
    readonly Repairs _repairs;
    readonly ElectronicWarfare _electronic;
    readonly Drives _drives;

    public Forces(CommanderState state, SideView view, Orders orders, CommanderLog log, Squads squads, Quartermaster quartermaster, Scouts scouts, Repairs repairs, ElectronicWarfare electronic, Drives drives)
    {
        _drives = drives;
        _electronic = electronic;
        _state = state;
        _view = view;
        _orders = orders;
        _log = log;
        _squads = squads;
        _quartermaster = quartermaster;
        _scouts = scouts;
        _repairs = repairs;
    }

    AiRules.ForceRules Rules => _view.Rules.Forces;
    IReadOnlyList<AiRules.GroupDef> Groups => _view.Mission.Groups;

    public bool Busy(int company) => _state.Operations.Exists(o => o.Kind != OperationKind.Scout && (o.Company == company || o.Companies.Contains(company)));

    int Type(string id) => _view.Data.Units.FindIndex(u => u.Id == id);
    /// <summary>What a group is meant to have: the plan in ai.json, but in the final push the home guard keeps only a
    /// couple of vehicles and the rest go to the main force (AI_OPPONENT.md, section 11, pacing).</summary>
    /// <remarks>What its technologies don't let it make is no part of a plan, or a group would wait for it forever.</remarks>
    Dictionary<string, int> PlanOf(AiRules.GroupDef group)
    {
        var plan = group.Purpose == "guard" && _view.Pushing ? _view.Rules.Pacing.Guard : group.Plan;
        return plan.Keys.All(id => _view.CanMake(Type(id))) ? plan : plan.Where(p => _view.CanMake(Type(p.Key))).ToDictionary(p => p.Key, p => p.Value);
    }
    int Planned(AiRules.GroupDef group, int type) => PlanOf(group).GetValueOrDefault(_view.Data.Units[type].Id);
    int Size(AiRules.GroupDef group) => PlanOf(group).Values.Sum();

    public void Think()
    {
        _scouts.Recruit();
        Release();
        Merge();
        Join();
        Ask();
        Supply();
        Wait();
        _electronic.Listen();
    }

    /// <summary>What a group has of what is planned for it: jammers and detectors, battery carriers and engineers come on top.</summary>
    int Filled(int company) => _squads.Members(company).Count(u => !_electronic.Uses(u) && !_drives.Carrier(u) && _view.Data.Units[u.Type].Role != "engineer");

    /// <summary>The groups being filled: of the raiders, and of the main force, only one that isn't ready at a time.</summary>
    List<AiRules.GroupDef> Filling()
    {
        var filling = new List<AiRules.GroupDef>();
        var building = new HashSet<string>();
        foreach (var group in Groups)
            if (group.Purpose == "guard" || Filled(group.Company) >= Size(group) * Rules.ReadyShare || building.Add(group.Purpose))
                filling.Add(group);
        return filling;
    }

    /// <summary>The home guard first, then the raiders, whose work begins long before an assault's, then whichever
    /// is farthest below its plan. Building up for an assault or recovering from losses, the main force comes before
    /// the raiders (AI_OPPONENT.md, section 11).</summary>
    List<AiRules.GroupDef> Neediest()
    {
        bool main = _state.Stance is Stance.BuildUp or Stance.Recover;
        return Filling()
            .OrderBy(g => g.Purpose switch { "guard" => 0, "raid" => main ? 2 : 1, _ => main ? 1 : 2 })
            .ThenBy(g => Filled(g.Company) / (float)Math.Max(1, Size(g)))
            .ThenBy(g => g.Company).ToList();
    }

    void Join()
    {
        int escort = Type("recon_vehicle"), held = 0;
        // Worked out again only once someone has joined: many may find no group that wants them.
        List<AiRules.GroupDef>? neediest = null;
        var lacking = new Dictionary<int, AiRules.GroupDef?>();
        // Battery carriers first: how many electric vehicles a group takes on depends on them.
        foreach (var u in _view.Own.OrderByDescending(u => _drives.Carrier(u)).ThenBy(u => u.Id).ToList())
        {
            if (u.Company != 0 || u.Route != 0 || _state.ScoutIds.Contains(u.Id)) continue;
            // Some are left for the convoys that want an escort.
            if (_view.KindOf(u) == escort && held < _state.EscortsWanted) { held++; continue; }
            if (_electronic.Uses(u))
            {
                if (_electronic.GroupFor(u) is > 0 and var with && _orders.JoinCompany(u.Id, with) == null) _view.Joined(u.Id, with);
                continue;
            }
            if (_drives.Carrier(u))
            {
                if (_drives.GroupForCarrier() is > 0 and var with && _orders.JoinCompany(u.Id, with) == null) _view.Joined(u.Id, with);
                continue;
            }
            int type = _view.KindOf(u), own = u.Type;
            neediest ??= Neediest();
            if (!lacking.TryGetValue(own, out var group))
                lacking[own] = group = neediest.Find(g => _drives.Takes(g, own) && _squads.Members(g.Company).Count(m => _view.KindOf(m) == type) < Planned(g, type))
                    ?? (_view.Mission.Role.Everyone && _squads.Armed(type) ? Smallest(own) : null);
            if (group == null) continue;
            if (_orders.JoinCompany(u.Id, group.Company) != null) continue;
            _view.Joined(u.Id, group.Company);
            neediest = null;
            lacking.Clear();
        }
    }

    /// <summary>The main force group with the fewest vehicles, for those that no plan has a place for.</summary>
    AiRules.GroupDef? Smallest(int type) => Groups.Where(g => g.Purpose == "main" && !Busy(g.Company) && _drives.Takes(g, type)).OrderBy(g => _squads.Members(g.Company).Count).ThenBy(g => g.Company).FirstOrDefault();

    /// <summary>One vehicle at a time is asked for, of the kind the neediest group lacks most.</summary>
    void Ask()
    {
        if (_state.OpeningDoneAt == 0 || !_view.Mission.Role.Builds) return;
        if (_state.Wants.Exists(w => w.Kind == WantKind.Unit && w.Reason.StartsWith("for "))) return;
        int Queued(int type) => _view.OwnBuildings.Sum(b => b.Queue.Count(t => _view.Data.BaseOf(t) == type));
        int Have(int type) => _view.Own.Count(u => _view.KindOf(u) == type) + Queued(type);
        // One hauling on a convoy route isn't there for a group.
        int ForGroups(int type) => _view.Own.Count(u => _view.KindOf(u) == type && (u.Company != 0 || u.Route == 0)) + Queued(type);
        int scout = Type(_view.Rules.Scouting.Unit);
        if (_view.CanMake(scout) && _state.ScoutIds.Count < _view.Rules.Scouting.Count && !_view.OwnBuildings.Any(b => b.Queue.Contains(scout)))
        {
            _quartermaster.Ask(new Want { Kind = WantKind.Unit, Type = scout, Count = Have(scout) + 1, Reason = "for scouting" });
            return;
        }
        // What charges electric vehicles, before any more of them.
        if (_drives.Wanted() is { } drives)
        {
            _quartermaster.Ask(drives.Want, drives.First);
            if (drives.Want.Kind == WantKind.Unit) return;
        }
        // An army it can't fuel is worse than a smaller one.
        if (_view.Stock(_view.Data.Good("fuel")) < Rules.FuelToGrow) return;
        if (_electronic.Wanted(_quartermaster) is { } electronic)
        {
            _quartermaster.Ask(electronic);
            return;
        }
        var filling = Filling();
        foreach (var group in Neediest())
        {
            var members = _squads.Members(group.Company);
            var plan = PlanOf(group);
            int Lacks(string id) => plan[id] - members.Count(m => _view.KindOf(m) == Type(id));
            // Once it has vehicles enough to fight, what keeps them going comes before more of them.
            // The tanker and the supply truck first; what repairs them only for a group that can spare the price of a tank.
            int fighting = members.Count(m => _squads.Armed(m));
            int Rank(string id) => _view.Data.Units[Type(id)].Tender == null ? 2
                : _repairs.Mends(Type(id)) ? (fighting >= _view.Rules.Repairs.FieldFrom ? 1 : 3)
                : fighting >= _view.Rules.Raids.FewestVehicles ? 0 : 2;
            foreach (string id in plan.Keys.OrderBy(Rank).ThenByDescending(Lacks).ThenBy(k => k, StringComparer.Ordinal))
            {
                int type = Type(id);
                if (Lacks(id) <= 0 || Rank(id) == 3 || _repairs.Mends(type) && !CanFill(type)) continue;
                // One already on its way, or waiting to join, will do.
                if (ForGroups(type) >= filling.Sum(g => Planned(g, type)) + (type == scout ? _view.Rules.Scouting.Count : 0)) continue;
                _quartermaster.Ask(new Want { Kind = WantKind.Unit, Type = _drives.Choose(type, group), Count = Have(type) + 1, Reason = $"for group {group.Company}" });
                return;
            }
        }
    }

    /// <summary>Whether home has the goods a maintenance vehicle takes on besides its price, without going into the reserve.</summary>
    bool CanFill(int type) => _view.BaseNear(_view.Home) is { } home && _view.Data.Units[type].Tender is { } t
        && _quartermaster.Unreserved(home, _view.Data.Good(t.Good)) >= t.Capacity && _quartermaster.Unreserved(home, _view.Data.Good(t.Good2!)) >= t.Capacity2;

    /// <summary>In the final push, the home guard's vehicles beyond its plan leave it, to join the main force.</summary>
    void Release()
    {
        if (!_view.Pushing) return;
        foreach (var group in Groups.Where(g => g.Purpose == "guard" && !Busy(g.Company)))
        {
            int released = 0;
            var kept = new Dictionary<int, int>();
            foreach (var u in _squads.Members(group.Company).OrderBy(u => u.Id))
            {
                int type = _view.KindOf(u);
                if (kept.GetValueOrDefault(type) < Planned(group, type)) { kept[type] = kept.GetValueOrDefault(type) + 1; continue; }
                _orders.LeaveCompany(u.Id);
                _view.Joined(u.Id, 0);
                released++;
            }
            if (released > 0) _log.Write($"The final push: the home guard keeps {Size(group)} vehicles and {released} go to the main force", _view.Home);
        }
    }

    /// <summary>What is left of a group that had filled up and is now under a third goes to others.</summary>
    void Merge()
    {
        while (_state.Peak.Count < Numbers) _state.Peak.Add(0);
        foreach (var group in Groups)
        {
            var members = _squads.Members(group.Company);
            _state.Peak[group.Company] = Math.Max(_state.Peak[group.Company], members.Count);
            if (members.Count == 0) { _state.Peak[group.Company] = 0; continue; }
            if (_state.Peak[group.Company] * 2 < Size(group) || members.Count * 3 >= Size(group) || Busy(group.Company)) continue;
            int moved = 0;
            foreach (var u in members)
            {
                var into = Groups.Where(g => g.Company != group.Company && !Busy(g.Company))
                    .OrderBy(g => g.Purpose != group.Purpose)
                    .ThenByDescending(g => _squads.Members(g.Company).Count)
                    .FirstOrDefault(g => _squads.Members(g.Company) is var m && m.Count > 0 && m.Count(x => _view.KindOf(x) == _view.KindOf(u)) < Planned(g, _view.KindOf(u)));
                if (into == null) continue;
                _orders.LeaveCompany(u.Id);
                _view.Joined(u.Id, 0);
                if (_orders.JoinCompany(u.Id, into.Company) == null) _view.Joined(u.Id, into.Company);
                moved++;
            }
            if (moved > 0) _log.Write($"Group {group.Company} is down to {members.Count}: the rest join others", Squads.Centre(members));
            _state.Peak[group.Company] = 0;
        }
    }

    /// <summary>A group with a tanker or a supply truck has them run a convoy between it and the base.</summary>
    void Supply()
    {
        foreach (var line in _view.OwnRoutes.Where(r => r.Company > 0).ToList())
        {
            var members = _squads.Members(line.Company);
            foreach (string id in new[] { "fuel_tanker", "supply_truck", _view.Rules.Drives.Carrier })
            {
                // One that is lost is left out until there is another: a convoy waits for all of its vehicles. An
                // assault on a headquarters may have given a group a second supply truck.
                int type = Type(id), there = members.Count(u => u.Type == type);
                if (line.Design.Count(t => t == type) == there) continue;
                if (there >= 1 || line.Design.Exists(t => t != type)) _orders.SetDesign(line.Id, type, there);
            }
            if (line.Design.Count > 0 && line.Convoys.Count == 0 && _view.ConvoyShortfall(line) == null) _orders.AddConvoy(line.Id);
        }
    }

    /// <summary>A group with nothing to do waits in front of the headquarters, off the road.</summary>
    void Wait()
    {
        for (int i = 0; i < Groups.Count; i++)
        {
            int company = Groups[i].Company;
            if (Busy(company)) continue;
            // Those still on their way to it come by themselves.
            var free = Squads.Present(_squads.Free(company)).Where(u => u.Joining == JoinPhase.None && !_electronic.Detector(u)).ToList();
            if (free.Count == 0 || free.Any(u => u.Mode == UnitMode.Moving || u.Order != UnitOrder.None || u.Resupplying)) continue;
            var post = _squads.Post(i);
            // The home guard in a line toward the enemy, the others, side by side, in blocks. A lone one can't be out of formation.
            var shape = Groups[i].Purpose == "guard" ? Formation.Line : Formation.Block;
            bool drawnUp = free.Count == 1 || free.Exists(u => u.Shape == shape);
            if (drawnUp && Vector2.Distance(Squads.Centre(free), post) <= Rules.Drift && free.All(u => Vector2.Distance(u.Pos, post) <= Rules.Drift * 2.5f)) continue;
            _orders.Move(free.Select(u => u.Id).ToList(), post, shape, _view.EnemyHome - post);
        }
    }
}
