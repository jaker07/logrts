using LogRts.Sim;

namespace LogRts.Campaign;

// What each side is supplied with in a battle: where it arrives, how fast, and what the headquarters starts with. A turn is
// "turnMinutes" of battle, so what a link carries in a turn and what a battle is sent are the same goods.
public sealed partial class CampaignSim
{
    /// <summary>The steps in which the goods share the room there is, so that no good takes it all.</summary>
    const int SupplySteps = 30;

    void BattleSupply(BattleSetup setup)
    {
        setup.Region.EntryPoints.Clear();
        foreach (bool attacker in new[] { PlayerAttacks, !PlayerAttacks })
        {
            var supply = SupplyOfBattle(attacker);
            int owner = attacker == PlayerAttacks ? Owners.Player : Owners.Enemy;
            // The same two places for each side in every battle, so that a new railway moves no hill: only what comes in there differs.
            string first = owner == Owners.Player ? "west" : "east", second = owner == Owners.Player ? "south" : "north";
            int road = supply.Entries.FindIndex(e => e.Kind == "road"), other = supply.Entries.FindIndex(e => e.Kind != "road");
            setup.Region.EntryPoints.Add(new() { Id = first + "_road", Kind = "road", Edge = first, Owner = owner, Opens = road < 0 ? "" : "road" });
            setup.Region.EntryPoints.Add(new() { Id = second + "_rail", Kind = "rail", Edge = second, Owner = owner, Opens = other < 0 ? "" : supply.Entries[other].Kind });

            for (int g = 0; g < supply.Rate.Length; g++)
                if (supply.Rate[g] > 0)
                    setup.StrategicSupply.Add(new SupplySpec
                    {
                        EntryPoint = supply.By[g] == road ? first + "_road" : $"{second}_{supply.Entries[supply.By[g]].Kind}", Good = Data.Game.Goods[g].Id, PerMinute = supply.Rate[g],
                    });
            // What was bought comes the way the rest of that good does.
            if ((attacker ? State.Battle!.Attacker : State.Battle!.Defender) is { } bought)
                for (int g = 0; g < bought.Amounts.Length; g++)
                    if (bought.Amounts[g] > 0)
                        setup.StrategicSupply.Add(new SupplySpec
                        {
                            EntryPoint = supply.By[g] == road ? first + "_road" : $"{second}_{supply.Entries[supply.By[g]].Kind}", Good = Data.Game.Goods[g].Id,
                            PerMinute = bought.Amounts[g] / BattleMinutes(BattleOperation!), Total = bought.Amounts[g], Source = BoughtSource,
                        });
            var start = Enumerable.Range(0, supply.Start.Length).Where(g => supply.Start[g] > 0).ToDictionary(g => Data.Game.Goods[g].Id, g => supply.Start[g]);
            if (owner == Owners.Player) setup.StartingGoods = start;
            else setup.EnemyStartingGoods = start;
        }
        // Hard makes more at home, and that is where these goods come from.
        foreach (var commander in setup.Commanders) commander.GoodsBonus = 0;
    }

    /// <summary>The nation that feeds a side. Of several that defend together it is a major one, if there is any: it has a home to send from.</summary>
    int FeederOf(bool attacker, List<Force> defenders) =>
        attacker ? State.Battle!.Nation
        : !PlayerAttacks ? State.PlayerNation
        : defenders.Count == 0 ? AnswererOf(BattleOperation!) is >= 0 and var sender ? sender : State.Regions[BattleOperation!.Target].Controller
        : defenders.GroupBy(f => f.Nation).OrderByDescending(g => Data.Nations[g.Key].Def.Major).ThenByDescending(g => StrengthOf(g.ToList())).ThenBy(g => g.Key).First().Key;

    /// <summary>The minutes the battle can last.</summary>
    float BattleMinutes(OperationStore op) => BattleMinutes(op.Kind, PlayerAttacks);

