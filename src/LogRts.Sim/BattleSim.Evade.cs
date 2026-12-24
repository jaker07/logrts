using System.Numerics;

namespace LogRts.Sim;

// What vehicles do for their own safety. Support vehicles get out of the line of fire: behind the armed vehicles of their
// company as seen from the attacker, no farther than needed, and back when it is quiet. Robots that stand cut off from the
// network drive back to the nearest base, where they take orders again. Anything they are told to do comes first.
public sealed partial class BattleSim
{
    const int EvadeTicks = 5;
    /// <summary>Meters beyond an enemy's range where a support vehicle already moves, and how far beyond it tries to get.</summary>
    const float EvadeMargin = 40, EvadeClear = 70;
    /// <summary>How long after a hit by someone unseen it counts as under fire, and how long it must be quiet before it goes back.</summary>
    const float UnderFireSeconds = 5, QuietAgainSeconds = 8;
    /// <summary>For how long an enemy that dropped out of sight is taken to be where it was.</summary>
    const float LostFromSightSeconds = 60;
    /// <summary>How far off armed vehicles can be and still be cover.</summary>
    const float CoverReach = 400;
    static readonly float[] EvadeBack = { 35, 60, 90, 130, 180, 240, 310, 400 };
    static readonly float[] EvadeTurns = { 0, 0.35f, -0.35f, 0.75f, -0.75f, 1.2f, -1.2f };

