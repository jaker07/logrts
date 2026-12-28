using LogRts.Sim;
using LogRts.Sim.Ai;

namespace LogRts.Campaign;

public sealed partial class CampaignSim
{
    /// <summary>The major nation whose side a nation is on, or -1.</summary>
    public int SideOf(int nation) => State.Nations[nation].Side;
    /// <summary>The same nation, or one on its side.</summary>
    public bool Friendly(int a, int b) => a == b || SideOf(a) >= 0 && SideOf(a) == SideOf(b);
    /// <summary>On the two sides of the war. A local nation that has joined neither is at war with nobody.</summary>
    public bool AtWar(int a, int b) => SideOf(a) >= 0 && SideOf(b) >= 0 && SideOf(a) != SideOf(b);
    /// <summary>The other major nation.</summary>
    public int EnemyOf(int major) => Enumerable.Range(0, State.Nations.Count).First(n => n != major && Data.Nations[n].Def.Major);

    public Force? FindForce(int id) => id <= 0 ? null : State.Forces.Find(f => f.Id == id);

    /// <summary>What one vehicle of a type counts for, whole and supplied, by the same measure as in battle.</summary>
    public float StrengthOf(int nation, int unit) => Strength.Full(Stats(nation).Units[unit], Data.Game);

    /// <summary>What a force counts for with full supply.</summary>
    public float StrengthOf(Force force) => StrengthOf(force.Nation, force.Units, force.HealthOf);

    float StrengthOf(int nation, int[] units, Func<int, float> health)
    {
        float sum = 0;
        for (int u = 0; u < units.Length; u++)
            if (units[u] > 0) sum += units[u] * StrengthOf(nation, u) * health(u);
        return sum;
    }

    float StrengthOf(IEnumerable<Force> forces) => forces.Sum(StrengthOf);

    /// <summary>Forces in a region that fight for whoever is on a nation's side.</summary>
    List<Force> ForcesOf(int nation, int region) => State.Forces.Where(f => f.Region == region && Friendly(f.Nation, nation)).ToList();

    /// <summary>How well supplied a group is, 0 to 1: the lesser of fuel and ammunition, each force by its strength.</summary>
    float SupplyOf(IReadOnlyCollection<Force> forces)
    {
        float total = StrengthOf(forces);
        return total <= 0 ? 1 : forces.Sum(f => StrengthOf(f) * Math.Min(f.Fuel, f.Ammunition)) / total;
    }

    /// <summary>The share of a group's strength that has something to shoot, given how much of each kind there is.</summary>
    float AmmunitionShare(int nation, int[] units, float shells, float drones)
    {
        float total = 0, armed = 0;
        for (int u = 0; u < units.Length; u++)
        {
            if (units[u] == 0) continue;
            float strength = units[u] * StrengthOf(nation, u);
            total += strength;
            armed += strength * (Stats(nation).Units[u].DroneCapacity > 0 ? drones : shells);
        }
        return total > 0 ? armed / total : 1;
    }

    // ---- Forming, splitting, moving ----

    Force NewForce(int nation, int region, int id = 0)
    {
        var force = new Force { Id = id > 0 ? id : ++State.LastId, Nation = nation, Region = region, Units = new int[Data.Game.Units.Count] };
        State.Forces.Add(force);
        return force;
    }

    /// <summary>
    /// Splits or merges forces at once instead of at the end of the turn: they stand in one region, and only who belongs to what changes.
    /// What was ordered of a force that is merged away goes over to the one it joins.
    /// </summary>
    /// <returns>Why it was refused, or null if it was done.</returns>
    public string? Regroup(int nation, CampaignOrder order)
    {
        if (order is not (SplitForce or MergeForces)) throw new ArgumentException("Only splitting and merging are done at once");
        if (State.Over) return "The war is over";
        if (State.Battle != null) return "A battle comes first";
        if (order.Refusal(this, nation) is { } no) return no;
        if (order is MergeForces merge)
        {
            var waiting = State.Orders.Where(p => p.Nation == nation).Select(p => p.Order).ToList();
            var plan = waiting.OfType<PlanOperation>().LastOrDefault(p => p.Forces.Contains(merge.From));
            // Merging it anyway would send vehicles into the attack that weren't chosen for it.
            if (plan != null && !plan.Forces.Contains(merge.Into)) return "Only one of them takes part in the planned attack";
            if (plan != null) plan.Forces = plan.Forces.Where(f => f != merge.From).ToArray();
            foreach (var sent in waiting.OfType<ReinforceForce>().Where(r => r.Force == merge.From)) sent.Force = merge.Into;
            foreach (var move in waiting.OfType<MoveForce>().Where(m => m.Force == merge.From)) Withdraw(nation, move);
        }
        order.Apply(this, nation);
        return null;
    }

    /// <summary>Takes vehicles out of a force into a new one beside it.</summary>
    internal Force Split(Force from, int[] units)
    {
        var part = NewForce(from.Nation, from.Region);
        (part.Fuel, part.Ammunition, part.Moved, part.Fought) = (from.Fuel, from.Ammunition, from.Moved, from.Fought);
        for (int u = 0; u < units.Length; u++)
        {
            if (units[u] <= 0) continue;
            part.Add(u, units[u], from.HealthOf(u));
            from.Units[u] -= units[u];
        }
        return part;
    }

