using System.Numerics;

namespace LogRts.Sim;

// A company is just the units that carry its number: it exists as long as one of them does.
public sealed partial class BattleSim
{
    public const int MaxCompanies = 10;

    bool CanJoinCompany(in Unit u, int owner) => u.Owner == owner && !OnHaul(u);

    /// <summary>How many of a type one company may have.</summary>
    public int CompanyLimit(int type) => Data.Units[type].Role switch { "command" or "jammer" => 1, "tanker" or "ammo" or "battery" => 3, "maintenance" or "signals" => 2, _ => int.MaxValue };

    bool HasRoom(int number, int type, int owner) =>
        CompanyMembers(number, owner).Count(id => Data.BaseOf(State.Units[UnitIndex(id)].Type) == Data.BaseOf(type)) < CompanyLimit(type);

    public List<int> CompanyMembers(int number, int owner)
    {
        var ids = new List<int>();
        for (int i = 0; i < State.UnitCount; i++)
            if (State.Units[i].Company == number && State.Units[i].Owner == owner) ids.Add(State.Units[i].Id);
        return ids;
    }

    /// <summary>Makes the given units a company, replacing whoever had the number. False if none of them can be in one.</summary>
    public bool FormCompany(int number, IReadOnlyList<int> unitIds, int owner)
    {
        if (number < 1 || number > MaxCompanies) return false;
        var joining = unitIds.Select(UnitIndex).Where(i => i >= 0 && CanJoinCompany(State.Units[i], owner)).ToList();
        if (joining.Count == 0) return false;
        foreach (int id in CompanyMembers(number, owner))
            if (!joining.Contains(UnitIndex(id))) RemoveFromCompany(id, owner);
        // Vehicles over a type's limit are left out.
        var added = new List<int>();
        foreach (int i in joining)
        {
            if (State.Units[i].Company == number || !HasRoom(number, State.Units[i].Type, owner)) continue;
            State.Units[i].Company = number;
            added.Add(i);
        }
        var all = CompanyMembers(number, owner).Select(UnitIndex).ToList();
        foreach (int i in added) TakeShape(i, all);
        Gather(number, owner, added);
        return true;
    }

    public void Disband(int number, int owner)
    {
        foreach (int id in CompanyMembers(number, owner)) RemoveFromCompany(id, owner);
    }

    public void RemoveFromCompany(int unitId, int owner)
    {
        if (UnitIndex(unitId) is not (>= 0 and var i) || State.Units[i].Owner != owner || State.Units[i].Company == 0) return;
        ref var u = ref State.Units[i];
        u.Company = 0;
        // One that was on its way to it stays where it is.
        if (u.Joining == JoinPhase.OnTheWay) u.Mode = UnitMode.Idle;
        EndJoining(ref u);
    }

    /// <summary>Where a company is headed if it is on the move, and otherwise where it is.</summary>
    Vector2 CompanyPoint(List<int> members)
    {
        var units = members.Select(id => State.Units[UnitIndex(id)]).ToList();
        // Those away on the supply line don't say where the company is.
        if (units.Any(u => u.Route == 0)) units.RemoveAll(u => u.Route != 0);
        // Nor do those still on their way to it.
        if (units.Any(u => u.Joining == JoinPhase.None)) units.RemoveAll(u => u.Joining != JoinPhase.None);
        var moving = units.Where(u => u.Mode == UnitMode.Moving).ToList();
        var points = moving.Count > 0 ? moving.Select(u => u.Slot).ToList() : units.Select(u => u.Pos).ToList();
        return points.Aggregate(Vector2.Zero, (a, b) => a + b) / points.Count;
    }

