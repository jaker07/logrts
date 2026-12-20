using System.Numerics;

namespace LogRts.Sim;

/// <summary>Keeps a stress-test battle busy: every truck on a convoy route and all combat units constantly on the move.</summary>
public sealed class StressDriver
{
    const int GroupSize = 40, GroupTicks = 300;

    readonly BattleSim _sim;
    readonly Rng _rng = new(1);
    readonly List<List<int>> _groups = new();

    public StressDriver(BattleSim sim)
    {
        _sim = sim;
        sim.NoDeaths = true;
        sim.FullCoverage = true;
        var hq = sim.Hubs.First(h => sim.Def(h).Id == "headquarters");
        var entries = sim.Hubs.Where(h => h.EntryPoint != null).ToList();
        var goods = new[] { "steel", "fuel", "parts" };
        int trucks = sim.CountTrucks(Owners.Player, _ => true), routes = 3;
        for (int i = 0; i < routes; i++)
        {
            var supply = sim.State.Setup.StrategicSupply[i];
            int from = entries.First(e => e.EntryPoint == supply.EntryPoint).Id;
            sim.CreateRoute(from, hq.Id, sim.Data.Good(goods[i]), trucks / routes, Owners.Player);
        }
        foreach (int owner in new[] { Owners.Player, Owners.Enemy })
        {
            var ids = new List<int>();
            for (int i = 0; i < sim.State.UnitCount; i++)
            {
                ref var u = ref sim.State.Units[i];
                if (u.Owner == owner && !sim.Stats.Units[u.Type].IsTruck) ids.Add(u.Id);
            }
            _groups.AddRange(ids.Chunk(GroupSize).Select(c => c.ToList()));
        }
    }

    /// <summary>Call once before each tick.</summary>
    public void Update()
    {
        // The headquarters would fill up and idle the convoys, so spend what arrives.
        var hq = _sim.Hubs.First(h => _sim.Def(h).Id == "headquarters");
        for (int g = 0; g < hq.Stock.Length; g++) hq.Stock[g] = MathF.Min(hq.Stock[g], hq.Capacity * 0.5f);

        // Tanks and racks are kept full: a crawling or silent army would be an easier load than a fighting one.
        for (int i = 0; i < _sim.State.UnitCount; i++)
        {
            ref var u = ref _sim.State.Units[i];
            u.Fuel = _sim.Stats.Units[u.Type].FuelCapacity;
            u.Ammo = _sim.Stats.Units[u.Type].AmmoCapacity;
        }

        // A full sky of drones, on top of the units.
        int launcher = _sim.Data.Unit("drone_launcher");
        float map = _sim.Map.WorldSize;
        for (int n = 0; n < 4 && _sim.State.Drones.Count < _sim.Data.Rules.MaxDrones; n++)
            _sim.Launch(launcher, n % 2 == 0 ? Owners.Player : Owners.Enemy,
                new Vector2(_rng.Range(0.3f, 0.7f) * map, _rng.Range(0.3f, 0.7f) * map), new Vector2(_rng.Range(0.35f, 0.65f) * map, _rng.Range(0.35f, 0.65f) * map));

        // Orders are staggered so groups don't all ask for a path at once, as with real play.
        for (int i = 0; i < _groups.Count; i++)
        {
            if ((_sim.State.Tick + i * GroupTicks / _groups.Count) % GroupTicks != 0 && _sim.State.Tick != 0) continue;
            var group = _groups[i];
            int owner = _sim.State.Units[_sim.UnitIndex(group[0])].Owner;
            float size = _sim.Map.WorldSize;
            _sim.AttackMove(group, new Vector2(_rng.Range(0.35f, 0.65f) * size, _rng.Range(0.35f, 0.65f) * size), owner);
        }
    }
}
