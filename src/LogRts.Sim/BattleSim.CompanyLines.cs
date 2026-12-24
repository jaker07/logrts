using System.Numerics;

namespace LogRts.Sim;

// Company supply lines. Every company gets one, from the nearest base to wherever its vehicles are. Its convoys are
// made of the company's own vehicles: tankers and supply trucks to carry, armed vehicles to escort them. They drive
// across country, load at the base, take the load to the company, top up everyone they reach and go back for more.
public sealed partial class BattleSim
{
    /// <summary>A company short of this share of fuel or ammunition is worth a run.</summary>
    const float RunShare = 0.75f;
    /// <summary>Above this share there is nothing more to deliver.</summary>
    const float EnoughShare = 0.95f;
    /// <summary>A base has to be this much nearer before a company's line moves to it.</summary>
    const float BaseSwitch = 60;

    /// <summary>Whether a type can carry the load on a line: the line's good, or for a company whatever a tender hands out.
    /// A field maintenance vehicle stays with its company.</summary>
    public bool Carries(ConvoyRoute route, int type) => route.Company > 0 ? IsTender(type) && !IsRepairer(type) : CanHaul(type, route.Good);

    public ConvoyRoute? CompanyLine(int number, int owner = Owners.Player) => State.Routes.Find(r => r.Company == number && r.Owner == owner);

