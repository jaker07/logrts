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
        var map = MapSource(setup.Region, data);
        var state = new BattleState { Setup = setup, Map = map, Rng = new Rng((ulong)setup.Region.Seed) };
        if (setup.Commanders.Select(c => c.Owner).Distinct().Count(Sides.Contains) != setup.Commanders.Count) throw new InvalidDataException("Each commander needs a side of its own");
        state.Commanders = setup.Commanders.Select(c => CommanderState.New(c, data, setup.Region.Seed)).ToList();

        int AddStarting(string type, int cx, int cz, string? entry, int owner = Owners.Player, int level = 1, int turn = 0)
        {
            var def = data.Buildings[data.Building(type)];
            var (w, h) = def.Footprint(level, turn);
            var b = new Building
            {
                Id = state.NextId++, Type = data.Building(type), Owner = owner, Level = level,
                X = cx - w / 2, Z = cz - h / 2, W = w, H = h, Turn = turn,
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
            var (w, h) = def.Footprint(spec.Level, spec.Turn);
            int id = AddStarting(spec.Type, x0 + w / 2, z0 + h / 2, null, spec.Owner, spec.Level, spec.Turn & 3);
            state.Buildings[^1].Health = Math.Clamp(spec.Health, 0.05f, 1);
            state.Structures[k] = new PlacedStructure { Id = id, X = x0, Z = z0 };
        }
        for (int k = 0; k < setup.Structures.Count; k++)
        {
            if (setup.Structures[k] is not { X: { } x0, Z: { } z0 } spec) continue;
            var def = data.Buildings[data.Building(spec.Type)];
            var (w, h) = def.Footprint(spec.Level, spec.Turn);
            bool free = true;
            for (int z = z0; z < z0 + h; z++)
                for (int x = x0; x < x0 + w; x++)
                    free &= map.InBounds(x, z) && map.Occupant[map.Index(x, z)] == 0 && map.Blocked[map.Index(x, z)] == 0;
            if (free) Place(k, x0, z0);
            // An entry point that was closed when it was built may be open now.
            else if (spec.Tag == StructureSpec.RestoredTag) state.Structures[k] = new PlacedStructure { X = x0, Z = z0 };
            else throw new InvalidDataException($"The {def.Name} '{spec.Tag}' can't stand at {x0}, {z0}");
        }
        bool restored = setup.Structures.Exists(s => s.Tag == StructureSpec.RestoredTag);
        var roads = setup.Roads.Where(c => map.InBounds(c.X, c.Z)).Select(c => map.Index(c.X, c.Z))
            .Where(c => map.Occupant[c] == 0 && map.Blocked[c] == 0 && map.RoadCells[c] == 0).ToList();
        foreach (int cell in roads) map.SetRoad(cell, RoadKind.Built);

        var sim = new BattleSim(data, state);
        foreach (var spec in setup.Bridges)
        {
            if (!map.InBounds(spec.X, spec.Z) || sim.BridgeAt(map.Index(spec.X, spec.Z)) is not { } bridge) continue;
            // One that is down stays so until its repair is finished, so it can't be whole; one that stands isn't at nothing.
            bridge.Health = spec.Down ? Math.Clamp(spec.Health, 0, 0.99f) : Math.Clamp(spec.Health, 0.05f, 1);
            bridge.Down = spec.Down;
            if (bridge.Down) sim.SetDeck(bridge, MapState.FallenDeck);
            // The player knows how it was left.
            state.Memory(Owners.Player).Bridges.Add(new BridgeMemory { Id = bridge.Id, Health = bridge.Health, Down = bridge.Down });
        }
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
        // From the road that leaves it, where an old base stands: the nearest open ground may be a yard with no way out.
        reach.Build(map, map.Nearest(map.CellAt(map.Center(map.Index(map.StartX, map.StartZ))), 12, c => map.Passable(c) && (!restored || map.RoadCells[c] != 0)));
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
        // Those that ask for the same place make one site: mines on their deposit, the rest round their forward operating base.
        var spurs = new List<int>();
        foreach (var site in Enumerable.Range(0, setup.Structures.Count).Where(k => setup.Structures[k] is { X: null } or { Z: null })
            .GroupBy(k => (setup.Structures[k].Owner, setup.Structures[k].At, setup.Structures[k].Side)))
        {
            var places = new SitePlanner(data, map, reach, site.Key.Owner).Plan(site.Select(k => data.Building(setup.Structures[k].Type)).ToList(), site.Key.At, Along(site.Key.At, site.Key.Side));
            foreach (var (k, place) in site.Zip(places))
            {
                var def = data.Buildings[data.Building(setup.Structures[k].Type)];
                if (place is { } at) Place(k, at.X, at.Z);
                // What the player has built stays, even where that leaves no room for the region's industry.
                else if (!restored) throw new InvalidDataException($"No room on the map for the {def.Name}");
            }
            map.RebuildCosts();
            foreach (int k in site)
                if (state.Structures[k].Id != 0 && data.Buildings[data.Building(setup.Structures[k].Type)].Hub != null) spurs.AddRange(SitePlanner.LayRoad(map, state.Buildings.Find(b => b.Id == state.Structures[k].Id)!));
            map.RebuildCosts();
        }
        // The buildings above are new to the simulation made earlier.
        if (setup.Buildings.Count > 0 || setup.Structures.Count > 0) sim = new BattleSim(data, state);
        foreach (int cell in roads) sim.LearnRoad(cell, Owners.Player);
        // The road to a site was there before the battle: like the map's others, both sides know it.
        foreach (int cell in spurs)
            foreach (int owner in Sides) sim.LearnRoad(cell, owner);
        // What a campaign sends may come damaged, or short of supplies.
        void Arrive(int unit, ForceSpec as_)
        {
            ref var u = ref state.Units[unit];
            u.Health = Math.Clamp(as_.Health, 0.05f, 1);
            u.Fuel *= Math.Clamp(as_.Fuel, 0.25f, 1); // enough to get somewhere
            u.Charge *= Math.Clamp(as_.Fuel, 0.25f, 1);
            u.Ammo *= Math.Clamp(as_.Ammunition, 0, 1);
            u.Drones *= Math.Clamp(as_.Ammunition, 0, 1);
        }
        foreach (var group in setup.Forces.GroupBy(f => (f.Owner, At: f.At ?? (f.Owner == Owners.Player ? 0f : 1f), f.Side)))
        {
            int owner = group.Key.Owner;
            // Whoever starts around a headquarters leaves room for it.
            bool atHome = group.Key.Side == 0 && (group.Key.At == 0 || group.Key.At == 1 && owner == Owners.Enemy && state.EnemyHeadquarters);
            var spots = sim.SpawnSpots(Along(group.Key.At, group.Key.Side), atHome ? 48 : 0, 15)
                .Where(p => owner == Owners.Player && !restored || reach.Reaches(map.CellAt(p))).GetEnumerator();
            foreach (var f in group)
            {
                int type = data.Unit(f.Unit);
                for (int i = 0; i < f.Count; i++)
                {
                    // A side with a headquarters and an economy of its own starts with its trucks inside.
                    if (sim.IsTruck(type) && sim.FullSide(owner)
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
