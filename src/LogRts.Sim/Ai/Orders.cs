using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>
/// The commander's only way to change anything: the same order methods the player's interface uses, with the owner
/// filled in. Each returns the simulation's own error text, or null, and refusals go in the log.
/// Moves, attack-moves and attacks need a path worked out, so only so many go out in a stretch of ticks; the rest
/// wait their turn. For those null means "given or waiting", and a later refusal only shows in the log.
/// </summary>
public sealed class Orders
{
    readonly BattleSim _sim;
    readonly CommanderState _state;
    readonly CommanderLog _log;

    public Orders(BattleSim sim, CommanderState state, CommanderLog log) { _sim = sim; _state = state; _log = log; }

    int Owner => _state.Owner;

    string? Try(string what, string? error, Vector2? at = null)
    {
        if (error != null) _log.Refusal($"Refused: {what}: {error}", at);
        return error;
    }

    string Building(int type) => _sim.Data.Buildings[type].Name.ToLowerInvariant();
    string Unit(int type) => _sim.Data.Units[type].Name.ToLowerInvariant();

    // ---- Building (Quartermaster, Logistics) ----

    /// <summary>X and Z are the lowest corner of the footprint.</summary>
    public string? PlaceBuilding(int type, int x, int z) =>
        Try($"build: {Building(type)}", _sim.PlaceBuilding(type, x, z, Owner), new Vector2(x, z) * MapState.CellSize);
    public string? Demolish(int building) => Try("demolish", _sim.Demolish(building, Owner));
    public string? QueueUnit(int building, int type) => Try($"make: {Unit(type)}", _sim.QueueUnit(building, type, Owner));
    public string? CancelQueued(int building, int index) => Try("cancel a vehicle", _sim.CancelQueued(building, index, Owner));
    /// <summary>The permanent bridges on its way are ordered with it.</summary>
    public string? BuildRoad(int from, int to) => Try("build a road", _sim.BuildRoad(from, to, Owner, bridges: true), _sim.Map.Center(to));
    /// <summary>A pontoon bridge from one bank to the other.</summary>
    public string? LayPontoon(int from, int to) => Try("lay a pontoon bridge", _sim.BuildBridge(BridgeKind.Pontoon, from, to, Owner), _sim.Map.Center(from));
    /// <summary>All that was paid comes back. The road beyond a permanent one is called off with it.</summary>
    public void CancelBridge(int id) => _sim.CancelBridge(id, Owner);
    public void CancelRoads() => _sim.CancelRoads(Owner);
    /// <summary>Sends engineers to a site, or to a damaged building or bridge. Free ones go to sites and roads by themselves.</summary>
    public string? AssignBuild(IReadOnlyList<int> engineers, int target) => Try("send engineers", _sim.AssignBuild(engineers, target, Owner));
    public string? AssignRoads(IReadOnlyList<int> engineers) => Try("send engineers to the road", _sim.AssignRoads(engineers, Owner));

    /// <summary>Sends damaged vehicles to a Vehicle Repair Depot.</summary>
    public string? SendToRepair(IReadOnlyList<int> units, int depot)
    {
        Forget(units);
        return Try("send vehicles to be repaired", _sim.SendToRepair(units, depot, Owner));
    }
    /// <summary>How much of a good a base keeps back from the buildings that draw on it.</summary>
    public string? SetMinimum(int building, int good, float amount) => Try("keep goods back", _sim.SetMinimum(building, good, amount, Owner));

    // ---- Convoys (Logistics) ----

    public string? CreateRoute(int from, int to, int good, int trucks) =>
        Try($"carry {_sim.Data.Goods[good].Name.ToLowerInvariant()}", _sim.CreateRoute(from, to, good, trucks, Owner));
    public void SetRouteTrucks(int route, int trucks) => _sim.SetRouteTrucks(route, trucks, Owner);
    public void DeleteRoute(int route) => _sim.DeleteRoute(route, Owner);
    public string? SetDesign(int route, int type, int count) => Try("design a convoy", _sim.SetDesign(route, type, count, Owner));
    public string? AddConvoy(int route) => Try("add a convoy", _sim.AddConvoy(route, Owner));
    public void RemoveConvoy(int route) => _sim.RemoveConvoy(route, Owner);

    // ---- The rescue (RescueRule) ----

    public string? Rescue(int good, float amount) => Try("rescue", _sim.GrantRescue(Owner, good, amount));

    // ---- Groups (Scouts and the operation handlers) ----

