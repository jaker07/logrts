namespace LogRts.Campaign;

public sealed partial class StrategicAi
{
    AiMemory Memory => _view.Own.Ai;

    void RunArmy()
    {
        var committed = Attack();
        ChooseEffort();
        var needs = Needs();
        Reinforce(needs);
        SendSupport();
        Shift(needs, committed);
    }

    // ---- What it needs where ----

    /// <summary>The strongest enemy next to a region, leaving one neighbor out. Only one offensive a turn can come.</summary>
    float Threat(int region, int but = -1) =>
        _view.Map(region).Neighbors.Where(n => n != but && _view.IsEnemy(n)).Select(n => _view.Seen(n).Strength).DefaultIfEmpty(0).Max();

    bool IsFront(int region) => _view.Map(region).Neighbors.Any(_view.IsEnemy);
    /// <summary>Its way in from home, and key regions, are never left without a guard.</summary>
    bool IsVital(int region) => _view.Map(region).Entry == _view.Nation || _view.Map(region).Def.Key;
    float CoverAt(int region, int fortification) => Data.Cover[region] * (1 + fortification * Data.Rules.Combat.Fortification);

    float GuardFor(int region, int but = -1)
    {
        float least = IsVital(region) ? _rules.Army.Least : IsFront(region) ? _rules.Army.Least / 2 : 0;
        return Math.Max(least, Threat(region, but) * _rules.Army.Guard / CoverAt(region, _view.Region(region)!.Fortification));
    }

    /// <summary>What a region is worth taking.</summary>
    float WorthOf(int region)
    {
        var rules = _rules.Targets;
        var map = _view.Map(region);
        float worth = rules.Plain;
        if (map.Def.Key) worth += rules.Key;
        if (map.Entry >= 0) worth += rules.Entry;
        worth += rules.Deposit * map.Deposits.Sum() + rules.Facility * map.Facilities.Sum();
        // Links between the enemy's regions that go through it.
        worth += rules.Link * map.Neighbors.Count(n => _view.Controller(n) == _view.Controller(region));
        if (map.Owner == _view.Nation) worth += rules.Liberate;
        if (IsUninvolved(region)) worth += rules.Neutral;
        return worth;
    }

    /// <summary>Held by a local nation on neither side that it hasn't fallen out with and isn't allied to.</summary>
    bool IsUninvolved(int region) => !_view.IsEnemy(region) && !_view.IsFriendly(region) && _view.Own.Relations[_view.Controller(region)] > -100
        && _view.TreatyWith(_view.Controller(region)) != TreatyLevel.Alliance;

    /// <summary>Its regions and what could be attacked from each.</summary>
    IEnumerable<(int From, int Target)> Ways() =>
        from r in _view.Regions from t in _view.Map(r).Neighbors where !_view.IsFriendly(t) && _view.Seen(t).Turn >= 0 select (r, t);

    /// <summary>The strength it takes to be fairly sure of a region.</summary>
    float Required(int target) => (_view.Seen(target).Strength + _rules.Answer.Expect * Data.Rules.Operations.Help.Worth * _view.HelpExpected(target)) * CoverAt(target, _view.Seen(target).Fortification) * _rules.Army.Odds;

    /// <summary>The chance it goes by: between the one without help for the defender and the one with it.</summary>
    float ChanceOf(Forecast forecast) => forecast.Chance + (forecast.Reinforced - forecast.Chance) * _rules.Answer.Expect;

    /// <summary>
    /// Settles on the region it gathers against: what is worth the most, less the further it is from being able to take it.
    /// </summary>
    void ChooseEffort()
    {
        float pool = 0;
        for (int u = 0; u < _view.Own.Pool.Length; u++) pool += _view.Own.Pool[u] * _view.StrengthOf(u);
        float Score((int From, int Target) way)
        {
            float have = _view.StrengthIn(way.From) + pool * 0.5f, need = Required(way.Target) + GuardFor(way.From, way.Target);
            return WorthOf(way.Target) * Math.Min(1, (have + 100) / (need + 100)) + (Memory.Target == way.Target && Memory.From == way.From ? _rules.Targets.Stay : 0);
        }
        var ways = Ways().Select(w => (Way: w, Score: Score(w))).Where(w => w.Score > 0).ToList();
        if (ways.Count == 0) { (Memory.From, Memory.Target) = (-1, -1); return; }
        var best = ways.OrderByDescending(w => w.Score).ThenBy(w => w.Way.Target).ThenBy(w => w.Way.From).First().Way;
        if (best.Target != Memory.Target || best.From != Memory.From) _why($"Gathers at {Name(best.From)} against {Name(best.Target)}");
        (Memory.From, Memory.Target) = best;
    }