    /// <summary>The closest vehicle of a type, or a variant of it, that is in no company and can take orders, or 0 if there is none.</summary>
    public int NearestUnassigned(int number, int type, int owner)
    {
        var members = CompanyMembers(number, owner);
        if (members.Count == 0 || !HasRoom(number, type, owner)) return 0;
        var at = CompanyPoint(members);
        int best = 0;
        float bestD = float.MaxValue;
        bool bestBusy = true;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (!Data.Suits(u.Type, type) || u.Company != 0 || !CanJoinCompany(u, owner) || IsOutOfNetwork(u)) continue;
            // An engineer in the middle of a job is only taken when no other will do.
            bool busy = u.BuildJob != 0;
            float d = Vector2.DistanceSquared(u.Pos, at);
            if (busy && !bestBusy || busy == bestBusy && d >= bestD) continue;
            (best, bestD, bestBusy) = (u.Id, d, busy);
        }
        return best;
    }

    /// <summary>Adds the nearest unassigned vehicle of a type to a company and sends it over.</summary>
    public string? Reinforce(int number, int type, int owner)
    {
        int id = NearestUnassigned(number, type, owner);
        if (id == 0) return "No unassigned vehicle of that type is available";
        return JoinCompany(id, number, owner);
    }

    /// <summary>Puts one more vehicle in a company. It drives over at its own speed: the others don't stop to wait for it.</summary>
    public string? JoinCompany(int unitId, int number, int owner)
    {
        if (number < 1 || number > MaxCompanies) return "No such company";
        if (UnitIndex(unitId) is not (>= 0 and var i) || !CanJoinCompany(State.Units[i], owner)) return "That can't join a company";
        if (State.Units[i].Company == number) return null;
        if (Enlist(i, number, owner) is { } no) return no;
        Gather(number, owner, new List<int> { i });
        return null;
    }

    string? Enlist(int index, int number, int owner)
    {
        if (!CanJoinCompany(State.Units[index], owner)) return "That can't join a company";
        if (!HasRoom(number, State.Units[index].Type, owner)) return "The company has its full number of those";
        TakeShape(index, CompanyMembers(number, owner).Select(UnitIndex).ToList());
        State.Units[index].Company = number;
        return null;
    }

    /// <summary>Whether a vehicle could be put in a company it isn't in, leaving the one it is in.</summary>
    public bool CanAddToCompany(int unitId, int number, int owner) => UnitIndex(unitId) is >= 0 and var i
        && State.Units[i].Company != number && CanJoinCompany(State.Units[i], owner) && HasRoom(number, State.Units[i].Type, owner);

    /// <summary>
    /// Puts more vehicles in a company, and has them drive to it; those in another leave it. Whoever can't join is left out.
    /// A number nobody has becomes a new company.
    /// </summary>
    /// <returns>Why none or not all of them joined, or null.</returns>
    public string? AddToCompany(int number, IReadOnlyList<int> unitIds, int owner)
    {
        if (number < 1 || number > MaxCompanies) return "No such company";
        var coming = unitIds.Where(id => UnitIndex(id) is >= 0 and var i && State.Units[i].Owner == owner && State.Units[i].Company != number).ToList();
        if (coming.Count == 0) return unitIds.Count == 0 ? "Select vehicles to add first" : "They are in that company already";
        string? error = null;
        int left = 0;
        var added = new List<int>();
        foreach (int id in coming)
            if (Enlist(UnitIndex(id), number, owner) is { } no) (error, left) = (no, left + 1);
            else added.Add(UnitIndex(id));
        Gather(number, owner, added);
        return left == 0 ? null : left == coming.Count ? error : $"{left} of {coming.Count} left out: {char.ToLowerInvariant(error![0])}{error[1..]}";
    }

    /// <summary>The speed units ordered together keep: that of the slowest if they are one company, else 0 for no limit.</summary>
    float Pace(IEnumerable<int> indices)
    {
        int company = -1;
        float pace = float.MaxValue;
        foreach (int i in indices)
        {
            if (company >= 0 && State.Units[i].Company != company) return 0;
            company = State.Units[i].Company;
            pace = MathF.Min(pace, StatsOf(State.Units[i]).Speed);
        }
        return company > 0 ? pace : 0;
    }
}
