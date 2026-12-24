namespace LogRts.Campaign;

public sealed partial class CampaignSim
{
    /// <summary>Whether a nation may move goods through what another holds.</summary>
    /// <param name="seller">A nation whose goods are being fetched: its own regions are open to them.</param>
    public bool CanUse(int holder, int user) =>
        Friendly(holder, user) || !State.Nations[holder].Embargoes[user] && (TreatyLevelWith(user, holder) >= TreatyLevel.Passage
            || State.Nations[holder].Transit[user] switch
            {
                0 => State.Nations[user].Relations[holder] >= Data.Rules.Relations.Transit,
                var said => said > 0,
            });

    /// <summary>
    /// How much can go between two places in a turn for a nation: neighbors by road and rail, ports on one sea by ship, and
    /// an entry region from home. Zero where nothing can.
    /// </summary>
    public float Capacity(int nation, int a, int b, int seller = -1)
    {
        if (a == Home) (a, b) = (b, a);
        bool Open(int holder) => holder == seller || CanUse(holder, nation);
        int here = State.Regions[a].Controller;
        if (!Open(here)) return 0;
        if (b == Home ? Data.Theater.Regions[a].Entry != nation || here != nation : !Open(State.Regions[b].Controller)) return 0;
        return WholeLinks(nation, a, b).Total * NotWrecked(a, b);
    }

    /// <summary>What can go between two places in a turn, by how it goes.</summary>
    readonly record struct LinkParts(float Road, float Rail, float Sea)
    {
        public float Total => Road + Rail + Sea;
        public static LinkParts operator +(LinkParts a, LinkParts b) => new(a.Road + b.Road, a.Rail + b.Rail, a.Sea + b.Sea);
        public static LinkParts operator *(LinkParts a, float share) => new(a.Road * share, a.Rail * share, a.Sea * share);
    }

    /// <summary>The links between two regions, or between an entry region and home, as they stand, whoever holds them. From a
    /// region to itself: its own roads.</summary>
    LinkParts LinksOf(int nation, int a, int b) => WholeLinks(nation, a, b) * NotWrecked(a, b);

    /// <summary>The share of the links between two places that damage leaves. That of the worse end counts.</summary>
    float NotWrecked(int a, int b) =>
        1 - (a == Home ? State.Regions[b].TransportDamage : b == Home ? State.Regions[a].TransportDamage : Math.Max(State.Regions[a].TransportDamage, State.Regions[b].TransportDamage));

    /// <summary>The links between two places as they would be without damage.</summary>
    LinkParts WholeLinks(int nation, int a, int b)
    {
        if (a == Home) (a, b) = (b, a);
        var tech = Stats(nation).Campaign;
        var from = State.Regions[a];
        var region = Data.Theater.Regions[a];
        if (b == Home) return EntryLink(region, from.Rail, from.Port, tech.Rail, tech.Port);
        var to = State.Regions[b];
        return LinkBetween(region, Data.Theater.Regions[b], Math.Min(from.Road, to.Road), Math.Min(from.Rail, to.Rail), Math.Min(from.Port, to.Port), tech.Road, tech.Rail, tech.Port);
    }

    /// <param name="road">The lesser of the two ends' levels; so for rail and port.</param>
    LinkParts LinkBetween(Region a, Region b, int road, int rail, int port, float byRoad = 1, float byRail = 1, float bySea = 1)
    {
        var links = Data.Rules.Links;
        if (a.Index == b.Index) return new(links.Road[road] * byRoad, 0, 0);
        bool near = a.Neighbors.Contains(b.Index);
        return new(near ? links.Road[road] * byRoad : 0, near ? links.Rail[rail] * byRail : 0, a.SharesSea(b) ? links.Sea[port] * bySea : 0);
    }

    /// <summary>An entry region's link with home: by rail or by sea, whichever carries more.</summary>
    LinkParts EntryLink(Region region, int railLevel, int portLevel, float byRail, float bySea)
    {
        var links = Data.Rules.Links;
        float port = region.Coastal ? links.EntryPort[portLevel] * bySea : 0;
        float rail = region.AtMapEdge ? links.EntryRail[railLevel] * byRail : 0;
        return port > rail ? new(0, 0, port) : new(0, rail, 0);
    }

