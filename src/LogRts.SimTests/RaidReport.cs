using System.Numerics;
using LogRts.Sim;
using LogRts.Sim.Ai;

namespace LogRts.SimTests;

/// <summary>
/// What became of one side's raids over a whole battle, for <c>duel --raids</c>: the commander's own log is too
/// short for that. Looks at both sides from outside, as nobody in the battle can, and changes nothing.
/// </summary>
sealed class RaidReport
{
    const float Near = 300;

    sealed class Raid
    {
        public int Id, Company, Went;
        public float Began, SetOut, InPlace, Left, Ended;
        public Vector2 Target;
        public string Why = "", End = "";
        public int Building;
        public float ToTraffic = float.MaxValue;
        public HashSet<int> Units = new(), Passed = new(), Seen = new();
        public int Lost, Trucks, Others;
        /// <summary>When it turned back: how far it was from its target and from the enemy's headquarters, and who was near it.</summary>
        public string Met = "";
    }

    readonly BattleSim _sim;
    readonly CommanderState _state;
    readonly int _owner;
    readonly List<Raid> _raids = new();
    readonly Dictionary<string, int> _idle = new();
    readonly List<string> _losses = new();
    Dictionary<int, Unit> _before = new();
    LogEntry? _last;

    /// <summary>Everything the commander wrote, from the start.</summary>
    public List<LogEntry> Log { get; } = new();

    public RaidReport(BattleSim sim, CommanderState state) { _sim = sim; _state = state; _owner = state.Owner; }

    float Minute => _sim.State.Tick / 600f;
    bool Hauls(in Unit u) => _sim.Data.Units[u.Type].Role is "logistics" or "tanker" or "ammo";
    bool Armed(in Unit u) => _sim.Stats.Units[u.Type].Range > 0 || _sim.Stats.Units[u.Type].DroneCapacity > 0;

