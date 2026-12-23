using System.Numerics;

namespace LogRts.Sim;

// Electronic warfare (UNITS.md, section 3). A jammer takes the other side's network away inside its circle. What
// transmits can be located by signals-detection vehicles, unless it is silent. Both go by the figures of a type, never by
// which type it is.

/// <summary>A transmitter as one side knows it: a place, exact or only roughly. What it is comes with being exact.</summary>
/// <param name="Number">Stays the same for as long as the side keeps the fix. Tells nothing about what it is.</param>
/// <param name="Pos">Where it is, or about where.</param>
/// <param name="Error">It is within this many meters of <paramref name="Pos"/>; 0 for an exact one.</param>
/// <param name="Id">The vehicle or building, or 0 while the fix is only rough.</param>
/// <param name="Type">Its type among the vehicles or, for a building, the buildings; -1 while rough.</param>
/// <param name="Age">Seconds since it was last heard.</param>
/// <param name="Live">Heard at the last look.</param>
public readonly record struct SignalContact(int Number, Vector2 Pos, float Error, bool Exact, int Id, int Type, bool Building, float Age, bool Live);

public sealed partial class BattleSim
{
    /// <summary>By jamming owner: a circle for each jammer of that side's that is at work.</summary>
    readonly List<(Vector2 At, float Radius)>[] _jamming = { new(), new(), new() };

    /// <summary>Where a side's own jammers are at work.</summary>
    public IReadOnlyList<(Vector2 At, float Radius)> Jamming(int owner) => _jamming[owner];

    /// <summary>A vehicle that can jam, and is doing it.</summary>
    public bool IsJamming(in Unit u) => Data.Units[u.Type].Jammer != null && !u.Silent && u.Mode != UnitMode.Docked;

    /// <summary>Inside an enemy jammer's circle, and so without network. Scripted enemies are never cut off.</summary>
    public bool IsJammed(Vector2 p, int owner)
    {
        if (!FullSide(owner)) return false;
        foreach (var (at, radius) in _jamming[Owners.Other(owner)])
            if (Vector2.DistanceSquared(at, p) <= radius * radius) return true;
        return false;
    }

    public bool IsJammed(in Unit u) => IsJammed(u.Pos, u.Owner);

    /// <summary>The enemy's jamming that a side knows of: by jammers it sees now, and by those it has located exactly.</summary>
    public IEnumerable<(Vector2 At, float Radius)> KnownEnemyJamming(int owner)
    {
        var told = new HashSet<int>();
        for (int i = 0; i < State.UnitCount; i++)
        {
            var u = State.Units[i];
            if (u.Owner != owner && u.Spotted && IsJamming(u) && told.Add(u.Id)) yield return (u.Pos, Data.Units[u.Type].Jammer!.Radius);
        }
        foreach (var s in SignalsOf(owner))
            if (s.Exact && !s.Building && Data.Units[s.Type].Jammer is { } jammer && !told.Contains(s.Id)) yield return (s.Pos, jammer.Radius);
    }

    /// <summary>A vehicle that can be told to stop transmitting: it jams, or it provides network.</summary>
    public bool CanBeSilent(in Unit u) => Data.Units[u.Type].Jammer != null || StatsOf(u).Network > 0;

    /// <summary>Silent mode: hidden from detection, and without effect. Takes effect with the next look, within half a second.</summary>
    public string? SetSilent(IReadOnlyList<int> unitIds, bool silent, int owner)
    {
        bool any = false;
        foreach (int id in unitIds)
        {
            if (UnitIndex(id) is not (>= 0 and var i) || State.Units[i].Owner != owner || !CanBeSilent(State.Units[i])) continue;
            State.Units[i].Silent = silent;
            any = true;
        }
        return any ? null : "Select a jammer or a command post";
    }

    /// <summary>Whether a vehicle gives itself away: a jammer or a command post that isn't silent, or a launcher with drones
    /// in the air.</summary>
    public bool IsTransmitting(in Unit u)
    {
        if (u.Mode == UnitMode.Docked) return false;
        if (!u.Silent && CanBeSilent(u)) return true;
        if (!IsLauncher(u)) return false;
        foreach (var d in State.Drones)
            if (d.Unit == u.Id) return true;
        return false;
    }

    /// <summary>A finished building that provides network can't be switched off, and is heard.</summary>
    public bool IsTransmitting(Building b) => b.Complete && b.Health > 0 && StatsOf(b).Network > 0;

