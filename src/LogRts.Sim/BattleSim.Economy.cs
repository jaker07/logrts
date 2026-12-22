using System.Numerics;

namespace LogRts.Sim;

// Base networks, construction, power and production. Every headquarters or depot is a hub with one shared stock;
// buildings inside its radius exchange goods with that stock automatically, limited by throughput and storage.
public sealed partial class BattleSim
{
    /// <summary>The buildings each hub serves, in the same order as <see cref="_hubs"/>.</summary>
    List<Building>[] _members = Array.Empty<List<Building>>();

    Building? HubCovering(Vector2 pos, int owner)
    {
        Building? best = null;
        float bestD = float.MaxValue;
        foreach (var hub in _hubs)
        {
            if (hub.Owner != owner || !hub.Complete) continue;
            float d = Vector2.Distance(hub.Center, pos);
            if (d <= Stats.Buildings[hub.Type].HubRadius && d < bestD) { best = hub; bestD = d; }
        }
        return best;
    }

    /// <summary>Works out which hub serves each building. Called whenever the set of buildings changes.</summary>
    void RefreshNetworks()
    {
        _hubs.Clear();
        foreach (var b in State.Buildings)
            if (Def(b).Hub != null) _hubs.Add(b);
        _members = _hubs.Select(_ => new List<Building>()).ToArray();
        foreach (var hub in _hubs) { hub.Capacity = Stats.Buildings[hub.Type].Storage; hub.FuelKept = 0; }
        foreach (var b in State.Buildings)
        {
            if (Def(b).Hub != null) { b.Hub = b; continue; }
            b.Hub = HubCovering(b.Center, b.Owner);
            if (b.Hub == null) continue;
            _members[_hubs.IndexOf(b.Hub)].Add(b);
            if (b.Complete) b.Hub.Capacity += Stats.Buildings[b.Type].Storage;
            if (b.Complete && IsGenerator(b) && Stats.Buildings[b.Type].PowerFuel == _fuel)
                b.Hub.FuelKept += Stats.Buildings[b.Type].FuelPerSecond * Data.Rules.Fuel.GeneratorReserveSeconds;
        }
        BuildingsVersion++;
    }

    bool IsGenerator(Building b) => Stats.Buildings[b.Type].PowerFuel >= 0;

    /// <summary>What vehicles, tankers and trucks may take of a hub's good. Fuel kept for its generators isn't theirs:
    /// otherwise vehicles refuelling at a base drink every drop a refinery makes, the power fails, the refinery slows,
    /// and the base never gets out of it.</summary>
    float Spare(Building hub, int good) => good == _fuel ? MathF.Max(0, hub.Stock[good] - hub.FuelKept) : hub.Stock[good];

    /// <summary>What the player wants kept of a good in a building, 0 if nothing was set.</summary>
    public static float Minimum(Building b, int good) => good < b.Min.Length ? b.Min[good] : 0;

    /// <summary>Sets how much of a good a building keeps back from processing. Zero is no minimum.</summary>
    public string? SetMinimum(int id, int good, float amount, int owner)
    {
        if (FindBuilding(id) is not { } b || b.Owner != owner) return "No such building";
        if (good < 0 || good >= Data.Goods.Count) return "No such good";
        if (b.Min.Length != Data.Goods.Count) b.Min = new float[Data.Goods.Count];
        b.Min[good] = MathF.Max(0, MathF.Floor(amount));
        return null;
    }

    /// <summary>Stops or restarts an extractor or factory. Anything that makes things can be paused.</summary>
    public string? SetPaused(int id, bool paused, int owner)
    {
        if (FindBuilding(id) is not { } b || b.Owner != owner) return "No such building";
        if (!b.Complete || (Stats.Buildings[b.Type].Recipe == null && Def(b).Produces.Count == 0)) return $"{Def(b).Name} makes nothing to pause";
        b.Paused = paused;
        return null;
    }

    static bool CanPay(Building hub, float[] cost, float factor)
    {
        for (int g = 0; g < cost.Length; g++)
            if (cost[g] > 0 && hub.Stock[g] < cost[g] * factor) return false;
        return true;
    }