    void TickSafety()
    {
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if ((State.Tick + u.Id) % EvadeTicks != 0 || u.Health <= 0 || !FullSide(u.Owner)) continue;
            if (IsSupport(u.Type)) Evade(ref u);
            if (StatsOf(u).Autonomous) ComeBack(ref u);
        }
    }

    /// <summary>Whether a support vehicle may leave where it is: it stands, works on a site, or is part of an attack. On a plain
    /// move, or on a trip of its own, it carries on.</summary>
    bool MayEvade(in Unit u) =>
        u.Mode is UnitMode.Idle or UnitMode.Moving && u.Route == 0 && !u.Resupplying && u.RepairAt == 0 && u.Joining == JoinPhase.None && u.Salvo == 0 && !u.Fetching
        && !IsOutOfNetwork(u) && (u.Evading || u.Mode == UnitMode.Idle || u.Order == UnitOrder.AttackMove || u.BuildJob != 0);

    void Evade(ref Unit u)
    {
        if (!MayEvade(u)) { u.Evading = false; return; }
        if (Danger(u, out var from))
        {
            u.EvadeSince = State.Tick;
            if (!u.Evading)
            {
                EndTrip(ref u);
                bool going = u.Mode == UnitMode.Moving && u.BuildJob == 0;
                u.BackTo = going ? u.Slot : u.Pos;
                u.BackGoal = going ? u.GoalCell : -1;
                u.BackMarch = going ? u.March : 0;
                u.BackPace = going ? u.Pace : 0;
                u.BackOrder = going ? u.Order : UnitOrder.None;
                u.Evading = true;
                u.Order = UnitOrder.None;
                u.March = 0;
                u.Pace = 0;
                u.Mode = UnitMode.Idle;
            }
            // A place that has become no better than this one is given up for another.
            if (u.Mode == UnitMode.Moving && !UnderThreat(u.Slot, u, EvadeMargin)) return;
            if (!SafePlace(u, from, out var at)) return;
            u.Mode = UnitMode.Idle;
            Chase(ref u, at);
            return;
        }
        if (!u.Evading || State.Tick - u.EvadeSince < QuietAgainSeconds / TickSeconds || UnderThreat(u.BackTo, u, EvadeMargin) || SeenNear(u.BackTo, u.Owner)) return;
        u.Evading = false;
        u.Mode = UnitMode.Idle;
        if (u.BuildJob != 0) return; // it drives back to its work by itself
        if (Vector2.DistanceSquared(u.Pos, u.BackTo) <= ArriveDistance * ArriveDistance) return;
        Chase(ref u, u.BackTo);
        if (u.BackGoal < 0) return;
        u.GoalCell = u.BackGoal;
        u.Slot = u.BackTo;
        u.March = u.BackMarch;
        u.Pace = u.BackPace;
        u.Order = u.BackOrder;
    }

    /// <summary>Whether an enemy that could shoot at a place was seen a little while ago, and may well still be there.</summary>
    bool SeenNear(Vector2 at, int owner)
    {
        foreach (var g in State.Memory(owner).Ghosts)
        {
            float reach = StatsFor(Owners.Other(owner)).Units[g.Type].Range;
            if (reach > 0 && State.Tick - g.SeenAt < LostFromSightSeconds / TickSeconds && Vector2.DistanceSquared(g.Pos, at) <= (reach + EvadeMargin) * (reach + EvadeMargin)) return true;
        }
        return false;
    }

    /// <summary>The enemy most able to shoot at a support vehicle: one its side sees with it in reach or nearly, or whoever just hit it.</summary>
    bool Danger(in Unit u, out Vector2 from)
    {
        from = default;
        float worst = u.Evading ? EvadeClear - 10 : EvadeMargin;
        bool any = false;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var e = ref State.Units[i];
            if (e.Owner == u.Owner || e.Health <= 0 || e.Mode == UnitMode.Docked) continue;
            float range = StatsOf(e).Range;
            if (range <= 0 || Vector2.DistanceSquared(e.Pos, u.Pos) > (range + worst) * (range + worst) || !IsVisible(e, u.Owner)) continue;
            worst = Vector2.Distance(e.Pos, u.Pos) - range;
            from = e.Pos;
            any = true;
        }
        if (any || u.HitAt <= 0 || State.Tick - u.HitAt > UnderFireSeconds / TickSeconds) return any;
        from = u.HitFrom;
        return true;
    }

    /// <summary>
    /// The nearest place out of reach of every enemy in sight, behind the armed vehicles close by, or without any just away from the
    /// attacker. If there is none, the place farthest from the attacker.
    /// </summary>
    bool SafePlace(in Unit u, Vector2 from, out Vector2 at)
    {
        var middle = Vector2.Zero;
        int guards = 0;
        for (int pass = 0; pass < 2 && guards == 0; pass++)
            for (int i = 0; i < State.UnitCount; i++)
            {
                ref var o = ref State.Units[i];
                if (o.Owner != u.Owner || o.Health <= 0 || o.Mode == UnitMode.Docked || o.Route != 0 || !IsArmed(o) || IsSupport(o.Type)) continue;
                if (pass == 0 && (u.Company == 0 || o.Company != u.Company) || Vector2.DistanceSquared(o.Pos, u.Pos) > CoverReach * CoverReach) continue;
                middle += o.Pos;
                guards++;
            }
        middle = guards > 0 ? middle / guards : u.Pos;
        if (Behind(u, middle, from, out at, out bool safe) && safe || guards == 0) return at != default;
        // Nothing safe behind them, as when they are beset from all sides: away on its own, if that is any better.
        if (Behind(u, u.Pos, from, out var alone, out safe) && (safe || at == default)) at = alone;
        return at != default;
    }

    bool Behind(in Unit u, Vector2 middle, Vector2 from, out Vector2 at, out bool safe)
    {
        at = default;
        safe = false;
        int cell = Map.Nearest(Map.CellAt(middle), 12, Map.Passable);
        if (cell < 0) return false;
        if (cell != Map.CellAt(middle)) middle = Map.Center(cell);
        var away = middle - from;
        if (away.LengthSquared() < 1) away = u.Pos - from;
        away = away.LengthSquared() < 1 ? new Vector2(0, 1) : Vector2.Normalize(away);
        float farthest = 0;
        foreach (float back in EvadeBack)
            foreach (float turn in EvadeTurns)
            {
                var (sin, cos) = MathF.SinCos(turn);
                var p = middle + new Vector2(away.X * cos - away.Y * sin, away.X * sin + away.Y * cos) * back;
                if (p.X < 1 || p.Y < 1 || p.X >= Map.WorldSize - 1 || p.Y >= Map.WorldSize - 1 || !Map.PassableAt(p) || !Map.LineClear(middle, p) || Claimed(p, u.Id)) continue;
                if (!UnderThreat(p, u, EvadeClear) && Vector2.DistanceSquared(p, from) > Vector2.DistanceSquared(middle, from)) { at = p; safe = true; return true; }
                float d = Vector2.DistanceSquared(p, from);
                if (d > farthest) { farthest = d; at = p; }
            }
        return at != default;
    }

    /// <summary>A robot that has stood cut off for a while, out of a fight, drives to the nearest base.</summary>
    void ComeBack(ref Unit u)
    {
        if (u.ComingBack && u.Mode != UnitMode.Moving) u.ComingBack = false;
        bool waits = u.Mode == UnitMode.Idle && u.Route == 0 && u.RepairAt == 0 && u.Salvo == 0 && u.Order == UnitOrder.None && u.Target == 0 && IsOutOfNetwork(u)
            && (u.LastFight == 0 || State.Tick - u.LastFight > EvadeTicks);
        if (!waits) { u.CutOffSince = 0; return; }
        if (u.CutOffSince == 0) { u.CutOffSince = Math.Max(1, State.Tick); return; }
        if (State.Tick - u.CutOffSince < Data.Rules.Network.ReturnSeconds / TickSeconds) return;
        u.CutOffSince = 0;
        Building? best = null;
        (bool, float) least = default;
        foreach (var hub in _hubs)
        {
            if (hub.Owner != u.Owner || !hub.Complete || StatsOf(hub).Network <= 0) continue;
            // One that is jammed is no help while there is another.
            var rank = (IsJammed(hub.Center, u.Owner), Vector2.DistanceSquared(hub.Center, u.Pos));
            if (best == null || rank.CompareTo(least) < 0) (best, least) = (hub, rank);
        }
        if (best == null || InReach(u.Pos, best)) return;
        int door = Map.Nearest(Map.CellAt(best.Center), 20, Map.Passable);
        if (door < 0) return;
        u.March = 0;
        u.Pace = 0;
        u.Arrayed = false;
        Chase(ref u, FreePlace(Map.Center(door), u));
        u.ComingBack = u.Mode == UnitMode.Moving;
    }
}
