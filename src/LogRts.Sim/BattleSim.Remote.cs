using System.Numerics;

namespace LogRts.Sim;

// Remote mines and wells. What they make waits on site until a truck of the right kind takes it, by road, to the
// nearest base: a fuel tanker for crude oil, a cargo truck for anything solid. The route is set up by itself; the
// player decides how many trucks it gets.
public sealed partial class BattleSim
{
    /// <summary>The unit role that carries a good away from where it is extracted, if it isn't an ordinary truck.</summary>
    string? Carrier(int good) => Data.Goods[good].Carrier;

    /// <summary>How much a vehicle can load: a truck's bed, or what a hauling vehicle of another kind takes.</summary>
    public float CarryCapacity(in Unit u) => Stats.Units[u.Type].IsTruck ? Stats.Units[u.Type].Cargo : Data.Units[u.Type].Haul;

    /// <summary>Busy with a convoy route, so not the player's to order about.</summary>
    public bool OnHaul(in Unit u) => Stats.Units[u.Type].IsTruck || u.Route != 0;

    /// <summary>The good a remote site makes.</summary>
    int SiteGood(Building b) => Array.FindIndex(Stats.Buildings[b.Type].Outputs, o => o > 0);

    public ConvoyRoute? CollectionRoute(Building site) => State.Routes.Find(r => r.Auto && r.From == site.Id);

    /// <summary>Keeps one route from each remote site to the nearest base with a road to it.</summary>
    void TickRemoteRoutes()
    {
        foreach (var b in State.Buildings)
        {
            if (b.Owner != Owners.Player || !b.Complete || !IsExtractor(b.Type)) continue;
            var route = CollectionRoute(b);
            if (!IsRemote(b))
            {
                // A base has grown around it: the goods move by themselves now.
                if (route != null) DeleteRoute(route.Id, b.Owner);
                continue;
            }
            var bases = _hubs.Where(h => IsBase(h, b.Owner)).OrderBy(h => Vector2.DistanceSquared(h.Center, b.Center)).ToList();
            if (bases.Count == 0) continue;
            var to = bases.Find(h => RoadConnected(b, h)) ?? bases[0];
            if (route == null) State.Routes.Add(new ConvoyRoute { Id = State.NextId++, Owner = b.Owner, From = b.Id, To = to.Id, Good = SiteGood(b), Trucks = 1, Auto = true });
            else route.To = to.Id;
        }
    }

    /// <summary>Whether a vehicle that isn't at work for someone can be taken for a route.</summary>
    bool FreeFor(in Unit u, ConvoyRoute route)
    {
        if (u.Owner != route.Owner || u.Job != TruckJob.None || u.Route != 0 || (u.Cargo > 0 && u.CargoGood != route.Good)) return false;
        if (route.Auto && Carrier(route.Good) is { } role)
            // Only one standing idle at a base: not one out with the army, or in a company.
            return Data.Units[u.Type].Role == role && Data.Units[u.Type].Haul > 0 && u.Company == 0 && u.Mode == UnitMode.Idle
                && !u.Resupplying && !u.Serving && HubCovering(u.Pos, u.Owner) != null;
        return Stats.Units[u.Type].IsTruck && u.Mode == UnitMode.Docked && u.Cargo == 0;
    }

    /// <summary>Stands a vehicle down from its route. Trucks wait inside a base; anything else stays in the open.</summary>
    void Release(ref Unit u)
    {
        u.Route = 0;
        u.Convoy = 0;
        u.Serving = false;
        u.Retreating = false;
        u.Pace = 0;
        u.Order = UnitOrder.None;
        u.Job = TruckJob.None;
        u.Path = null;
        u.Timer = 0;
        bool truck = Stats.Units[u.Type].IsTruck;
        if (u.Mode == UnitMode.Road && !truck) u.Mode = UnitMode.Idle;
        if (u.Mode != UnitMode.Docked || FindBuilding(u.Dock) is not { } dock) return;
        if (truck && Def(dock).Hub != null) return;
        if (Def(dock).Hub != null && u.Cargo > 0) Unload(ref u, dock, u.Cargo);
        var access = RoadAccess(dock);
        int cell = access.Count > 0 ? access[0] : Map.Nearest(Map.CellAt(dock.Center), 12, Map.Passable);
        u.Mode = UnitMode.Idle;
        u.Dock = 0;
        u.Pos = u.PrevPos = cell >= 0 ? Map.Center(cell) : dock.Center;
    }
}
