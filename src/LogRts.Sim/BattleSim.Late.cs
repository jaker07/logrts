using System.Numerics;

namespace LogRts.Sim;

/// <summary>Vehicles of one side that are still on their way to the battle.</summary>
/// <param name="SecondsLeft">Until the next of them arrive.</param>
/// <param name="Units">Those that arrive then, by unit type.</param>
public sealed record LateForces(float SecondsLeft, int[] Units)
{
    public int Count => Units.Sum();
}

// Forces that reach the battle some time after it began (CAMPAIGN.md, section 8): they drive in at their side's entry points.
public sealed partial class BattleSim
{
    /// <summary>The setup's late forces that haven't come yet, by index.</summary>
    List<int> _late = new();

    void FindLate() => _late = Enumerable.Range(0, State.Setup.Forces.Count).Where(i => State.Setup.Forces[i].Minutes > 0 && !State.LateArrived.Contains(i)).ToList();

    static float SecondsOf(ForceSpec spec) => spec.Minutes * 60;

    /// <summary>The next help that is on its way to a side, or null when none is. It is for that side alone to know.</summary>
    public LateForces? HelpComing(int owner)
    {
        var own = _late.Select(i => State.Setup.Forces[i]).Where(f => f.Owner == owner).ToList();
        if (own.Count == 0) return null;
        float next = own.Min(SecondsOf);
        var units = new int[Data.Units.Count];
        foreach (var f in own.Where(f => SecondsOf(f) == next)) units[Data.Unit(f.Unit)] += f.Count;
        return new LateForces(MathF.Max(0, next - State.Tick * TickSeconds), units);
    }

    void TickLate()
    {
        if (_late.Count == 0) return;
        float now = State.Tick * TickSeconds;
        foreach (var group in _late.Where(i => SecondsOf(State.Setup.Forces[i]) <= now).GroupBy(i => State.Setup.Forces[i].Owner).ToList())
        {
            BringLate(group.Key, group.Select(i => State.Setup.Forces[i]).ToList());
            State.LateArrived.AddRange(group);
            _late.RemoveAll(group.Contains);
        }
    }

    void BringLate(int owner, List<ForceSpec> forces)
    {
        var before = OnHand(owner);
        var own = State.Buildings.Find(b => b.Owner == owner && Def(b).Id == "headquarters");
        var home = own?.Center ?? Map.Center(owner == Owners.Player ? Map.Index(Map.StartX, Map.StartZ) : Map.Index(Map.EnemyX, Map.EnemyZ));
        var reach = new FlowField();
        reach.Build(Map, Map.Nearest(Map.CellAt(home), 20, Map.Passable));
        // Half by each way in, so that they don't stand in each other's way; round the headquarters when nothing leads there from the edge.
        var gates = State.Buildings.Where(b => b.Owner == owner && b.EntryPoint != null).Select(b => b.Center).ToList();
        if (gates.Count == 0) gates.Add(home);
        var taken = new HashSet<int>();
        var atHome = SpawnSpots(home, 48, 15).Where(p => taken.Add(Map.CellAt(p))).GetEnumerator();
        var spots = gates.Select(g => SpawnSpots(g, g == home ? 48 : 24, 15).Where(p => reach.Reaches(Map.CellAt(p)) && taken.Add(Map.CellAt(p))).GetEnumerator()).ToList();
        int count = 0;
        foreach (var f in forces)
        {
            int type = Data.Unit(f.Unit);
            for (int i = 0; i < f.Count; i++, count++)
            {
                if (IsTruck(type) && FullSide(owner) && own != null) { Load(AddDockedTruck(type, owner, own), f); continue; }
                int gate = Enumerable.Range(count, gates.Count).Select(g => g % gates.Count).Where(g => spots[g].MoveNext()).DefaultIfEmpty(-1).First();
                var at = gate >= 0 ? spots[gate].Current : atHome.MoveNext() ? atHome.Current : home;
                Load(AddUnit(type, owner, at, HeadingOf(home - at)), f);
            }
        }
        // What they carry for others counts as theirs from the start.
        var after = OnHand(owner);
        var account = Account(owner);
        for (int g = 0; g < after.Length; g++) account.Started[g] += after[g] - before[g];
        // The enemy's help is for the player to find out about.
        if (owner == Owners.Player) Events.Add(new BattleEvent(BattleEventKind.HelpArrived, count, owner, gates[0]));
    }

    /// <summary>What a campaign sends may come damaged, or short of supplies.</summary>
    void Load(int unit, ForceSpec spec)
    {
        ref var u = ref State.Units[unit];
        u.Health = Math.Clamp(spec.Health, 0.05f, 1);
        u.Fuel *= Math.Clamp(spec.Fuel, 0.25f, 1); // enough to get somewhere
        u.Charge *= Math.Clamp(spec.Fuel, 0.25f, 1);
        u.Ammo *= Math.Clamp(spec.Ammunition, 0, 1);
        u.Drones *= Math.Clamp(spec.Ammunition, 0, 1);
    }
}
