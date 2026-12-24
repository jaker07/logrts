using System.Numerics;

namespace LogRts.Sim;

// Remote mines and wells. What they make waits on site until a truck of the right kind takes it, by road, to a
// base: a fuel tanker for crude oil, a cargo truck for anything solid. The line is set up by itself and goes to the
// nearest base, until the player picks one. The player also decides how many trucks it gets, or takes it away.
public sealed partial class BattleSim
{
    /// <summary>The unit role that carries a good away from where it is extracted, if it isn't an ordinary truck.</summary>
    string? Carrier(int good) => Data.Goods[good].Carrier;

    /// <summary>How much a vehicle can load: a truck's bed, or what a hauling vehicle of another kind takes.</summary>
    /// <summary>Whether a type is a cargo truck, whoever has it.</summary>
    public bool IsTruck(int type) => Data.Units[type].Cargo > 0;
    public float CarryCapacity(in Unit u) => StatsOf(u).IsTruck ? StatsOf(u).Cargo : Data.Units[u.Type].Haul;

    /// <summary>Busy with a convoy route, so not the player's to order about.</summary>
    public bool OnHaul(in Unit u) => StatsOf(u).IsTruck || u.Route != 0;

    /// <summary>The good a remote site makes.</summary>
    int SiteGood(Building b) => Array.FindIndex(StatsOf(b).Outputs, o => o > 0);

    public int MineGood(Building site) => SiteGood(site);

    public ConvoyRoute? CollectionRoute(Building site) => State.Routes.Find(r => r.Auto && r.From == site.Id);

    /// <summary>Gives a remote site a line to the base the player picked, or moves the one it has there.</summary>
    string? SendFromSite(Building site, Building to, int trucks, int owner)
    {
        if (State.Routes.Find(r => r.From == site.Id && r.Owner == owner) is { } line) return SetRouteTarget(line.Id, to.Id, owner);
        var route = NewRoute(site, to, SiteGood(site), trucks);
        route.Auto = route.Chosen = true;
        State.Routes.Add(route);
        site.NoLine = false;
        return null;
    }

    /// <summary>Keeps one route from each remote site to the nearest base with a road to it, if it has no other,
    /// unless the player has picked the base or taken the line away.</summary>
    void TickRemoteRoutes()
    {
        foreach (var b in State.Buildings)
        {
            if (!FullSide(b.Owner) || !b.Complete || !IsExtractor(b.Type)) continue;
            if (!IsRemote(b))
            {
                // A base has grown around it: the goods move by themselves now.
                foreach (var idle in State.Routes.Where(r => r.From == b.Id).ToList()) DropRoute(idle.Id, b.Owner);
                continue;
            }
            if (b.NoLine || State.Routes.Exists(r => r.From == b.Id && !r.Auto)) continue;
            var route = CollectionRoute(b);
            if (route is { ChoiceLost: true })
            {
                route.ChoiceLost = false;
                Events.Add(new BattleEvent(BattleEventKind.LineAutomatic, route.Good, route.Owner, b.Center));
            }
            if (route is { Chosen: true }) continue;
            var bases = _hubs.Where(h => IsBase(h, b.Owner)).OrderBy(h => Vector2.DistanceSquared(h.Center, b.Center)).ToList();
            if (bases.Count == 0) continue;
            var to = bases.Find(h => RoadConnected(b, h)) ?? bases[0];
            if (route == null) State.Routes.Add(route = NewRoute(b, to, SiteGood(b), 1));
            route.Auto = true;
            route.To = to.Id;
        }
    }

    /// <summary>
    /// Stands a vehicle down from its route. One at a base is free for any line. One anywhere else, with nothing to do,
    /// drives home to the nearest base, where a line can take it: a tanker waiting at an entry point would otherwise be
    /// stuck there for ever. Loaded ones keep their load until they get there. A company's vehicles stay with it.
    /// </summary>
    void Release(ref Unit u)
    {
        // One away to fill up has its trip still, and then stands free at that base.
        bool filling = u.Resupplying;
        Unassign(ref u);
        if (!filling && u.Company == 0 && u.Mode != UnitMode.Docked && HubCovering(u.Pos, u.Owner) == null) { u.Job = TruckJob.ToHub; u.Timer = 0; }
    }

    /// <summary>On its way home from a line that no longer needs it, for one that isn't a cargo truck: any order or a company ends it.</summary>
    bool HeadsHome(in Unit u) => u.Route == 0 && u.Job == TruckJob.ToHub && !StatsOf(u).IsTruck;

    static void StayOut(ref Unit u)
    {
        u.Job = TruckJob.None;
        u.Path = null;
        if (u.Mode == UnitMode.Road) u.Mode = UnitMode.Idle;
    }

    void Unassign(ref Unit u)
    {
        // Away from its convoy to fill up: it still does, and then stands free at that base.
        if (u.Route != 0 && u.Resupplying) u.Home = SupplyPoint(u, Data.Units[u.Type].Tender!)?.Center ?? u.Pos;
        u.Route = 0;
        u.Convoy = 0;
        u.Place = 0;
        u.Serving = false;
        u.Retreating = false;
        u.Pace = 0;
        u.March = 0;
        u.Depth = 0;
        u.Order = UnitOrder.None;
        u.Job = TruckJob.None;
        u.Path = null;
        u.Timer = 0;
        bool truck = StatsOf(u).IsTruck;
        if (u.Mode == UnitMode.Road && !truck) u.Mode = UnitMode.Idle;
        if (u.Mode != UnitMode.Docked || FindBuilding(u.Dock) is not { } dock) return;
        if (truck && Def(dock).Hub != null) return;
        if (Def(dock).Hub != null && u.Cargo > 0) Unload(ref u, dock, u.Cargo);
        StepOutside(ref u, dock);
    }

    void StepOutside(ref Unit u, Building dock)
    {
        var access = RoadAccess(dock);
        int cell = access.Count > 0 ? access[0] : Map.Nearest(Map.CellAt(dock.Center), 12, Map.Passable);
        u.Mode = UnitMode.Idle;
        u.Dock = 0;
        u.Pos = u.PrevPos = cell >= 0 ? Map.Center(cell) : dock.Center;
    }
}
