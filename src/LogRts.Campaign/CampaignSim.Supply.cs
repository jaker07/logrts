namespace LogRts.Campaign;

public sealed partial class CampaignSim
{
    /// <summary>Less than this isn't worth moving, and is lost in the rounding.</summary>
    const float Trifle = 0.01f;

    float[] _shipped;
    /// <summary>What the theater took of the nations' home stocks in the last turn, by good: sent by road, or used on the grid. Not saved.</summary>
    public IReadOnlyList<float> Shipped => _shipped;

    /// <summary>
    /// Step 5: goods go by road to where they will be needed next turn, and what isn't needed there comes back. They are there
    /// when the turn is over. On the grid nothing has to be moved. Uses are served in each good's order, and vehicles go last and
    /// bring their first goods along.
    /// </summary>
    internal void Supply()
    {
        Settle();
        State.Flows.Clear();
        var network = _network ??= new Network(this);

        // Each pass serves the use that stands at that rank for a good: within it, what is marked first, over all places.
        for (int k = 0; k < Uses6; k++)
            foreach (var priority in new[] { Priority.High, Priority.Normal, Priority.Low })
                for (int n = 0; n < State.Nations.Count; n++)
                    foreach (int r in Posts(n).Union(Held(n).Where(r => !OnGrid(r))).Order().ToList())
                    {
                        var wants = network.Wants(n, r);
                        for (int g = 0; g < Data.Game.Goods.Count; g++)
                        {
                            var order = UseOrderOf(n, g);
                            var use = order[k];
                            if (wants.Next[(int)use][g] <= 0 || wants.Rank[(int)use][g] != priority) continue;
                            float target = 0;
                            for (int i = 0; i <= k; i++) target += wants.Next[(int)order[i]][g];
                            Bring(network, n, r, g, target, use);
                        }
                    }

        Deploy(network);
        SendBack(network);
        network.KeepFlows(State.Flows);
        _network = null;
    }

    /// <summary>What a place off the grid has beyond what is wanted there goes back to the grid's stock: what is made there, what was
    /// left over and what forces that have left didn't use.</summary>
    void SendBack(Network network)
    {
        for (int n = 0; n < State.Nations.Count; n++)
        {
            if (!Data.Nations[n].Def.Major) continue;
            foreach (int r in Held(n))
            {
                if (OnGrid(r)) continue;
                for (int g = 0; g < Data.Game.Goods.Count; g++)
                    Move(network, n, g, network.Spare(n, r, g), r, Home);
            }
        }
    }

    /// <summary>Sends for what a place will lack of a good next turn, counting what this turn leaves of it there and what is on the way.</summary>
    void Bring(Network network, int nation, int place, int good, float target, SupplyUse use)
    {
        var wants = network.Wants(nation, place);
        float left = Math.Max(0, StockAt(nation, place)[good] - wants.Now.Sum(u => u[good]));
        Fill(network, nation, place, good, target - left - Coming(nation, place, good), use, Ship);
    }

