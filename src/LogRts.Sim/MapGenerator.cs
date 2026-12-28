namespace LogRts.Sim;

/// <summary>Builds a battle map from region data. The same region and seed always give the same map: the ground first, and then
/// the roads and rail lines that the region's levels stand for, which move nothing that is there (CAMPAIGN.md, section 12).</summary>
public static partial class MapGenerator
{
    public static MapState Generate(RegionSpec region, GameData data)
    {
        var map = Undeveloped(region, data);
        Develop(map, region);
        return map;
    }

    /// <summary>The map without the region's road and rail levels, which it doesn't look at: what they change comes afterwards.</summary>
    public static MapState Undeveloped(RegionSpec region, GameData data)
    {
        region = region.Variation(0);
        region.RoadLevel = region.RailLevel = null;
        if (!data.Terrain.ContainsKey(region.Terrain)) throw new InvalidDataException($"Unknown terrain type '{region.Terrain}'");
        if (region.Size < 128 || region.Size % 32 != 0) throw new InvalidDataException("Map size must be a multiple of 32, at least 128");
        if (region.Layout is not ("frontier" or "even")) throw new InvalidDataException($"Unknown map layout '{region.Layout}'");
        // A river needs room for its crossings, and an even map has to be fair. A seed that isn't gets a few variations, always in the same order.
        MapState? first = null;
        InvalidDataException? failed = null;
        for (int k = 0; k < Variations; k++)
        {
            try
            {
                var builder = new Builder(region.Variation(k * 100003), data);
                var map = builder.Run();
                if (!builder.OnlyTheFordHolds())
                {
                    failed ??= new InvalidDataException($"Seed {region.Seed}: the river can be crossed anywhere, or not at all");
                    continue;
                }
                if (region.Layout == "frontier" || builder.Fair()) return map;
                first ??= map;
            }
            catch (InvalidDataException e) { failed = e; }
        }
        if (first == null && region.Layout == "frontier") return new Builder(region, data) { AnyCrossings = true }.Run();
        return first ?? throw failed!;
    }

    const int Variations = 24;

    sealed partial class Builder
    {
        readonly RegionSpec _r;
        readonly GameData _data;
        readonly TerrainDef _t;
        readonly MapState _m;
        readonly Rng _rng;
        readonly int _n, _w;
        readonly bool[] _reserved; // flattened sites, kept free of forest
        readonly List<(int X, int Z, int R)> _towns = new();
        readonly List<(int X, int Z)> _deposits = new();
        readonly List<(DepositSpec Spec, int X, int Z)> _placed = new(); // even maps: what went where, to compare the sides
        readonly List<(DepositSpec Spec, string Place)> _wanted;
        bool Even => _r.Layout == "even";
        /// <summary>How many cells from the headquarters a "close" deposit is: out of its reach, and a short drive.</summary>
        const int CloseMin = 22, CloseMax = 48;
        readonly GridSearch _search = new();

        public Builder(RegionSpec r, GameData data)
        {
            _r = r; _data = data; _t = data.Terrain[r.Terrain];
            _n = r.Size; _w = _n + 1;
            _m = new MapState(_n);
            _rng = new Rng((ulong)r.Seed * 7919 + 13);
            _reserved = new bool[_n * _n];
            _wanted = WantedDeposits();
        }

        /// <summary>The region's deposits, and what a base's usual start lacks: oil and iron near it, and one more of each close by.</summary>
        List<(DepositSpec, string)> WantedDeposits()
        {
            var all = _r.Deposits.Select((d, i) => (Spec: d, Place: d.Place ?? (Even ? "" : i < 2 ? "near" : i < 4 ? "home" : "anywhere"))).ToList();
            if (_r.ExactDeposits) return all;
            foreach (string place in new[] { "near", "close" })
                foreach (string good in new[] { "crude_oil", "iron_ore" })
                    foreach (int owner in Even ? new[] { Owners.Player, Owners.Enemy } : new[] { Owners.Player })
                        if (!all.Any(d => d.Place == place && d.Spec.Good == good && d.Spec.Owner == owner))
                            all.Add((new DepositSpec { Good = good, Place = place, Owner = owner, Amount = place == "near" ? 12000 : good == "crude_oil" ? 8000 : 9000 }, place));
            return all;
        }

        public MapState Run()
        {
            ShapeTerrain();
            CarveRiver();
            CutCoast();
            PickStarts();
            PlaceEntryPoints();
            PlaceTowns();
            if (!Even) PlaceDeposits();
            ClassifyGround();
            BuildTownsAndIndustry();
            PlaceCrossings();
            _m.RebuildCosts();
            ConnectRoads();
            PlantTrees();
            // An even map places them last, when it can tell how far each side has to drive to them.
            if (Even) PlaceDeposits();
            EnsureReachable();
            // Again now that every road has been graded.
            for (int i = 0; i < _n * _n; i++) _m.BuildAbutment(i);
            _m.RebuildCosts();
            return _m;
        }

        // ---- Terrain ----

