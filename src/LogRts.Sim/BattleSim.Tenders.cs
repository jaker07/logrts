using System.Numerics;

namespace LogRts.Sim;

// Fuel tankers and supply trucks. They top up any friendly vehicle close by that has run low, go back to a base to
// refill when they run out, and then return to their company.
public sealed partial class BattleSim
{
    const byte FillingFuel = 1, FillingAmmo = 2;

    public bool IsTender(int type) => Data.Units[type].Tender != null;

    /// <summary>What a tender still carries, 0..1; 1 for anything else.</summary>
    public float LoadShare(in Unit u) => Data.Units[u.Type].Tender is { } t ? u.Store / t.Capacity : 1;

    int TenderGood(TenderDef t) => Data.Good(t.Good);

    void TickTenders()
    {
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (!FullSide(u.Owner) || u.Health <= 0 || u.Route != 0 || Data.Units[u.Type].Tender is not { } t) continue;
            int good = TenderGood(t);

            if (SupplySource(u, good) is { } source)
            {
                float take = MathF.Min(MathF.Min(t.LoadPerSecond * TickSeconds, t.Capacity - u.Store), Spare(source, good));
                if (take > 0) { u.Store += take; source.Stock[good] -= take; }
            }

            u.Serving = false;
            if (u.Store > 0) Serve(ref u, t, good == _fuel);
            if (u.RepairAt == 0) TickResupply(ref u, t, good);
        }
    }

    void Serve(ref Unit tender, TenderDef t, bool fuel, bool topUp = false)
    {
        byte bit = fuel ? FillingFuel : FillingAmmo;
        for (int j = 0; j < State.UnitCount && tender.Store > 0; j++)
        {
            ref var u = ref State.Units[j];
            if (u.Owner != tender.Owner || u.Mode == UnitMode.Docked || Vector2.DistanceSquared(u.Pos, tender.Pos) > t.Range * t.Range) continue;
            if (fuel ? !BurnsFuel(u) : !UsesAmmo(u)) continue;
            // Starts when it runs low, and then carries on until full.
            if (topUp || (fuel ? IsLowOnFuel(u) : IsLowOnAmmo(u))) u.Filling |= bit;
            if ((u.Filling & bit) == 0) continue;
            float capacity = fuel ? Stats.Units[u.Type].FuelCapacity : Stats.Units[u.Type].AmmoCapacity;
            float take = MathF.Min(MathF.Min(t.PerSecond * TickSeconds, capacity - (fuel ? u.Fuel : u.Ammo)), tender.Store);
            if (take <= 1e-5f) { u.Filling &= (byte)~bit; continue; }
            if (fuel) u.Fuel += take; else u.Ammo += take;
            tender.Store -= take;
            tender.Serving = true;
        }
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

    void TickResupply(ref Unit u, TenderDef t, int good)
    {
        if (!u.Resupplying)
        {
            // Sets off once empty, if it is waiting or keeping up with its company, and somewhere has stock.
            if (u.Store >= 1 || (u.Mode != UnitMode.Idle && u.March == 0) || SupplySource(u, good) != null || SupplyPoint(u, good) == null) return;
            u.Resupplying = true;
            u.Home = u.Pos;
            u.March = 0;
            u.Pace = 0;
            u.Arrayed = false;
        }
        var hub = SupplyPoint(u, good);
        // Full, or as full as anywhere can make it.
        if (u.Store >= t.Capacity - 0.01f || (hub == null && u.Store >= 1))
        {
            u.Resupplying = false;
            int self = u.Id;
            var others = u.Company == 0 ? new List<int>()
                : CompanyMembers(u.Company, u.Owner).Where(id => id != self && !State.Units[UnitIndex(id)].Resupplying).ToList();
            var back = others.Count > 0 ? CompanyPoint(others) : u.Home;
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