    /// <summary>What a place wants, by use. For home that is the whole grid.</summary>
    /// <param name="battle">The turn is past its upkeep: only the operation still takes something.</param>
    Wants WantsOf(int nation, int place, bool battle)
    {
        int goods = Data.Game.Goods.Count, fuel = Data.FuelGood;
        bool pooled = place == Home, held = pooled || Holds(nation, place);
        var here = pooled ? GridOf(nation).ToList() : new List<int> { place };
        float[][] now = Blank(goods), next = Blank(goods);
        var rank = DefaultUseOrder.Select(u => Enumerable.Repeat(u is SupplyUse.Operation or SupplyUse.Forces ? Priority.Normal : Priority.Low, goods).ToArray()).ToArray();
        void Want(SupplyUse use, int good, float amount, Priority priority)
        {
            if (amount <= 0) return;
            next[(int)use][good] += amount;
            rank[(int)use][good] = Higher(rank[(int)use][good], priority);
        }

        foreach (var use in DefaultUseOrder)
            if (use == SupplyUse.Operation || !battle && use != SupplyUse.Factories)
                now[(int)use] = DemandNow(nation, place, use);

        if (!pooled)
        {
            var coming = Sum(State.Forces.Where(f => f.Nation == nation && HeadedFor(f) == place));
            next[(int)SupplyUse.Forces] = Uses(nation, coming, Data.Rules.Upkeep.Tanks, Data.Rules.Upkeep.Loads, place);
            if (Data.Theater.Regions[place].Neighbors.Any(r => !Friendly(State.Regions[r].Controller, nation)))
                next[(int)SupplyUse.Operation] = OperationNeeds(nation, coming, place);
        }

        var makes = new float[goods];
        if (held)
            foreach (var plan in PlansSharing(nation, place))
            {
                Add(makes, plan.Outputs);
                for (int g = 0; g < goods; g++) Want(SupplyUse.Factories, g, plan.Inputs[g], plan.Priority);
                Want(SupplyUse.Factories, fuel, plan.Fuel, plan.Priority);
            }
        // On the grid works take what they need this turn, and next turn there will be more; elsewhere next turn's has to be sent for now.
        if (!pooled && Holds(nation, place)) AddWorks(nation, place, Want);

        // What is made here needn't be brought, except fuel: power is drawn before anything is made. It goes to uses in their order.
        for (int g = 0; g < goods; g++)
        {
            if (g == fuel) continue;
            float left = makes[g];
            foreach (var use in UseOrderOf(nation, g))
            {
                if (use is SupplyUse.Operation or SupplyUse.Forces) continue;
                float covered = Math.Min(left, next[(int)use][g]);
                next[(int)use][g] -= covered;
                left -= covered;
            }
        }
        return new Wants(now, next, rank);
    }

    static float[][] Blank(int goods) => DefaultUseOrder.Select(_ => new float[goods]).ToArray();

    static void Add(float[] to, float[] from)
    {
        for (int g = 0; g < from.Length; g++) to[g] += from[g];
    }

    static Priority Higher(Priority a, Priority b)
    {
        static int Order(Priority p) => p == Priority.High ? 0 : p == Priority.Normal ? 1 : 2;
        return Order(a) <= Order(b) ? a : b;
    }

    /// <summary>The goods set aside for a nation's operation in a stock: nobody but the forces may use them.</summary>
    float[] SetAside(int nation, int place)
    {
        var goods = new float[Data.Game.Goods.Count];
        if (State.Nations[nation].Operation is { Region: >= 0 } op && SameStock(op.Region, place)) Add(goods, op.Goods);
        return goods;
    }

    /// <summary>Where a force will be when the turn's orders to move have been carried out.</summary>
    int HeadedFor(Force force)
    {
        for (int i = State.Orders.Count - 1; i >= 0; i--)
            if (State.Orders[i].Nation == force.Nation && State.Orders[i].Order is MoveForce move && move.Force == force.Id) return move.To;
        return force.Region;
    }

    IEnumerable<int> Held(int nation) => Enumerable.Range(0, State.Regions.Count).Where(r => State.Regions[r].Controller == nation);
    /// <summary>Where its forces will be off the grid: in what it holds, and in an ally's land, where its goods are brought to them.</summary>
    List<int> Posts(int nation) => State.Forces.Where(f => f.Nation == nation).Select(HeadedFor).Distinct().Order()
        .Where(r => State.Regions[r].Grid != nation && (State.Regions[r].Controller == nation || MayEnter(nation, r))).ToList();
    bool Holds(int nation, int region) => region >= 0 && region < State.Regions.Count && State.Regions[region].Controller == nation;

