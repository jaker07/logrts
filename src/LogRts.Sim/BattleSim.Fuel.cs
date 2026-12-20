using System.Numerics;

namespace LogRts.Sim;

// Vehicle fuel and field supply. Driving and idling burn fuel, and vehicles near a headquarters or depot refill their
// tanks and ammunition from that hub's stock.
// Only the player's vehicles use it: the enemy has no economy to supply them from.
public sealed partial class BattleSim
{
    readonly int _fuel, _ammo;

    public bool BurnsFuel(in Unit u) => u.Owner == Owners.Player && Stats.Units[u.Type].FuelCapacity > 0;

    /// <summary>How full the tank is, 0..1. A vehicle that burns no fuel always counts as full.</summary>
    public float FuelShare(in Unit u) => BurnsFuel(u) ? u.Fuel / Stats.Units[u.Type].FuelCapacity : 1;

    public bool IsLowOnFuel(in Unit u) => FuelShare(u) < Data.Rules.Fuel.LowShare;

    /// <summary>For warnings: 0 is fine, 1 low, 2 empty.</summary>
    public int FuelLevel(in Unit u) => IsOutOfFuel(u) ? 2 : IsLowOnFuel(u) ? 1 : 0;

    /// <summary>The same for ammunition; a launch vehicle's ammunition is the drones on its rack.</summary>
    public int AmmoLevel(in Unit u)
    {
        if (IsLauncher(u)) return u.Owner != Owners.Player ? 0 : u.Drones < 1 ? 2 : IsLowOnDrones(u) ? 1 : 0;
        return !UsesAmmo(u) ? 0 : !CanFire(u) ? 2 : IsLowOnAmmo(u) ? 1 : 0;
    }

    public bool IsOutOfFuel(in Unit u) => BurnsFuel(u) && u.Fuel <= 0;

    /// <summary>True where the vehicle can take on fuel right now: inside a hub that has some.</summary>
    public bool CanRefuel(in Unit u) => SupplySource(u, _fuel) != null;

    float SpeedFactor(in Unit u) => IsOutOfFuel(u) ? Data.Rules.Fuel.EmptySpeedFactor : 1;

    /// <summary>The hub a vehicle would draw a good from: the one it is docked in, or the nearest in reach with some.</summary>
    Building? SupplySource(in Unit u, int good)
    {
        if (u.Mode == UnitMode.Docked) return FindBuilding(u.Dock) is { } dock && dock.Stock[good] > 0 ? dock : null;
        Building? best = null;
        float bestD = float.MaxValue;
        foreach (var hub in _hubs)
        {
            if (hub.Owner != u.Owner || !hub.Complete || hub.Stock[good] <= 0) continue;
            float radius = Stats.Buildings[hub.Type].HubRadius, d = Vector2.DistanceSquared(hub.Center, u.Pos);
            if (d <= radius * radius && d < bestD) { best = hub; bestD = d; }
        }
        return best;
    }

    /// <summary>Moves fuel from a hub's stock into a tank, up to <paramref name="amount"/>.</summary>
    void Refuel(ref Unit u, Building hub, float amount)
    {
        float take = MathF.Min(MathF.Min(amount, Stats.Units[u.Type].FuelCapacity - u.Fuel), hub.Stock[_fuel]);
        if (take <= 0) return;
        u.Fuel += take;
        hub.Stock[_fuel] -= take;
    }

    void Rearm(ref Unit u, Building hub, float amount)
    {
        float take = MathF.Min(MathF.Min(amount, Stats.Units[u.Type].AmmoCapacity - u.Ammo), hub.Stock[_ammo]);
        if (take <= 0) return;
        u.Ammo += take;
        hub.Stock[_ammo] -= take;
    }

    void LoadDrones(ref Unit u, Building hub, float amount)
    {
        float take = MathF.Min(MathF.Min(amount, Stats.Units[u.Type].DroneCapacity - u.Drones), hub.Stock[_strikeDrones]);
        if (take <= 0) return;
        u.Drones += take;
        hub.Stock[_strikeDrones] -= take;
    }

    void TickFuel()
    {
        float pumped = Data.Rules.Fuel.RefuelPerSecond * TickSeconds, loaded = Data.Rules.Ammo.RearmPerSecond * TickSeconds;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (UsesAmmo(u) && SupplySource(u, _ammo) is { } armory) Rearm(ref u, armory, loaded);
            if (u.Owner == Owners.Player && IsLauncher(u) && SupplySource(u, _strikeDrones) is { } rackSource)
                LoadDrones(ref u, rackSource, Data.Units[u.Type].Drones!.LoadPerSecond * TickSeconds);
            if (!BurnsFuel(u)) continue;
            // A docked truck's engine is off.
            if (u.Mode != UnitMode.Docked)
            {
                ref readonly var s = ref Stats.Units[u.Type];
                float burn = MathF.Max(s.FuelPerKm * u.Speed * TickSeconds / 1000, s.FuelIdle * TickSeconds);
                u.Fuel = MathF.Max(0, u.Fuel - burn);
            }
            if (SupplySource(u, _fuel) is { } hub) Refuel(ref u, hub, pumped);
        }
    }
}