        void ShapeTerrain()
        {
            for (int z = 0; z < _w; z++)
                for (int x = 0; x < _w; x++)
                {
                    float plain = 3 + Noise.Fbm(x / 40f, z / 40f, _r.Seed, 4) * 7;
                    // Ridges and hollows across the open country: gentle enough to drive and mostly to build on.
                    float swell = (14 + 24 * _r.Hilliness) * _t.Swell;
                    plain += 5 + (Noise.Fbm(x / 34f, z / 34f, _r.Seed + 1700, 3) - 0.5f) * swell
                        + (Noise.Fbm(x / 13f, z / 13f, _r.Seed + 1900, 2) - 0.5f) * swell * 0.16f;
                    plain = MathF.Max(plain, 2.2f);
                    float hillMask = Noise.Fbm(x / 70f, z / 70f, _r.Seed + 500, 3);
                    float hill = Smooth(0.62f - 0.12f * _r.Hilliness - _t.Heights, 0.80f - _t.Heights, hillMask) * (18 + 30 * _r.Hilliness)
                        * (0.6f + 0.8f * Noise.Fbm(x / 14f, z / 14f, _r.Seed + 900, 3));
                    float lake = Smooth(0.30f + 0.06f * _r.Water, 0.22f, Noise.Fbm(x / 55f, z / 55f, _r.Seed + 1300, 2));
                    _m.Heights[z * _w + x] = (plain + hill) * (1 - lake) - 4 * lake;
                }
        }

        void CarveRiver()
        {
            if (_r.Water < 0.2f) return;
            bool vertical = _riverRunsDown = _rng.Chance(0.5f);
            _river = new float[_w];
            float middle = _n * _rng.Range(0.42f, 0.58f), width = 2.2f + 2.5f * _r.Water;
            int phase = _rng.Int(0, 1000);
            for (int t = 0; t < _w; t++)
            {
                float c = middle + (Noise.Fbm(t / 45f, phase, _r.Seed + 77, 3) - 0.5f) * _n * 0.4f;
                _river[t] = c;
                // Far enough out that the valley sides reach the surrounding country without a cliff.
                for (int s = Math.Max(0, (int)c - 40); s <= Math.Min(_n, (int)c + 40); s++)
                {
                    float d = MathF.Abs(s - c);
                    int v = vertical ? t * _w + s : s * _w + t;
                    // Banks slope down over several cells so shores stay drivable.
                    float bed = d < width ? -3 : -3 + (d - width) * 1.6f;
                    _m.Heights[v] = MathF.Min(_m.Heights[v], bed);
                }
            }
        }

        /// <summary>
        /// The sea along the southern edge, where the theater has it, from the southeast corner. The player's headquarters is in the
        /// southwest and the enemy's in the northeast, so it ends before it comes near either, and neither has it nearer than the other.
        /// </summary>
        void CutCoast()
        {
            if (_t.Sea <= 0) return;
            int phase = _rng.Int(0, 1000);
            for (int z = 0; z < _w; z++)
                for (int x = 0; x < _w; x++)
                {
                    // Along the edge from the corner, and in from it.
                    int along = _n - x, inland = _n - z;
                    float shore = _t.Sea * Smooth(_n * 0.62f, _n * 0.3f, along) * (0.7f + 0.6f * Noise.Fbm(along / 26f, phase, _r.Seed + 3100, 3));
                    // A beach that vehicles can drive along, rising to the country behind it.
                    float bed = MathF.Min(-4 + (inland - shore) * 0.55f, 40);
                    if (shore < 6) bed += (6 - shore) * 3;
                    ref float h = ref _m.Heights[z * _w + x];
                    h = MathF.Max(MathF.Min(h, bed), -4);
                }
        }

        /// <summary>Smoothstep from 0 at <paramref name="a"/> to 1 at <paramref name="b"/> (b may be below a).</summary>
        static float Smooth(float a, float b, float v)
        {
            float t = Math.Clamp((v - a) / (b - a), 0, 1);
            return t * t * (3 - 2 * t);
        }

        // ---- Sites ----

        (int X, int Z) Start(int owner) => owner == Owners.Player ? (_m.StartX, _m.StartZ) : (_m.EnemyX, _m.EnemyZ);

        /// <summary>Height range around a cell plus a penalty for water; lower is a better site.</summary>
        float SiteScore(int cx, int cz, int radius)
        {
            float min = float.MaxValue, max = float.MinValue;
            int wet = 0, count = 0;
            for (int z = cz - radius; z <= cz + radius; z += 2)
                for (int x = cx - radius; x <= cx + radius; x += 2)
                {
                    if (x < 0 || z < 0 || x > _n || z > _n) return float.MaxValue;
                    float h = _m.Heights[z * _w + x];
                    min = MathF.Min(min, h); max = MathF.Max(max, h);
                    if (h < 1) wet++;
                    count++;
                }
            return max - min + 60f * wet / count;
        }