    /// <summary>Brings an amount of a good to a place from wherever is nearest, along as many routes as it takes.</summary>
    /// <param name="by">How: <see cref="Ship"/> or <see cref="Carry"/>.</param>
    void Fill(Network network, int nation, int place, int good, float amount, SupplyUse use, Func<Network, int, int, float, Network.Path, float> by)
    {
        while (amount > Trifle)
        {
            if (network.Route(nation, place, from => !SameStock(from, place) && network.Spare(nation, from, good, use) > Trifle) is not { } route) return;
            float moved = by(network, nation, good, Math.Min(amount, network.Spare(nation, route.Source, good, use)), route);
            if (moved <= Trifle) return;
            amount -= moved;
        }
    }

    /// <summary>Sends goods from one place to another, along as many routes as it takes.</summary>
    /// <returns>How much will arrive.</returns>
    float Move(Network network, int nation, int good, float amount, int from, int to)
    {
        float sent = 0;
        while (amount - sent > Trifle)
        {
            if (network.Route(nation, to, place => SameStock(place, from)) is not { } route) break;
            float moved = Ship(network, nation, good, Math.Min(amount - sent, StockAt(nation, from)[good]), route);
            if (moved <= Trifle) break;
            sent += moved;
        }
        return sent;
    }

    /// <summary>Sends goods along a route. They are on the way until the turn is over.</summary>
    float Ship(Network network, int nation, int good, float amount, Network.Path route)
    {
        amount = Load(network, nation, good, amount, route);
        if (amount <= 0) return 0;
        int to = StockPlace(route.Places[^1]);
        if (State.OnTheWay.Find(t => t.Nation == nation && t.To == to && t.Good == good) is { } more) more.Amount += amount;
        else State.OnTheWay.Add(new Transit { Nation = nation, To = to, Good = good, Amount = amount });
        return amount;
    }

    /// <summary>Takes goods along a route at once, as what is bought abroad and what vehicles bring along are.</summary>
    float Carry(Network network, int nation, int good, float amount, Network.Path route)
    {
        amount = Load(network, nation, good, amount, route);
        StockAt(nation, route.Places[^1])[good] += amount;
        return amount;
    }

    /// <summary>Takes goods out of the stock where a route begins, as far as there is room on the way and at its end.</summary>
    float Load(Network network, int nation, int good, float amount, Network.Path route)
    {
        int to = route.Places[^1];
        amount = Math.Min(Math.Min(amount, route.Room), Storage(nation, to) - StockAt(nation, to)[good] - Coming(nation, to, good));
        if (amount <= Trifle) return 0;
        StockAt(nation, route.Source)[good] -= amount;
        network.Use(route, amount);
        if (StockPlace(route.Source) == Home) _shipped[good] += amount;
        return amount;
    }

    /// <summary>What is on its way to a place.</summary>
    internal float Coming(int nation, int place, int good)
    {
        int to = StockPlace(place);
        foreach (var t in State.OnTheWay)
            if (t.Nation == nation && t.To == to && t.Good == good) return t.Amount;
        return 0;
    }

    /// <summary>The end of the turn: what was on the road is there. Where the place has been lost it turns back.</summary>
    internal void Arrive()
    {
        foreach (var t in State.OnTheWay)
        {
            int to = t.To;
            if (to != Home && !Holds(t.Nation, to) && !MayEnter(t.Nation, to))
                to = Data.Nations[t.Nation].Def.Major ? Home : Held(t.Nation).DefaultIfEmpty(to).First();
            StockAt(t.Nation, to)[t.Good] += t.Amount;
        }
        State.OnTheWay.Clear();
    }

    /// <summary>Forces that have taken a region bring along what they will use next turn, as nothing could be sent there before.</summary>
    void TakeAlong(int nation, int from, int to)
    {
        if (SameStock(from, to)) return;
        float[] needs = UpkeepAt(nation, to), stock = StockAt(nation, from), there = StockAt(nation, to);
        for (int g = 0; g < needs.Length; g++)
        {
            float moved = Math.Clamp(needs[g] - there[g], 0, Math.Max(0, Math.Min(stock[g], Storage(nation, to) - there[g])));
            stock[g] -= moved;
            there[g] += moved;
        }
    }

