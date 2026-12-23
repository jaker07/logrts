using System.Numerics;

namespace LogRts.Sim;

// Company vehicles that fetch supplies and repairs themselves. One that is short drives to a support vehicle standing with
// its company, waits there until it has what it came for, and goes back to its place. Support vehicles never come to it.
// Only from a company that stands still, a few at a time, and any order ends the trip. The vehicles of a supply line never
// leave it: their support vehicle looks after them as they drive and where they wait.
public sealed partial class BattleSim
{
    /// <summary>As full as is worth waiting for.</summary>
    const float FilledShare = 0.95f;
    /// <summary>How close to a support vehicle others stop, as a share of its reach.</summary>
    const float StandShare = 0.6f;
    /// <summary>Extra distance from an enemy's range before a place counts as quiet enough to go to for repair.</summary>
    const float QuietMargin = 20;
    /// <summary>After this long on the way, it gives up.</summary>
    const float TripSeconds = 300;
    /// <summary>Where to stand by a support vehicle, as turns away from the first choice.</summary>
    static readonly float[] StandTurns = { 0, 0.7f, -0.7f, 1.4f, -1.4f, 2.1f, -2.1f, 2.8f, -2.8f };

    readonly List<(float Share, int Id, int From, SupplyNeed Need)> _wanting = new();
    readonly (int Of, int Away, int Armed, int ArmedAway)[] _room = new (int, int, int, int)[(Owners.Enemy + 1) * (MaxCompanies + 1)];

    /// <summary>On its way back to its place after fetching something.</summary>
    public bool ReturnsFromSupply(in Unit u) => u.SupplyNeed != SupplyNeed.None && u.SupplyFrom == 0;

    /// <summary>The share below which a vehicle goes for something: less in a fight, where it is missed.</summary>
    float FetchBelow(SupplyNeed need, bool fighting)
    {
        var rules = Data.Rules.Fetch;
        return !fighting ? rules.Below : need == SupplyNeed.Repair ? rules.FightHealth : rules.FightBelow;
    }

    float ShareOf(in Unit u, SupplyNeed need) => need switch { SupplyNeed.Fuel => FuelShare(u), SupplyNeed.Ammunition => AmmoShare(u), _ => u.Health };

    bool Supplies(in Unit tender, SupplyNeed need) => Data.Units[tender.Type].Tender is { } t && !TenderEmpty(tender)
        && (need == SupplyNeed.Repair ? t.RepairsTo > 0 : t.RepairsTo <= 0 && TenderGood(t) == (need == SupplyNeed.Fuel ? _fuel : _ammo));

    /// <summary>Whether a support vehicle stands with the company, ready to be driven to. One that is going somewhere itself,
    /// for whatever reason, isn't: the two would chase each other.</summary>
    bool StandsReady(in Unit tender, in Unit u, SupplyNeed need) =>
        tender.Id != u.Id && tender.Owner == u.Owner && tender.Company == u.Company && u.Company != 0 && tender.Health > 0 && tender.Route == 0
        && tender.Mode == UnitMode.Idle && tender.Joining == JoinPhase.None && !tender.Resupplying && tender.SupplyNeed == SupplyNeed.None && tender.RepairAt == 0 && Supplies(tender, need);

    /// <summary>Whether a vehicle may leave its place at all: nothing it was told to do is still going on.</summary>
    bool MayFetch(in Unit u) =>
        u.Company != 0 && u.Mode == UnitMode.Idle && u.Order == UnitOrder.None && u.Salvo == 0 && u.Route == 0 && u.Job == TruckJob.None && u.BuildJob == 0
        && u.RepairAt == 0 && !u.Resupplying && u.SupplyNeed == SupplyNeed.None && u.Joining == JoinPhase.None && !u.SupplyDeclined && u.Health > 0 && FullSide(u.Owner) && !IsOutOfNetwork(u);