    /// <param name="byPlayer">Whether the player is the one who attacks.</param>
    float BattleMinutes(OperationKind kind, bool byPlayer)
    {
        var rules = Data.Rules.Operations.Battle;
        return kind == OperationKind.Raid ? rules.Raid : byPlayer ? rules.Attack : rules.Defense;
    }

    /// <summary>The goods an operation really has: what was asked for, as far as they are in the region it starts from. The
    /// battle, the fight that is worked out and the forecast all go by this.</summary>
    float[] BroughtTo(OperationStore op) => StockAt(State.Regions[op.Region].Controller, op.Region).Select((v, g) => Math.Min(v, op.Goods.Length > g ? op.Goods[g] : 0)).ToArray();

    float[] ByGood(Dictionary<string, float> goods)
    {
        var amounts = new float[Data.Game.Goods.Count];
        foreach (var (id, amount) in goods) amounts[Data.Game.Good(id)] = amount;
        return amounts;
    }

    /// <summary>
    /// What a side of the battle the turn has stopped for is supplied with. The attacker is fed through the region it starts from,
    /// by that region's roads, rail and port, the defender through the neighbors of the region it holds. Both have what the turn's own supply left.
    /// On the rail grid the goods are the nation's one stock, and the levels of rail and road set only how fast they come.
    /// </summary>
    public BattleSupply SupplyOfBattle(bool attacker)
    {
        var op = BattleOperation ?? throw new InvalidOperationException("There is no battle");
        var rules = Data.Rules.Operations.Battle;
        var defenders = DefendersOf(op);
        int nation = FeederOf(attacker, defenders), place = attacker ? op.Region : op.Target, goods = Data.Game.Goods.Count;
        float minutes = BattleMinutes(op), turn = Data.Rules.TurnMinutes;
        var stock = StockAt(nation, place);
        int own_ = StockPlace(place);
        var reserved = new Dictionary<(int Place, int Good), (float Starts, float Arrives)>();

        if (SupplyShare is { } share) return GivenSupply(share, attacker, nation, op, place);

        // What the headquarters starts with: the usual, and what the forces take to an operation.
        var usual = ByGood(rules.Goods);
        float supplied = SupplyOf(defenders);
        var needs = attacker ? BroughtTo(op) : OperationNeeds(nation, Meeting(op, defenders), place).Select(n => n * supplied).ToArray();
        float[] start = new float[goods], startFree = new float[goods];
        for (int g = 0; g < goods; g++)
        {
            float wanted = usual[g] + needs[g], had = MathF.Floor(Math.Min(wanted, stock[g]));
            start[g] = Math.Max(had, MathF.Ceiling(wanted * rules.LeastSupply - 0.001f));
            startFree[g] = start[g] - had;
            if (had > 0) reserved[(own_, g)] = (had, 0);
        }

        // What goes on arriving. The goods share the room in small steps, each by what is usual of it.
        var network = new Network(this, battle: true);
        var normal = ByGood(rules.Supply);
        var rate = new float[goods];
        var taken = new Dictionary<(int Place, int Good), float>(); // by the minute
        var own = LinksOf(nation, place, place);
        float crossing = attacker ? LinksToFront(nation, op.Region, op.Target).Total / turn : float.MaxValue, roads = own.Road / turn;
        float Left(int from, int g)
        {
            from = StockPlace(from);
            float there = from == own_ ? stock[g] - reserved.GetValueOrDefault((from, g)).Starts : network.Spare(nation, from, g);
            return there / minutes - taken.GetValueOrDefault((from, g));
        }
        const float little = 0.001f;
        var open = Enumerable.Range(0, goods).Where(g => normal[g] > 0).ToList();
        for (int step = 0; step < SupplySteps && open.Count > 0; step++)
            foreach (int g in open.ToList())
            {
                float wanted = normal[g] * rules.MostSupply / SupplySteps;
                while (wanted > little)
                {
                    float room = Math.Min(wanted, crossing), here = Math.Min(room, Left(place, g));
                    // In the region itself: an attacker has it at the border, a defender moves it on the region's own roads.
                    if (!attacker) here = Math.Min(here, roads);
                    int from = own_;
                    if (here > little)
                    {
                        if (!attacker) roads -= here;
                    }
                    else
                    {
                        if (room <= little || network.Route(nation, place, p => p != place && Left(p, g) > little) is not { } route) break;
                        from = StockPlace(route.Source);
                        here = Math.Min(room, Math.Min(route.Room / turn, Left(from, g)));
                        if (here <= little / 10) break;
                        network.Use(route, here * turn);
                    }
                    if (attacker) crossing -= here;
                    taken[(from, g)] = taken.GetValueOrDefault((from, g)) + here;
                    rate[g] += here;
                    wanted -= here;
                }
                if (wanted > little) open.Remove(g);
            }

        var rateFree = new float[goods];
        for (int g = 0; g < goods; g++)
        {
            if (normal[g] <= 0) continue;
            float came = rate[g], paid = MathF.Floor(came + 0.015f); // over a battle less than one more than there is
            rate[g] = Math.Max(paid, MathF.Ceiling(normal[g] * rules.LeastSupply - 0.001f));
            // Below the floor even a fraction that got through counts: only the rest is free.
            paid = Math.Max(Math.Min(paid, rate[g]), Math.Min(rate[g], came));
            rateFree[g] = rate[g] - paid;
            if (came <= 0) continue;
            foreach (var (from, amount) in taken.Where(t => t.Key.Good == g).Select(t => (t.Key.Place, t.Value)).ToList())
                reserved[(from, g)] = (reserved.GetValueOrDefault((from, g)).Starts, amount * paid / came * minutes);
        }

        var entries = Entries(attacker ? new[] { LinksToFront(nation, op.Region, op.Target) } : LinksInto(nation, place, network));
        return new BattleSupply
        {
            Nation = nation, Start = start, StartFree = startFree, Rate = rate, RateFree = rateFree, By = Spread(entries, rate), Entries = entries,
            Reserved = reserved.OrderBy(r => r.Key.Good).ThenBy(r => r.Key.Place).Select(r => new ReservedGoods(r.Key.Place, r.Key.Good, r.Value.Starts, r.Value.Arrives)).ToList(),
        };
    }