    /// <summary>Called once a second, right after the commander has had its turn with its operations.</summary>
    public void Look()
    {
        Burn();
        int from = _last == null ? 0 : _state.Log.LastIndexOf(_last) + 1;
        var said = _state.Log.Skip(from).ToList();
        Log.AddRange(said);
        _last = _state.Log.LastOrDefault();

        var now = new Dictionary<int, Unit>();
        for (int i = 0; i < _sim.State.UnitCount; i++) now[_sim.State.Units[i].Id] = _sim.State.Units[i];
        var gone = _before.Where(u => !now.ContainsKey(u.Key)).Select(u => u.Value).ToList();

        foreach (var op in _state.Operations.Where(o => o.Kind == OperationKind.Raid))
        {
            var raid = _raids.Find(r => r.Id == op.Id);
            if (raid == null)
            {
                _raids.Add(raid = new Raid { Id = op.Id, Company = op.Company, Began = Minute, Target = op.Target, Why = op.Why, Building = op.TargetBuilding });
                raid.Units.UnionWith(op.Units);
                foreach (var route in _sim.State.Routes.Where(r => r.Owner != _owner && r.Company == 0 && r.Trucks + r.Convoys.Count > 0))
                    if (_sim.RouteCells(route) is { } cells)
                        raid.ToTraffic = MathF.Min(raid.ToTraffic, cells.Min(c => Vector2.Distance(_sim.Map.Center(c), op.Target)));
            }
            if (op.Phase >= OperationPhase.Approach && raid.SetOut == 0) (raid.SetOut, raid.Went) = (Minute, op.Units.Count);
            if (op.Phase >= OperationPhase.Strike && raid.InPlace == 0 && raid.Left == 0 && op.Phase == OperationPhase.Strike) raid.InPlace = Minute;
            if (op.Phase == OperationPhase.Withdraw && raid.Left == 0) raid.Left = Minute;
        }
        foreach (var raid in _raids.Where(r => r.Ended == 0))
        {
            foreach (var e in said.Where(e => e.Text.StartsWith($"Raid {raid.Id}, withdraw") || e.Text.StartsWith($"Raid {raid.Id}, done")))
                raid.End += (raid.End == "" ? "" : " / ") + e.Text[(e.Text.IndexOf(':') + 2)..];
            var units = now.Values.Where(u => raid.Units.Contains(u.Id)).ToList();
            if (raid.Left > 0 && raid.Met == "" && units.Count > 0)
            {
                var at = Squads.Centre(units);
                var enemy = _sim.State.Buildings.First(b => b.Owner != _owner && _sim.Def(b).Id == "headquarters").Center;
                var near = now.Values.Where(u => u.Owner != _owner && Armed(u) && Vector2.Distance(u.Pos, at) < 250).GroupBy(u => u.Type);
                raid.Met = $"{Vector2.Distance(at, raid.Target):0} m short, target {Vector2.Distance(raid.Target, enemy):0} from their HQ, met {string.Join("+", near.Select(g => $"{g.Count()} {_sim.Data.Units[g.Key].Id}"))}";
            }
            raid.Lost += gone.Count(u => raid.Units.Contains(u.Id));
            if (raid.InPlace > 0 && raid.Left == 0)
                foreach (var u in now.Values.Where(u => u.Owner != _owner && Hauls(u) && u.Mode == UnitMode.Road && Vector2.Distance(u.Pos, raid.Target) < 180))
                {
                    raid.Passed.Add(u.Id);
                    if (u.Spotted) raid.Seen.Add(u.Id);
                }
            foreach (var u in gone.Where(u => u.Owner != _owner && units.Any(r => Vector2.Distance(r.Pos, u.Pos) < Near)))
                if (Hauls(u)) raid.Trucks++; else raid.Others++;
            if (!_state.Operations.Exists(o => o.Id == raid.Id)) raid.Ended = Minute;
        }
        foreach (var u in gone.Where(u => u.Owner != _owner && Hauls(u)))
        {
            var killers = now.Values.Where(k => k.Owner == _owner && Armed(k) && Vector2.Distance(k.Pos, u.Pos) < Near).ToList();
            string by = killers.Count == 0 ? "nobody near" : string.Join("+", killers.Select(k => _raids.Exists(r => r.Ended == 0 && r.Units.Contains(k.Id)) ? "raid"
                : _state.ScoutIds.Contains(k.Id) ? "scout" : _state.Operations.Exists(o => o.Kind == OperationKind.Defend && o.Companies.Contains(k.Company)) ? "defense" : k.Route != 0 ? "escort" : "idle").Distinct().Order());
            _losses.Add($"{Minute,6:0.0} {_sim.Data.Units[u.Type].Id} {(u.Route == 0 ? "off route" : u.Mode.ToString())} killed by: {by}");
        }
        if (_sim.State.Tick % 600 < 10) Idle(now.Values);
        if (_sim.State.Tick % 3000 < 10) Army(now.Values.Where(u => u.Owner == _owner).ToList());
        _before = now;
    }

    /// <summary>Each minute: why no raid is under way.</summary>
    void Idle(IEnumerable<Unit> units)
    {
        if (Minute < _sim.Data.AiRules.Difficulties[_state.Difficulty].FirstRaidMinute) return;
        void Count(string what) => _idle[what] = _idle.GetValueOrDefault(what) + 1;
        foreach (var group in _sim.Data.AiRules.Forces.Groups.Where(g => g.Purpose == "raid"))
        {
            var members = units.Where(u => u.Owner == _owner && u.Company == group.Company && Armed(u)).ToList();
            float Fuel(Unit u) => u.Fuel / _sim.Stats.Units[u.Type].FuelCapacity;
            float Ammo(Unit u) => u.Ammo / _sim.Stats.Units[u.Type].AmmoCapacity;
            int need = _sim.Data.AiRules.Raids.FewestVehicles;
            if (_state.Operations.Exists(o => o.Kind == OperationKind.Raid && o.Company == group.Company)) Count("raiding");
            else if (_state.Operations.Exists(o => o.Kind == OperationKind.Defend && o.Companies.Contains(group.Company))) Count("defending");
            else if (members.Count < need) Count("too few vehicles");
            else if (members.Count(u => Fuel(u) >= _sim.Data.AiRules.Raids.FuelToGo) < need) Count(members.Count(u => Fuel(u) <= 0.01f) > 0 ? "no fuel, some stranded" : "low on fuel");
            else if (members.Average(Ammo) < 0.5f) Count("low on ammunition");
            else if (_sim.State.Tick < _state.NextRaidAt) Count("waiting for the gap");
            else Count("ready, no target");
        }
    }