    /// <summary>The region network during one turn: what each link has left, and what each place keeps for itself.</summary>
    sealed class Network
    {
        /// <param name="Places">From the source to the destination.</param>
        public sealed record Path(int Nation, int[] Places, float Room)
        {
            public int Source => Places[0];
        }

        readonly CampaignSim _sim;
        readonly Dictionary<(int, int), float> _used = new();
        readonly Dictionary<(int, int), float> _flows = new();
        readonly Dictionary<(int Nation, int Place), (float[] Operation, float[] Upkeep, float[] Inputs, bool[] Makes, Priority[] Rank)> _wants = new();
        readonly int _home;

        /// <param name="afterSupply">What the turn's supply sent along the links has used them up already.</param>
        public Network(CampaignSim sim, bool afterSupply = false)
        {
            _sim = sim;
            _home = sim.State.Regions.Count; // the node after the last region
            if (!afterSupply) return;
            foreach (var flow in sim.State.Flows)
            {
                var link = Link(Node(flow.From), Node(flow.To));
                _used[link] = _used.GetValueOrDefault(link) + flow.Amount;
            }
        }

        (float[] Operation, float[] Upkeep, float[] Inputs, bool[] Makes, Priority[] Rank) Wants(int nation, int place)
        {
            if (_wants.TryGetValue((nation, place), out var known)) return known;
            int goods = _sim.Data.Game.Goods.Count, fuel = _sim.Data.FuelGood;
            var operation = new float[goods];
            if (_sim.State.Nations[nation].Operation is { } next && next.Region == place) Add(operation, next.Goods);
            var upkeep = (float[])operation.Clone();
            Add(upkeep, _sim.UpkeepAt(nation, place));

            var plans = _sim.Plans(nation, place);
            var takes = new float[goods];
            var makes = new float[goods];
            var rank = new Priority[goods];
            Array.Fill(rank, Priority.Low);
            foreach (var plan in plans)
            {
                Add(takes, plan.Inputs);
                Add(makes, plan.Outputs);
                takes[fuel] += plan.Fuel;
                for (int g = 0; g < goods; g++)
                    if (plan.Inputs[g] > 0 || g == fuel && plan.Fuel > 0) rank[g] = Higher(rank[g], plan.Priority);
            }
            _sim.AddOtherNeeds(nation, place, takes, rank);
            // What is made here needn't be brought, except fuel: power is drawn before anything is made.
            var inputs = new float[goods];
            for (int g = 0; g < goods; g++) inputs[g] = g == fuel ? takes[g] : Math.Max(0, takes[g] - makes[g]);
            return _wants[(nation, place)] = (operation, upkeep, inputs, makes.Select(m => m > 0).ToArray(), rank);
        }

        static void Add(float[] to, float[] from)
        {
            for (int g = 0; g < to.Length; g++) to[g] += from[g];
        }

        static Priority Higher(Priority a, Priority b)
        {
            static int Order(Priority p) => p == Priority.High ? 0 : p == Priority.Normal ? 1 : 2;
            return Order(a) <= Order(b) ? a : b;
        }

        /// <summary>What the next operation wants in a place.</summary>
        public float[] Operation(int nation, int place) => Wants(nation, place).Operation;
        /// <summary>The same with the upkeep of the forces there on top.</summary>
        public float[] Upkeep(int nation, int place) => Wants(nation, place).Upkeep;
        /// <summary>What the place's own industry wants brought in.</summary>
        public float[] Inputs(int nation, int place) => Wants(nation, place).Inputs;
        public Priority Rank(int nation, int place, int good) => Wants(nation, place).Rank[good];
        public bool Makes(int nation, int place, int good) => Wants(nation, place).Makes[good];

