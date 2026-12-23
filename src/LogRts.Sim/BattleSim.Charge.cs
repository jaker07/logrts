namespace LogRts.Sim;

// Electric vehicles run on charge, which comes from the power grid and isn't a good. Charging stations fill whatever stands in
// their base's reach, with the power the factories leave; battery carriers take charge to the field as tankers do fuel.
public sealed partial class BattleSim
{
    public const string ChargeId = "charge";
    /// <summary>Stands for charge where a good is expected.</summary>
    const int ChargeGood = -1;

    public bool RunsOnCharge(in Unit u) => FullSide(u.Owner) && StatsOf(u).ChargeCapacity > 0;

    /// <summary>How full the battery is, 0..1. A vehicle that needs no charge always counts as full.</summary>
    public float ChargeShare(in Unit u) => RunsOnCharge(u) ? u.Charge / StatsOf(u).ChargeCapacity : 1;

    public bool IsOutOfCharge(in Unit u) => RunsOnCharge(u) && u.Charge <= 0;

    /// <summary>For warnings: 0 is fine, 1 low, 2 empty.</summary>
    public int ChargeLevel(in Unit u) => IsOutOfCharge(u) ? 2 : ChargeShare(u) < Data.Rules.Fuel.LowShare ? 1 : 0;

    /// <summary>True where the vehicle can charge right now: inside a base with a station that has power.</summary>
    public bool CanCharge(in Unit u) => SupplySource(u, ChargeGood) != null;

    /// <summary>What a base has of a good, or of charge: as much as anyone wants while a station there has power.</summary>
    static float Holds(Building hub, int good) => good != ChargeGood ? hub.Stock[good] : hub.ChargeRate > 0 ? float.MaxValue : 0;

    /// <summary>Shares the power the factories leave among a base's charging stations. Returns what they draw.</summary>
    float PowerStations(Building hub, List<Building> members, float left)
    {
        float use = 0, full = 0;
        foreach (var b in members)
        {
            if (!b.Complete || Def(b).Charging is not { } station) continue;
            use += StatsOf(b).PowerUse;
            full += station.PerSecond;
        }
        if (use <= 0) { hub.ChargeRate = 0; return 0; }
        float share = Math.Clamp(left / use, 0, 1);
        hub.ChargeRate = share < 0.05f ? 0 : full * share;
        foreach (var b in members)
            if (b.Complete && Def(b).Charging != null)
                b.Status = hub.ChargeAsked <= 0 ? BuildingStatus.Idle : hub.ChargeRate <= 0 ? BuildingStatus.NoPower : BuildingStatus.Working;
        float asked = use * MathF.Min(1, hub.ChargeAsked / full);
        hub.PowerDemand += asked;
        return MathF.Min(asked, MathF.Max(0, left));
    }

    /// <summary>The most one vehicle takes a second at a base: the best of its stations.</summary>
    float ChargePerVehicle(Building hub)
    {
        float most = 0;
        foreach (var b in _members[_hubs.IndexOf(hub)])
            if (b.Complete && Def(b).Charging is { } station) most = MathF.Max(most, station.PerVehicle);
        return most;
    }

    /// <summary>The base whose stations a vehicle stands at, whether they have power or not.</summary>
    Building? StationsFor(in Unit u)
    {
        foreach (var hub in _hubs)
        {
            if (hub.Owner != u.Owner || !hub.Complete || ChargePerVehicle(hub) <= 0) continue;
            float radius = StatsOf(hub).HubRadius;
            if (u.Mode == UnitMode.Docked ? u.Dock == hub.Id : System.Numerics.Vector2.DistanceSquared(hub.Center, u.Pos) <= radius * radius) return hub;
        }
        return null;
    }

    void TickCharge()
    {
        foreach (var hub in _hubs) hub.ChargeAsked = 0;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (!RunsOnCharge(u)) continue;
            ref readonly var s = ref StatsOf(u);
            if (u.Mode != UnitMode.Docked) u.Charge = MathF.Max(0, u.Charge - MathF.Max(s.ChargePerKm * u.Speed * TickSeconds / 1000, s.ChargeIdle * TickSeconds));
            if (u.Charge < s.ChargeCapacity && StationsFor(u) is { } hub) u.Charge += Draw(hub, s.ChargeCapacity - u.Charge, ChargePerVehicle(hub));
        }
        // Battery carriers load what the vehicles leave.
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (FullSide(u.Owner) && Data.Units[u.Type].Tender is { Good: ChargeId } t && u.Store < t.Capacity && StationsFor(u) is { } hub)
                u.Store += Draw(hub, t.Capacity - u.Store, t.LoadPerSecond);
        }

        static float Draw(Building hub, float room, float perSecond)
        {
            float wanted = MathF.Min(room, perSecond * TickSeconds);
            float left = MathF.Max(0, hub.ChargeRate - hub.ChargeAsked) * TickSeconds;
            hub.ChargeAsked += wanted / TickSeconds;
            return MathF.Min(wanted, left);
        }
    }

    // ---- What tenders hand out ----

    bool Uses(in Unit u, int good) => good == _fuel ? BurnsFuel(u) : good == ChargeGood ? RunsOnCharge(u) : UsesAmmo(u);

    float ShareOf(in Unit u, int good) => good == _fuel ? FuelShare(u) : good == ChargeGood ? ChargeShare(u) : AmmoShare(u);

    float RoomFor(in Unit u, int good) => good == _fuel ? StatsOf(u).FuelCapacity - u.Fuel : good == ChargeGood ? StatsOf(u).ChargeCapacity - u.Charge : StatsOf(u).AmmoCapacity - u.Ammo;

    void Give(ref Unit u, int good, float amount)
    {
        if (good == _fuel) u.Fuel += amount;
        else if (good == ChargeGood) u.Charge += amount;
        else u.Ammo += amount;
    }

    /// <summary>The good behind a need that a tender meets.</summary>
    int GoodFor(SupplyNeed need) => need switch { SupplyNeed.Fuel => _fuel, SupplyNeed.Charge => ChargeGood, _ => _ammo };
}
