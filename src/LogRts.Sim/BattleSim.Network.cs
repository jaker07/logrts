using System.Numerics;

namespace LogRts.Sim;

// Sight and the control network (UNITS.md, section 2). A unit always sees what is within its own sight.
// Inside network coverage it also gets what other covered units and buildings see. Robots outside coverage keep
// their last orders, take no new ones, react slower and aim worse. Scripted enemies are always linked.
// Inside an enemy jammer's circle there is no coverage (BattleSim.Signals.cs).
public sealed partial class BattleSim
{
    const int SightTicks = 5;

    /// <summary>For the benchmark: every unit counts as covered, so orders reach all of them.</summary>
    public bool FullCoverage { get; set; }

    /// <summary>By owner: a circle for each live provider of that side's.</summary>
    readonly List<(Vector2 At, float Radius)>[] _coverage = { new(), new(), new() };
    readonly List<Building> _lookouts = new();

    /// <summary>The player's network: a circle for each live provider.</summary>
    public IReadOnlyList<(Vector2 At, float Radius)> Coverage => _coverage[Owners.Player];

    /// <summary>Whether a side can see it: its own, or a hostile that something of its own sees.</summary>
    public bool IsVisible(in Unit u, int owner = Owners.Player) => u.Owner == owner || u.Spotted;
    /// <summary>The other side's buildings stay on the map once found: they don't move.</summary>
    public bool IsVisible(Building b, int owner = Owners.Player) => b.Owner == owner || b.Seen;
    /// <summary>A robot or drone that has lost the network.</summary>
    public bool IsOutOfNetwork(in Unit u) => StatsOf(u).Autonomous && !u.Linked && !FullCoverage;

    /// <summary>Inside a side's network. A scripted enemy's reaches everywhere.</summary>
    public bool InCoverage(Vector2 p, int owner)
    {
        if (!FullSide(owner)) return true;
        if (IsJammed(p, owner)) return false;
        foreach (var (at, radius) in _coverage[owner])
            if (Vector2.DistanceSquared(at, p) <= radius * radius) return true;
        return false;
    }

    /// <summary>Whether one unit can aim at another: with its own eyes, or through the network.</summary>
    bool CanSee(in Unit looker, in Unit target)
    {
        return Notices(looker.Pos, StatsOf(looker).Sight, StatsOf(looker).Scouting, target) || (looker.Linked && target.Shared);
    }

    /// <summary>How far trees let a lookout at one place notice a unit, as a share of its usual sight.</summary>
    /// <param name="scouting">How well the lookout sees through trees: a unit's own figure, 1 for a building or a drone.</param>
    public float CoverFactor(Vector2 from, float scouting, in Unit target, bool fromAbove = false)
    {
        var rules = Data.Rules.Cover;
        float share = Map.GroundAt(Map.CellAt(target.Pos)) == Ground.Forest ? rules.InTrees
            : !fromAbove && Screened(from, target.Pos) ? rules.BehindTrees : 1;
        if (share >= 1) return 1;
        float hidden = (1 - share) * StatsOf(target).Concealment / scouting;
        return 1 - Math.Clamp(hidden, 0, 0.9f);
    }

    /// <summary>Is there a wooded cell on the way? Trees right beside the lookout don't count: it sees out between them.</summary>
    bool Screened(Vector2 from, Vector2 to)
    {
        var d = to - from;
        float length = d.Length();
        if (length <= 20) return false;
        var step = d / length;
        for (float at = 12; at < length - 4; at += MapState.CellSize)
            if (Map.GroundAt(Map.CellAt(from + step * at)) == Ground.Forest) return true;
        return false;
    }

    bool Notices(Vector2 from, float sight, float scouting, in Unit target, bool fromAbove = false)
    {
        float d = Vector2.DistanceSquared(from, target.Pos);
        if (d > sight * sight) return false;
        // Close enough that no amount of trees would matter: skip looking for them.
        float sure = sight * Data.Rules.Cover.InTrees * 0.5f;
        if (d <= sure * sure) return true;
        float reach = sight * StatsOf(target).Signature * CoverFactor(from, scouting, target, fromAbove);
        return d <= reach * reach;
    }

