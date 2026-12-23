using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>
/// Repairs (AI_OPPONENT.md, section 7): an engineer to damaged buildings where no enemy is near, a Vehicle Repair Depot
/// once there is work for one, damaged vehicles of idle groups to it, and a badly damaged group made whole before the
/// next attack if that is sooner than new vehicles. It gives the player's own orders and pays what the player pays, and
/// leaves the reserve of steel alone. Field maintenance vehicles are asked for by <see cref="Forces"/>, and once with a
/// group they work by themselves.
/// </summary>
public sealed class Repairs
{
    readonly CommanderState _state;
    readonly SideView _view;
    readonly Orders _orders;
    readonly CommanderLog _log;
    readonly Squads _squads;
    readonly Strength _strength;
    readonly Quartermaster _quartermaster;
    readonly int _steel, _parts;

    public Repairs(CommanderState state, SideView view, Orders orders, CommanderLog log, Squads squads, Strength strength, Quartermaster quartermaster)
    {
        _state = state;
        _view = view;
        _orders = orders;
        _log = log;
        _squads = squads;
        _strength = strength;
        _quartermaster = quartermaster;
        _steel = view.Data.Good("steel");
        _parts = view.Data.Good("parts");
    }

    AiRules.RepairRules Rules => _view.Rules.Repairs;
    ConstructionRules Work => _view.Data.Rules.Construction;
    bool Quiet(long tick) => tick == 0 || _view.SecondsSince(tick) > Work.QuietSeconds;

    public void Think()
    {
        WantDepot();
        KeepReserve();
        Engineers();
        Release();
        HoldGroups();
        SendVehicles();
    }

    // ---- The depot ----

    /// <summary>A Vehicle Repair Depot that works: finished, and joined to a base.</summary>
    Building? Depot() => _view.OwnBuildings.FirstOrDefault(b => b.Complete && b.Hub != null && _view.Data.Buildings[b.Type].Repair != null);

    /// <summary>Whether a depot has enough by it to be worth driving to. One with little left finishes what it has.</summary>
    bool Stocked(Building depot) => Has(depot, _steel) >= Rules.LeastGoods && Has(depot, _parts) >= Rules.LeastGoods;

    /// <summary>What a depot has of a good, or can still draw from its base.</summary>
    float Has(Building depot, int good) => depot.Stock[good] + MathF.Max(0, depot.Hub!.Stock[good] - (good < depot.Hub.Min.Length ? depot.Hub.Min[good] : 0));

    /// <summary>The steel it would take to make a vehicle whole.</summary>
    float Steel(in Unit u) => _view.Data.Units[u.Type].RepairSeconds <= 0 ? 0 : (1 - u.Health) * _view.OwnStats.UnitCosts[u.Type][_steel] * _view.Data.Rules.VehicleRepair.CostShare;

    /// <summary>Asked for after the opening, and only once the damage there is to repair is worth a building.</summary>
    void WantDepot()
    {
        if (_state.OpeningDoneAt == 0) return;
        int type = _view.Data.Building(Rules.Depot);
        if (_view.OwnBuildings.Any(b => b.Type == type)) return;
        float steel = 0;
        foreach (var u in _view.Own) steel += Steel(u);
        if (steel < Rules.DepotFromSteel) return;
        _quartermaster.Ask(new Want { Kind = WantKind.Building, Type = type, Reason = $"its vehicles have damage worth {steel:0} steel" });
    }

    /// <summary>A repair depot draws on its base as a factory does. The minimum set there, as the player would set it, keeps
    /// the reserve out of its reach.</summary>
    void KeepReserve()
    {
        if (Depot() is not { } depot) return;
        float reserve = _view.Rules.Economy.Reserve.GetValueOrDefault("steel");
        var hub = depot.Hub!;
        if (hub.Min.Length <= _steel || hub.Min[_steel] != reserve) _orders.SetMinimum(hub.Id, _steel, reserve);
    }

    // ---- Buildings ----