    static bool Pay(Building hub, float[] cost, float factor = 1)
    {
        if (!CanPay(hub, cost, factor)) return false;
        for (int g = 0; g < cost.Length; g++) hub.Stock[g] -= cost[g] * factor;
        return true;
    }

    bool PayFromNearestHub(Vector2 pos, int owner, float[] cost, float factor = 1)
    {
        Building? best = null;
        float bestD = float.MaxValue;
        foreach (var hub in _hubs)
        {
            if (!IsBase(hub, owner)) continue;
            float d = Vector2.DistanceSquared(hub.Center, pos);
            if (d < bestD && CanPay(hub, cost, factor)) { best = hub; bestD = d; }
        }
        return best != null && Pay(best, cost, factor);
    }

    void TickSupply()
    {
        foreach (var (entry, good, perTick) in _supply)
            entry.Stock[good] = MathF.Min(entry.Capacity, entry.Stock[good] + perTick);
    }

    void TickConstruction()
    {
        bool finished = false;
        foreach (var b in State.Buildings)
        {
            if (b.Complete) continue;
            int builders = Builders(b.Id, b.Owner);
            b.Status = builders > 0 ? BuildingStatus.Constructing : BuildingStatus.WaitingForEngineer;
            b.Progress += builders * TickSeconds / Def(b).BuildSeconds;
            if (b.Progress < 1) continue;
            b.Progress = 1;
            b.Complete = true;
            b.Status = BuildingStatus.Idle;
            finished = true;
        }
        if (finished) RefreshNetworks();
    }

    void TickEconomy()
    {
        for (int h = 0; h < _hubs.Count; h++)
        {
            var hub = _hubs[h];
            if (!hub.Complete) continue;
            var members = _members[h];
            ExchangeGoods(hub, members);
            float power = BalancePower(hub, members);
            foreach (var b in members)
                if (b.Complete) Produce(b, hub, power);
            Produce(hub, hub, 1); // headquarters can build vehicles on its own power
        }
        foreach (var b in State.Buildings)
        {
            if (!b.Complete || b.Hub != null) continue;
            // A remote mine or well runs on its own power and keeps what it makes until it is collected.
            if (IsExtractor(b.Type)) RunRecipe(b, Stats.Buildings[b.Type], 1);
            else { b.Status = BuildingStatus.NoHub; b.Working = false; }
        }
    }

    /// <summary>Moves goods between buildings and the hub's stock within both throughput limits.</summary>
    void ExchangeGoods(Building hub, List<Building> members)
    {
        if (members.Count == 0) return;
        float hubBudget = Stats.Buildings[hub.Type].HubThroughput * TickSeconds;
        float cycles = Data.Rules.BufferCycles;
        // Start with a different building each tick so a busy hub shares its throughput fairly.
        int offset = (int)(State.Tick % members.Count);
        for (int pass = 0; pass < 2; pass++) // generators first, so a fuel shortage never starves the power that would fix it
            for (int k = 0; k < members.Count; k++)
            {
                var b = members[(k + offset) % members.Count];
                if (!b.Complete || IsGenerator(b) != (pass == 0)) continue;
                ref readonly var s = ref Stats.Buildings[b.Type];
                float budget = s.Throughput * TickSeconds;
                if (s.PowerFuel >= 0) Pull(s.PowerFuel, s.FuelPerSecond * 60);
                // A repair depot keeps steel and parts by, as a factory keeps its inputs.
                // The emptiest first, so that one good doesn't take all the throughput while the other waits.
                if (Data.Buildings[b.Type].Repair is { } repair)
                    foreach (var (id, amount) in repair.Keeps.OrderBy(k => b.Stock[Data.Good(k.Key)] / k.Value))
                        Pull(Data.Good(id), amount, Minimum(hub, Data.Good(id)));
                if (s.Recipe == null) continue;
                for (int g = 0; g < b.Stock.Length; g++)
                {
                    if (s.Outputs[g] > 0)
                    {
                        float move = MathF.Min(MathF.Min(b.Stock[g], hub.Capacity - hub.Stock[g]), MathF.Min(budget, hubBudget));
                        if (move <= 0) continue;
                        b.Stock[g] -= move; hub.Stock[g] += move; budget -= move; hubBudget -= move;
                    }
                    else if (s.Inputs[g] > 0 && !b.Paused) Pull(g, s.Inputs[g] * cycles, Minimum(hub, g));
                }

                // What the hub keeps back stays there: only a generator's fuel is exempt, since the power must not fail.
                void Pull(int g, float target, float keep = 0)
                {
                    float move = MathF.Min(MathF.Min(target - b.Stock[g], hub.Stock[g] - keep), MathF.Min(budget, hubBudget));
                    if (move <= 0) return;
                    b.Stock[g] += move; hub.Stock[g] -= move; budget -= move; hubBudget -= move;
                }
            }
    }