    internal void Merge(Force into, Force from)
    {
        float a = Math.Max(1, into.Units.Sum()), b = from.Units.Sum();
        into.Fuel = (into.Fuel * a + from.Fuel * b) / (a + b);
        into.Ammunition = (into.Ammunition * a + from.Ammunition * b) / (a + b);
        into.Moved |= from.Moved;
        into.Fought |= from.Fought;
        for (int u = 0; u < from.Units.Length; u++) into.Add(u, from.Units[u], from.HealthOf(u));
        State.Forces.Remove(from);
    }

    /// <summary>
    /// The way a force can go in one turn through land its side holds or may pass through, without the region it is in: one step over any
    /// border, or more along rail that isn't wrecked. Null when it can't get there.
    /// </summary>
    public int[]? MarchRoute(int nation, int from, int to)
    {
        bool Open(int r) => MayEnter(nation, r);
        if (from == to || !Open(to)) return null;
        var regions = Data.Theater.Regions;
        if (regions[from].Neighbors.Contains(to)) return new[] { to };
        bool Rail(int r) => State.Regions[r].Rail > 0 && State.Regions[r].TransportDamage < 0.5f;
        if (!Rail(from)) return null;
        var before = new Dictionary<int, int> { [from] = -1 };
        var layer = new List<int> { from };
        for (int step = 0; step < Data.Rules.Forces.RailSteps; step++)
        {
            var further = new List<int>();
            foreach (int r in layer)
                foreach (int next in regions[r].Neighbors)
                    if (Open(next) && Rail(next) && before.TryAdd(next, r)) further.Add(next);
            if (before.ContainsKey(to))
            {
                var way = new List<int>();
                for (int r = to; r != from; r = before[r]) way.Add(r);
                way.Reverse();
                return way.ToArray();
            }
            layer = further;
        }
        return null;
    }

    /// <summary>What mending a nation's forces in a place would take this turn, by good.</summary>
    float[] ForceRepairNeeds(int nation, int place)
    {
        var needs = new float[Data.Game.Goods.Count];
        var rules = Data.Rules.Forces;
        foreach (var force in State.Forces.Where(f => f.Nation == nation && f.Region == place && f.Health.Length > 0))
            for (int u = 0; u < force.Units.Length; u++)
            {
                float part = Math.Min(1 - force.Health[u], rules.RepairPerTurn) * force.Units[u] * rules.RepairCost;
                if (part <= 0) continue;
                var cost = Stats(nation).UnitCosts[u];
                for (int g = 0; g < needs.Length; g++) needs[g] += cost[g] * part;
            }
        return needs;
    }

    /// <summary>Damaged vehicles are mended in regions their nation holds, as far as the goods there allow.</summary>
    void RepairForces()
    {
        foreach (var here in State.Forces.Where(f => f.Health.Length > 0 && Holds(f.Nation, f.Region)).GroupBy(f => (f.Nation, f.Region)).ToList())
        {
            var needs = ForceRepairNeeds(here.Key.Nation, here.Key.Region);
            float[] stock = StockAt(here.Key.Nation, here.Key.Region), free = FreeAt(here.Key.Nation, here.Key.Region, SupplyUse.Repairs);
            float part = 1;
            for (int g = 0; g < needs.Length; g++)
                if (needs[g] > 0) part = Math.Min(part, free[g] / needs[g]);
            // Local nations look after their own: they have no industry for it in the campaign.
            if (!Data.Nations[here.Key.Nation].Def.Major) part = 1;
            else for (int g = 0; g < needs.Length; g++) Note(here.Key.Nation, SupplyUse.Repairs, g, needs[g], needs[g] * part, free[g] < needs[g] - 0.01f);
            if (Data.Nations[here.Key.Nation].Def.Major) for (int g = 0; g < needs.Length; g++) TakeFrom(stock, here.Key.Region, g, needs[g] * part);
            foreach (var force in here)
            {
                for (int u = 0; u < force.Units.Length; u++)
                    force.Health[u] = force.Units[u] == 0 ? 1 : Math.Min(1, force.Health[u] + Math.Min(1 - force.Health[u], Data.Rules.Forces.RepairPerTurn) * part);
                if (force.Health.All(h => h >= 0.999f)) force.Health = Array.Empty<float>();
            }
        }
    }

    /// <summary>Local nations bring their garrisons back up to what they began with, a little each turn.</summary>
    void RegrowGarrisons()
    {
        for (int n = 0; n < State.Nations.Count; n++)
        {
            if (Data.Nations[n].Def.Major) continue;
            foreach (var (region, start) in Data.StartingForces(n))
            {
                if (!Holds(n, region)) continue;
                var force = State.Forces.Find(f => f.Nation == n && f.Region == region);
                for (int u = 0; u < start.Length; u++)
                {
                    int have = State.Forces.Where(f => f.Nation == n && f.Region == region).Sum(f => f.Units[u]);
                    // A part of a vehicle is the chance of a whole one.
                    float due = Math.Min(start[u] * Data.Rules.Garrison.Regrow, start[u] - have);
                    if (due <= 0) continue;
                    int come = (int)due + (State.Rng.Chance(due - (int)due) ? 1 : 0);
                    if (come > 0) (force ??= NewForce(n, region)).Add(u, come, 1);
                }
            }
        }
    }
}
