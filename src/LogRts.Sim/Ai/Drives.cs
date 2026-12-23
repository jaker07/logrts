namespace LogRts.Sim.Ai;

/// <summary>
/// Hybrid and electric vehicles (AI_OPPONENT.md, section 7): which drive the next vehicle gets, the charging station that
/// comes before any electric one, the battery carriers, and how many electric vehicles a group can keep charged. A side
/// without the technologies, and without such vehicles, does none of it.
/// </summary>
public sealed class Drives
{
    readonly CommanderState _state;
    readonly SideView _view;
    readonly Squads _squads;
    readonly Quartermaster _quartermaster;
    readonly int _carrier, _station;

    public Drives(CommanderState state, SideView view, Squads squads, Quartermaster quartermaster)
    {
        _state = state;
        _view = view;
        _squads = squads;
        _quartermaster = quartermaster;
        _carrier = view.Data.Unit(view.Rules.Drives.Carrier);
        _station = view.Data.Building(view.Rules.Drives.Station);
    }

    AiRules.DriveRules Rules => _view.Rules.Drives;

    public bool Carrier(in Unit u) => u.Type == _carrier;
    /// <summary>One that has to be charged by somebody else.</summary>
    public bool Electric(int type) => type != _carrier && _view.OwnStats.Units[type].ChargeCapacity > 0;

    bool Has => _view.Own.Any(u => Electric(u.Type));
    /// <summary>Whether a finished station near home has the power to charge anything.</summary>
    bool Charges => _view.OwnBuildings.Any(b => b.Type == _station && b.Complete && b.Hub is { ChargeRate: > 0 });

    int Carriers(int company) => _squads.Members(company).Count(u => Carrier(u));
    int Electrics(int company) => _squads.Members(company).Count(u => Electric(u.Type));

    /// <summary>How many electric vehicles a group can keep charged: the home guard by the station, any other by its battery carriers.</summary>
    int Room(AiRules.GroupDef group) => group.Purpose == "guard" && Charges ? Rules.ByStation : Carriers(group.Company) * Rules.ByCarrier;

    /// <summary>Whether a group can take on a vehicle without leaving it stranded one day. Nobody is kept out of the army for good:
    /// a side that can't make a battery carrier takes everyone it has.</summary>
    public bool Takes(AiRules.GroupDef group, int type) => !Electric(type) || Electrics(group.Company) < Room(group) || !MakesCarriers;

    bool MakesCarriers => _view.CanMake(_carrier) && _view.Mission.Role.Builds && _view.Mission.PaysOff
        && _view.OwnBuildings.Any(b => b.Complete && b.Hub != null && _view.Data.Buildings[b.Type].Produces.Contains(Rules.Carrier));

    /// <summary>The group a battery carrier without one belongs in, or 0: one with electric vehicles that has too few, or else the
    /// main force group with the most to fight with.</summary>
    public int GroupForCarrier() => _view.Mission.Groups
        .Where(g => g.Purpose != "guard" && Carriers(g.Company) * Rules.ByCarrier < Math.Max(g.Purpose == "main" ? 1 : 0, Electrics(g.Company)))
        .OrderByDescending(g => Electrics(g.Company)).ThenByDescending(g => _squads.Members(g.Company).Count).ThenBy(g => g.Company).Select(g => g.Company).FirstOrDefault();

    /// <summary>Whether home has so many times the price of something beyond the reserve, so that nothing waits for it.</summary>
    bool Plenty(float[] cost, float times)
    {
        if (_view.BaseNear(_view.Home) is not { } home) return false;
        for (int g = 0; g < cost.Length; g++)
            if (cost[g] > 0 && _quartermaster.Unreserved(home, g) < cost[g] * times) return false;
        return true;
    }

    /// <summary>The next thing electric vehicles need, or null: the station first, at once if it has some already and otherwise out of
    /// plenty; then a battery carrier for a group that has electric vehicles, or could have.</summary>
    public (Want Want, bool First)? Wanted()
    {
        if (!_view.CanBuild(_station) || !_view.Mission.Role.Builds) return null;
        bool has = Has;
        if (!_view.OwnBuildings.Any(b => b.Type == _station))
            return has || Plenty(_view.OwnStats.Buildings[_station].Cost, Rules.AffordTimes)
                ? (new Want { Kind = WantKind.Building, Type = _station, Reason = has ? "its electric vehicles have nowhere to charge" : "before the first electric vehicle" }, has) : null;
        if (!Charges || !_view.CanMake(_carrier)) return null;
        int carriers = _view.Own.Count(u => Carrier(u)) + _view.OwnBuildings.Sum(b => b.Queue.Count(t => t == _carrier));
        // Those that no group could take yet are waiting for one.
        int loose = _view.Own.Count(u => Electric(u.Type) && u.Company == 0 && u.Route == 0 && !_state.ScoutIds.Contains(u.Id));
        int afield = _view.Mission.Groups.Where(g => g.Purpose != "guard").Sum(g => Electrics(g.Company)) + loose;
        bool needed = carriers * Rules.ByCarrier < afield;
        int ready = _view.Mission.Groups.Count(g => g.Purpose == "main" && _squads.Members(g.Company).Count(u => _squads.Armed(u)) >= Rules.CarrierFrom);
        if (!needed && (carriers >= Math.Min(ready, Rules.Carriers) || !Plenty(_view.OwnStats.UnitCosts[_carrier], Rules.AffordTimes))) return null;
        return (new Want { Kind = WantKind.Unit, Type = _carrier, Count = carriers + 1, Reason = "for charging in the field" }, false);
    }

    /// <summary>
    /// The version of a vehicle to make for a group: electric where a station has power and the group can keep one more
    /// charged, else hybrid, and either only while there is plenty of what it costs. Otherwise the plain one, which never waits.
    /// </summary>
    public int Choose(int type, AiRules.GroupDef group)
    {
        // Those made and not yet in a group may be meant for this one.
        int coming = _view.Own.Count(u => Electric(u.Type) && u.Company == 0) + _view.OwnBuildings.Sum(b => b.Queue.Count(Electric));
        int hybrid = -1;
        for (int t = 0; t < _view.Data.Units.Count; t++)
        {
            if (t == type || _view.Data.BaseOf(t) != type || !_view.CanMake(t) || !Plenty(_view.OwnStats.UnitCosts[t], Rules.AffordTimes)) continue;
            if (!Electric(t)) hybrid = t;
            else if (Charges && Electrics(group.Company) + coming < Room(group)) return t;
        }
        return hybrid >= 0 ? hybrid : type;
    }
}