        (int X, int Z)? BestSite(int x0, int z0, int x1, int z1, int radius, Func<int, int, bool>? allowed = null, int tries = 60)
        {
            (int, int)? best = null;
            float bestScore = float.MaxValue;
            if (x1 <= x0 || z1 <= z0) return null;
            for (int i = 0; i < tries; i++)
            {
                int x = _rng.Int(x0, x1), z = _rng.Int(z0, z1);
                if (allowed != null && !allowed(x, z)) continue;
                float s = SiteScore(x, z, radius);
                if (s < bestScore) { bestScore = s; best = (x, z); }
            }
            return best;
        }

        void Flatten(int cx, int cz, int radius, float strength = 1)
        {
            float sum = 0; int count = 0;
            for (int z = Math.Max(0, cz - radius); z <= Math.Min(_n, cz + radius); z++)
                for (int x = Math.Max(0, cx - radius); x <= Math.Min(_n, cx + radius); x++) { sum += _m.Heights[z * _w + x]; count++; }
            float level = MathF.Max(sum / count, 3);
            int outer = radius + 12;
            for (int z = Math.Max(0, cz - outer); z <= Math.Min(_n, cz + outer); z++)
                for (int x = Math.Max(0, cx - outer); x <= Math.Min(_n, cx + outer); x++)
                {
                    float d = MathF.Sqrt((x - cx) * (x - cx) + (z - cz) * (z - cz));
                    float t = (1 - Smooth(radius, outer, d)) * strength;
                    // Water already marked out stays as deep as it was. (Ground isn't classified yet on a frontier map.)
                    if (WetCorner(x, z)) continue;
                    ref float h = ref _m.Heights[z * _w + x];
                    h += (level - h) * t;
                }
            for (int z = Math.Max(0, cz - radius); z < Math.Min(_n, cz + radius); z++)
                for (int x = Math.Max(0, cx - radius); x < Math.Min(_n, cx + radius); x++)
                    if (!Far(x, z, cx, cz, radius)) _reserved[_m.Index(x, z)] = true;
        }

        bool WetCorner(int x, int z)
        {
            for (int dz = -1; dz <= 0; dz++)
                for (int dx = -1; dx <= 0; dx++)
                    if (_m.InBounds(x + dx, z + dz) && _m.GroundAt(_m.Index(x + dx, z + dz)) is Ground.Water or Ground.Ford) return true;
            return false;
        }

        void PickStarts()
        {
            int a = _n / 6, b = _n / 3;
            (_m.StartX, _m.StartZ) = BestSite(a, _n - b, b, _n - a, 16)!.Value;
            Flatten(_m.StartX, _m.StartZ, 18);
            if (!Even)
            {
                (_m.EnemyX, _m.EnemyZ) = BestSite(_n - b, a, _n - a, b, 14)!.Value;
                Flatten(_m.EnemyX, _m.EnemyZ, 14);
                return;
            }
            // Across the middle of the map from the player's, and leveled as widely.
            int mx = _n - _m.StartX, mz = _n - _m.StartZ;
            (_m.EnemyX, _m.EnemyZ) = BestSite(mx - 6, mz - 6, mx + 6, mz + 6, 16)!.Value;
            Flatten(_m.EnemyX, _m.EnemyZ, 18);
        }

        void PlaceEntryPoints()
        {
            foreach (var e in _r.EntryPoints)
            {
                const int margin = 6;
                int lo = _n / 8, hi = _n - _n / 8;
                // On an even map each side's entry points are level with its own headquarters.
                int alongX = 0, alongZ = 0, loX = lo, hiX = hi, loZ = lo, hiZ = hi;
                if (Even)
                {
                    (alongX, alongZ) = Start(e.Owner);
                    (loX, hiX) = (Math.Max(lo, alongX - 8), Math.Min(hi, alongX + 8));
                    (loZ, hiZ) = (Math.Max(lo, alongZ - 8), Math.Min(hi, alongZ + 8));
                }
                var (x, z) = (e.Edge switch
                {
                    "west" => BestSite(margin, loZ, margin + 4, hiZ, 5),
                    "east" => BestSite(_n - margin - 4, loZ, _n - margin, hiZ, 5),
                    "north" => BestSite(loX, margin, hiX, margin + 4, 5),
                    "south" => BestSite(loX, _n - margin - 4, hiX, _n - margin, 5),
                    _ => throw new InvalidDataException($"Entry point '{e.Id}': unknown edge '{e.Edge}'"),
                })!.Value;
                Flatten(x, z, 5);
                _m.EntryPoints.Add(new EntryPointState { Id = e.Id, Kind = e.Kind, Owner = e.Owner, X = x, Z = z });
            }
        }

        static bool Far(int x, int z, int x2, int z2, int d) => (x - x2) * (x - x2) + (z - z2) * (z - z2) >= d * d;

