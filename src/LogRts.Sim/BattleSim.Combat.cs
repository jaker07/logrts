using System.Numerics;

namespace LogRts.Sim;

public enum BattleEventKind : byte { Shot, UnitDestroyed, BuildingDestroyed, UnitHit, BuildingHit, DroneStrike, BridgeDestroyed, ConvoyShort, LineAutomatic, RallyLost, HelpArrived }

/// <summary>Something that happened in the last tick, for the view to draw and play. Never saved.</summary>
public readonly record struct BattleEvent(BattleEventKind Kind, int Type, int Owner, Vector2 Pos, Vector2 To = default, float Heading = 0);

// Direct fire: a shot hits the moment it is fired. Units shoot at whatever hostile is in range; an attack order
// chases one target, and attack-move stops to fight and then carries on.
public sealed partial class BattleSim
{
    const float TargetCell = 64;
    const int RetargetTicks = 5;

    public readonly List<BattleEvent> Events = new();

    /// <summary>For the benchmark: everyone shoots and nobody dies, so the load stays at its heaviest.</summary>
    public bool NoDeaths { get; set; }

    // A coarse spatial hash for target searches, rebuilt every tick.
    int _targetSize;
    int[] _targetHead = Array.Empty<int>(), _targetNext = Array.Empty<int>();

    public bool IsArmed(in Unit u) => StatsOf(u).Range > 0;
    /// <summary>Like fuel, ammunition is only counted for full sides: scripted enemies have no economy.</summary>
    public bool UsesAmmo(in Unit u) => FullSide(u.Owner) && StatsOf(u).AmmoCapacity > 0;
    public float AmmoShare(in Unit u) => UsesAmmo(u) ? u.Ammo / StatsOf(u).AmmoCapacity : 1;
    public bool IsLowOnAmmo(in Unit u) => AmmoShare(u) < Data.Rules.Ammo.LowShare;
    public bool CanFire(in Unit u) => IsArmed(u) && (!UsesAmmo(u) || u.Ammo >= StatsOf(u).AmmoPerShot - 1e-4f);
    public bool CanRearm(in Unit u) => SupplySource(u, _ammo) != null;
    public bool CanBeAttacked(Building b) => StatsOf(b).MaxHealth > 0;
    /// <summary>Whether vehicles and drones pick it as a target by themselves. A bunker has no guns: only an order brings fire on it,
    /// or an attack would stop at every one.</summary>
    bool DrawsFire(Building b) => CanBeAttacked(b) && Def(b).Shelter == null;

    /// <summary>The share of a hit that reaches a vehicle by where it stands: less close to a bunker of its own side.</summary>
    public float ShelterAt(Vector2 pos, int owner)
    {
        float share = 1;
        foreach (var b in _shelters)
            if (b.Owner == owner && b.Complete && b.Health > 0 && Def(b).Shelter is { } s && Vector2.DistanceSquared(b.Center, pos) <= s.Radius * s.Radius) share = MathF.Min(share, s.Damage);
        return share;
    }

    /// <summary>Orders armed units to destroy one enemy unit or building, or a bridge, chasing it if need be.</summary>
    public string? Attack(IReadOnlyList<int> unitIds, int targetId, int owner)
    {
        int t = UnitIndex(targetId);
        var building = t < 0 ? FindBuilding(targetId) : null;
        // A bridge is nobody's, and everyone knows where the map's are.
        if (t >= 0 || building != null || FindBridge(targetId) is not { Health: > 0 } bridge || !KnowsBridge(bridge, owner))
        {
            if (t >= 0 ? State.Units[t].Owner == owner : building == null || building.Owner == owner || !CanBeAttacked(building))
                return "That can't be attacked";
            if (FullSide(owner) && (t >= 0 ? !IsVisible(State.Units[t], owner) : !IsVisible(building!, owner))) return "Nothing of yours can see that";
        }
        bool any = false, deaf = false;
        float pace = Pace(unitIds.Select(UnitIndex).Where(i => i >= 0 && State.Units[i].Owner == owner && CanFire(State.Units[i])));
        foreach (int id in unitIds)
        {
            int i = UnitIndex(id);
            if (i < 0 || State.Units[i].Owner != owner) continue;
            ref var u = ref State.Units[i];
            if (IsOutOfNetwork(u)) { deaf = true; continue; }
            if (!CanFire(u) || OnHaul(u)) continue;
            LeaveDepot(ref u);
            u.SupplyDeclined = false;
            u.Order = UnitOrder.Attack;
            u.OrderTarget = targetId;
            u.Pace = pace;
            u.March = 0;
            u.Arrayed = false;
            u.Target = 0;
            u.Engaged = false;
            u.Mode = UnitMode.Idle;
            any = true;
        }
        return any ? null : deaf ? OutOfNetworkError : "No selected vehicle has ammunition to attack with";
    }