        /// <summary>What a place has of a good beyond its own needs and what it has been told to keep.</summary>
        public float Spare(int nation, int place, int good)
        {
            var wants = Wants(nation, place);
            var keep = place == Home ? _sim.State.Nations[nation].Keep : _sim.State.Regions[place].Keep;
            // At home, goods wanted by production lines are no reason to hold back: the lines had theirs first.
            float needed = wants.Upkeep[good] + wants.Inputs[good] + keep[good];
            return Math.Max(0, _sim.StockAt(nation, place)[good] - needed);
        }

        int Node(int place) => place == Home ? _home : place;
        int Place(int node) => node == _home ? Home : node;
        static (int, int) Link(int a, int b) => a < b ? (a, b) : (b, a);

        float Room(int nation, int a, int b, int seller) =>
            _sim.Capacity(nation, Place(a), Place(b), seller) - _used.GetValueOrDefault(Link(a, b));

        /// <summary>What is left of a link between two places.</summary>
        public float RoomLeft(int nation, int a, int b) => Room(nation, Node(a), Node(b), -1);

        /// <summary>
        /// The shortest way with room to it from somewhere that will do, searched outward from the destination. Among
        /// sources equally near, the region with the lowest index, and home after the regions.
        /// </summary>
        /// <param name="seller">Whose regions the goods come from, when they aren't the nation's own.</param>
        /// <param name="least">The room every link must have: more than a trifle for what can't be split.</param>
        /// <param name="guest">A nation whose regions are open besides, as a buyer's are to what it buys.</param>
        public Path? Route(int nation, int to, Func<int, bool> source, int seller = -1, float least = Trifle, int guest = -1)
        {
            int owner = seller >= 0 ? seller : nation;
            int open = seller >= 0 ? seller : guest;
            int start = Node(to);
            var theater = _sim.Data.Theater;
            var next = new Dictionary<int, int> { [start] = -1 }; // the step from each node toward the destination
            var layer = new List<int> { start };
            while (layer.Count > 0)
            {
                var further = new List<int>();
                foreach (int node in layer)
                {
                    // Home is an end of a route, not a way from one entry region to another.
                    if (node == _home && node != start) continue;
                    foreach (int other in Neighbors(nation, node))
                        if (!next.ContainsKey(other) && Room(nation, node, other, open) >= least)
                        {
                            next[other] = node;
                            further.Add(other);
                        }
                }
                further.Sort();
                foreach (int node in further)
                    if ((node == _home ? seller < 0 : _sim.State.Regions[node].Controller == owner) && source(Place(node)))
                    {
                        var places = new List<int>();
                        float room = float.MaxValue;
                        for (int n = node; n != -1; n = next[n])
                        {
                            places.Add(Place(n));
                            if (next[n] != -1) room = Math.Min(room, Room(nation, n, next[n], open));
                        }
                        return new Path(nation, places.ToArray(), room);
                    }
                layer = further;
            }
            return null;
        }

        IEnumerable<int> Neighbors(int nation, int node)
        {
            var regions = _sim.Data.Theater.Regions;
            if (node == _home) return regions.Where(r => r.Entry == nation).Select(r => r.Index);
            var region = regions[node];
            var near = region.Neighbors.Concat(regions.Where(r => region.SharesSea(r)).Select(r => r.Index)).Distinct().Order();
            return region.Entry == nation ? near.Append(_home) : near;
        }

        public void Use(Path path, float amount)
        {
            for (int i = 0; i + 1 < path.Places.Length; i++)
            {
                int a = path.Places[i], b = path.Places[i + 1];
                var link = Link(Node(a), Node(b));
                _used[link] = _used.GetValueOrDefault(link) + amount;
                _flows[(a, b)] = _flows.GetValueOrDefault((a, b)) + amount;
            }
        }

        public void KeepFlows(List<Flow> flows)
        {
            foreach (var ((from, to), amount) in _flows.OrderBy(f => f.Key.Item1).ThenBy(f => f.Key.Item2))
                flows.Add(new Flow { From = from, To = to, Amount = amount });
        }
    }
}