    /// <summary>What a vehicle takes up on a link: its steel.</summary>
    public float WeightOf(int nation, int unit) => Math.Max(1, Stats(nation).UnitCosts[unit][Data.Game.Good("steel")]);

    /// <summary>Moves whole vehicles from the pool into the force in their region, then brings what they will use.</summary>
    void Deploy(Network network)
    {
        foreach (var order in State.Deployments)
        {
            int n = order.Nation;
            int wanted = Holds(n, order.Region) ? Math.Min(order.Count, State.Nations[n].Pool[order.Unit]) : 0;
            float weight = WeightOf(n, order.Unit);
            int sent = 0;
            while (sent < wanted && network.Route(n, order.Region, place => place == Home, least: weight) is { } route)
            {
                int room = (int)((route.Room + Trifle) / weight);
                if (room < 1) break;
                int now = Math.Min(wanted - sent, room);
                network.Use(route, now * weight);
                sent += now;
            }
            if (sent < order.Count) Report(ReportKind.VehiclesLeft, n, order.Region, amount: order.Count - sent, item: order.Unit);
            if (sent == 0) continue;

            State.Nations[n].Pool[order.Unit] -= sent;
            // A force that is being formed comes to be with the first of its vehicles; one that has gone is not looked for.
            var force = FindForce(order.Force) is { } named && named.Nation == n && named.Region == order.Region ? named
                : order.Force > 0 && FindForce(order.Force) == null ? NewForce(n, order.Region, order.Force)
                : State.Forces.Find(f => f.Nation == n && f.Region == order.Region) ?? NewForce(n, order.Region);
            // An attack that starts from here this turn was planned without them.
            var attack = State.Nations[n].Operation is { Kind: not OperationKind.Buildup } planned && planned.Region == order.Region ? planned : null;
            var before = attack == null ? null : AttackNeeds(n, attack);
            force.Add(order.Unit, sent, 1);
            Report(ReportKind.VehiclesSent, n, order.Region, amount: sent, item: order.Unit);

            // Their fuel and ammunition were not asked for when the rest was: what they use this turn comes with them, if there is room, and
            // if they are part of an attack what that takes of them too. Next turn's is sent after them.
            if (attack != null)
            {
                var after = AttackNeeds(n, attack);
                for (int g = 0; g < attack.Goods.Length; g++) attack.Goods[g] += Math.Max(0, after[g] - before![g]);
            }
            network.Forget(n, order.Region);
            if (OnGrid(order.Region)) continue;
            var wants = network.Wants(n, order.Region);
            for (int g = 0; g < Data.Game.Goods.Count; g++)
            {
                float fighting = wants.Now[(int)SupplyUse.Operation][g] + wants.Now[(int)SupplyUse.Forces][g];
                if (fighting > 0) Fill(network, n, order.Region, g, fighting - StockAt(n, order.Region)[g], SupplyUse.Forces, Carry);
                // And what they will use next turn, and what an attack would take.
                float target = 0;
                foreach (var use in new[] { SupplyUse.Forces, SupplyUse.Operation })
                {
                    if (wants.Next[(int)use][g] <= 0) continue;
                    target += wants.Next[(int)use][g];
                    Bring(network, n, order.Region, g, target, use);
                }
            }
        }
        State.Deployments.Clear();
    }

    /// <summary>What a planned attack takes of the vehicles that would go on it as they stand now.</summary>
    float[] AttackNeeds(int nation, OperationStore op)
    {
        var forces = op.Forces.Select(FindForce).OfType<Force>().Where(f => f.Nation == nation && f.Region == op.Region);
        return OperationNeeds(nation, Committed(op.Kind, forces, op.Leave), op.Region);
    }
}