    readonly List<string> _army = new(), _fuelLines = new();
    readonly Dictionary<string, float> _burnt = new();
    float _refining, _pumping;

    /// <summary>What its vehicles burn, by kind, and how far its wells and refineries run.</summary>
    void Burn()
    {
        for (int i = 0; i < _sim.State.UnitCount; i++)
        {
            ref readonly var u = ref _sim.State.Units[i];
            if (u.Owner != _owner || u.Mode == UnitMode.Docked || u.Fuel <= 0) continue;
            ref readonly var st = ref _sim.Stats.Units[u.Type];
            float drive = st.FuelPerKm * u.Speed / 1000;
            string key = _sim.Data.Units[u.Type].Id + (drive > st.FuelIdle ? "" : "(idle)");
            _burnt[key] = _burnt.GetValueOrDefault(key) + MathF.Max(drive, st.FuelIdle);
        }
        foreach (var b in _sim.State.Buildings.Where(b => b.Owner == _owner && b.Complete))
        {
            if (_sim.Def(b).Id == "refinery" && b.Status == BuildingStatus.Working) _refining++;
            if (_sim.Def(b).Id == "oil_well" && b.Status == BuildingStatus.Working) _pumping += _sim.DepositShare(b);
            if (_sim.Stats.Buildings[b.Type].PowerFuel >= 0 && b.Status == BuildingStatus.Working && b.Hub is { } hub)
            {
                float built = _sim.Stats.Buildings[hub.Type].PowerOutput, gen = hub.PowerSupply - built;
                if (gen > 0) _burnt["generators"] = _burnt.GetValueOrDefault("generators") + _sim.Stats.Buildings[b.Type].FuelPerSecond * Math.Clamp((hub.PowerDemand - built) / gen, 0, 1);
            }
        }
    }