    /// <summary>The middle of a company, leaving out the vehicles away on its supply line or still joining it.</summary>
    public Vector2? CompanyCentre(int number, int owner = Owners.Player)
    {
        var sum = Vector2.Zero;
        var all = Vector2.Zero;
        int n = 0, total = 0;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Company != number || u.Owner != owner) continue;
            all += u.Pos;
            total++;
            // Those on the supply line, and those still on their way to it.
            if (u.Route != 0 || u.Joining != JoinPhase.None) continue;
            sum += u.Pos;
            n++;
        }
        return n > 0 ? sum / n : total > 0 ? all / total : null;
    }

    /// <summary>Gives each company its line, keeps it starting from the nearest base and drops those of companies gone.</summary>
    void TickCompanyLines()
    {
        foreach (var gone in State.Routes.Where(r => r.Company > 0 && CompanyMembers(r.Company, r.Owner).Count == 0).ToList())
            DeleteRoute(gone.Id, gone.Owner);
        foreach (int owner in Sides)
        for (int number = 1; number <= MaxCompanies && FullSide(owner); number++)
        {
            var line = CompanyLine(number, owner);
            if (CompanyCentre(number, owner) is not { } centre || NearestBase(centre, owner) is not { } nearest) continue;
            if (line == null)
                State.Routes.Add(new ConvoyRoute { Id = State.NextId++, Owner = owner, From = nearest.Id, Company = number, Good = -1, Status = RouteStatus.NoTrucks });
            else if (FindBuilding(line.From) is not { } now || Vector2.Distance(centre, nearest.Center) + BaseSwitch < Vector2.Distance(centre, now.Center))
                line.From = nearest.Id;
        }
    }

    /// <summary>Whether some vehicle of the company is short of what a tender of this kind carries.</summary>
    bool CompanyNeeds(ConvoyRoute route, int good, float share)
    {
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Company != route.Company || u.Owner != route.Owner || u.Route != 0 || u.Joining != JoinPhase.None) continue;
            if (Short(u, good, share)) return true;
        }
        return false;
    }

    bool Short(in Unit u, int good, float share) => Uses(u, good) && ShareOf(u, good) < share;

    /// <summary>Moves a company's convoys on from loading to driving out, delivering and going back.</summary>
    void DispatchCompany(ConvoyRoute route)
    {
        if (FindBuilding(route.From) is not { } from || CompanyCentre(route.Company, route.Owner) is not { } centre) return;
        float yard = StatsOf(from).HubRadius * 0.6f;
        foreach (var convoy in route.Convoys)
        {
            var members = ConvoyMembers(route, convoy).Select(UnitIndex).ToList();
            var carriers = members.Where(i => IsTender(State.Units[i].Type)).ToList();
            if (members.Count == 0) { convoy.Phase = ConvoyPhase.AtBase; continue; }
            var next = convoy.Phase;
            switch (convoy.Phase)
            {
                case ConvoyPhase.AtBase:
                    bool gathered = !convoy.Threatened && members.Count >= route.Places.Count
                        && members.All(i => Vector2.Distance(State.Units[i].Pos, from.Center) <= yard + 30);
                    convoy.Waited = gathered ? convoy.Waited + 5 * TickSeconds : 0;
                    // A company camped at the base fills up there without help.
                    if (!gathered || Vector2.Distance(centre, from.Center) <= StatsOf(from).HubRadius) break;
                    bool full = carriers.All(i => State.Units[i].Store >= Data.Units[State.Units[i].Type].Tender!.Capacity - 0.5f);
                    if ((full || convoy.Waited > Data.Rules.ConvoyMaxWaitSeconds)
                        && carriers.Any(i => State.Units[i].Store >= 1 && CompanyNeeds(route, TenderGood(Data.Units[State.Units[i].Type].Tender!), RunShare)))
                        next = ConvoyPhase.Out;
                    break;
                case ConvoyPhase.Out:
                    if (carriers.Count == 0) next = ConvoyPhase.Back;
                    // Topping up its own escort on the way isn't delivering yet; serving the company's outermost vehicles is.
                    else if (carriers.Any(i => Vector2.Distance(State.Units[i].Pos, centre) is var d && (d < 50 || d < 150 && State.Units[i].Serving))) next = ConvoyPhase.Delivering;
                    break;
                case ConvoyPhase.Delivering:
                    bool more = carriers.Any(i => State.Units[i].Store >= 0.5f && CompanyNeeds(route, TenderGood(Data.Units[State.Units[i].Type].Tender!), EnoughShare));
                    convoy.Waited = more ? 0 : convoy.Waited + 5 * TickSeconds;
                    if (convoy.Waited > 3) next = ConvoyPhase.Back;
                    break;
                case ConvoyPhase.Back:
                    if (members.All(i => Vector2.Distance(State.Units[i].Pos, from.Center) <= yard + 30)) next = ConvoyPhase.AtBase;
                    break;
            }
            if (next != convoy.Phase) { convoy.Phase = next; convoy.Waited = 0; }
        }
    }

    /// <summary>One vehicle of a company's convoy: fight, get out of the way, or go where the run has got to.</summary>
    void TickCompanyConvoy(ref Unit u, ConvoyRoute route)
    {
        int id = u.Convoy;
        if (route.Convoys.Find(c => c.Id == id) is not { } convoy || FindBuilding(route.From) is not { } from) return;
        var tender = Data.Units[u.Type].Tender;
        u.Serving = false;
        u.Job = convoy.Phase == ConvoyPhase.Out ? TruckJob.ToDestination : TruckJob.ToOrigin;
        // On the way it keeps together as a company on the march does: all make for one point, each so far behind the
        // one ahead of it in the driving order, and a fast escort neither runs ahead nor overtakes. Under attack each drives as it can.
        bool together = convoy.Phase is ConvoyPhase.Out or ConvoyPhase.Back && !convoy.Threatened;
        u.March = together ? convoy.Id : 0;
        u.Pace = together ? Pace(route) : 0;
        u.Depth = together ? (route.Places.Count - 1 - DriveRank(route, u)) * Data.Rules.ConvoySpacing : 0;
        if (tender == null)
        {
            if (EscortFights(ref u, convoy)) return;
        }
        else if (convoy.Threatened && Vector2.Distance(u.Pos, convoy.ThreatAt) < 260)
        {
            // Carries on if that leads away from the attacker; otherwise makes off.
            var bound = convoy.Phase is ConvoyPhase.Out or ConvoyPhase.Delivering ? CompanyCentre(route.Company, route.Owner) ?? u.Pos : from.Center;
            if (Vector2.Dot(bound - u.Pos, convoy.ThreatAt - u.Pos) >= 0)
            {
                Chase(ref u, u.Pos + Vector2.Normalize(u.Pos - convoy.ThreatAt) * 150);
                return;
            }
        }

        // Places a little apart, so that they don't all make for one spot.
        var members = ConvoyMembers(route, convoy);
        int place = members.IndexOf(u.Id);
        var aside = Direction(MathF.Tau * place / Math.Max(1, members.Count)) * (members.Count > 1 ? 16 : 0);
        // On the way they do, one behind the other.
        var ahead = convoy.Phase == ConvoyPhase.Out ? CompanyCentre(route.Company, route.Owner) ?? from.Center : from.Center;
        if (together && Vector2.Distance(u.Pos, ahead) > 80) aside = Vector2.Zero;
        float yard = StatsOf(from).HubRadius * 0.6f;
        switch (convoy.Phase)
        {
            case ConvoyPhase.AtBase or ConvoyPhase.Back:
                if (tender != null && Vector2.Distance(u.Pos, from.Center) <= yard + 30)
                    LoadTender(ref u, tender, from, TenderGood(tender));
                if (Vector2.Distance(u.Pos, from.Center) <= yard) Halt(ref u);
                else Chase(ref u, from.Center + aside * 2);
                break;
            case ConvoyPhase.Out or ConvoyPhase.Delivering:
                var target = (CompanyCentre(route.Company, route.Owner) ?? from.Center) + aside;
                if (tender != null)
                {
                    int good = TenderGood(tender);
                    float before = u.Store;
                    if (u.Store > 0) Serve(ref u, tender, good, topUp: true);
                    route.Delivered += before - u.Store;
                    // Over to whoever is short and out of reach of the hose.
                    if (convoy.Phase == ConvoyPhase.Delivering && u.Store >= 0.5f && NearestShort(u, route, good) is { } wanting)
                    {
                        if (Vector2.Distance(u.Pos, wanting) <= tender.Range * 0.7f) { Halt(ref u); return; }
                        target = wanting;
                    }
                }
                if (Vector2.Distance(u.Pos, target) <= 20) Halt(ref u);
                else Chase(ref u, target);
                break;
        }

        static void Halt(ref Unit u)
        {
            if (u.Mode == UnitMode.Moving) u.Mode = UnitMode.Idle;
        }
    }

    Vector2? NearestShort(in Unit tender, ConvoyRoute route, int good)
    {
        Vector2? best = null;
        float bestD = float.MaxValue;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Company != route.Company || u.Owner != route.Owner || u.Route != 0 || u.Joining != JoinPhase.None || !Short(u, good, EnoughShare)) continue;
            float d = Vector2.DistanceSquared(u.Pos, tender.Pos);
            if (d < bestD) { best = u.Pos; bestD = d; }
        }
        return best;
    }
}