    /// <summary>A move that stops to fight whatever comes into range.</summary>
    public string? AttackMove(IReadOnlyList<int> unitIds, Vector2 target, int owner, Placement how = default)
    {
        if (MoveUnits(unitIds, target, owner, how) is { } error) return error;
        foreach (int id in unitIds)
            if (UnitIndex(id) is >= 0 and var i && State.Units[i].Owner == owner && State.Units[i].Mode == UnitMode.Moving && State.Units[i].Joining == JoinPhase.None
                && !IsOutOfNetwork(State.Units[i]))
                State.Units[i].Order = UnitOrder.AttackMove;
        return null;
    }

    void BuildTargetHash()
    {
        if (_targetHead.Length == 0)
        {
            _targetSize = (int)(Map.WorldSize / TargetCell) + 1;
            _targetHead = new int[_targetSize * _targetSize];
        }
        if (_targetNext.Length < State.UnitCount) _targetNext = new int[State.Units.Length];
        Array.Fill(_targetHead, -1);
        for (int i = 0; i < State.UnitCount; i++)
        {
            if (State.Units[i].Mode == UnitMode.Docked) continue;
            var p = State.Units[i].Pos;
            int h = (int)(p.Y / TargetCell) * _targetSize + (int)(p.X / TargetCell);
            _targetNext[i] = _targetHead[h];
            _targetHead[h] = i;
        }
    }

    /// <summary>The nearest hostile unit in range, or failing that the nearest hostile building; 0 if none.</summary>
    int FindTarget(in Unit u, float range)
    {
        int best = 0;
        float bestD = range * range;
        int reach = (int)(range / TargetCell) + 1, hx = (int)(u.Pos.X / TargetCell), hz = (int)(u.Pos.Y / TargetCell);
        for (int z = Math.Max(0, hz - reach); z <= Math.Min(_targetSize - 1, hz + reach); z++)
            for (int x = Math.Max(0, hx - reach); x <= Math.Min(_targetSize - 1, hx + reach); x++)
                for (int j = _targetHead[z * _targetSize + x]; j >= 0; j = _targetNext[j])
                {
                    ref var o = ref State.Units[j];
                    if (o.Owner == u.Owner || o.Health <= 0 || !CanSee(u, o)) continue;
                    float d = Vector2.DistanceSquared(u.Pos, o.Pos);
                    if (d <= bestD) { best = o.Id; bestD = d; }
                }
        if (best != 0) return best;
        foreach (var b in State.Buildings)
        {
            // Scripted enemies know where the player's buildings are; a full side has to find them.
            if (b.Owner == u.Owner || !DrawsFire(b) || b.Health <= 0 || (FullSide(u.Owner) && !b.Seen)) continue;
            float d = Vector2.DistanceSquared(u.Pos, b.Center);
            if (d <= bestD) { best = b.Id; bestD = d; }
        }
        return best;
    }

    bool TargetPosition(int id, out Vector2 pos)
    {
        pos = default;
        if (UnitIndex(id) is >= 0 and var i)
        {
            if (State.Units[i].Health <= 0 || State.Units[i].Mode == UnitMode.Docked) return false;
            pos = State.Units[i].Pos;
            return true;
        }
        if (FindBridge(id) is { Health: > 0 } bridge) { pos = BridgeCenter(bridge); return true; }
        if (FindBuilding(id) is not { } b || b.Health <= 0) return false;
        pos = b.Center;
        return true;
    }

    void TickCombat()
    {
        BuildTargetHash();
        if (State.Tick % SightTicks == 0) UpdateSight();
        var network = Data.Rules.Network;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Mode == UnitMode.Docked || u.Health <= 0 || !IsArmed(u)) continue;
            ref readonly var s = ref StatsOf(u);
            u.Cooldown = MathF.Max(0, u.Cooldown - TickSeconds);
            bool armed = CanFire(u);
            float range2 = s.Range * s.Range;

            if (u.Order == UnitOrder.AttackMove && u.Mode != UnitMode.Moving) u.Order = UnitOrder.None;
            if (u.Order == UnitOrder.Attack)
            {
                if (!armed || !TargetPosition(u.OrderTarget, out var at)) EndAttack(ref u);
                else if (UnitIndex(u.OrderTarget) is >= 0 and var t && !CanSee(u, State.Units[t]))
                {
                    // Lost sight of it: head for where it was, fighting whatever turns up.
                    EndAttack(ref u);
                    Chase(ref u, at);
                    u.Order = UnitOrder.AttackMove;
                }
                else if (Vector2.DistanceSquared(u.Pos, at) <= range2) { u.Target = u.OrderTarget; u.Mode = UnitMode.Idle; }
                else { u.Target = 0; Chase(ref u, at); }
            }

