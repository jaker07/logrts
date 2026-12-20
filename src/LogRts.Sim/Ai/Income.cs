using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>
/// What each good gains and loses a minute, over the whole side. Worked out from the definitions, so it stays right
/// when those change: buildings at work and how far their power, deposits and inputs let them, what home sends as
/// far as trucks collect it, and what buildings going up will use. Goods are counted as one store; moving them
/// between bases is for task 3.6's Logistics. What vehicles burn and shoot isn't in it.
/// </summary>
public sealed class Income
{
    readonly SideView _view;
    readonly Dictionary<int, (float Share, int Short)> _work = new();

    /// <summary>Per good, per minute.</summary>
    public float[] Gain { get; }
    public float[] Loss { get; }
    public float Net(int good) => Gain[good] - Loss[good];

    /// <summary>How much of its full output a building manages, 0..1, and the good that holds it back, or -1.</summary>
    public (float Share, int Short) Work(Building b) => _work.GetValueOrDefault(b.Id, (0, -1));

    public Income(SideView view)
    {
        _view = view;
        int goods = view.Data.Goods.Count;
        Gain = new float[goods];
        Loss = new float[goods];
        var makers = view.OwnBuildings.Where(b => b.Complete && view.Stats.Buildings[b.Type].Recipe != null).ToList();
        var possible = makers.Select(Possible).ToArray();
        var share = (float[])possible.Clone();
        var limit = new int[makers.Count];
        var home = FromHome();

        // What one building makes feeds the next: go round until that has settled, at most once for each in a chain.
        for (int round = 0; round <= makers.Count; round++)
        {
            Array.Clear(Gain);
            for (int g = 0; g < goods; g++) Gain[g] = home[g];
            var wanted = new float[goods];
            for (int i = 0; i < makers.Count; i++)
            {
                Add(Gain, Stats(makers[i]).Outputs, PerMinute(makers[i]) * share[i]);
                Add(wanted, Stats(makers[i]).Inputs, PerMinute(makers[i]) * possible[i]);
            }
            bool settled = true;
            for (int i = 0; i < makers.Count; i++)
            {
                float most = possible[i];
                limit[i] = -1;
                var inputs = Stats(makers[i]).Inputs;
                for (int g = 0; g < goods; g++)
                {
                    if (inputs[g] <= 0 || wanted[g] <= 0) continue;
                    // What is in store counts as coming in over the time a good may take to collect.
                    float fed = (Gain[g] + view.Stock(g) * 60 / view.Rules.Economy.CollectSeconds) / wanted[g] * possible[i];
                    if (fed >= most) continue;
                    most = fed;
                    limit[i] = g;
                }
                settled &= MathF.Abs(most - share[i]) < 1e-3f;
                share[i] = most;
            }
            if (settled) break;
        }
        for (int i = 0; i < makers.Count; i++)
        {
            _work[makers[i].Id] = (share[i], limit[i]);
            Add(Loss, Stats(makers[i]).Inputs, PerMinute(makers[i]) * share[i]);
        }
        // Planned: whoever is still being built will want its inputs.
        foreach (var b in view.OwnBuildings)
            if (!b.Complete && Stats(b).Recipe != null) Add(Loss, Stats(b).Inputs, PerMinute(b));
        foreach (var hub in view.Bases)
        {
            var power = new Power(view, hub);
            if (power.Generated <= 0) continue;
            float load = Math.Clamp((power.Use - power.BuiltIn) / power.Generated, 0, 1);
            foreach (var b in view.OwnBuildings)
                if (b.Complete && b.Hub == hub && Stats(b).PowerFuel >= 0) Loss[Stats(b).PowerFuel] += Stats(b).FuelPerSecond * 60 * load;
        }
    }

    ref readonly ResolvedStats.BuildingStats Stats(Building b) => ref _view.Stats.Buildings[b.Type];

    /// <summary>Times a minute it goes through its recipe at full speed.</summary>
    float PerMinute(Building b) => 60 / Stats(b).Recipe!.Seconds * Stats(b).ProductionSpeed;

    static void Add(float[] to, float[] amounts, float times)
    {
        for (int g = 0; g < to.Length; g++) to[g] += amounts[g] * times;
    }

    /// <summary>The share of its full speed that its power and its deposit allow, and for a remote site its trucks.</summary>
    float Possible(Building b)
    {
        float most = Stats(b).Recipe!.Deposit != null ? _view.DepositShare(b) : 1;
        if (b.Hub != null)
        {
            var power = new Power(_view, b.Hub);
            return power.Use <= 0 ? most : most * MathF.Min(1, power.Supply / power.Use);
        }
        int good = Array.FindIndex(Stats(b).Outputs, o => o > 0);
        float made = Stats(b).Outputs[good] * PerMinute(b);
        return MathF.Min(most, _view.OwnRoutes.Where(r => r.From == b.Id).Sum(Hauled) / made);
    }

    /// <summary>What home sends, as far as there are trucks on a route to bring it in.</summary>
    float[] FromHome()
    {
        var come = new float[Gain.Length];
        foreach (var line in _view.Supply)
            come[line.Good] += MathF.Min(line.PerMinute, _view.OwnRoutes.Where(r => r.From == line.Entry.Id && r.Good == line.Good).Sum(Hauled));
        return come;
    }

    /// <summary>What a route's trucks can carry in a minute, going there and back in a straight line.</summary>
    float Hauled(ConvoyRoute route)
    {
        var from = _view.OwnBuildings.FirstOrDefault(b => b.Id == route.From);
        var to = _view.OwnBuildings.FirstOrDefault(b => b.Id == route.To);
        if (from == null || to == null || route.Status == RouteStatus.NoRoad) return 0;
        float carried = 0, meters = Vector2.Distance(from.Center, to.Center) * 2;
        foreach (var u in _view.Own)
        {
            if (u.Route != route.Id) continue;
            float load = _view.Stats.Units[u.Type].IsTruck ? _view.Stats.Units[u.Type].Cargo : _view.Data.Units[u.Type].Haul;
            if (load > 0) carried += load * 60 / (meters / _view.Stats.Units[u.Type].Speed + 2 * load / _view.Data.Rules.TruckLoadPerSecond);
        }
        return carried;
    }
}