        void PlaceTowns()
        {
            var rules = _t.Towns;
            int count = (int)MathF.Round(rules.Count + (int)MathF.Round(_r.Urbanization * rules.CountBuiltUp));
            for (int i = 0; i < count; i++)
            {
                int radius = _rng.Int(rules.Smallest, rules.Largest + 1 + (int)(_r.Urbanization * rules.LargestBuiltUp));
                // Room to build a base, however large the town.
                int clear = Math.Max(40, radius + 22), gate = Math.Max(26, radius + 10);
                var site = BestSite(24, 24, _n - 24, _n - 24, radius, (x, z) =>
                    Far(x, z, _m.StartX, _m.StartZ, clear) && Far(x, z, _m.EnemyX, _m.EnemyZ, Even ? clear : clear - 6)
                    && _m.EntryPoints.All(e => Far(x, z, e.X, e.Z, gate)) && _towns.All(t => Far(x, z, t.X, t.Z, rules.Apart)));
                if (site is not { } s) continue;
                if (rules.OneGrid) s = (s.X / Block * Block, s.Z / Block * Block);
                Flatten(s.X, s.Z, radius, 0.85f);
                _towns.Add((s.X, s.Z, radius));
            }
        }

        void PlaceDeposits()
        {
            if (Even) { PlaceEvenDeposits(); return; }
            // Those round the base first, while there is room for them.
            foreach (var ((spec, place), i) in _wanted.Select((w, i) => (w, i)).OrderBy(d => d.w.Place switch { "near" => 0, "close" => 1, _ => 2 }).ToList())
            {
                int good = _data.Good(spec.Good);
                // The near ones are inside the headquarters' reach so the economy can begin; the rest need depots and convoys.
                bool near = place == "near", close = place == "close";
                int min = near ? 8 : close ? CloseMin : 26, max = near ? 13 : close ? CloseMax : place == "home" ? 80 : _n;
                (int X, int Z)? Look() => BestSite(Math.Max(10, _m.StartX - max), Math.Max(10, _m.StartZ - max),
                    Math.Min(_n - 10, _m.StartX + max), Math.Min(_n - 10, _m.StartZ + max), 4, (x, z) =>
                        Far(x, z, _m.StartX, _m.StartZ, min) && !Far(x, z, _m.StartX, _m.StartZ, max)
                        && Far(x, z, _m.EnemyX, _m.EnemyZ, 22)
                        && _m.EntryPoints.All(e => Far(x, z, e.X, e.Z, 12))
                        && _towns.All(t => Far(x, z, t.X, t.Z, t.R + 7))
                        && _deposits.All(d => Far(x, z, d.X, d.Z, near ? 12 : 22)), 600);
                var site = Look();
                if (site == null && close) { max = 80; site = Look(); } // crowded country: rather farther off than none
                if (site is not { } s) throw new InvalidDataException($"Seed {_r.Seed}: no room for deposit {i} ({spec.Good})");
                if (!near) Flatten(s.X, s.Z, 4);
                Deposit(s.X, s.Z, good, spec.Amount, i);
            }
        }

        void Deposit(int cx, int cz, int good, float amount, int number)
        {
            _deposits.Add((cx, cz));
            var cells = new List<int>();
            for (int z = cz - 4; z <= cz + 4; z++)
                for (int x = cx - 4; x <= cx + 4; x++)
                {
                    float d = MathF.Sqrt((x - cx) * (x - cx) + (z - cz) * (z - cz));
                    if (d <= 2.6f + 1.4f * Noise.Fbm(x / 2f, z / 2f, _r.Seed + number, 1)) cells.Add(_m.Index(x, z));
                }
            foreach (int c in cells)
            {
                _m.DepositGood[c] = (byte)(good + 1);
                _m.DepositAmount[c] = amount / cells.Count;
                if (Even) _m.GroundCells[c] = (byte)Ground.Dirt; // the ground has been classified already
            }
        }

        /// <summary>Open ground all round a deposit's middle, so that the whole of it can be built on.</summary>
        bool Clear(int cx, int cz)
        {
            for (int z = cz - 4; z <= cz + 4; z++)
                for (int x = cx - 4; x <= cx + 4; x++)
                {
                    if (!_m.InBounds(x, z)) return false;
                    int i = _m.Index(x, z);
                    if (_m.Blocked[i] != 0 || _m.RoadCells[i] != 0 || _m.GroundAt(i) is Ground.Water or Ground.Ford or Ground.Rock) return false;
                }
            return true;
        }

        static bool Level(float a, float b) => MathF.Max(a, b) <= MathF.Min(a, b) * 1.3f;

        static float Cells(int x, int z, (int X, int Z) from) => MathF.Sqrt((x - from.X) * (x - from.X) + (z - from.Z) * (z - from.Z));