            Vector2 aim = default;
            bool has = armed && u.Target != 0 && TargetPosition(u.Target, out aim) && Vector2.DistanceSquared(u.Pos, aim) <= range2
                && (UnitIndex(u.Target) is not (>= 0 and var seen) || CanSee(u, State.Units[seen]));
            bool cutOff = IsOutOfNetwork(u);
            if (!has)
            {
                u.Target = 0;
                if (armed && (State.Tick + u.Id) % RetargetTicks == 0)
                {
                    u.Target = FindTarget(u, s.Range);
                    has = u.Target != 0 && TargetPosition(u.Target, out aim);
                    if (has && cutOff) u.Cooldown = MathF.Max(u.Cooldown, network.UncoveredReactionSeconds);
                }
            }
            // Only an attack-move halts for targets of opportunity; a plain move fires on the way past.
            u.Engaged = has && u.Order == UnitOrder.AttackMove;
            if (!has || u.Cooldown > 0) continue;

            u.Cooldown = s.Cooldown;
            u.LastFight = State.Tick;
            if (UsesAmmo(u)) u.Ammo = MathF.Max(0, u.Ammo - s.AmmoPerShot);
            Events.Add(new BattleEvent(BattleEventKind.Shot, u.Type, u.Owner, u.Pos, aim));
            Damage(u.Target, cutOff ? s.Damage * network.UncoveredAccuracy : s.Damage, s.Piercing, u.Pos);
        }
        TickDrones();
        RemoveDestroyed();
    }

    static void EndAttack(ref Unit u)
    {
        u.Order = UnitOrder.None;
        u.OrderTarget = 0;
        u.Mode = UnitMode.Idle;
    }

    void Chase(ref Unit u, Vector2 at)
    {
        // A new path only once the target has moved a fair way.
        if (u.Mode == UnitMode.Moving && Vector2.DistanceSquared(u.Slot, at) < 32 * 32) return;
        int goal = Map.Nearest(Map.CellAt(at), 12, Map.Passable);
        if (goal < 0) return;
        u.Mode = UnitMode.Moving;
        u.Detour = false;
        u.GoalCell = goal;
        u.Slot = goal == Map.CellAt(at) ? at : Map.Center(goal);
        u.Stuck = 0;
    }

    /// <summary>The share of a hit that gets through armor: half at the rules' halving value beyond the piercing.</summary>
    public float ArmorFactor(float armor, float piercing)
    {
        float half = Data.Rules.Combat.ArmorHalving;
        return half / (half + MathF.Max(0, armor - piercing));
    }

    void Damage(int targetId, float damage, float piercing, Vector2? from = null)
    {
        float floor = NoDeaths ? 0.05f : float.MinValue;
        if (UnitIndex(targetId) is >= 0 and var i)
        {
            ref var o = ref State.Units[i];
            o.LastFight = State.Tick;
            o.RepairDeclined = false;
            if (from is { } shooter) (o.HitAt, o.HitFrom) = (State.Tick, shooter);
            o.Health = MathF.Max(floor, o.Health - damage * ShelterAt(o.Pos, o.Owner) * ArmorFactor(StatsOf(o).Armor, piercing) / StatsOf(o).MaxHealth);
            // Only the player's losses are news.
            if (o.Owner == Owners.Player) Events.Add(new BattleEvent(BattleEventKind.UnitHit, o.Type, o.Owner, o.Pos));
        }
        else if (FindBridge(targetId) is { } bridge) DamageBridge(bridge, damage, piercing);
        else if (FindBuilding(targetId) is { } b)
        {
            b.LastHit = State.Tick;
            b.Health = MathF.Max(floor, b.Health - damage / StatsOf(b).MaxHealth);
            if (b.Owner == Owners.Player) Events.Add(new BattleEvent(BattleEventKind.BuildingHit, b.Type, b.Owner, b.Center));
        }
    }

    void RemoveDestroyed()
    {
        // Trucks inside a destroyed hub go with it, along with their loads.
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Mode == UnitMode.Docked && FindBuilding(u.Dock) is { Health: <= 0 }) u.Health = 0;
        }
        for (int i = State.UnitCount - 1; i >= 0; i--)
        {
            ref var u = ref State.Units[i];
            if (u.Health > 0) continue;
            (u.Owner == Owners.Player ? State.UnitsLost : State.EnemyUnitsLost)[u.Type]++;
            Events.Add(new BattleEvent(BattleEventKind.UnitDestroyed, u.Type, u.Owner, u.Pos, Heading: u.Heading));
            _unitIndex.Remove(u.Id);
            int last = --State.UnitCount;
            if (i == last) continue;
            State.Units[i] = State.Units[last];
            _unitIndex[State.Units[i].Id] = i;
        }
        for (int k = State.Buildings.Count - 1; k >= 0; k--)
        {
            var b = State.Buildings[k];
            if (b.Health > 0) continue;
            (b.Owner == Owners.Player ? State.BuildingsLost : State.EnemyBuildingsLost).Add(b.Type);
            Events.Add(new BattleEvent(BattleEventKind.BuildingDestroyed, b.Type, b.Owner, b.Center));
            RemoveBuilding(b);
        }
    }
}