    /// <summary>What a side knows of the other side's transmitters, from its signals detection alone.</summary>
    public IEnumerable<SignalContact> SignalsOf(int owner)
    {
        if (!FullSide(owner)) yield break;
        var memory = State.Memory(owner);
        foreach (var f in memory.Signals)
        {
            float age = (State.Tick - f.HeardAt) * TickSeconds;
            yield return new SignalContact(f.Number, f.Pos, f.Error, f.Exact, f.Exact ? f.Source : 0, f.Exact ? f.Type : -1, f.Exact && f.Building,
                age, f.HeardAt >= memory.ListenedAt);
        }
    }

    void BuildJamming()
    {
        foreach (var circles in _jamming) circles.Clear();
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (IsJamming(u)) _jamming[u.Owner].Add((u.Pos, Data.Units[u.Type].Jammer!.Radius));
        }
    }

    readonly List<(Vector2 Pos, float Range)> _ears = new();

    /// <summary>Brings a side's fixes on the other side's transmitters up to date. Part of the look at sight.</summary>
    void Listen(int owner)
    {
        _ears.Clear();
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Owner == owner && u.Mode != UnitMode.Docked && Data.Units[u.Type].Detector is { } d) _ears.Add((u.Pos, d.Range));
        }
        var memory = State.Memory(owner);
        if (_ears.Count == 0 && memory.Signals.Count == 0) return;
        memory.ListenedAt = State.Tick;
        for (int i = 0; i < State.UnitCount && _ears.Count > 0; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Owner != owner && IsTransmitting(u)) Hear(memory, u.Id, u.Type, false, u.Pos);
        }
        foreach (var b in State.Buildings)
            if (_ears.Count > 0 && b.Owner != owner && IsTransmitting(b)) Hear(memory, b.Id, b.Type, true, b.Center);

        var rules = Data.Rules.Signals;
        memory.Signals.RemoveAll(f => (State.Tick - f.HeardAt) * TickSeconds > rules.ForgetSeconds
            // Someone has looked where it was said to be, and it isn't there.
            || f.HeardAt < State.Tick && f.Exact && InSight(f.Pos, owner) && !(UnitIndex(f.Source) is >= 0 and var i && State.Units[i].Spotted)
                && FindBuilding(f.Source) == null);
    }

    /// <summary>Notes one transmitter if a detector is in reach of it: exact if two are, or if it is now being listened to
    /// from somewhere well away from where it was first heard.</summary>
    void Hear(SideMemory memory, int source, int type, bool building, Vector2 pos)
    {
        int heard = 0;
        Vector2 near = default;
        float nearest = float.MaxValue;
        foreach (var (at, range) in _ears)
        {
            float d = Vector2.Distance(at, pos);
            if (d > range) continue;
            heard++;
            if (d < nearest) (nearest, near) = (d, at);
        }
        if (heard == 0) return;

        var rules = Data.Rules.Signals;
        var fix = memory.Signals.Find(f => f.Source == source);
        // One that fell quiet may have moved since: listening starts again.
        if (fix != null && fix.HeardAt < State.Tick - SightTicks) { memory.Signals.Remove(fix); fix = null; }
        if (fix == null) memory.Signals.Add(fix = new SignalFix { Number = State.NextId++, Source = source, Type = type, Building = building, From = near });
        fix.HeardAt = State.Tick;
        fix.Exact |= heard > 1 || Vector2.Distance(near, fix.From) >= rules.MoveOn;
        fix.Error = fix.Exact ? 0 : MathF.Max(rules.LeastError, nearest * rules.ErrorShare);
        fix.Pos = fix.Exact ? pos : Vector2.Clamp(pos + Offset(fix.Number) * fix.Error, Vector2.Zero, new Vector2(Map.WorldSize - 1));
    }

    /// <summary>Where a rough fix puts its middle, as a share of its error from the truth. The same every time for one fix,
    /// and nothing the battle's random numbers are used for.</summary>
    static Vector2 Offset(int number)
    {
        uint h = unchecked((uint)number * 2654435761u);
        float angle = (h >> 16) / 65536f * MathF.Tau, share = 0.25f + (h & 0xFFFF) / 65536f * 0.65f;
        var (sin, cos) = MathF.SinCos(angle);
        return new Vector2(cos, sin) * share;
    }
}
