using System.Numerics;

namespace LogRts.Sim;

// A company on the move keeps together: whoever gets ahead of the formation slows or waits for the rest, and
// stragglers drive flat out. It halts with the heaviest armor in front and support vehicles at the back.
public sealed partial class BattleSim
{
    /// <summary>Meters a vehicle may be ahead of the hindmost before it eases off, and over which it slows to a stop.</summary>
    const float MarchSlack = 10, MarchBrake = 20;
    /// <summary>How long a straggler can make no headway before the rest stop waiting for it.</summary>
    const float GiveUpOn = 4;

    readonly Dictionary<int, (float Most, float Least)> _marches = new();

    public bool IsSupport(int type) => Data.Units[type].Role is "engineer" or "command" or "tanker" or "ammo" or "battery" or "maintenance" or "jammer" or "signals";

    /// <summary>Where a type stands when a company halts: lower is farther forward.</summary>
    (int Support, float Armor) Rank(int type) => (IsSupport(type) ? 1 : 0, -Data.Units[type].Armor);

    /// <summary>
    /// The ways to where vehicles are headed aren't saved, and are found a few a tick. After loading they are all
    /// found at once: a company whose members' distances aren't known yet would march differently.
    /// </summary>
    internal void FindWaysAgain()
    {
        for (int i = 0; i < State.UnitCount; i++)
            if (State.Units[i].Mode == UnitMode.Moving) Fields.Get(Map, State.Units[i].GoalCell, force: true);
    }

    /// <summary>Works out how far each marching vehicle still has to go, and so who is waiting for whom.</summary>
    void UpdateMarches()
    {
        _marches.Clear();
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.March == 0 || u.Mode != UnitMode.Moving) continue;
            u.ToGo = DistanceToGo(u);
            if (u.ToGo < 0 || u.Stuck > GiveUpOn) continue;
            _marches[u.March] = _marches.TryGetValue(u.March, out var m)
                ? (MathF.Max(m.Most, u.ToGo), MathF.Min(m.Least, u.ToGo))
                : (u.ToGo, u.ToGo);
        }
    }

    /// <summary>A point on the last stretch of the route from a place to a goal cell.</summary>
    Vector2 ApproachFrom(Vector2 from, int goal)
    {
        const float LastStretch = 80;
        int cell = Map.CellAt(from);
        if (Fields.Get(Map, goal, force: true) is not { } field || !field.Reaches(cell)) return from;
        float over = field.Meters(Map, cell) - LastStretch;
        if (over <= 0) return from;
        for (; over > 0 && cell != goal; over -= MapState.CellSize) cell = field.Next[cell];
        return Map.Center(cell);
    }

    /// <summary>Meters left to a vehicle's place in the formation, along the way it will drive; -1 if not yet known.</summary>
    float DistanceToGo(in Unit u)
    {
        float straight = Vector2.Distance(u.Pos, u.Slot);
        if (straight < DirectRange && Map.LineClear(u.Pos, u.Slot)) return straight + (u.Convoy != 0 ? u.Depth : 0); // a convoy's vehicles share one place
        if (Fields.Get(Map, u.GoalCell) is not { } field || !field.Reaches(Map.CellAt(u.Pos))) return -1;
        return MathF.Max(0, field.Meters(Map, Map.CellAt(u.Pos)) + u.Depth);
    }

    /// <summary>The speed a vehicle should make, before terrain: its own, held back to stay with its company.</summary>
    float MarchSpeed(in Unit u, float own)
    {
        float paced = u.Pace > 0 ? MathF.Min(u.Pace, own) : own;
        if (u.March == 0 || u.ToGo < 0 || !_marches.TryGetValue(u.March, out var march)) return paced;
        float ahead = march.Most - u.ToGo;
        float speed = u.ToGo - march.Least > MarchSlack ? own : paced;
        return speed * Math.Clamp(1 - (ahead - MarchSlack) / MarchBrake, 0, 1);
    }

    /// <summary>Halts a company where it is, drawn up facing the way it was going.</summary>
    void FormUp(List<int> indices)
    {
        var center = Vector2.Zero;
        var facing = Vector2.Zero;
        foreach (int i in indices)
        {
            center += State.Units[i].Pos;
            facing += Direction(State.Units[i].Heading);
        }
        March(indices, center / indices.Count, facing.LengthSquared() < 0.01f ? new Vector2(0, -1) : Vector2.Normalize(facing));
    }
}
