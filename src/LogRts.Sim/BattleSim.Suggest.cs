using System.Numerics;

namespace LogRts.Sim;

/// <summary>A line of a suggested company: a type (variants count as it), how many are suggested, how many are free and the most one can take.</summary>
public readonly record struct SuggestedLine(int Type, int Count, int Free, int Most);

// A standard company out of the vehicles that are doing nothing else, gathered where the player says.
public sealed partial class BattleSim
{
    /// <summary>Whether a vehicle can be taken for a new company: in none, at no work, and able to take the order to gather.</summary>
    public bool IsFree(in Unit u, int owner) => u.Company == 0 && CanJoinCompany(u, owner) && u.Mode != UnitMode.Docked
        && u.BuildJob == 0 && !u.Repairing && !u.Fetching && u.RepairAt == 0 && u.Patient == 0 && u.RepairOrder == 0 && !u.Resupplying && !IsOutOfNetwork(u);

    /// <summary>The first company number nobody has, or 0.</summary>
    public int FreeCompanyNumber(int owner)
    {
        for (int number = 1; number <= MaxCompanies; number++)
            if (CompanyMembers(number, owner).Count == 0) return number;
        return 0;
    }

    bool IsFighting(int type) => Data.Units[type].Role == "combat";

    /// <summary>There is a number for one and a free fighting vehicle to put in it.</summary>
    public bool CanSuggestCompany(int owner)
    {
        if (FreeCompanyNumber(owner) == 0) return false;
        for (int i = 0; i < State.UnitCount; i++)
            if (IsFighting(State.Units[i].Type) && IsFree(State.Units[i], owner)) return true;
        return false;
    }

    /// <summary>
    /// The standard company as far as the free vehicles go: the lines of the standard first, then whatever else is free, at none.
    /// Tanks that are short (the first armed line of the standard) are made up from other armed vehicles, and support waits for a
    /// force big enough to need it.
    /// </summary>
    public List<SuggestedLine> SuggestCompany(int owner)
    {
        var free = new int[Data.Units.Count];
        for (int i = 0; i < State.UnitCount; i++)
            if (IsFree(State.Units[i], owner)) free[Data.BaseOf(State.Units[i].Type)]++;

        var standard = Data.Rules.SuggestedCompany;
        var types = standard.Select(s => Data.Unit(s.Unit)).ToList();
        types.AddRange(Enumerable.Range(0, free.Length).Where(t => free[t] > 0 && !types.Contains(t)));
        int Most(int type) => Math.Min(free[type], CompanyLimit(type));

        var count = new int[free.Length];
        int armed = 0, missing = -1;
        foreach (var place in standard)
        {
            int type = Data.Unit(place.Unit);
            if (!IsFighting(type)) continue;
            count[type] = Math.Min(place.Count, Most(type));
            armed += count[type];
            if (missing < 0) missing = place.Count - count[type];
        }
        foreach (int type in types.Where(IsFighting))
        {
            int more = Math.Clamp(missing, 0, Most(type) - count[type]);
            count[type] += more;
            armed += more;
            missing -= more;
        }
        foreach (var place in standard)
        {
            int type = Data.Unit(place.Unit);
            if (!IsFighting(type) && armed >= place.From) count[type] = Math.Min(place.Count, Most(type));
        }
        return types.Select(t => new SuggestedLine(t, count[t], free[t], Most(t))).ToList();
    }

    /// <summary>
    /// Forms a company of so many of each type, out of the free vehicles nearest to a point, and sends it there as one. Those that are
    /// no longer free are replaced by others or left out.
    /// </summary>
    /// <returns>The new company's number, or why there is none.</returns>
    public (int Number, string? Error) FormCompanyAt(IReadOnlyDictionary<int, int> counts, Vector2 point, int owner)
    {
        int number = FreeCompanyNumber(owner);
        if (number == 0) return (0, "All company numbers are taken");
        if (Map.Nearest(Map.CellAt(point), 12, Map.Passable) < 0) return (0, "Units can't go there");
        var chosen = new List<int>();
        foreach (var (type, count) in counts)
            chosen.AddRange(Enumerable.Range(0, State.UnitCount)
                .Where(i => Data.BaseOf(State.Units[i].Type) == type && IsFree(State.Units[i], owner))
                .OrderBy(i => Vector2.DistanceSquared(State.Units[i].Pos, point))
                .Take(Math.Clamp(count, 0, CompanyLimit(type))));
        if (chosen.Count == 0) return (0, "No free vehicles are left for a company");
        foreach (int i in chosen)
        {
            State.Units[i].Company = number;
            EndJoining(ref State.Units[i]); // one on its way to a rally point goes with the rest
        }
        return (number, MoveUnits(chosen.Select(i => State.Units[i].Id).ToList(), point, owner));
    }

    /// <summary>
    /// Where a new company gathers when no place is picked: open ground beside the base closest to the vehicles that could be in it,
    /// or where they are if there is no base.
    /// </summary>
    public Vector2 GatheringBesideBase(IReadOnlyDictionary<int, int> counts, int owner)
    {
        var sum = Vector2.Zero;
        int n = 0;
        for (int i = 0; i < State.UnitCount; i++)
            if (counts.GetValueOrDefault(Data.BaseOf(State.Units[i].Type)) > 0 && IsFree(State.Units[i], owner)) (sum, n) = (sum + State.Units[i].Pos, n + 1);
        var from = n > 0 ? sum / n : Vector2.Zero;
        var closest = Hubs.Where(h => h.Owner == owner && h.Complete && h.EntryPoint == null)
            .OrderBy(h => Vector2.DistanceSquared(h.Center, from)).FirstOrDefault();
        if (closest == null) return from;

        bool Open(int cell)
        {
            int cx = cell % Map.Size, cz = cell / Map.Size;
            for (int z = cz - 2; z <= cz + 2; z++)
                for (int x = cx - 2; x <= cx + 2; x++)
                    if (!Map.InBounds(x, z) || Map.Index(x, z) is var i && (!Map.Passable(i) || Map.Occupant[i] != 0 || Map.RoadCells[i] != 0)) return false;
            return true;
        }
        int at = Map.CellAt(closest.Center);
        int spot = Map.Nearest(at, 40, Open);
        if (spot < 0) spot = Map.Nearest(at, 40, Map.Passable);
        return spot < 0 ? closest.Center : Map.Center(spot);
    }
}