    /// <summary>Every ten minutes: what it has and where it is.</summary>
    void Army(List<Unit> own)
    {
        var hq = _sim.State.Buildings.Find(b => b.Owner == _owner && _sim.Def(b).Id == "headquarters");
        if (hq == null) return;
        string groups = string.Join(" ", Enumerable.Range(0, 7).Select(c => $"g{c}:{own.Count(u => u.Company == c && Armed(u))}"));
        string empty = $"dry {own.Count(u => Armed(u) && u.Fuel <= 0)} no ammo {own.Count(u => Armed(u) && _sim.Stats.Units[u.Type].AmmoCapacity > 0 && u.Ammo < _sim.Stats.Units[u.Type].AmmoPerShot)}";
        var stock = string.Join(" ", new[] { "fuel", "ammunition", "steel", "parts", "electronics", "crude_oil", "copper", "rare_earths" }.Select(g => $"{g} {hq.Stock[_sim.Data.Good(g)]:0}"));
        foreach (var b in _sim.State.Buildings.Where(b => b.Owner == _owner && b != hq && _sim.Def(b).Hub != null && _sim.Def(b).Buildable))
            stock += $" / depot {Vector2.Distance(b.Center, hq.Center):0} m: fuel {b.Stock[_sim.Data.Good("fuel")]:0} ammo {b.Stock[_sim.Data.Good("ammunition")]:0}, "
                + string.Join(",", _sim.State.Buildings.Where(m => m.Hub == b && m != b).Select(m => _sim.Def(m).Id));
        int f = _sim.Data.Good("fuel");
        stock += " / refineries " + string.Join(",", _sim.State.Buildings.Where(b => b.Owner == _owner && _sim.Def(b).Id == "refinery")
            .Select(b => $"{b.Status} hub {(b.Hub == hq ? "hq" : b.Hub == null ? "none" : "depot")} has {b.Stock[f]:0}/{b.Stock[_sim.Data.Good("crude_oil")]:0}"));
        stock += $" / in tanks {_sim.State.Units.Take(_sim.State.UnitCount).Where(u => u.Owner == _owner).Sum(u => u.Fuel + (_sim.Data.Units[u.Type].Tender?.Good == "fuel" ? u.Store : 0) + (u.CargoGood == f ? u.Cargo : 0)):0}";
        string routes = string.Join(" ", _sim.State.Routes.Where(r => r.Owner == _owner && r.Company == 0).GroupBy(r => r.Status).Select(g => $"{g.Key}:{g.Count()}"));
        string wants = string.Join("; ", _state.Wants.Take(3).Select(w => $"{(w.Kind == WantKind.Unit ? _sim.Data.Units[w.Type].Id : _sim.Data.Buildings[w.Type].Id)} ({w.Reason})"));
        string Wells() => string.Join(",", _sim.State.Buildings.Where(b => b.Owner == _owner && _sim.Def(b).Id == "oil_well").Select(b => $"{_sim.DepositShare(b):0.0}{(b.Hub == null ? "r" : "")}"));
        string fuel = $"fuel/min: in refined {_refining / 300 * 18:0} of {30 * _pumping / 300:0} crude, wells {Wells()}; out {_burnt.Values.Sum() / 5:0} ({string.Join(" ", _burnt.OrderByDescending(b => b.Value).Take(7).Select(b => $"{b.Key} {b.Value / 5:0.0}"))})";
        _burnt.Clear(); _refining = _pumping = 0;
        _fuelLines.Add($"{Minute,5:0} {fuel}; fuel routes {string.Join(",", _sim.State.Routes.Where(r => r.Owner == _owner && r.Good == _sim.Data.Good("fuel")).Select(r => $"{(_sim.FindBuilding(r.From)?.EntryPoint != null ? "home" : "out")} {r.Status} {r.Delivered:0}"))}");
        _army.Add($"{Minute,5:0} {groups} {empty} trucks {own.Count(u => _sim.Data.Units[u.Type].Id == "cargo_truck")} tankers {own.Count(u => _sim.Data.Units[u.Type].Id == "fuel_tanker")} | {stock} | {routes} | {wants}");
    }

    public void Print(string name)
    {
        Console.WriteLine($"  {name}: {_raids.Count} raids; group-minutes: {string.Join(", ", _idle.OrderByDescending(i => i.Value).Select(i => $"{i.Key} {i.Value}"))}");
        string At(float m) => m == 0 ? "    -" : $"{m,5:0.0}";
        foreach (var r in _raids)
            Console.WriteLine($"    {At(r.Began)} g{r.Company} {r.Why,-22} out{At(r.SetOut)} ({r.Went}) there{At(r.InPlace)} left{At(r.Left)} end{At(r.Ended)}  "
                + $"{(r.ToTraffic == float.MaxValue ? "no traffic" : $"{r.ToTraffic,4:0} m off")}  passed {r.Passed.Count} seen {r.Seen.Count}  killed {r.Trucks} trucks {r.Others} other, lost {r.Lost}  {r.End}  {r.Met}");
        foreach (var line in _army) Console.WriteLine("      has " + line);
        foreach (var line in _fuelLines) Console.WriteLine("      fuel " + line);
        foreach (var line in _losses) Console.WriteLine("      took " + line);
    }
}