    void BuildCoverage()
    {
        BuildJamming();
        foreach (var circles in _coverage) circles.Clear();
        _lookouts.Clear();
        foreach (var b in State.Buildings)
        {
            if (!b.Complete) continue;
            _lookouts.Add(b);
            if (StatsOf(b).Network > 0) _coverage[b.Owner].Add((b.Center, StatsOf(b).Network));
        }
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Mode != UnitMode.Docked && !u.Silent && StatsOf(u).Network > 0)
                _coverage[u.Owner].Add((u.Pos, StatsOf(u).Network));
        }
    }

    /// <summary>Who is linked, and who is seen by whom. Needs the target hash.</summary>
    void UpdateSight()
    {
        BuildCoverage();
        float farthest = 0;
        foreach (int owner in Sides)
            foreach (var s in StatsFor(owner).Units) farthest = MathF.Max(farthest, s.Sight);
        int reach = (int)(farthest / TargetCell) + 1;

        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            u.Linked = u.Mode == UnitMode.Docked || InCoverage(u.Pos, u.Owner);
        }
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            u.Spotted = u.Shared = false;
            if (u.Mode != UnitMode.Docked) Look(ref u, reach);
        }
        foreach (var b in State.Buildings)
        {
            // A full side finds buildings by having them in sight (see Remember); a scripted one, by coming near.
            if (b.Seen || FullSide(Owners.Other(b.Owner))) continue;
            float half = Math.Max(b.W, b.H) * MapState.CellSize * 0.5f;
            for (int i = 0; i < State.UnitCount && !b.Seen; i++)
            {
                ref var u = ref State.Units[i];
                if (u.Owner == b.Owner || u.Mode == UnitMode.Docked) continue;
                float sight = StatsOf(u).Sight + half;
                b.Seen = Vector2.DistanceSquared(u.Pos, b.Center) <= sight * sight;
            }
            foreach (var d in State.Drones)
            {
                if (b.Seen) break;
                float sight = Data.Units[d.Launcher].Drones!.Sight + half;
                b.Seen = d.Owner != b.Owner && Vector2.DistanceSquared(d.Pos, b.Center) <= sight * sight;
            }
        }
        foreach (int owner in Sides)
            if (FullSide(owner))
            {
                UpdateFog(owner);
                Listen(owner);
            }
    }

    void Look(ref Unit u, int reach)
    {
        foreach (var b in _lookouts)
        {
            if (b.Owner == u.Owner || !Notices(b.Center, StatsOf(b).Sight, 1, u)) continue;
            u.Spotted = true;
            // Buildings share what they see only inside their side's coverage.
            if (InCoverage(b.Center, b.Owner)) { u.Shared = true; return; }
        }
        // Drones carry cameras, so they spot for their side too.
        foreach (var d in State.Drones)
        {
            if (d.Owner == u.Owner || !Notices(d.Pos, Data.Units[d.Launcher].Drones!.Sight, 1, u, fromAbove: true)) continue;
            u.Spotted = true;
            if (d.Linked) { u.Shared = true; return; }
        }
        int hx = (int)(u.Pos.X / TargetCell), hz = (int)(u.Pos.Y / TargetCell);
        for (int z = Math.Max(0, hz - reach); z <= Math.Min(_targetSize - 1, hz + reach); z++)
            for (int x = Math.Max(0, hx - reach); x <= Math.Min(_targetSize - 1, hx + reach); x++)
                for (int j = _targetHead[z * _targetSize + x]; j >= 0; j = _targetNext[j])
                {
                    ref var o = ref State.Units[j];
                    if (o.Owner == u.Owner) continue;
                    if (!Notices(o.Pos, StatsOf(o).Sight, StatsOf(o).Scouting, u)) continue;
                    u.Spotted = true;
                    if (o.Linked) { u.Shared = true; return; }
                }
    }

    /// <summary>Brings sight up to date outside the normal rhythm, as at the start of a battle.</summary>
    void RefreshSight()
    {
        BuildTargetHash();
        UpdateSight();
    }
}