    bool EnemyNear(Vector2 at) => _view.Contacts.Any(c => _squads.Armed(c.Type) && _view.SecondsSince(c.SeenAt) < Rules.SafeSeconds && Vector2.Distance(c.Pos, at) < Rules.SafeMeters);

    bool Engineer(in Unit u) => _view.Data.Units[u.Type].Role == "engineer";
    static bool Free(in Unit u) => u.BuildJob == 0 && u.Company == 0 && u.RepairAt == 0 && u.Mode == UnitMode.Idle;

    void Engineers()
    {
        int busy = 0;
        foreach (var u in _view.Own.Where(u => Engineer(u) && u.Repairing).ToList())
        {
            var b = _view.OwnBuildings.FirstOrDefault(b => b.Id == u.BuildJob);
            var hub = _view.BaseNear(u.Pos);
            string? why = b == null ? null : EnemyNear(b.Center) ? "the enemy is near"
                // It would go on filling up from what is kept back.
                : hub != null && _quartermaster.Unreserved(hub, _steel) <= 0 && u.Store < (1 - b.Health) * _view.Data.Buildings[b.Type].RepairSteel ? "the steel is wanted for the reserve" : null;
            if (why == null) { busy++; continue; }
            _orders.Move(new[] { u.Id }, _squads.OffRoad(_view.BaseNear(_view.Home)?.Center ?? _view.Home));
            _log.Again($"Leaves the repair of a {_view.Data.Buildings[b!.Type].Name.ToLowerInvariant()}: {why}", b.Center);
        }
        // One that was called away doesn't go back to older work by itself.
        foreach (var u in _view.Own.Where(u => Engineer(u) && Free(u) && u.HeldBefore > 0).ToList())
        {
            var site = _view.OwnBuildings.FirstOrDefault(b => !b.Complete && !_view.Own.Any(o => o.BuildJob == b.Id) && !EnemyNear(b.Center));
            if (site != null ? _orders.AssignBuild(new[] { u.Id }, site.Id) == null : _view.RoadsPlanned > 0 && _orders.AssignRoads(new[] { u.Id }) == null) return;
        }
        if (busy >= Rules.Engineers) return;
        var free = _view.Own.Where(u => Engineer(u) && Free(u)).ToList();
        if (free.Count == 0) return;
        foreach (var b in _view.OwnBuildings.Where(NeedsRepair).OrderBy(b => _view.Data.Buildings[b.Type].Hub == null).ThenBy(b => b.Health).ThenBy(b => b.Id))
        {
            var u = free.MinBy(u => Vector2.DistanceSquared(u.Pos, b.Center));
            // Whatever the repair costs, it takes on a full load where there is one to be had.
            if (_view.BaseNear(u.Pos) is not { } hub || _quartermaster.Unreserved(hub, _steel) < Work.CarrySteel - u.Store) continue;
            if (_orders.AssignBuild(new[] { u.Id }, b.Id) == null)
                _log.Write($"Sends an engineer to repair the {_view.Data.Buildings[b.Type].Name.ToLowerInvariant()}, at {b.Health:P0}", b.Center);
            return;
        }
    }

    /// <summary>Damaged enough to be worth the trip, of a kind that can be repaired (a headquarters can't), and out of the fight.</summary>
    bool NeedsRepair(Building b) => b.Complete && b.Health < Rules.BuildingsBelow && _view.Data.Buildings[b.Type].RepairSteel > 0
        && Quiet(b.LastHit) && !EnemyNear(b.Center) && !_view.Own.Any(u => u.Repairing && u.BuildJob == b.Id);

    // ---- Vehicles ----

    bool Busy(int company) => _state.Operations.Exists(o => o.Kind != OperationKind.Scout && o.Phase < OperationPhase.Done && (o.Company == company || o.Companies.Contains(company)));

