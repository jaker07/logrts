using System.Numerics;

namespace LogRts.Sim;

// Support vehicles. Fuel tankers and supply trucks top up any friendly vehicle close by that has run low; a field
// maintenance vehicle repairs one with its steel and parts. All go back to a base to refill when they run out, and then
// return to their company.
public sealed partial class BattleSim
{
    const byte FillingFuel = 1, FillingAmmo = 2;

    public bool IsTender(int type) => Data.Units[type].Tender != null;

    /// <summary>A support vehicle that repairs, rather than handing its goods out.</summary>
    public bool IsRepairer(int type) => Data.Units[type].Tender is { RepairsTo: > 0 };

    /// <summary>What a tender still carries, 0..1, of two goods the one it is shorter of; 1 for anything else.</summary>
    public float LoadShare(in Unit u) => Data.Units[u.Type].Tender is not { } t ? 1
        : t.Good2 == null ? u.Store / t.Capacity : MathF.Min(u.Store / t.Capacity, u.Store2 / t.Capacity2);

    /// <summary>Whether it has run out of something it needs.</summary>
    public bool TenderEmpty(in Unit u) => Data.Units[u.Type].Tender is { } t && (u.Store < 1 || t.Good2 != null && u.Store2 < 1);

    int TenderGood(TenderDef t) => Data.Good(t.Good);

    /// <summary>Takes a tick's worth of each of its goods on from a base.</summary>
    void LoadTender(ref Unit u, TenderDef t, Building from, int good)
    {
        float take = MathF.Min(MathF.Min(t.LoadPerSecond * TickSeconds, t.Capacity - u.Store), Spare(from, good));
        if (take > 0) { u.Store += take; from.Stock[good] -= take; }
    }

    void LoadSecond(ref Unit u, TenderDef t, Building from, int good)
    {
        float take = MathF.Min(MathF.Min(t.LoadPerSecond * TickSeconds, t.Capacity2 - u.Store2), Spare(from, good));
        if (take > 0) { u.Store2 += take; from.Stock[good] -= take; }
    }