    /// <summary>A custom battle's supply: the usual, more or less, all of it from nowhere. It comes in where the links are.</summary>
    BattleSupply GivenSupply(float share, bool attacker, int nation, OperationStore op, int place)
    {
        var (going, meeting) = BattleForces();
        var usual = ByGood(Data.Rules.Operations.Battle.Goods);
        var needs = OperationNeeds(nation, attacker ? going : meeting, place);
        var start = usual.Select((u, g) => MathF.Ceiling((u + needs[g]) * share - 0.001f)).ToArray();
        var rate = ByGood(Data.Rules.Operations.Battle.Supply).Select(n => MathF.Ceiling(n * share - 0.001f)).ToArray();
        var entries = Entries(attacker ? new[] { LinksToFront(nation, op.Region, op.Target) } : LinksInto(nation, place, new Network(this, battle: true)));
        return new BattleSupply { Nation = nation, Start = start, StartFree = start, Rate = rate, RateFree = rate, By = Spread(entries, rate), Entries = entries };
    }

    /// <summary>What an attacker's region can send on to the battle. Only its own roads, rail, port and damage count: what the
    /// enemy's side of the border is like, or how much of it has been wrecked, does not hold the attacker's supply up.</summary>
    LinkParts LinksToFront(int nation, int from, int target)
    {
        var tech = Stats(nation).Campaign;
        var state = State.Regions[from];
        return LinkBetween(Data.Theater.Regions[from], Data.Theater.Regions[target], state.Road, state.Rail, state.Port, tech.Road, tech.Rail, tech.Port) * NotWrecked(from);
    }

    /// <summary>The links into a region a nation holds or helps to hold, with what the turn has left of them.</summary>
    IEnumerable<LinkParts> LinksInto(int nation, int region, Network network)
    {
        foreach (int from in Enumerable.Range(0, State.Regions.Count).Prepend(Home))
        {
            if (from == region || BattleCapacity(nation, region, from) is not (> 0 and var all)) continue;
            yield return LinksOf(nation, region, from) * Math.Clamp(network.RoomLeft(nation, region, from) / all, 0, 1);
        }
    }

