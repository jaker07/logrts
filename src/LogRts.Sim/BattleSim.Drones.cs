using System.Numerics;

namespace LogRts.Sim;

/// <summary>A strike drone in the air. Far lighter than a unit, and counted against its own limit.</summary>
public sealed class Drone
{
    public int Id { get; set; }
    public int Owner { get; set; }
    /// <summary>The unit type of the launcher, which holds the drone's figures.</summary>
    public int Launcher { get; set; }
    public Vector2 Pos { get; set; }
    public Vector2 PrevPos { get; set; }
    /// <summary>The middle of the area it was sent to.</summary>
    public Vector2 Area { get; set; }
    public int Target { get; set; }
    public float Age { get; set; }
    public bool Linked { get; set; }
    /// <summary>The vehicle that launched it, which is heard while it flies; 0 if none.</summary>
    public int Unit { get; set; }
}

// Strike drones are goods: launch vehicles load them from a hub and use them up. The player points a launcher at
// an area; each drone flies there and hunts on its own within a leash of that point until its battery runs out.
public sealed partial class BattleSim
{
    readonly int _strikeDrones;

    public bool IsLauncher(in Unit u) => StatsOf(u).DroneCapacity > 0;
    public float DroneShare(in Unit u) => IsLauncher(u) ? u.Drones / StatsOf(u).DroneCapacity : 1;
    public bool IsLowOnDrones(in Unit u) => FullSide(u.Owner) && DroneShare(u) < Data.Rules.Ammo.LowShare;

    /// <summary>Sends a salvo from each launcher at an area, driving into range first if need be.</summary>
    public string? LaunchStrike(IReadOnlyList<int> unitIds, Vector2 area, int owner)
    {
        bool launcher = false, any = false;
        foreach (int id in unitIds)
        {
            int i = UnitIndex(id);
            if (i < 0 || State.Units[i].Owner != owner || !IsLauncher(State.Units[i])) continue;
            launcher = true;
            ref var u = ref State.Units[i];
            int loaded = (int)(u.Drones + 1e-3f);
            if (loaded == 0) continue;
            LeaveDepot(ref u);
            u.SupplyDeclined = false;
            u.Salvo = Math.Min(Data.Units[u.Type].Drones!.Salvo, loaded);
            u.StrikeAt = area;
            u.Mode = UnitMode.Idle;
            u.Order = UnitOrder.None;
            u.OrderTarget = 0;
            u.Engaged = false;
            any = true;
        }
        return any ? null : launcher ? "No drones loaded: resupply at a forward operating base that has some" : "Select a drone launch vehicle";
    }