    /// <summary>Runs the generators and returns the share of demand that is met, 0..1.</summary>
    float BalancePower(Building hub, List<Building> members)
    {
        float builtIn = Stats.Buildings[hub.Type].PowerOutput, generated = 0, demand = 0;
        foreach (var b in members)
        {
            if (!b.Complete) continue;
            ref readonly var s = ref Stats.Buildings[b.Type];
            if (b.Working && !b.Paused) demand += s.PowerUse;
            if (s.PowerOutput <= 0) continue;
            if (s.PowerFuel < 0) builtIn += s.PowerOutput;
            else if (b.Stock[s.PowerFuel] > 0) generated += s.PowerOutput;
        }
        float load = generated > 0 ? Math.Clamp((demand - builtIn) / generated, 0, 1) : 0;
        foreach (var b in members)
        {
            ref readonly var s = ref Stats.Buildings[b.Type];
            if (!b.Complete || s.PowerFuel < 0) continue;
            bool fueled = b.Stock[s.PowerFuel] > 0;
            b.Status = !fueled ? BuildingStatus.NoFuel : load > 0 ? BuildingStatus.Working : BuildingStatus.Idle;
            if (fueled) b.Stock[s.PowerFuel] = MathF.Max(0, b.Stock[s.PowerFuel] - s.FuelPerSecond * load * TickSeconds);
        }
        hub.PowerSupply = builtIn + generated;
        hub.PowerDemand = demand;
        return demand <= 0 ? 1 : MathF.Min(1, hub.PowerSupply / demand);
    }

    void Produce(Building b, Building hub, float power)
    {
        ref readonly var s = ref Stats.Buildings[b.Type];
        if (s.Recipe != null) RunRecipe(b, s, power);
        else if (Def(b).Produces.Count > 0) RunUnitQueue(b, hub, s, power);
    }

    void RunRecipe(Building b, in ResolvedStats.BuildingStats s, float power)
    {
        var recipe = s.Recipe!;
        if (b.Paused) { b.Status = BuildingStatus.Paused; return; }
        float efficiency = 1;
        if (recipe.Deposit != null)
        {
            efficiency = DepositShare(b);
            if (efficiency <= 0) { b.Working = false; b.Status = BuildingStatus.DepositEmpty; return; }
        }
        if (!b.Working)
        {
            bool inputs = true, room = false;
            for (int g = 0; g < b.Stock.Length; g++)
            {
                if (s.Inputs[g] > b.Stock[g] + 1e-4f) inputs = false;
                // Its own minimum too: a cycle may not start if it would take the good below it.
                if (s.Inputs[g] > 0 && b.Stock[g] - s.Inputs[g] < Minimum(b, g) - 1e-4f) inputs = false;
                // One output with room is enough: a full chemicals tank must not stop fuel production.
                if (s.Outputs[g] > 0 && b.Stock[g] + s.Outputs[g] <= OutputRoom(b, s.Outputs[g]) + 1e-3f) room = true;
            }
            if (!room) { b.Status = BuildingStatus.OutputFull; return; }
            if (!inputs) { b.Status = BuildingStatus.MissingInputs; return; }
            for (int g = 0; g < b.Stock.Length; g++) b.Stock[g] = MathF.Max(0, b.Stock[g] - s.Inputs[g]);
            b.Working = true;
            b.RecipeProgress = 0;
        }
        b.Status = power < 0.05f ? BuildingStatus.NoPower : BuildingStatus.Working;
        b.RecipeProgress += TickSeconds / recipe.Seconds * s.ProductionSpeed * efficiency * power;
        if (b.RecipeProgress < 1) return;
        b.Working = false;
        b.RecipeProgress = 0;
        for (int g = 0; g < b.Stock.Length; g++)
        {
            if (s.Outputs[g] <= 0) continue;
            float made = recipe.Deposit != null ? Extract(b, g, s.Outputs[g]) : s.Outputs[g];
            b.Stock[g] = MathF.Min(b.Stock[g] + made, MathF.Max(b.Stock[g], OutputRoom(b, s.Outputs[g])));
        }
    }