        /// <summary>
        /// Near deposits, then home, then the middle; in each, one side and then the other. The second of a pair
        /// is looked for across the map from where the first went, so that both sides have the same way to go.
        /// </summary>
        void PlaceEvenDeposits()
        {
            var order = _wanted.Select((w, i) => (spec: w.Spec, i))
                .OrderBy(d => d.spec.Place switch
                {
                    "near" => 0, "close" => 1, "home" => 2, "middle" => 3,
                    _ => throw new InvalidDataException($"Deposit {d.i}: an even map needs a place of near, close, home or middle"),
                })
                .ThenBy(d => _wanted.Take(d.i).Count(o => o.Spec.Place == d.spec.Place && o.Spec.Owner == d.spec.Owner))
                .ThenBy(d => d.spec.Owner).ToList();
            _m.RebuildCosts();
            var fields = new[] { new FlowField(), new FlowField() };
            fields[0].Build(_m, _m.Index(_m.StartX, _m.StartZ));
            fields[1].Build(_m, _m.Index(_m.EnemyX, _m.EnemyZ));
            foreach (var (spec, i) in order)
            {
                int good = _data.Good(spec.Good);
                bool near = spec.Place == "near", middle = spec.Place == "middle", close = spec.Place == "close";
                int from = near ? 8 : close ? CloseMin : 26, to = near ? 13 : close ? CloseMax : 80;
                var own = Start(spec.Owner);
                var other = Start(spec.Owner == Owners.Player ? Owners.Enemy : Owners.Player);
                bool Fits(int x, int z)
                {
                    float mine = Cells(x, z, own), theirs = Cells(x, z, other);
                    if (middle ? MathF.Abs(mine - theirs) > 14 : mine < from || mine > to || !near && mine > theirs - 15) return false;
                    if (!_m.EntryPoints.All(e => Far(x, z, e.X, e.Z, 12)) || !_towns.All(t => Far(x, z, t.X, t.Z, t.R + 7))
                        || !_deposits.All(d => Far(x, z, d.X, d.Z, near ? 12 : 22)) || !Clear(x, z)) return false;
                    int cell = _m.Index(x, z), side = spec.Owner == Owners.Player ? 0 : 1;
                    if (!fields[0].Reaches(cell) || !fields[1].Reaches(cell)) return false;
                    if (middle) return Level(fields[0].Meters(_m, cell), fields[1].Meters(_m, cell));
                    var pair = _placed.Where(p => p.Spec.Place == spec.Place && p.Spec.Good == spec.Good && p.Spec.Owner != spec.Owner).ToList();
                    return pair.Count == 0 || Level(fields[side].Meters(_m, cell), fields[1 - side].Meters(_m, _m.Index(pair[0].X, pair[0].Z)));
                }
                (int X, int Z)? site = null;
                var twin = _placed.Where(p => p.Spec.Place == spec.Place && p.Spec.Good == spec.Good && p.Spec.Owner != spec.Owner).ToList();
                if (!middle && twin.Count > 0)
                {
                    int mx = own.X + other.X - twin[0].X, mz = own.Z + other.Z - twin[0].Z;
                    for (int reach = 2; reach <= 10 && site == null; reach += 4)
                        site = BestSite(Math.Max(10, mx - reach), Math.Max(10, mz - reach), Math.Min(_n - 10, mx + reach + 1), Math.Min(_n - 10, mz + reach + 1), 4, Fits, 200);
                }
                (int X, int Z)? Look(int max) =>
                    BestSite(Math.Max(10, own.X - max), Math.Max(10, own.Z - max), Math.Min(_n - 10, own.X + max), Math.Min(_n - 10, own.Z + max), 4, Fits, 1500);
                site ??= Look(middle ? _n : to);
                if (site == null && close) site = Look(to = 80); // crowded country: rather farther off than none
                if (site is not { } s) throw new InvalidDataException($"Seed {_r.Seed}: no room for deposit {i} ({spec.Good})");
                if (!near) Flatten(s.X, s.Z, 4);
                _placed.Add((spec, s.X, s.Z));
                Deposit(s.X, s.Z, good, spec.Amount, i);
            }
        }

        /// <summary>Whether neither side has much farther to drive than the other, to any deposit or entry point, and what should be close to them is.</summary>
        public bool Fair()
        {
            if (_placed.Any(p => p.Spec.Place == "close" && Cells(p.X, p.Z, Start(p.Spec.Owner)) > CloseMax)) return false;
            var first = new FlowField();
            var second = new FlowField();
            first.Build(_m, _m.Index(_m.StartX, _m.StartZ));
            second.Build(_m, _m.Index(_m.EnemyX, _m.EnemyZ));
            FlowField Of(int owner) => owner == Owners.Player ? first : second;
            bool Level(int cell, int owner, int otherCell, int otherOwner)
            {
                float a = Of(owner).Meters(_m, cell), b = Of(otherOwner).Meters(_m, otherCell);
                return Of(owner).Reaches(cell) && Of(otherOwner).Reaches(otherCell) && MathF.Max(a, b) <= MathF.Min(a, b) * 4 / 3;
            }
            foreach (var group in _placed.GroupBy(p => (p.Spec.Place, p.Spec.Good)))
            {
                var mine = group.Where(p => p.Spec.Owner == Owners.Player).ToList();
                var theirs = group.Where(p => p.Spec.Owner != Owners.Player).ToList();
                if (group.Key.Place == "middle")
                {
                    if (group.Any(p => !Level(_m.Index(p.X, p.Z), Owners.Player, _m.Index(p.X, p.Z), Owners.Enemy))) return false;
                }
                else if (mine.Zip(theirs).Any(t => !Level(_m.Index(t.First.X, t.First.Z), Owners.Player, _m.Index(t.Second.X, t.Second.Z), Owners.Enemy))) return false;
            }
            foreach (var kind in _m.EntryPoints.GroupBy(e => e.Kind))
                if (kind.Where(e => e.Owner == Owners.Player).Zip(kind.Where(e => e.Owner != Owners.Player))
                    .Any(t => !Level(_m.Index(t.First.X, t.First.Z), Owners.Player, _m.Index(t.Second.X, t.Second.Z), Owners.Enemy))) return false;
            return CrossingUnfairness(_m, new[] { first, second }) <= CrossingLimit;
        }