    /// <summary>The damaged vehicles of groups with nothing to do go to the depot, wherever they wait: in its base's reach they
    /// would go by themselves, unless an order has taken them off it. Only so many of a group at a time, so that
    /// there is always somebody to meet an attack; all of one that is held for repairs.</summary>
    void SendVehicles()
    {
        if (Depot() is not { } depot || !Stocked(depot) || EnemyNear(depot.Center)) return;
        var going = new List<int>();
        foreach (var group in _view.Rules.Forces.Groups)
        {
            if (Busy(group.Company)) continue;
            var members = _squads.Free(group.Company);
            int away = members.Count(u => u.RepairAt != 0);
            int most = Held(group.Company) ? members.Count : Math.Max(1, (int)(members.Count * Rules.AwayShare));
            foreach (var u in members.Where(u => u.Health < Rules.SendBelow && !Squads.Away(u) && !u.Resupplying && u.Mode == UnitMode.Idle && u.Order == UnitOrder.None
                && u.Salvo == 0 && Quiet(u.LastFight) && _view.Data.Units[u.Type].RepairSeconds > 0).OrderBy(u => u.Health).ThenBy(u => u.Id))
            {
                if (away >= most) break;
                going.Add(u.Id);
                away++;
            }
        }
        if (going.Count > 0 && _orders.SendToRepair(going, depot.Id) == null) _log.Again("Sends damaged vehicles to the repair depot", depot.Center);
    }

    /// <summary>Whether a vehicle is too badly damaged to be sent out while there is a depot that would repair it.</summary>
    public bool First(in Unit u) => u.Health < Rules.FitHealth && Depot() is { } depot && Stocked(depot);

    /// <summary>With nothing left to repair them with, those fit to fight don't stand waiting at the depot.</summary>
    void Release()
    {
        foreach (var depot in _view.OwnBuildings.Where(b => b.Complete && b.Hub != null && _view.Data.Buildings[b.Type].Repair != null))
        {
            if (Has(depot, _steel) >= 1 && Has(depot, _parts) >= 1) continue;
            var waiting = _view.Own.Where(u => u.RepairAt == depot.Id && u.ArrivedAt > 0 && u.Health >= Rules.FitHealth && _view.SecondsSince(u.ArrivedAt) > Rules.ReleaseSeconds)
                .Select(u => u.Id).ToList();
            if (waiting.Count == 0) continue;
            _orders.Stop(waiting);
            _log.Again("The repair depot is out of steel or parts: those fit to fight go back to their groups", depot.Center);
        }
    }

    // ---- Groups ----

    /// <summary>Whether a group is kept back from attacks until it has been repaired.</summary>
    public bool Held(int company) => _state.Mending.Exists(m => m.Company == company && !m.Over);

    /// <summary>How whole a group's fighting vehicles are, each counted for its strength.</summary>
    float Whole(IEnumerable<Unit> units)
    {
        float full = 0, now = 0;
        foreach (var u in units)
        {
            if (!_squads.Armed(u)) continue;
            full += _strength.Full(u.Type);
            now += _strength.Full(u.Type) * u.Health;
        }
        return full <= 0 ? 1 : now / full;
    }

    /// <summary>Whether a force is so badly damaged, and a depot so well placed to do something about it, that it should go
    /// there before it does anything else.</summary>
    public bool ShouldMend(IReadOnlyList<Unit> units, out Building? at, out string why)
    {
        at = null;
        why = "";
        float whole = Whole(units);
        if (whole >= Rules.GroupBelow || Depot() is not { } depot || !Stocked(depot) || !Sooner(units, depot, out why)) return false;
        why = $"it is down to {whole:P0} of its health, and {why}";
        at = depot.Hub;
        return true;
    }