    /// <summary>How much of an output a building holds: a remote site, enough to be worth a truck's trip.</summary>
    float OutputRoom(Building b, float perCycle) =>
        MathF.Max(perCycle * Data.Rules.BufferCycles, b.Hub == null ? Data.Rules.RemoteStorage : 0);

    /// <summary>Share of a mine's footprint that still has ore under it.</summary>
    public float DepositShare(Building b)
    {
        int good = Data.Good(Data.Recipe(Def(b).Recipe!).Deposit!) + 1, cells = 0;
        for (int z = b.Z; z < b.Z + b.H; z++)
            for (int x = b.X; x < b.X + b.W; x++)
            {
                int i = Map.Index(x, z);
                if (Map.DepositGood[i] == good && Map.DepositAmount[i] > 0) cells++;
            }
        return cells / (float)(b.W * b.H);
    }

    float Extract(Building b, int good, float amount)
    {
        float left = amount;
        for (int z = b.Z; z < b.Z + b.H && left > 0; z++)
            for (int x = b.X; x < b.X + b.W && left > 0; x++)
            {
                int i = Map.Index(x, z);
                if (Map.DepositGood[i] != good + 1) continue;
                float take = MathF.Min(left, Map.DepositAmount[i]);
                Map.DepositAmount[i] -= take;
                left -= take;
            }
        return amount - left;
    }

    public string? QueueUnit(int buildingId, int unitType, int owner)
    {
        if (FindBuilding(buildingId) is not { } b || b.Owner != owner || !b.Complete) return "That building isn't ready";
        if (!Def(b).Produces.Contains(Data.Units[unitType].Id)) return $"{Def(b).Name} can't build that";
        if (b.Queue.Count >= 20) return "The build queue is full";
        if (b.Hub == null) return "Not connected to a base";
        if (Shortfall(b.Hub, Stats.UnitCosts[unitType]) is { } lack) return lack;
        Pay(b.Hub, Stats.UnitCosts[unitType]);
        b.Queue.Add(unitType);
        return null;
    }

    void RunUnitQueue(Building b, Building hub, in ResolvedStats.BuildingStats s, float power)
    {
        if (b.Paused) { b.Status = BuildingStatus.Paused; return; }
        if (b.Queue.Count == 0) { b.Working = false; b.Status = BuildingStatus.Idle; return; }
        int type = b.Queue[0];
        b.Working = true;
        b.Status = power < 0.05f ? BuildingStatus.NoPower : BuildingStatus.Working;
        b.QueueProgress += TickSeconds / Data.Units[type].BuildSeconds * s.ProductionSpeed * power;
        if (b.QueueProgress < 1) return;
        b.Queue.RemoveAt(0);
        b.QueueProgress = 0;
        int unit;
        if (Stats.Units[type].IsTruck) unit = AddDockedTruck(type, b.Owner, hub);
        else
        {
            int cell = Map.Nearest(Map.Index(b.X + b.W / 2, b.Z + b.H / 2), 20, Map.Passable);
            unit = AddUnit(type, b.Owner, cell >= 0 ? Map.Center(cell) : b.Center, 0);
        }
        // A new vehicle's first tank comes out of the base's stock, not from nowhere.
        ref var u = ref State.Units[unit];
        // A tender's load is taken on from the stock too, once it is on the map.
        u.Store = u.Store2 = 0;
        if (BurnsFuel(u))
        {
            u.Fuel = 0;
            Refuel(ref u, hub, float.MaxValue);
        }
        if (UsesAmmo(u))
        {
            u.Ammo = 0;
            Rearm(ref u, hub, float.MaxValue);
        }
        if (IsLauncher(u))
        {
            u.Drones = 0;
            LoadDrones(ref u, hub, float.MaxValue);
        }
    }
}