    /// <summary>The support vehicle to go to for something: for repairs, done one at a time, the one fewest wait at.</summary>
    int ReadySupplier(in Unit u, SupplyNeed need)
    {
        int best = 0;
        (int, float) least = default;
        float reach = Data.Rules.Fetch.Reach;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var o = ref State.Units[i];
            float d = Vector2.DistanceSquared(o.Pos, u.Pos);
            if (d > reach * reach || !StandsReady(o, u, need)) continue;
            var load = (need == SupplyNeed.Repair ? Customers(o.Id) : 0, d);
            if (best == 0 || load.CompareTo(least) < 0) (best, least) = (o.Id, load);
        }
        return best;
    }

    /// <summary>The vehicles on their way to a support vehicle or waiting at it.</summary>
    int Customers(int tender)
    {
        int n = 0;
        for (int i = 0; i < State.UnitCount; i++)
            if (State.Units[i].SupplyFrom == tender) n++;
        return n;
    }

    /// <summary>What a vehicle needs most, of the things some support vehicle has for it.</summary>
    (float Share, int From, SupplyNeed Need)? Wants(in Unit u, bool fighting)
    {
        (float Share, int From, SupplyNeed Need)? worst = null;
        for (var need = SupplyNeed.Fuel; need <= SupplyNeed.Repair; need++)
        {
            float share = ShareOf(u, need);
            if (share >= FetchBelow(need, fighting) || worst is { } w && share >= w.Share) continue;
            if (need == SupplyNeed.Repair ? Data.Units[u.Type].RepairSeconds <= 0
                : SupplySource(u, need == SupplyNeed.Fuel ? _fuel : _ammo) != null) continue; // a base is filling it up
            int from = ReadySupplier(u, need);
            if (from == 0) continue;
            // It would leave a fight for nothing if the enemy could still shoot at it there.
            if (need == SupplyNeed.Repair && !StandBy(u, State.Units[UnitIndex(from)], need, QuietMargin, out _)) continue;
            worst = (share, from, need);
        }
        return worst;
    }

    /// <summary>Whether a vehicle standing at a place would be in a fight with an enemy its side can see: in range of that one's
    /// weapon, or with it in range of its own.</summary>
    bool UnderThreat(Vector2 at, in Unit u, float margin)
    {
        float own = CanFire(u) ? Stats.Units[u.Type].Range : 0;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var e = ref State.Units[i];
            if (e.Owner == u.Owner || e.Health <= 0 || e.Mode == UnitMode.Docked || !IsVisible(e, u.Owner)) continue;
            float range = MathF.Max(own, Stats.Units[e.Type].Range) + margin;
            if (range > margin && Vector2.DistanceSquared(e.Pos, at) <= range * range) return true;
        }
        return false;
    }

    /// <summary>
    /// Where to stand by a support vehicle. For fuel and ammunition, on the side it comes from. Repairs only work out of the
    /// fight, so for those on the far side from the nearest enemy, and only out of every enemy's reach by a margin; false if there
    /// is no such place.
    /// </summary>
    bool StandBy(in Unit u, in Unit tender, SupplyNeed need, float margin, out Vector2 at)
    {
        var way = u.Pos - tender.Pos;
        if (need == SupplyNeed.Repair)
        {
            float nearest = float.MaxValue;
            for (int i = 0; i < State.UnitCount; i++)
            {
                ref var e = ref State.Units[i];
                if (e.Owner == u.Owner || e.Health <= 0 || e.Mode == UnitMode.Docked || Stats.Units[e.Type].Range <= 0 || !IsVisible(e, u.Owner)) continue;
                float d = Vector2.DistanceSquared(e.Pos, tender.Pos);
                if (d < nearest) { nearest = d; way = tender.Pos - e.Pos; }
            }
        }
        way = way.LengthSquared() < 0.01f ? new Vector2(0, 1) : Vector2.Normalize(way);
        way *= Data.Units[tender.Type].Tender!.Range * StandShare;
        bool any = false;
        at = default;
        foreach (float turn in StandTurns)
        {
            var (sin, cos) = MathF.SinCos(turn);
            var p = tender.Pos + new Vector2(way.X * cos - way.Y * sin, way.X * sin + way.Y * cos);
            if (!Map.PassableAt(p) || need == SupplyNeed.Repair && UnderThreat(p, u, margin)) continue;
            if (!any) at = p;
            any = true;
            if (!Occupied(p, u.Id)) { at = p; return true; }
        }
        return any;
    }

    /// <summary>Whether another vehicle stands at a place, or is on a trip to it.</summary>
    bool Occupied(Vector2 at, int except)
    {
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var o = ref State.Units[i];
            if (o.Id == except || o.Mode == UnitMode.Docked) continue;
            if (Vector2.DistanceSquared(o.SupplyFrom != 0 && o.Mode == UnitMode.Moving ? o.Slot : o.Pos, at) < 9 * 9) return true;
        }
        return false;
    }

    /// <summary>
    /// Counts how many more of each company may leave: a quarter of it, and of its fighting vehicles a quarter too, so that a
    /// company with many support vehicles doesn't empty its line. One counts from when it leaves until it is back in its place.
    /// </summary>
    void CountRoom()
    {
        Array.Clear(_room);
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Company == 0 || u.Route != 0 || u.Joining != JoinPhase.None) continue;
            int gone = u.SupplyNeed != SupplyNeed.None || u.RepairAt != 0 ? 1 : 0;
            ref var room = ref RoomOf(u);
            room.Of++;
            room.Away += gone;
            if (!FightsFor(u)) continue;
            room.Armed++;
            room.ArmedAway += gone;
        }
    }

    ref (int Of, int Away, int Armed, int ArmedAway) RoomOf(in Unit u) => ref _room[u.Owner * (MaxCompanies + 1) + u.Company];

    bool HasLeave(in Unit u)
    {
        bool Room(int of, int away) => away < Math.Max(1, (int)(of * Data.Rules.Fetch.CompanyShare));
        var room = RoomOf(u);
        return Room(room.Of, room.Away) && (!FightsFor(u) || Room(room.Armed, room.ArmedAway));
    }

    bool FightsFor(in Unit u) => IsArmed(u) || IsLauncher(u);

    void TickSupplies()
    {
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.SupplyNeed != SupplyNeed.None) Fetch(ref u);
        }
        if (State.Tick % AssignTicks != 0) return;

        _wanting.Clear();
        CountRoom();
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.SupplyDeclined && MathF.Min(MathF.Min(FuelShare(u), AmmoShare(u)), u.Health) >= Data.Rules.Fetch.Below) u.SupplyDeclined = false;
            if (!MayFetch(u) || !HasLeave(u) || Wants(u, InFight(u)) is not { } want || StillMarching(u.March)) continue;
            _wanting.Add((want.Share, u.Id, want.From, want.Need));
        }
        if (_wanting.Count == 0) return;
        // Those worst off go first.
        _wanting.Sort();
        foreach (var (_, id, from, need) in _wanting)
        {
            ref var u = ref State.Units[UnitIndex(id)];
            // A support vehicle others are coming to or waiting at stays.
            if (!HasLeave(u) || IsTender(u.Type) && Customers(id) > 0) continue;
            // Whoever left just now may be the very one it meant to go to.
            ref var tender = ref State.Units[UnitIndex(from)];
            if (!StandsReady(tender, u, need)) continue;
            u.Home = u.Pos;
            SetOff(ref u, tender, need);
            ref var room = ref RoomOf(u);
            room.Away++;
            if (FightsFor(u)) room.ArmedAway++;
        }
    }

    void SetOff(ref Unit u, in Unit tender, SupplyNeed need)
    {
        u.SupplyNeed = need;
        u.SupplyFrom = tender.Id;
        u.SupplySince = State.Tick;
        u.March = 0;
        u.Pace = 0;
        if (!Reached(u, tender) || need == SupplyNeed.Repair && UnderThreat(u.Pos, u, QuietMargin)) DriveTo(ref u, tender);
    }

    bool Reached(in Unit u, in Unit tender)
    {
        float range = Data.Units[tender.Type].Tender!.Range * 0.9f;
        return Vector2.DistanceSquared(u.Pos, tender.Pos) <= range * range;
    }

    void DriveTo(ref Unit u, in Unit tender)
    {
        if (StandBy(u, tender, u.SupplyNeed, QuietMargin, out var at)) Chase(ref u, at);
    }

    /// <summary>One tick of a trip: there, wait, on to the next thing it is short of, and back.</summary>
    void Fetch(ref Unit u)
    {
        if (u.RepairAt != 0) { EndTrip(ref u); return; } // a depot has it now
        if (u.SupplyFrom == 0)
        {
            if (u.Mode != UnitMode.Moving) EndTrip(ref u);
            return;
        }
        int t = UnitIndex(u.SupplyFrom);
        bool there = t >= 0 && StandsReady(State.Units[t], u, u.SupplyNeed);
        float enough = u.SupplyNeed == SupplyNeed.Repair && t >= 0 ? Data.Units[State.Units[t].Type].Tender!.RepairsTo : FilledShare;
        bool done = ShareOf(u, u.SupplyNeed) >= enough;
        if (there && !done)
        {
            ref var tender = ref State.Units[t];
            bool check = (State.Tick + u.Id) % RetryDriveTicks == 0;
            if (check && u.SupplyNeed == SupplyNeed.Repair && UnderThreat(u.Pos, u, 0))
            {
                // The fight has come to it: round to a quiet side, or if there is none left, back into line.
                if (!StandBy(u, tender, u.SupplyNeed, 0, out var at)) GoBack(ref u);
                else if (u.Mode != UnitMode.Moving) Chase(ref u, at);
                return;
            }
            if (Reached(u, tender)) { u.SupplySince = State.Tick; return; }
            if (State.Tick - u.SupplySince > TripSeconds / TickSeconds) { u.SupplyDeclined = true; GoBack(ref u); return; }
            if (check && u.Mode != UnitMode.Moving) DriveTo(ref u, tender);
            return;
        }
        // While it is out of the line anyway, whatever else it is short of.
        if (Wants(u, false) is { } next) SetOff(ref u, State.Units[UnitIndex(next.From)], next.Need);
        else GoBack(ref u);
    }

    void GoBack(ref Unit u)
    {
        u.SupplyFrom = 0;
        u.Mode = UnitMode.Idle;
        if (Vector2.DistanceSquared(u.Pos, u.Home) > ArriveDistance * ArriveDistance) Chase(ref u, u.Home);
    }

    static void EndTrip(ref Unit u)
    {
        u.SupplyNeed = SupplyNeed.None;
        u.SupplyFrom = 0;
    }

    /// <summary>An order comes first. A vehicle taken off its trip isn't sent out again by itself, until its company marches or it
    /// is no longer short; an order that has nothing to do with where it stands clears that again.</summary>
    static void LeaveTrip(ref Unit u)
    {
        if (u.SupplyNeed == SupplyNeed.None) return;
        EndTrip(ref u);
        u.SupplyDeclined = true;
    }
}
