using System.Numerics;

namespace LogRts.Sim;

// Sight and the control network (UNITS.md, section 2). A unit always sees what is within its own sight.
// Inside network coverage it also gets what other covered units and buildings see. Robots outside coverage keep
// their last orders, take no new ones, react slower and aim worse. The enemy is always linked.
public sealed partial class BattleSim
{
    const int SightTicks = 5;

    /// <summary>For the benchmark: every unit counts as covered, so orders reach all of them.</summary>
    public bool FullCoverage { get; set; }

    readonly List<(Vector2 At, float Radius)> _coverage = new();
    readonly List<Building> _lookouts = new();

    /// <summary>The player's network: a circle for each live provider.</summary>
    public IReadOnlyList<(Vector2 At, float Radius)> Coverage => _coverage;

    /// <summary>Whether the player can see it: their own, or an enemy that something of theirs sees.</summary>
    public bool IsVisible(in Unit u) => u.Owner == Owners.Player || u.Spotted;
    /// <summary>Enemy buildings stay on the map once found: they don't move.</summary>
    public bool IsVisible(Building b) => b.Owner == Owners.Player || b.Seen;
    /// <summary>A robot or drone that has lost the network.</summary>
    public bool IsOutOfNetwork(in Unit u) => Stats.Units[u.Type].Autonomous && !u.Linked && !FullCoverage;

    public bool InCoverage(Vector2 p)
    {
        foreach (var (at, radius) in _coverage)
            if (Vector2.DistanceSquared(at, p) <= radius * radius) return true;
        return false;
    }

    /// <summary>Whether one unit can aim at another: with its own eyes, or through the network.</summary>
    bool CanSee(in Unit looker, in Unit target)
    {
        float sight = Stats.Units[looker.Type].Sight;
        return Vector2.DistanceSquared(looker.Pos, target.Pos) <= sight * sight || (looker.Linked && target.Shared);
    }

    void BuildCoverage()
    {
        _coverage.Clear();
        _lookouts.Clear();
        foreach (var b in State.Buildings)
        {
            if (!b.Complete) continue;
            _lookouts.Add(b);
            if (b.Owner == Owners.Player && Stats.Buildings[b.Type].Network > 0) _coverage.Add((b.Center, Stats.Buildings[b.Type].Network));
        }
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Owner == Owners.Player && u.Mode != UnitMode.Docked && Stats.Units[u.Type].Network > 0)
                _coverage.Add((u.Pos, Stats.Units[u.Type].Network));
        }
    }

    /// <summary>Who is linked, and who is seen by whom. Needs the target hash.</summary>
    void UpdateSight()
    {
        BuildCoverage();
        float farthest = 0;
        for (int i = 0; i < Stats.Units.Length; i++) farthest = MathF.Max(farthest, Stats.Units[i].Sight);
        int reach = (int)(farthest / TargetCell) + 1;

        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            u.Linked = u.Owner != Owners.Player || u.Mode == UnitMode.Docked || InCoverage(u.Pos);
        }
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            u.Spotted = u.Shared = false;
            if (u.Mode != UnitMode.Docked) Look(ref u, reach);
        }
        foreach (var b in State.Buildings)
        {
            if (b.Seen) continue;
            float half = Math.Max(b.W, b.H) * MapState.CellSize * 0.5f;
            for (int i = 0; i < State.UnitCount && !b.Seen; i++)
            {
                ref var u = ref State.Units[i];
                if (u.Owner == b.Owner || u.Mode == UnitMode.Docked) continue;
                float sight = Stats.Units[u.Type].Sight + half;
                b.Seen = Vector2.DistanceSquared(u.Pos, b.Center) <= sight * sight;
            }
            foreach (var d in State.Drones)
            {
                if (b.Seen) break;
                float sight = Data.Units[d.Launcher].Drones!.Sight + half;
                b.Seen = d.Owner != b.Owner && Vector2.DistanceSquared(d.Pos, b.Center) <= sight * sight;
            }
        }
    }

    void Look(ref Unit u, int reach)
    {
        foreach (var b in _lookouts)
        {
            float sight = Stats.Buildings[b.Type].Sight;
            if (b.Owner == u.Owner || Vector2.DistanceSquared(b.Center, u.Pos) > sight * sight) continue;
            u.Spotted = true;
            // The enemy's buildings are always linked; the player's only inside coverage.
            if (b.Owner != Owners.Player || InCoverage(b.Center)) { u.Shared = true; return; }
        }
        // Drones carry cameras, so they spot for their side too.
        foreach (var d in State.Drones)
        {
            float sight = Data.Units[d.Launcher].Drones!.Sight;
            if (d.Owner == u.Owner || Vector2.DistanceSquared(d.Pos, u.Pos) > sight * sight) continue;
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
                    float sight = Stats.Units[o.Type].Sight;
                    if (Vector2.DistanceSquared(o.Pos, u.Pos) > sight * sight) continue;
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