    /// <summary>The strength it wants in each of its regions.</summary>
    Dictionary<int, float> Needs()
    {
        var needs = _view.Regions.ToDictionary(r => r, r => GuardFor(r));
        if (Memory.From >= 0 && needs.ContainsKey(Memory.From)) needs[Memory.From] = GuardFor(Memory.From, Memory.Target) + Required(Memory.Target);
        return needs;
    }

    // ---- The operation of the turn ----

    /// <returns>The forces that take part, which can't be sent anywhere else.</returns>
    HashSet<int> Attack()
    {
        var committed = new HashSet<int>();
        float own = _view.Forces.Sum(_view.StrengthOf);
        float enemy = Enumerable.Range(0, _view.Count).Where(_view.IsEnemy).Sum(r => _view.Seen(r).Strength);
        // The stronger it is, and the longer it has waited, the less it asks for.
        float wanted = own > enemy ? Math.Max(_rules.Targets.LeastChance, _level.Chance - _rules.Targets.Impatience * Memory.Idle) : _level.Chance;

        (float Score, int From, int Target, List<Force> Forces, float Leave, Forecast Forecast)? best = null;
        foreach (var (from, target) in Ways())
        {
            if (_view.TurnsToLaunch(from) > 0) continue;
            var forces = _view.ForcesIn(from).ToList();
            float strength = forces.Sum(_view.StrengthOf), worth = WorthOf(target);
            if (strength <= 0 || worth <= 0) continue;
            float stay = Threat(from, target) > 0 || IsVital(from) ? GuardFor(from, target) / strength : 0;
            if (stay > _rules.Army.Leave) continue; // it is needed where it is
            // Fewer go when the roads can't feed them all: what is supplied fights, the rest is in the way.
            foreach (float leave in _rules.Army.Parts.Select(p => Math.Max(stay, 1 - p)).Distinct())
            {
                // Without a chance at full supply there is none with less, and that is quicker to find out.
                if (ChanceOf(_view.Forecast(OperationKind.Offensive, target, forces, leave)) < wanted) break;
                var forecast = _view.Forecast(OperationKind.Offensive, target, forces, leave, _view.SupplyExpected(OperationKind.Offensive, from, forces, leave));
                float chance = ChanceOf(forecast);
                if (chance < wanted) continue;
                float score = worth * chance - forecast.OwnLoss * forecast.Strength / 200;
                if (best == null || score > best.Value.Score) best = (score, from, target, forces, leave, forecast);
            }
        }
        if (best is { } go && Order(new PlanOperation { Kind = OperationKind.Offensive, From = go.From, Target = go.Target, Forces = go.Forces.Select(f => f.Id).ToArray(), Leave = go.Leave, Supplies = SuppliesFor(OperationKind.Offensive, ChanceOf(go.Forecast)) },
            Text($"Attacks {Name(go.Target)} from {Name(go.From)}: {go.Forecast.Strength:0} against about {go.Forecast.EnemyStrength:0}, chance {go.Forecast.Chance:0%}, {go.Forecast.Reinforced:0%} with help (wanted {wanted:0%})")))
        {
            Memory.Idle = 0;
            committed.UnionWith(go.Forces.Select(f => f.Id));
            return committed;
        }
        Memory.Idle++;
        if (Raid() is { } raiders) committed.UnionWith(raiders);
        else BuildUp();
        return committed;
    }

    /// <summary>What it buys for a battle that could go either way, from money it can do without; null for nothing.</summary>
    float[]? SuppliesFor(OperationKind kind, float chance)
    {
        if (chance > _rules.Army.Buy) return null;
        var most = _view.BoughtLimit(kind);
        var outlook = _view.MoneyOutlook();
        // What its orders of this turn cost is spent, and the crews of the turns to come are kept.
        float held = _rules.Economy.PayTurns * Math.Max(0, outlook.Pay - outlook.Income - outlook.Recurring);
        float spare = (outlook.Money + outlook.Trade - outlook.Recurring - _rules.Economy.Reserve - held) * _rules.Economy.Spend;
        float cost = _view.BoughtCost(most), share = cost <= 0 ? 0 : Math.Clamp(spare / cost, 0, 1);
        return share < 0.1f ? null : most.Select(m => MathF.Floor(m * share)).ToArray();
    }