    /// <summary>Where a side's goods come in: by road, and by whichever carries more of rail and sea, which takes what the other has too.</summary>
    static List<SupplyEntry> Entries(IEnumerable<LinkParts> links)
    {
        var all = links.Aggregate(new LinkParts(), (a, b) => a + b);
        var entries = new List<SupplyEntry>();
        if (all.Road > 0) entries.Add(new("road", all.Road));
        if (all.Rail + all.Sea > 0) entries.Add(new(all.Sea > all.Rail ? "port" : "rail", all.Rail + all.Sea));
        if (entries.Count == 0) entries.Add(new("road", 0)); // a track across the border, for the floor
        return entries;
    }

    /// <summary>Gives each good to one entry, so that each has its part by its room. An entry that is left with nothing goes.</summary>
    /// <returns>The entry of each good.</returns>
    static int[] Spread(List<SupplyEntry> entries, float[] rate)
    {
        float room = entries.Sum(e => e.Room), all = rate.Sum();
        var left = entries.Select(e => room <= 0 ? 1 : e.Room / room * all).ToArray();
        var by = new int[rate.Length];
        foreach (int g in Enumerable.Range(0, rate.Length).Where(g => rate[g] > 0).OrderByDescending(g => rate[g]).ThenBy(g => g))
        {
            by[g] = Array.IndexOf(left, left.Max());
            left[by[g]] -= rate[g];
        }
        for (int e = entries.Count - 1; e >= 0; e--)
        {
            if (entries.Count == 1 || Enumerable.Range(0, rate.Length).Any(g => rate[g] > 0 && by[g] == e)) continue;
            entries.RemoveAt(e);
            for (int g = 0; g < by.Length; g++) if (by[g] > e) by[g]--;
        }
        return by;
    }

    /// <summary>
    /// What a nation can tell of the enemy's supply in the battle, from the map alone: who holds what, and the roads, rail and
    /// ports the regions are known for. Not what is in stock, what else is on the way, or what has been built or wrecked since.
    /// </summary>
    internal BattleSupply SupplyAsKnown(bool attacker)
    {
        var op = BattleOperation ?? throw new InvalidOperationException("There is no battle");
        var rules = Data.Rules.Operations.Battle;
        int nation = FeederOf(attacker, DefendersOf(op)), side = attacker ? nation : State.Regions[op.Target].Controller;
        var map = Data.Theater.Regions;
        var links = new List<LinkParts>();
        if (attacker) links.Add(LinkBetween(map[op.Region], map[op.Target], map[op.Region].Def.Road, map[op.Region].Def.Rail, map[op.Region].Def.Port));
        else
        {
            for (int r = 0; r < map.Count; r++)
                if (r != op.Target && Friendly(State.Regions[r].Controller, side)) links.Add(Known(op.Target, r));
            if (map[op.Target].Entry == nation) links.Add(EntryLink(map[op.Target], map[op.Target].Def.Rail, map[op.Target].Def.Port, 1, 1));
        }
        LinkParts Known(int a, int b)
        {
            Region from = map[a], to = map[b];
            return LinkBetween(from, to, Math.Min(from.Def.Road, to.Def.Road), Math.Min(from.Def.Rail, to.Def.Rail), Math.Min(from.Def.Port, to.Def.Port));
        }

        var normal = ByGood(rules.Supply);
        float room = links.Sum(l => l.Total) / Data.Rules.TurnMinutes, share = Math.Min(rules.MostSupply, room / Math.Max(1, normal.Sum()));
        var rate = normal.Select(n => n <= 0 ? 0 : Math.Max(MathF.Floor(n * share), MathF.Ceiling(n * rules.LeastSupply - 0.001f))).ToArray();
        var entries = Entries(links);
        return new BattleSupply { Nation = nation, Rate = rate, By = Spread(entries, rate), Entries = entries };
    }
}