    void TickDrones()
    {
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Mode == UnitMode.Docked || u.Health <= 0 || !IsLauncher(u)) { u.HoldsBack = false; continue; }
            var rack = Data.Units[u.Type].Drones!;
            HoldBack(ref u, rack);
            if (u.Salvo <= 0) continue;
            u.Cooldown = MathF.Max(0, u.Cooldown - TickSeconds);
            // On an attack-move it stands where it can reach them, and drives on when they are gone.
            if (u.Order != UnitOrder.AttackMove)
            {
                if (Vector2.DistanceSquared(u.Pos, u.StrikeAt) > rack.Range * rack.Range) { Chase(ref u, u.StrikeAt); continue; }
                u.Mode = UnitMode.Idle;
            }
            if (u.Cooldown > 0 || State.Drones.Count >= Data.Rules.MaxDrones) continue;
            u.Cooldown = 60 / rack.FireRate;
            u.Drones = MathF.Max(0, u.Drones - 1);
            u.Salvo--;
            u.LastFight = State.Tick;
            Launch(u.Type, u.Owner, u.Pos, u.StrikeAt, u.Id);
        }

        for (int i = State.Drones.Count - 1; i >= 0; i--)
        {
            var d = State.Drones[i];
            if (Fly(d)) continue;
            State.Drones[i] = State.Drones[^1];
            State.Drones.RemoveAt(State.Drones.Count - 1);
        }
    }

    /// <summary>On an attack-move a launcher stops as soon as an enemy its side can see is in its drones' reach, which is well outside
    /// that of guns, and launches at it by itself.</summary>
    void HoldBack(ref Unit u, DroneRackDef rack)
    {
        if (u.Order == UnitOrder.AttackMove && u.Mode != UnitMode.Moving) u.Order = UnitOrder.None;
        if (u.Order != UnitOrder.AttackMove) { u.HoldsBack = false; return; }
        if ((State.Tick + u.Id) % RetargetTicks != 0) return;
        int target = FindTarget(u, rack.Range);
        u.HoldsBack = target != 0;
        if (target == 0 || u.Salvo > 0 || u.Drones < 1 || !TargetPosition(target, out var at)) return;
        int wanted = Math.Min(DronesFor(u, rack, target, at) - DronesComing(u.Owner, at, rack.Leash), Math.Min(rack.Salvo, (int)(u.Drones + 1e-3f)));
        if (wanted <= 0) return;
        u.Salvo = wanted;
        u.StrikeAt = at;
    }

    /// <summary>The drones it takes to destroy the enemies in sight round a point; for a building, a salvo.</summary>
    int DronesFor(in Unit u, DroneRackDef rack, int target, Vector2 at)
    {
        if (UnitIndex(target) < 0) return rack.Salvo;
        int sum = 0;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var o = ref State.Units[i];
            if (o.Owner == u.Owner || o.Health <= 0 || o.Mode == UnitMode.Docked || Vector2.DistanceSquared(o.Pos, at) > rack.Leash * rack.Leash || !CanSee(u, o)) continue;
            sum += (int)MathF.Ceiling(o.Health * StatsOf(o).MaxHealth / (rack.Damage * ArmorFactor(StatsOf(o).Armor, rack.Piercing)));
        }
        return sum;
    }

    /// <summary>A side's drones on their way to a place, and those about to be launched at it.</summary>
    int DronesComing(int owner, Vector2 at, float within)
    {
        int sum = State.Drones.Count(d => d.Owner == owner && Vector2.DistanceSquared(d.Area, at) <= within * within);
        for (int i = 0; i < State.UnitCount; i++)
            if (State.Units[i].Owner == owner && State.Units[i].Salvo > 0 && Vector2.DistanceSquared(State.Units[i].StrikeAt, at) <= within * within) sum += State.Units[i].Salvo;
        return sum;
    }

    /// <summary>Puts a drone in the air. Orders go through <see cref="LaunchStrike"/>; this is also used by the benchmark.</summary>
    public void Launch(int launcherType, int owner, Vector2 from, Vector2 area, int unit = 0) =>
        State.Drones.Add(new Drone
        {
            Id = State.NextId++, Launcher = launcherType, Owner = owner, Pos = from, PrevPos = from, Area = area,
            Linked = InCoverage(from, owner), Unit = unit,
        });

    /// <summary>Moves one drone on by a tick; false once it has struck or run out.</summary>
    bool Fly(Drone d)
    {
        var rack = Data.Units[d.Launcher].Drones!;
        d.PrevPos = d.Pos;
        d.Age += TickSeconds;
        if (d.Age > rack.Endurance) return false;
        d.Linked = FullCoverage || InCoverage(d.Pos, d.Owner);

        Vector2 aim = default;
        bool hunting = d.Target != 0 && TargetPosition(d.Target, out aim) && Vector2.Distance(aim, d.Area) <= rack.Leash + 30;
        if (!hunting)
        {
            d.Target = (State.Tick + d.Id) % SightTicks == 0 ? PickDroneTarget(d, rack) : 0;
            hunting = d.Target != 0 && TargetPosition(d.Target, out aim);
        }
        if (!hunting)
        {
            // Out to the area, then circle it.
            float angle = d.Age * 1.2f + d.Id;
            aim = Vector2.Distance(d.Pos, d.Area) > 60 ? d.Area : d.Area + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 40;
        }

        var to = aim - d.Pos;
        float distance = to.Length(), step = rack.Speed * TickSeconds;
        if (hunting && distance <= step + 3)
        {
            d.Pos = aim;
            Events.Add(new BattleEvent(BattleEventKind.DroneStrike, d.Launcher, d.Owner, aim));
            Damage(d.Target, d.Linked ? rack.Damage : rack.Damage * Data.Rules.Network.UncoveredAccuracy, rack.Piercing);
            return false;
        }
        if (distance > 0.01f) d.Pos += to / distance * MathF.Min(step, distance);
        return true;
    }

    /// <summary>The nearest hostile in the area it can see that other drones haven't already doomed.</summary>
    int PickDroneTarget(Drone d, DroneRackDef rack)
    {
        int best = 0;
        float bestD = float.MaxValue;
        int reach = (int)(rack.Leash / TargetCell) + 1, hx = (int)(d.Area.X / TargetCell), hz = (int)(d.Area.Y / TargetCell);
        for (int z = Math.Max(0, hz - reach); z <= Math.Min(_targetSize - 1, hz + reach); z++)
            for (int x = Math.Max(0, hx - reach); x <= Math.Min(_targetSize - 1, hx + reach); x++)
                for (int j = _targetHead[z * _targetSize + x]; j >= 0; j = _targetNext[j])
                {
                    ref var o = ref State.Units[j];
                    if (o.Owner == d.Owner || o.Health <= 0 || Vector2.DistanceSquared(o.Pos, d.Area) > rack.Leash * rack.Leash) continue;
                    float dist = Vector2.DistanceSquared(o.Pos, d.Pos);
                    if (dist >= bestD || (!Notices(d.Pos, rack.Sight, 1, o, fromAbove: true) && !(d.Linked && o.Shared))) continue;
                    // Enough already on the way, counting what its armor will stop?
                    if (Doomed(o.Id, o.Health * StatsOf(o).MaxHealth, rack.Damage * ArmorFactor(StatsOf(o).Armor, rack.Piercing))) continue;
                    best = o.Id;
                    bestD = dist;
                }
        if (best != 0) return best;
        foreach (var b in State.Buildings)
        {
            if (b.Owner == d.Owner || !DrawsFire(b) || b.Health <= 0 || Vector2.DistanceSquared(b.Center, d.Area) > rack.Leash * rack.Leash) continue;
            float dist = Vector2.DistanceSquared(b.Center, d.Pos);
            if (dist >= bestD || (dist > rack.Sight * rack.Sight && FullSide(d.Owner) && !b.Seen)) continue;
            best = b.Id;
            bestD = dist;
        }
        if (best != 0) return best;
        // Nothing of the other side's there: a salvo aimed at a bridge goes for the bridge.
        foreach (var bridge in State.Bridges)
            if (bridge.Health > 0 && bridge.Cells.Any(c => Vector2.DistanceSquared(Map.Center(c), d.Area) <= MapState.CellSize * MapState.CellSize)) return bridge.Id;
        return best;
    }

    bool Doomed(int target, float health, float damage)
    {
        float coming = 0;
        foreach (var other in State.Drones)
            if (other.Target == target) coming += damage;
        return coming >= health;
    }
}