        // ---- Ground and structures ----

        void ClassifyGround()
        {
            for (int z = 0; z < _n; z++)
                for (int x = 0; x < _n; x++)
                {
                    int i = _m.Index(x, z);
                    float h = _m.HeightAt(_m.Center(i));
                    float dry = Noise.Fbm(x / 22f, z / 22f, _r.Seed + 2100, 3);
                    
                    Ground g;
                    if (h < MapState.WaterLevel - 0.2f) g = Ground.Water;
                    else if (_m.Steepness(x, z) > 5.5f) g = Ground.Rock;
                    else if (_m.DepositGood[i] != 0) g = Ground.Dirt;
                    
                    else if (h < 1.2f) g = Ground.Dirt;
                    else g = dry > _t.Dry ? Ground.DryGrass : Ground.Grass;
                    _m.GroundCells[i] = (byte)g;
                }
        }

        void AddNeutral(string kind, int x0, int z0, int w, int h, float height, bool blocks = true)
        {
            for (int z = z0; z < z0 + h; z++)
                for (int x = x0; x < x0 + w; x++)
                {
                    if (!_m.InBounds(x, z)) return;
                    int i = _m.Index(x, z);
                    if (_m.Blocked[i] != 0 || _m.RoadCells[i] != 0 || _m.DepositGood[i] != 0 || _m.GroundAt(i) is Ground.Water or Ground.Rock) return;
                }
            if (blocks)
                for (int z = z0; z < z0 + h; z++)
                    for (int x = x0; x < x0 + w; x++) _m.Blocked[_m.Index(x, z)] = 1;
            _m.Neutrals.Add(new NeutralStructure { Kind = kind, X = x0, Z = z0, W = w, H = h, Height = height });
        }

        /// <summary>Cells from one street of a town to the next.</summary>
        const int Block = 5;

        void BuildTownsAndIndustry()
        {
            for (int t = 0; t < _towns.Count; t++)
            {
                var (cx, cz, r) = _towns[t];
                bool industrial = t < _t.Towns.Industrial;
                for (int z = cz - r; z <= cz + r; z++)
                    for (int x = cx - r; x <= cx + r; x++)
                    {
                        if (!_m.InBounds(x, z) || Far(x, z, cx, cz, r)) continue;
                        int i = _m.Index(x, z);
                        if (_m.GroundAt(i) is Ground.Water or Ground.Rock || _m.DepositGood[i] != 0) continue;
                        _m.GroundCells[i] = (byte)Ground.Urban;
                        if ((x - cx) % Block == 0 || (z - cz) % Block == 0) _m.RoadCells[i] = (byte)RoadKind.Existing;
                    }
                // One block at a time, between the streets.
                int reach = r / Block + 1;
                for (int bz = -reach; bz < reach; bz++)
                    for (int bx = -reach; bx < reach; bx++)
                    {
                        int x0 = cx + bx * Block + 1, z0 = cz + bz * Block + 1;
                        if (Far(x0 + 2, z0 + 2, cx, cz, r - 1)) continue;
                        if (industrial || _rng.Chance(0.15f))
                        {
                            if (_rng.Chance(0.75f)) AddNeutral("factory", x0, z0, 4, 3, _rng.Range(9, 15));
                            continue;
                        }
                        for (int hz = 0; hz < 4; hz += 2)
                            for (int hx = 0; hx < 4; hx += 2)
                                if (_rng.Chance(0.65f)) AddNeutral("house", x0 + hx, z0 + hz, 1, _rng.Chance(0.3f) ? 2 : 1, _rng.Range(5, 12));
                    }
                // Rail yard scenery beside the industrial town: parallel tracks, drivable.
                if (industrial)
                    for (int k = 0; k < 4; k++)
                        for (int x = cx - r; x < cx + r; x++) AddNeutral("rail", x, cz + r + 2 + k, 1, 1, 0.4f, blocks: false);
            }
        }

        // ---- Trees ----