    List<int>? Raid()
    {
        (float Score, int From, int Target, List<Force> Forces, Forecast Forecast)? best = null;
        foreach (var (from, target) in Ways())
        {
            if (!_view.IsEnemy(target) || _view.Map(target).Facilities.Sum() == 0) continue;
            var forces = _view.ForcesIn(from).ToList();
            if (forces.Sum(_view.StrengthOf) <= 0) continue;
            var forecast = _view.Forecast(OperationKind.Raid, target, forces, 0, _view.SupplyExpected(OperationKind.Raid, from, forces));
            float chance = ChanceOf(forecast), score = _view.Map(target).Facilities.Sum() * chance;
            if (chance >= _rules.Targets.RaidChance && (best == null || score > best.Value.Score)) best = (score, from, target, forces, forecast);
        }
        if (best is not { } go) return null;
        var ids = go.Forces.Select(f => f.Id).ToList();
        return Order(new PlanOperation { Kind = OperationKind.Raid, From = go.From, Target = go.Target, Forces = ids.ToArray(), Supplies = SuppliesFor(OperationKind.Raid, ChanceOf(go.Forecast)) },
            Text($"Raids {Name(go.Target)} from {Name(go.From)}, chance {go.Forecast.Chance:0%}")) ? ids : null;
    }