    public string? FormCompany(int number, IReadOnlyList<int> units) =>
        Try($"form company {number}", _sim.FormCompany(number, units, Owner) ? null : "None of them can join");
    /// <summary>A vehicle that joins a group drives to it by itself. While the group is out on a raid or an assault it is told to stay
    /// where it is instead: it would cross the map alone, and joins the others when they are back.</summary>
    public string? JoinCompany(int unit, int number)
    {
        var error = Try($"join group {number}", _sim.JoinCompany(unit, number, Owner));
        if (error == null && Out(number) && _sim.State.Units[_sim.UnitIndex(unit)].Joining != JoinPhase.None) Stop(new[] { unit });
        return error;
    }

    bool Out(int company) => _state.Operations.Exists(o => o.Kind is OperationKind.Raid or OperationKind.Assault
        && o.Phase is > OperationPhase.Gather and < OperationPhase.Done && (o.Company == company || o.Companies.Contains(company)));
    public void Disband(int number) => _sim.Disband(number, Owner);
    public void LeaveCompany(int unit) => _sim.RemoveFromCompany(unit, Owner);

    /// <summary>Sends a salvo of drones against whatever is near a point.</summary>
    public string? Strike(IReadOnlyList<int> launchers, Vector2 area)
    {
        Forget(launchers);
        return Try("launch drones", _sim.LaunchStrike(launchers, area, Owner), area);
    }

    public void Stop(IReadOnlyList<int> units)
    {
        Forget(units);
        _sim.StopUnits(units, Owner);
    }

    /// <summary>Has a jammer or command post stop transmitting, or start again.</summary>
    public string? SetSilent(int unit, bool silent) => Try("silent mode", _sim.SetSilent(new[] { unit }, silent, Owner));

    /// <summary>All of them go as one body, whatever groups they are from, in a formation that suits what they are sent for.</summary>
    public string? Move(IReadOnlyList<int> units, Vector2 to, Formation shape = Formation.Block, Vector2 facing = default) => Give(GroupOrderKind.Move, units, to, 0, shape, facing);
    /// <summary>Moves, stopping to fight whatever is met on the way.</summary>
    public string? AttackMove(IReadOnlyList<int> units, Vector2 to, Formation shape = Formation.Block, Vector2 facing = default) =>
        Give(GroupOrderKind.AttackMove, units, to, 0, shape, facing);
    /// <summary>Goes after one enemy unit, building or bridge.</summary>
    public string? Attack(IReadOnlyList<int> units, int target) => Give(GroupOrderKind.Attack, units, default, target);

    string? Give(GroupOrderKind kind, IReadOnlyList<int> units, Vector2 to, int target, Formation shape = Formation.Block, Vector2 facing = default)
    {
        if (units.Count == 0) return null; // everyone it was for is at repairs
        var order = new GroupOrder { Kind = kind, Units = units.ToList(), To = to, Target = target, Shape = shape, Facing = facing, Part = _log.Part };
        Forget(units);
        if (_state.Waiting.Count == 0 && MaySend()) return Send(order);
        _state.Waiting.Add(order);
        return null;
    }

    /// <summary>A new order to a vehicle takes the place of one still waiting.</summary>
    void Forget(IReadOnlyList<int> units)
    {
        foreach (var w in _state.Waiting) w.Units.RemoveAll(units.Contains);
        _state.Waiting.RemoveAll(w => w.Units.Count == 0);
    }

    bool MaySend()
    {
        var rules = _sim.Data.AiRules.Orders;
        _state.Sent.RemoveAll(t => t <= _sim.State.Tick - rules.WithinTicks);
        return _state.Sent.Count < rules.Groups;
    }

    string? Send(GroupOrder order)
    {
        _state.Sent.Add(_sim.State.Tick);
        string now = _log.Part;
        _log.Part = order.Part;
        // One that is sent somewhere by itself stays in the formation of its group.
        var how = order.Units.Count > 1 ? new Placement(order.Facing, 1, order.Shape, Whole: true) : default;
        var error = order.Kind switch
        {
            GroupOrderKind.Move => Try("move", _sim.MoveUnits(order.Units, order.To, Owner, how), order.To),
            GroupOrderKind.AttackMove => Try("advance", _sim.AttackMove(order.Units, order.To, Owner, how), order.To),
            _ => Try("attack", _sim.Attack(order.Units, order.Target, Owner)),
        };
        _log.Part = now;
        return error;
    }

    /// <summary>Sends what has been waiting, as far as it may. Called by the commander every tick.</summary>
    internal void SendWaiting()
    {
        while (_state.Waiting.Count > 0 && MaySend())
        {
            var next = _state.Waiting[0];
            _state.Waiting.RemoveAt(0);
            Send(next);
        }
    }
}