        /// <summary>
        /// Ragged woods, small groves, and lines of trees along field edges and river banks. Planted after the roads,
        /// with its own random numbers, so that it moves nothing else on the map.
        /// </summary>
        void PlantTrees()
        {
            var rng = new Rng((ulong)_r.Seed * 31 + 7);
            bool Open(int x, int z)
            {
                if (!_m.InBounds(x, z)) return false;
                int i = _m.Index(x, z);
                return _m.GroundAt(i) is Ground.Grass or Ground.DryGrass && !_reserved[i] && _m.RoadCells[i] == 0 && _m.Blocked[i] == 0
                    && _m.HeightAt(_m.Center(i)) > 0.4f;
            }
            void Plant(int x, int z) { if (Open(x, z)) _m.GroundCells[_m.Index(x, z)] = (byte)Ground.Forest; }
            bool Beside(int x, int z, Func<int, bool> test)
            {
                for (int dz = -2; dz <= 2; dz++)
                    for (int dx = -2; dx <= 2; dx++)
                        if (_m.InBounds(x + dx, z + dz) && test(_m.Index(x + dx, z + dz))) return true;
                return false;
            }

            for (int z = 0; z < _n; z++)
                for (int x = 0; x < _n; x++)
                {
                    // Woods: broad patches, thinned so that there are clearings and stragglers.
                    float wood = Noise.Fbm(x / 18f, z / 18f, _r.Seed + 2500, 3) + (Noise.Fbm(x / 4f, z / 4f, _r.Seed + 2600, 2) - 0.5f) * 0.3f;
                    if (wood > _t.Woods && rng.Chance(0.75f)) Plant(x, z);
                    // River banks, in stretches.
                    else if (Noise.Fbm(x / 9f, z / 9f, _r.Seed + 2700, 2) > 0.52f && Beside(x, z, i => _m.GroundAt(i) == Ground.Water) && rng.Chance(0.4f)) Plant(x, z);
                }

            // Tree lines: the country is laid out in fields, so they run one of two ways, at right angles.
            float lie = rng.Range(0, MathF.PI / 2);
            for (int line = (int)(_n * _n / 1100 * _t.TreeLines); line > 0; line--)
            {
                float angle = lie + (rng.Chance(0.5f) ? MathF.PI / 2 : 0) + rng.Range(-0.08f, 0.08f);
                float x = rng.Range(0, _n), z = rng.Range(0, _n), dx = MathF.Cos(angle), dz = MathF.Sin(angle);
                for (int step = rng.Int(12, 40); step > 0; step--, x += dx, z += dz)
                    if (rng.Chance(0.88f)) Plant((int)x, (int)z);
            }

            // Groves of a few trees, and some that stand alone.
            for (int grove = (int)(_n * _n / 900 * _t.Groves); grove > 0; grove--)
            {
                int x = rng.Int(0, _n), z = rng.Int(0, _n);
                for (int k = rng.Int(1, 7); k > 0; k--) Plant(x + rng.Int(-2, 3), z + rng.Int(-2, 3));
            }
        }

        // ---- Roads ----

        float RoadCost(int i)
        {
            if (_m.Blocked[i] != 0) return -1;
            if (_m.RoadCells[i] != 0) return 0.25f;
            if (_fordside.Contains(i)) return -1;
            int x = i % _n, z = i / _n;
            if (x < 2 || z < 2 || x >= _n - 2 || z >= _n - 2) return -1;
            // Keep the headquarters and entry point sites clear.
            if (Math.Abs(x - _m.StartX) <= 2 && z >= _m.StartZ - 2 && z < _m.StartZ + 2) return -1;
            if (Even && Math.Abs(x - _m.EnemyX) <= 2 && z >= _m.EnemyZ - 2 && z < _m.EnemyZ + 2) return -1;
            foreach (var e in _m.EntryPoints)
                if (Math.Abs(x - e.X) <= 1 && Math.Abs(z - e.Z) <= 1) return -1;
            if (_m.DepositGood[i] != 0) return 12;
            return _m.GroundAt(i) switch
            {
                Ground.Water => 7,
                Ground.Rock => 14,
                Ground.Forest => 1.6f,
                _ => 1 + _m.Steepness(x, z) * 0.25f,
            };
        }

        /// <summary>Water is only crossed on the bridges there are, unless there is no other way. On a <paramref name="bank"/>, not even
        /// there. With <paramref name="orNone"/> no road is laid if the bank has no way.</summary>
        void LayRoad(int from, ICollection<int> goals, bool bank = false, bool orNone = false)
        {
            int[]? Find(Func<int, float> price)
            {
                var cost = Once(_m, price);
                return _search.Find(_n, new[] { from }, goals, cost, diagonals: true, corner: c => cost(c) >= 0);
            }
            bool planned = _bridges.Count > 0;
            var path = planned && bank ? Find(c => _m.GroundAt(c) == Ground.Water ? -1 : RoadCost(c)) : null;
            if (path == null && orNone) return;
            path ??= planned ? Find(c => _m.GroundAt(c) == Ground.Water && _m.RoadCells[c] == 0 ? -1 : RoadCost(c)) : null;
            path ??= Find(RoadCost);
            if (path == null) return;
            foreach (int c in path)
                if (_m.RoadCells[c] == 0) _m.SetRoad(c, RoadKind.Existing);
            GradeRoad(path);
        }