    void BuildUp()
    {
        int at = _view.Projects.Where(p => p.Place >= 0 && _view.Controller(p.Place) == _view.Nation).GroupBy(p => p.Place)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => g.Key).DefaultIfEmpty(Memory.From).First();
        if (at < 0 || _view.Controller(at) != _view.Nation) return;
        // Something to build there: works where it gathers, for the supply of what is to come.
        if (!_view.Projects.Any(p => p.Place == at) && !Start(new Build { Region = at, Kind = ProjectKind.Road }, "To supply an attack"))
            Start(new Build { Region = at, Kind = ProjectKind.Fortification }, "To hold what it has");
        Order(new PlanOperation { Kind = OperationKind.Buildup, From = at }, $"Builds up {Name(at)}: no attack is good enough");
    }

    // ---- Getting the army where it is needed ----

    /// <summary>Sends what waits in the pool, as much as can be fed: to vital places without a guard, then where it gathers, then to the rest of the front.</summary>
    void Reinforce(Dictionary<int, float> needs)
    {
        var pool = (int[])_view.Own.Pool.Clone();
        int fuel = Data.FuelGood;
        float room = _makes[fuel] * 0.9f - _takes[fuel] + _view.Own.Goods[fuel] / _rules.Army.Horizon;
        var one = new int[pool.Length];
        float FuelOf(int unit)
        {
            Array.Clear(one);
            one[unit] = 1;
            return _view.Upkeep(one)[fuel];
        }
        var order = needs.Keys.Select(r => (Region: r, Gap: needs[r] - _view.StrengthIn(r)))
            .OrderByDescending(x => IsVital(x.Region) && _view.StrengthIn(x.Region) < _rules.Army.Least * 0.6f)
            .ThenByDescending(x => x.Region == Memory.From).ThenByDescending(x => x.Gap).ThenBy(x => x.Region).ToList();
        foreach (var (region, gap) in order)
        {
            // Where it gathers takes all there is; the others what they lack.
            float want = region == Memory.From ? float.MaxValue : gap;
            if (want <= _rules.Army.Least * 0.1f) continue;
            // More mouths where the roads don't feed those who are there would only make all of them weaker.
            if (_view.ForcesIn(region).Any(f => Math.Min(f.Fuel, f.Ammunition) < _rules.Army.Fed)) continue;
            var send = new int[pool.Length];
            float total = Enumerable.Range(0, pool.Length).Sum(u => pool[u] * _view.StrengthOf(u));
            if (total <= 0 || room <= 0) return;
            float share = Math.Min(1, want / total);
            foreach (int u in Enumerable.Range(0, pool.Length).Where(u => pool[u] > 0 && _view.StrengthOf(u) > 0))
            {
                float each = FuelOf(u);
                int count = Math.Min((int)MathF.Ceiling(pool[u] * share), each > 0 ? (int)(Math.Max(0, room) / each) : pool[u]);
                if (count <= 0) continue;
                send[u] = count;
                pool[u] -= count;
                room -= count * each;
            }
            if (send.Sum() == 0) continue;
            string why = $"{send.Sum()} vehicles to {Name(region)}";
            if (_view.ForcesIn(region).Where(f => f.Id > 0).OrderByDescending(_view.StrengthOf).FirstOrDefault() is { } there)
            {
                for (int u = 0; u < send.Length; u++)
                    if (send[u] > 0) Order(new ReinforceForce { Force = there.Id, Unit = u, Count = send[u] });
                _why(why);
            }
            else Order(new FormForce { Region = region, Units = send }, why);
        }
    }

    /// <summary>Sends what doesn't fight to the forces that lack it, by the vehicles each has: where it gathers first, then the largest.</summary>
    void SendSupport()
    {
        var pool = _view.Own.Pool;
        if (!Support().Any(s => pool[s.Unit] > 0)) return;
        var left = Support().ToDictionary(s => s.Unit, s => pool[s.Unit]);
        foreach (var force in _view.Forces.Where(f => f.Id > 0 && _view.StrengthOf(f) > 0).OrderByDescending(f => f.Region == Memory.From).ThenByDescending(_view.StrengthOf).ThenBy(f => f.Id).ToList())
            foreach (var (unit, wanted) in Support(new[] { force }))
            {
                int count = Math.Min(left[unit], wanted - force.Units[unit]);
                if (count <= 0 || !Order(new ReinforceForce { Force = force.Id, Unit = unit, Count = count }, $"{count} {Data.Game.Units[unit].Name.ToLowerInvariant()}s to {Name(force.Region)}")) continue;
                left[unit] -= count;
            }
    }

    /// <summary>
    /// Forces with nothing to guard go to where strength is wanted, a turn's march at a time. One that is larger than its
    /// place needs is split first, and the free part goes next turn.
    /// </summary>
    void Shift(Dictionary<int, float> needs, HashSet<int> committed)
    {
        var expected = needs.Keys.ToDictionary(r => r, _view.StrengthIn);
        foreach (int region in needs.Keys.OrderBy(r => IsFront(r)).ThenBy(r => r).ToList())
        {
            var here = _view.ForcesIn(region).Where(f => !committed.Contains(f.Id) && f.Id > 0).OrderBy(_view.StrengthOf).ToList();
            if (here.Count == 0 || _view.ForcesIn(region).Any(f => committed.Contains(f.Id))) continue;
            float spare = expected[region] - needs[region];
            int goal = -1;
            float bestScore = 0;
            foreach (int other in needs.Keys)
            {
                float gap = needs[other] - expected[other];
                if (other == region || gap <= _rules.Army.Least * 0.2f || spare <= _rules.Army.Least * 0.2f) continue;
                if (Way(region, other) is not { } way) continue;
                float score = (Math.Min(gap, spare) + (other == Memory.From ? _rules.Army.Least : 0)) / way.Count;
                if (score > bestScore) (goal, bestScore) = (other, score);
            }
            // The largest that can be spared goes.
            var free = goal < 0 ? null : here.Where(f => _view.StrengthOf(f) <= spare * 1.1f).LastOrDefault();
            if (free != null)
            {
                var way = Way(region, goal)!;
                int step = way.Take(Data.Rules.Forces.RailSteps).Reverse().First(r => _view.MarchRoute(region, r) != null);
                if (Order(new MoveForce { Force = free.Id, To = step }, $"{free.Units.Sum()} vehicles from {Name(region)} toward {Name(goal)}"))
                {
                    expected[region] -= _view.StrengthOf(free);
                    expected[goal] += _view.StrengthOf(free);
                    here.Remove(free);
                }
            }
            else if (goal >= 0)
            {
                var large = here[^1];
                float share = spare / _view.StrengthOf(large);
                var part = large.Units.Select(u => (int)(u * Math.Min(share, 0.9f))).ToArray();
                if (part.Sum() > 0 && Order(new SplitForce { Force = large.Id, Units = part }, $"{part.Sum()} vehicles at {Name(region)} make ready to go to {Name(goal)}")) continue;
            }
            // What stays together fights together.
            if (goal < 0)
                for (int k = 0; k + 1 < here.Count; k++) Order(new MergeForces { Into = here[^1].Id, From = here[k].Id });
        }
    }

    /// <summary>The shortest way between two of its regions through land its side holds, without the first.</summary>
    List<int>? Way(int from, int to)
    {
        var before = new Dictionary<int, int> { [from] = -1 };
        var open = new Queue<int>();
        open.Enqueue(from);
        while (open.TryDequeue(out int r))
        {
            if (r == to)
            {
                var way = new List<int>();
                for (int k = to; k != from; k = before[k]) way.Add(k);
                way.Reverse();
                return way;
            }
            foreach (int next in _view.Map(r).Neighbors)
                if (_view.IsFriendly(next) && before.TryAdd(next, r)) open.Enqueue(next);
        }
        return null;
    }
}
