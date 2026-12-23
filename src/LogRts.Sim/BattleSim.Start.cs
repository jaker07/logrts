using System.Numerics;
using LogRts.Sim.Ai;

namespace LogRts.Sim;

// How a battle begins: the map, what stands on it and who arrives, all from the battle setup.
public sealed partial class BattleSim
{
    /// <summary>Starts a battle from a battle setup.</summary>
    public static BattleSim New(GameData data, BattleSetup setup)
    {
        RollSupply(data, setup);
        var map = MapGenerator.Generate(setup.Region, data);
        var state = new BattleState { Setup = setup, Map = map, Rng = new Rng((ulong)setup.Region.Seed) };
        if (setup.Commanders.Select(c => c.Owner).Distinct().Count(Sides.Contains) != setup.Commanders.Count) throw new InvalidDataException("Each commander needs a side of its own");
        state.Commanders = setup.Commanders.Select(c => CommanderState.New(c, data, setup.Region.Seed)).ToList();

        int AddStarting(string type, int cx, int cz, string? entry, int owner = Owners.Player)
        {
            var def = data.Buildings[data.Building(type)];
            var b = new Building
            {
                Id = state.NextId++, Type = data.Building(type), Owner = owner,
                X = cx - def.Size[0] / 2, Z = cz - def.Size[1] / 2, W = def.Size[0], H = def.Size[1],
                Paid = true, Complete = true, Progress = 1, Stock = new float[data.Goods.Count], EntryPoint = entry,
            };
            map.Level(b.X, b.Z, b.W, b.H);
            for (int z = b.Z; z < b.Z + b.H; z++)
                for (int x = b.X; x < b.X + b.W; x++) map.Occupant[map.Index(x, z)] = b.Id;
            state.Buildings.Add(b);
            return b.Id;
        }

        // The player's headquarters is put up first: it is the first hub.
        AddStarting("headquarters", map.StartX, map.StartZ, null);
        state.Buildings[^1].Stock = StartingGoods(data, setup, Owners.Player);
        state.EnemyHeadquarters = setup.EqualSides && setup.Region.Layout == "even";
        if (state.EnemyHeadquarters)
        {
            AddStarting("headquarters", map.EnemyX, map.EnemyZ, null, Owners.Enemy);
            state.Buildings[^1].Stock = StartingGoods(data, setup, Owners.Enemy);
        }
        foreach (var e in map.EntryPoints) AddStarting("entry_point", e.X, e.Z, e.Id, e.Owner);
        // Structures with a place of their own first, then the roads of before: what has to be searched for goes round them.
        state.Structures = setup.Structures.Select(_ => new PlacedStructure()).ToList();
        void Place(int k, int x0, int z0)
        {
            var spec = setup.Structures[k];
            var def = data.Buildings[data.Building(spec.Type)];
            int id = AddStarting(spec.Type, x0 + def.Size[0] / 2, z0 + def.Size[1] / 2, null, spec.Owner);
            state.Buildings[^1].Health = Math.Clamp(spec.Health, 0.05f, 1);
            state.Structures[k] = new PlacedStructure { Id = id, X = x0, Z = z0 };
        }
        for (int k = 0; k < setup.Structures.Count; k++)
        {
            if (setup.Structures[k] is not { X: { } x0, Z: { } z0 } spec) continue;
            var def = data.Buildings[data.Building(spec.Type)];
            for (int z = z0; z < z0 + def.Size[1]; z++)
                for (int x = x0; x < x0 + def.Size[0]; x++)
                    if (!map.InBounds(x, z) || map.Occupant[map.Index(x, z)] != 0 || map.Blocked[map.Index(x, z)] != 0)
                        throw new InvalidDataException($"The {def.Name} '{spec.Tag}' can't stand at {x0}, {z0}");
            Place(k, x0, z0);
        }
        var roads = setup.Roads.Where(c => map.InBounds(c.X, c.Z)).Select(c => map.Index(c.X, c.Z))
            .Where(c => map.Occupant[c] == 0 && map.Blocked[c] == 0 && map.RoadCells[c] == 0).ToList();
        foreach (int cell in roads) map.SetRoad(cell, RoadKind.Built);

        var sim = new BattleSim(data, state);
        // A point on the line from the headquarters (0) to the enemy's corner (1), or off to one side of it.
        Vector2 Along(float at, float side)
        {
            var home = map.Center(map.Index(map.StartX, map.StartZ));
            var line = map.Center(map.Index(map.EnemyX, map.EnemyZ)) - home;
            var p = home + line * at + new Vector2(-line.Y, line.X) * side;
            return Vector2.Clamp(p, new Vector2(64), new Vector2(map.WorldSize - 64));
        }
        // Outposts and their guards only go where the base can get to them.
        var reach = new FlowField();
        reach.Build(map, map.Nearest(map.CellAt(map.Center(map.Index(map.StartX, map.StartZ))), 12, map.Passable));
        // The nearest free spot to a point with room around it for a building.
        int Spot(string type, float at, float side)
        {
            var def = data.Buildings[data.Building(type)];
            int w = def.Size[0], h = def.Size[1];
            bool Free(int cell)
            {
                int x0 = cell % map.Size - w / 2, z0 = cell / map.Size - h / 2;
                if (!reach.Reaches(cell)) return false;
                for (int z = z0 - 1; z <= z0 + h; z++)
                    for (int x = x0 - 1; x <= x0 + w; x++)
                        if (!map.InBounds(x, z) || !map.Passable(map.Index(x, z)) || map.RoadCells[map.Index(x, z)] != 0) return false;
                return true;
            }
            int spot = map.Nearest(map.CellAt(Along(at, side)), 60, Free);
            return spot >= 0 ? spot : throw new InvalidDataException($"No room on the map for the {def.Name}");
        }
        foreach (var spec in setup.Buildings)
        {
            int spot = Spot(spec.Type, spec.At, spec.Side);
            AddStarting(spec.Type, spot % map.Size, spot / map.Size, null, spec.Owner);
            map.RebuildCosts();
        }
        for (int k = 0; k < setup.Structures.Count; k++)
        {
            var spec = setup.Structures[k];
            if (spec.X != null && spec.Z != null) continue;
            int spot = Spot(spec.Type, spec.At, spec.Side);
            var def = data.Buildings[data.Building(spec.Type)];
            Place(k, spot % map.Size - def.Size[0] / 2, spot / map.Size - def.Size[1] / 2);
            map.RebuildCosts();
        }
        // The buildings above are new to the simulation made earlier.
        if (setup.Buildings.Count > 0 || setup.Structures.Count > 0) sim = new BattleSim(data, state);
        foreach (int cell in roads) sim.LearnRoad(cell, Owners.Player);
        // What a campaign sends may come damaged, or short of supplies.
        void Arrive(int unit, ForceSpec as_)
        {
            ref var u = ref state.Units[unit];
            u.Health = Math.Clamp(as_.Health, 0.05f, 1);
            u.Fuel *= Math.Clamp(as_.Fuel, 0.25f, 1); // enough to get somewhere
            u.Ammo *= Math.Clamp(as_.Ammunition, 0, 1);
            u.Drones *= Math.Clamp(as_.Ammunition, 0, 1);
        }
        foreach (var group in setup.Forces.GroupBy(f => (f.Owner, At: f.At ?? (f.Owner == Owners.Player ? 0f : 1f), f.Side)))
        {
            int owner = group.Key.Owner;
            // Whoever starts around a headquarters leaves room for it.
            bool atHome = group.Key.Side == 0 && (group.Key.At == 0 || group.Key.At == 1 && owner == Owners.Enemy && state.EnemyHeadquarters);
            var spots = sim.SpawnSpots(Along(group.Key.At, group.Key.Side), atHome ? 48 : 0, 15)
                .Where(p => owner == Owners.Player || reach.Reaches(map.CellAt(p))).GetEnumerator();
            foreach (var f in group)
            {
                int type = data.Unit(f.Unit);
                for (int i = 0; i < f.Count; i++)
                {
                    // A side with a headquarters and an economy of its own starts with its trucks inside.
                    if (sim.Stats.Units[type].IsTruck && sim.FullSide(owner)
                        && state.Buildings.Find(b => b.Owner == owner && data.Buildings[b.Type].Id == "headquarters") is { } own)
                    { Arrive(sim.AddDockedTruck(type, owner, own), f); continue; }
                    if (!spots.MoveNext()) throw new InvalidDataException("No room on the map for all starting forces");
                    Arrive(sim.AddUnit(type, owner, spots.Current, 0), f);
                }
            }
        }
        sim.RefreshSight();
        // Where there is an enemy headquarters, it alone decides the battle: there are no outposts to count.
        state.Outposts = state.EnemyHeadquarters ? 0 : sim.OutpostsLeft;
        state.FirstBuiltId = state.NextId;
        if (setup.Goal is { Raid: > 0 }) state.RaidTargets = sim.RaidTargetsLeft;
        state.UnitsLost = new int[data.Units.Count];
        state.EnemyUnitsLost = new int[data.Units.Count];
        sim.OpenAccounts();
        return sim;
    }
}