        /// <summary>Smooths heights along a new road so it doesn't roll over every bump.</summary>
        void GradeRoad(int[] path)
        {
            for (int pass = 0; pass < 3; pass++)
                foreach (int c in path)
                {
                    int x = c % _n, z = c / _n;
                    // Water stays as deep as it was: the bridge carries the road over it.
                    if (x < 1 || z < 1 || x >= _n - 1 || z >= _n - 1 || _m.GroundAt(c) == Ground.Water) continue;
                    for (int v = 0; v < 4; v++)
                    {
                        int i = (z + v / 2) * _w + x + v % 2;
                        float avg = (_m.Heights[i - 1] + _m.Heights[i + 1] + _m.Heights[i - _w] + _m.Heights[i + _w]) * 0.25f;
                        float h = _m.Heights[i] * 0.5f + avg * 0.5f;
                        _m.Heights[i] = h;
                    }
                }
        }

        int RoadStart => _m.Index(_m.StartX, _m.StartZ + 2); // just outside the headquarters footprint
        int EnemyRoadStart => _m.Index(_m.EnemyX, _m.EnemyZ + 2);

        void ConnectRoads()
        {
            _m.SetRoad(RoadStart, RoadKind.Existing);
            // Supplies come in the shortest way: laid after the roads to the bridges, these would join one that runs far along the river.
            if (_bridges.Count > 0)
                foreach (var e in _m.EntryPoints)
                    LayRoad(_m.Index(e.X, e.Z + 2), Connected(Even && e.Owner == Owners.Enemy ? EnemyRoadStart : RoadStart, bank: true), bank: true, orNone: true);
            if (_bridges.Count > 0) JoinBridges(RoadStart, Even ? EnemyRoadStart : _m.Index(_m.EnemyX, _m.EnemyZ));
            // Always join to the part of the network that already reaches the base.
            foreach (var e in _m.EntryPoints) LayRoad(_m.Index(e.X, e.Z + 2), Connected(RoadStart));
            foreach (var t in _towns) LayRoad(_m.Index(t.X, t.Z), Connected(RoadStart));
            if (!Even) { LayRoad(_m.Index(_m.EnemyX, _m.EnemyZ), Connected(RoadStart)); return; }
            var joined = Connected(RoadStart);
            _m.SetRoad(EnemyRoadStart, RoadKind.Existing);
            LayRoad(EnemyRoadStart, joined);
        }

        /// <summary>The roads joined to a cell, or only those that are without a <paramref name="bank"/> being left over a bridge.</summary>
        HashSet<int> Connected(int start, bool bank = false)
        {
            var seen = new HashSet<int> { start };
            var queue = new Queue<int>(seen);
            while (queue.TryDequeue(out int c))
            {
                int x = c % _n, z = c / _n;
                for (int k = 0; k < 9; k++)
                {
                    int nx = x + k % 3 - 1, nz = z + k / 3 - 1;
                    if (!_m.InBounds(nx, nz)) continue;
                    int i = _m.Index(nx, nz);
                    if (_m.RoadCells[i] != 0 && !(bank && _m.Deck[i] != MapState.NoDeck) && seen.Add(i)) queue.Enqueue(i);
                }
            }
            return seen;
        }

        /// <summary>Every deposit must be drivable from the start; lay a road to any that isn't.</summary>
        void EnsureReachable()
        {
            if (Even) { EnsureReachableFromBoth(); return; }
            var field = new FlowField();
            bool changed = true; // what can be reached stays the same until a road is laid
            foreach (var (x, z) in _deposits)
            {
                _m.RebuildCosts();
                if (changed) field.Build(_m, RoadStart);
                changed = !field.Reaches(_m.Index(x, z));
                if (changed) LayRoad(_m.Index(x, z + 4), Connected(RoadStart));
            }
        }

        void EnsureReachableFromBoth()
        {
            var goals = _deposits.Select(d => (Cell: _m.Index(d.X, d.Z), Road: _m.Index(d.X, d.Z + 4)))
                .Concat(_m.EntryPoints.Select(e => (Cell: _m.Index(e.X, e.Z), Road: _m.Index(e.X, e.Z + 2)))).ToList();
            var field = new FlowField();
            foreach (int start in new[] { RoadStart, EnemyRoadStart })
            {
                _m.RebuildCosts();
                field.Build(_m, start);
                foreach (var (cell, road) in goals)
                {
                    if (field.Reaches(cell)) continue;
                    LayRoad(road, Connected(start));
                    _m.RebuildCosts();
                    field.Build(_m, start);
                    if (!field.Reaches(cell)) throw new InvalidDataException($"Seed {_r.Seed}: part of the map can't be reached");
                }
            }
        }
    }
}
