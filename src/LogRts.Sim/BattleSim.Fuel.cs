using System.Numerics;

namespace LogRts.Sim;

// Vehicle fuel. Driving and idling burn it, and vehicles near a headquarters or depot refill from that hub's stock.
// Only the player's vehicles use it: the enemy has no economy to supply them from.
public sealed partial class BattleSim
{
    readonly int _fuel;

    public bool BurnsFuel(in Unit u) => u.Owner == Owners.Player && Stats.Units[u.Type].FuelCapacity > 0;

    /// <summary>How full the tank is, 0..1. A vehicle that burns no fuel always counts as full.</summary>
    public float FuelShare(in Unit u) => BurnsFuel(u) ? u.Fuel / Stats.Units[u.Type].FuelCapacity : 1;

    public bool IsLowOnFuel(in Unit u) => FuelShare(u) < Data.Rules.Fuel.LowShare;

    public bool IsOutOfFuel(in Unit u) => BurnsFuel(u) && u.Fuel <= 0;

    /// <summary>True where the vehicle can take on fuel right now: inside a hub that has some.</summary>
    public bool CanRefuel(in Unit u) => FuelSource(u) != null;

    float SpeedFactor(in Unit u) => IsOutOfFuel(u) ? Data.Rules.Fuel.EmptySpeedFactor : 1;

    /// <summary>The hub a vehicle would draw from: the one it is docked in, or the nearest in reach with fuel.</summary>
    Building? FuelSource(in Unit u)
    {
        if (u.Mode == UnitMode.Docked) return FindBuilding(u.Dock) is { } dock && dock.Stock[_fuel] > 0 ? dock : null;
        Building? best = null;
        float bestD = float.MaxValue;
        foreach (var hub in _hubs)
        {
            if (hub.Owner != u.Owner || !hub.Complete || hub.Stock[_fuel] <= 0) continue;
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

    void TickFuel()
    {
        float pumped = Data.Rules.Fuel.RefuelPerSecond * TickSeconds;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (!BurnsFuel(u)) continue;
            // A docked truck's engine is off.
            if (u.Mode != UnitMode.Docked)
            {
                ref readonly var s = ref Stats.Units[u.Type];
                float burn = MathF.Max(s.FuelPerKm * u.Speed * TickSeconds / 1000, s.FuelIdle * TickSeconds);
                u.Fuel = MathF.Max(0, u.Fuel - burn);
            }
            if (FuelSource(u) is { } hub) Refuel(ref u, hub, pumped);
        }
    }
}