    /// <summary>
    /// Whether the health a force has lost comes back sooner at the depot than as new vehicles from its plants. For each, the
    /// longer of the work itself and the wait for the goods that aren't there yet.
    /// </summary>
    bool Sooner(IReadOnlyList<Unit> units, Building depot, out string why)
    {
        why = "";
        if (_quartermaster.Income is not { } income) return false;
        var repair = _view.Data.Buildings[depot.Type].Repair!;
        var price = new float[_view.Data.Goods.Count];
        float mending = 0, making = 0;
        foreach (var u in units)
        {
            if (!_squads.Armed(u) || _view.Data.Units[u.Type].RepairSeconds <= 0) continue;
            float lost = 1 - u.Health;
            mending += lost * _view.Data.Units[u.Type].RepairSeconds / (repair.Speed * repair.Bays);
            string id = _view.Data.Units[u.Type].Id;
            int plants = _view.OwnBuildings.Count(b => b.Complete && b.Hub != null && _view.Data.Buildings[b.Type].Produces.Contains(id));
            making += plants == 0 ? float.PositiveInfinity : lost * _view.Data.Units[u.Type].BuildSeconds / plants;
            for (int g = 0; g < price.Length; g++) price[g] += lost * _view.OwnStats.UnitCosts[u.Type][g];
        }
        float Wait(int good, float need, float have) => need <= have ? 0 : income.Net(good) <= 0 ? float.PositiveInfinity : (need - have) / income.Net(good) * 60;
        float share = _view.Data.Rules.VehicleRepair.CostShare;
        foreach (int g in new[] { _steel, _parts }) mending = MathF.Max(mending, Wait(g, price[g] * share, Has(depot, g)));
        for (int g = 0; g < price.Length; g++)
            if (price[g] > 0) making = MathF.Max(making, Wait(g, price[g], _view.Stock(g)));
        if (float.IsInfinity(mending) || mending >= making) return false;
        why = $"repairs take {mending:0} s where new vehicles take {(float.IsInfinity(making) ? "goods it doesn't get" : $"{making:0} s")}";
        return true;
    }

    /// <summary>A badly damaged group of the main force stays home until it has been repaired, but never longer than the rules allow.</summary>
    void HoldGroups()
    {
        foreach (var note in _state.Mending.ToArray())
        {
            var members = _squads.Free(note.Company);
            float whole = Whole(members);
            // A note that is over stays while the group is no better, so that it isn't held all over again.
            if (members.Count == 0 || whole >= Rules.GroupReady || note.Over && _view.SecondsSince(note.Since) > Rules.WaitSeconds * 2)
            {
                _state.Mending.Remove(note);
                if (members.Count > 0 && !note.Over) _log.Write($"Group {note.Company} is repaired: {whole:P0} of its health", Squads.Centre(members));
            }
            else if (!note.Over && (_view.SecondsSince(note.Since) > Rules.WaitSeconds || Depot() == null))
            {
                note.Over = true;
                _log.Write($"Group {note.Company} has waited long enough for repairs, at {whole:P0} of its health", Squads.Centre(members));
            }
        }
        foreach (var group in _view.Rules.Forces.Groups.Where(g => g.Purpose == "main"))
        {
            if (Busy(group.Company) || _state.Mending.Exists(m => m.Company == group.Company)) continue;
            var members = _squads.Free(group.Company);
            if (!ShouldMend(members, out _, out string why)) continue;
            _state.Mending.Add(new Mending { Company = group.Company, Since = _view.Tick });
            _log.Write($"Group {group.Company} is repaired before the next attack: {why}", Squads.Centre(members));
        }
    }

    // ---- In the field ----

    /// <summary>A field maintenance vehicle.</summary>
    public bool Mends(int type) => _view.Data.Units[type].Tender is { RepairsTo: > 0 };

    /// <summary>One of a force's field maintenance vehicles that has the goods to work with and isn't off to fetch more, or null.</summary>
    public Unit? FieldRepair(IEnumerable<Unit> force)
    {
        foreach (var u in force)
            if (Mends(u.Type) && u.Route == 0 && !u.Resupplying && !Squads.Away(u) && u.Store >= 1 && u.Store2 >= 1) return u;
        return null;
    }

    /// <summary>Whether a maintenance vehicle has work in hand that an order to move would break off.</summary>
    public bool AtWork(Unit mender) => Mends(mender.Type) && (mender.Serving || _view.Own.Any(u => u.SupplyFrom == mender.Id));
}

/// <summary>A group held back for repairs, and since when. Over: it has waited long enough, and goes as it is.</summary>
public sealed class Mending
{
    public int Company { get; set; }
    public long Since { get; set; }
    public bool Over { get; set; }
}