    void TickTenders()
    {
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (!FullSide(u.Owner) || u.Health <= 0 || u.Route != 0 || Data.Units[u.Type].Tender is not { } t) continue;
            int good = TenderGood(t);

            if (SupplySource(u, good) is { } source) LoadTender(ref u, t, source, good);
            if (t.Good2 != null && SupplySource(u, Data.Good(t.Good2)) is { } second) LoadSecond(ref u, t, second, Data.Good(t.Good2));

            u.Serving = false;
            if (t.RepairsTo > 0) FieldRepair(ref u, t);
            else if (u.Store > 0) Serve(ref u, t, good == _fuel);
            if (u.RepairAt == 0 && u.SupplyNeed == SupplyNeed.None) TickResupply(ref u, t, good);
        }
    }

    void Serve(ref Unit tender, TenderDef t, bool fuel, bool topUp = false)
    {
        byte bit = fuel ? FillingFuel : FillingAmmo;
        for (int j = 0; j < State.UnitCount && tender.Store > 0; j++)
        {
            ref var u = ref State.Units[j];
            if (u.Owner != tender.Owner || u.Mode == UnitMode.Docked != (tender.Mode == UnitMode.Docked)) continue;
            // From inside a building, only those waiting in the same one.
            if (u.Mode == UnitMode.Docked ? u.Dock != tender.Dock : Vector2.DistanceSquared(u.Pos, tender.Pos) > t.Range * t.Range) continue;
            if (fuel ? !BurnsFuel(u) : !UsesAmmo(u)) continue;
            // Starts at half, and then carries on until full.
            if (topUp || (fuel ? FuelShare(u) : AmmoShare(u)) < Data.Rules.Fetch.Below) u.Filling |= bit;
            if ((u.Filling & bit) == 0) continue;
            float capacity = fuel ? Stats.Units[u.Type].FuelCapacity : Stats.Units[u.Type].AmmoCapacity;
            float take = MathF.Min(MathF.Min(t.PerSecond * TickSeconds, capacity - (fuel ? u.Fuel : u.Ammo)), tender.Store);
            if (take <= 1e-5f) { u.Filling &= (byte)~bit; continue; }
            if (fuel) u.Fuel += take; else u.Ammo += take;
            tender.Store -= take;
            tender.Serving = true;
        }
    }

    // ---- Field repairs ----

    /// <summary>Works on one vehicle at a time, the worst damaged in reach first, and stays with it until it is done.
    /// Both have to stand still.</summary>
    void FieldRepair(ref Unit u, TenderDef t)
    {
        if (u.Resupplying || u.RepairAt != 0 || u.Mode is not (UnitMode.Idle or UnitMode.Docked)) { u.Patient = 0; return; }
        if (UnitIndex(u.Patient) < 0 || !CanPatch(u, State.Units[UnitIndex(u.Patient)], t)) u.Patient = WorstInReach(u, t);
        if (u.Patient == 0) return;
        u.Serving = RepairVehicle(ref State.Units[UnitIndex(u.Patient)], ref u.Store, ref u.Store2, t.RepairsTo, 1);
        if (!u.Serving) u.Patient = 0;
    }

    /// <summary>Never itself, and not one that is going to or standing at a Vehicle Repair Depot. From inside a base, where
    /// a convoy waits, it reaches the vehicles waiting in the same one.</summary>
    bool CanPatch(in Unit by, in Unit u, TenderDef t) =>
        u.Id != by.Id && u.Owner == by.Owner && u.Health > 0 && u.Health < t.RepairsTo && u.RepairAt == 0
        && Data.Units[u.Type].RepairSeconds > 0 && !InFight(u)
        && (by.Mode == UnitMode.Docked ? u.Mode == UnitMode.Docked && u.Dock == by.Dock
            : u.Mode == UnitMode.Idle && Vector2.DistanceSquared(u.Pos, by.Pos) <= t.Range * t.Range);

    int WorstInReach(in Unit by, TenderDef t)
    {
        int best = 0;
        float worst = float.MaxValue;
        for (int j = 0; j < State.UnitCount; j++)
        {
            ref var u = ref State.Units[j];
            if (u.Health >= worst || !CanPatch(by, u, t) || Taken(u.Id, by.Id)) continue;
            (best, worst) = (u.Id, u.Health);
        }
        return best;
    }

    /// <summary>Whether another is already at work on it: each takes a vehicle of its own.</summary>
    bool Taken(int patient, int by)
    {
        for (int i = 0; i < State.UnitCount; i++)
            if (State.Units[i].Patient == patient && State.Units[i].Id != by) return true;
        return false;
    }

    /// <summary>Whether there is a base it could fill up at: one with all the goods it carries.</summary>
    public bool CanRefill(in Unit u) => Data.Units[u.Type].Tender is { } t && SupplyPoint(u, t) != null;

    /// <summary>The closest base a tender can fill up at.</summary>
    Building? SupplyPoint(in Unit u, TenderDef t)
    {
        int good = TenderGood(t);
        if (t.Good2 == null) return SupplyPoint(u, good);
        int other = Data.Good(t.Good2);
        Building? best = null;
        float bestD = float.MaxValue;
        foreach (var hub in _hubs)
        {
            if (hub.Owner != u.Owner || !hub.Complete || Spare(hub, good) <= 0.5f || Spare(hub, other) <= 0.5f || Stats.Buildings[hub.Type].HubRadius <= 0) continue;
            float d = Vector2.DistanceSquared(hub.Center, u.Pos);
            if (d < bestD) { best = hub; bestD = d; }
        }
        return best;
    }

    /// <summary>The closest base with any of the good, however far away. Not an entry point: what waits there is only
    /// loaded onto trucks, and a tanker that drove there would circle it for ever.</summary>
    Building? SupplyPoint(in Unit u, int good)
    {
        Building? best = null;
        float bestD = float.MaxValue;
        foreach (var hub in _hubs)
        {
            if (hub.Owner != u.Owner || !hub.Complete || Spare(hub, good) <= 0.5f || Stats.Buildings[hub.Type].HubRadius <= 0) continue;
            float d = Vector2.DistanceSquared(hub.Center, u.Pos);
            if (d < bestD) { best = hub; bestD = d; }
        }
        return best;
    }

    /// <summary>A company this close to where its support vehicle left it is still in its place.</summary>
    const float StillThere = 100;

    void TickResupply(ref Unit u, TenderDef t, int good)
    {
        if (!u.Resupplying)
        {
            // Sets off once out of something, if it is waiting or keeping up with its company, and somewhere has stock.
            if (!TenderEmpty(u) || (u.Mode != UnitMode.Idle && u.March == 0)) return;
            // Unless a base it stands in is already filling up whatever it has run out of.
            if ((u.Store >= 1 || SupplySource(u, good) != null) && (t.Good2 == null || u.Store2 >= 1 || SupplySource(u, Data.Good(t.Good2)) != null)) return;
            if (SupplyPoint(u, t) == null) return;
            u.Resupplying = true;
            u.Home = u.Pos;
            u.March = 0;
            u.Pace = 0;
            u.Arrayed = false;
        }
        var hub = SupplyPoint(u, t);
        // Full, or as full as anywhere can make it.
        bool full = u.Store >= t.Capacity - 0.01f && (t.Good2 == null || u.Store2 >= t.Capacity2 - 0.01f);
        if (full || (hub == null && !TenderEmpty(u)))
        {
            u.Resupplying = false;
            int self = u.Id;
            var others = u.Company == 0 ? new List<int>()
                : CompanyMembers(u.Company, u.Owner).Where(id => id != self && !State.Units[UnitIndex(id)].Resupplying).ToList();
            // Its own place, unless the company has gone elsewhere: the middle of one in a fight is no place for it.
            var back = others.Count > 0 && CompanyPoint(others) is var now && Vector2.Distance(now, u.Home) > StillThere ? now : u.Home;
            u.Mode = UnitMode.Idle;
            Chase(ref u, back);
            return;
        }
        if (hub == null) return;
        float near = Stats.Buildings[hub.Type].HubRadius * 0.6f;
        if (Vector2.DistanceSquared(u.Pos, hub.Center) <= near * near) u.Mode = UnitMode.Idle;
        else if (u.Mode != UnitMode.Moving || (State.Tick + u.Id) % RetryDriveTicks == 0) Chase(ref u, hub.Center);
    }
}
