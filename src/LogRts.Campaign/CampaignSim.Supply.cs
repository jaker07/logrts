namespace LogRts.Campaign;

public sealed partial class CampaignSim
{
    /// <summary>Less than this isn't worth moving, and is lost in the rounding.</summary>
    const float Trifle = 0.01f;

    float[] _shipped = Array.Empty<float>();
    /// <summary>What left the nations' homes for the theater in the last turn, by good. Not saved.</summary>
    public IReadOnlyList<float> Shipped => _shipped;

    /// <summary>
    /// Step 5: goods move through the network. Requests are served in turn: the next operation, forces' upkeep, facility
    /// inputs, goods and vehicles sent by order, and last what is left over goes home.
    /// </summary>
    internal void Supply()
    {
        State.Flows.Clear();
        _shipped = new float[Data.Game.Goods.Count];
        var network = _network ??= new Network(this);

        // What every place wants to have, in three layers: each is asked for over the ones before it.
        for (int n = 0; n < State.Nations.Count; n++) BringToOperation(network, n);
        for (int n = 0; n < State.Nations.Count; n++) BringUpkeep(network, n);

        // Facility inputs: those of high priority first, over all places.
        foreach (var rank in new[] { Priority.High, Priority.Normal, Priority.Low })
            for (int n = 0; n < State.Nations.Count; n++)
                foreach (int r in Held(n))
                {
                    var wanted = network.Inputs(n, r);
                    for (int g = 0; g < wanted.Length; g++)
                        if (wanted[g] > 0 && network.Rank(n, r, g) == rank)
                            Fill(network, n, r, g, network.Upkeep(n, r)[g] + wanted[g] - StockAt(n, r)[g]);
                }

        SendByOrder(network);
        Deploy(network);

        for (int n = 0; n < State.Nations.Count; n++)
        {
            if (!Data.Nations[n].Def.Major) continue;
            foreach (int r in Held(n))
                for (int g = 0; g < Data.Game.Goods.Count; g++)
                    if (network.Makes(n, r, g))
                        Move(network, n, g, network.Spare(n, r, g), r, Home);
        }
        network.KeepFlows(State.Flows);
        _network = null;
    }

    void BringToOperation(Network network, int nation)
    {
        if (State.Nations[nation].Operation is { } next && next.Region >= 0 && Friendly(State.Regions[next.Region].Controller, nation))
            Fill(network, nation, next.Region, place => network.Operation(nation, place), next.Goods);
    }

    void BringUpkeep(Network network, int nation)
    {
        foreach (int r in Posts(nation))
            Fill(network, nation, r, place => network.Upkeep(nation, place), network.Upkeep(nation, r));
    }

    IEnumerable<int> Held(int nation) => Enumerable.Range(0, State.Regions.Count).Where(r => State.Regions[r].Controller == nation);
    /// <summary>What it holds, and where else its forces stand: in an ally's land its goods are brought to them.</summary>
    IEnumerable<int> Posts(int nation) => Enumerable.Range(0, State.Regions.Count).Where(r => State.Regions[r].Controller == nation
        || Friendly(State.Regions[r].Controller, nation) && State.Forces.Any(f => f.Nation == nation && f.Region == r)).ToList();
    bool Holds(int nation, int region) => region >= 0 && region < State.Regions.Count && State.Regions[region].Controller == nation;

    /// <summary>Brings a place up to what it wants of every good.</summary>
    void Fill(Network network, int nation, int place, Func<int, float[]> layer, float[] wanted)
    {
        for (int g = 0; g < wanted.Length; g++)
            if (wanted[g] > 0)
                Fill(network, nation, place, g, layer(place)[g] - StockAt(nation, place)[g]);
    }

    /// <summary>Brings an amount of a good to a place from wherever is nearest, along as many routes as it takes.</summary>
    void Fill(Network network, int nation, int place, int good, float amount)
    {
        while (amount > Trifle)
        {
            if (network.Route(nation, place, from => network.Spare(nation, from, good) > Trifle) is not { } route) return;
            float moved = Carry(network, nation, good, Math.Min(amount, network.Spare(nation, route.Source, good)), route);
            if (moved <= Trifle) return;
            amount -= moved;
        }
    }

    /// <summary>Takes goods from one place to another, along as many routes as it takes.</summary>
    /// <returns>How much arrived.</returns>
    float Move(Network network, int nation, int good, float amount, int from, int to)
    {
        float arrived = 0;
        while (amount - arrived > Trifle)
        {
            if (network.Route(nation, to, place => place == from) is not { } route) break;
            float moved = Carry(network, nation, good, Math.Min(amount - arrived, StockAt(nation, from)[good]), route);
            if (moved <= Trifle) break;
            arrived += moved;
        }
        return arrived;
    }

    float Carry(Network network, int nation, int good, float amount, Network.Path route)
    {
        int to = route.Places[^1];
        amount = Math.Min(Math.Min(amount, route.Room), Storage(to) - StockAt(nation, to)[good]);
        if (amount <= Trifle) return 0;
        StockAt(nation, route.Source)[good] -= amount;
        StockAt(nation, to)[good] += amount;
        network.Use(route, amount);
        if (route.Source == Home) _shipped[good] += amount;
        return amount;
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

            // Their fuel and ammunition were not asked for when the rest was, so they are brought now, if there is room:
            // what they use standing there, and if they are part of an attack, what that takes of them too.
            if (attack != null)
            {
                var after = AttackNeeds(n, attack);
                for (int g = 0; g < attack.Goods.Length; g++) attack.Goods[g] += Math.Max(0, after[g] - before![g]);
            }
            var needs = UpkeepAt(n, order.Region);
            var inputs = network.Inputs(n, order.Region);
            for (int g = 0; g < needs.Length; g++)
            {
                // The goods gathered for the attack aren't there for the upkeep.
                float standing = needs[g] + (attack != null && g < attack.Goods.Length ? attack.Goods[g] : 0);
                if (standing > 0) Fill(network, n, order.Region, g, standing + inputs[g] - StockAt(n, order.Region)[g]);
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

    void SendByOrder(Network network)
    {
        foreach (var shipment in State.Shipments.ToList())
        {
            int n = shipment.Nation;
            bool yours = (shipment.From == Home || Holds(n, shipment.From)) && (shipment.To == Home || Holds(n, shipment.To));
            float amount = yours ? Math.Min(shipment.Amount, network.Spare(n, shipment.From, shipment.Good)) : 0;
            float arrived = yours ? Move(network, n, shipment.Good, amount, shipment.From, shipment.To) : 0;
            if (arrived < shipment.Amount - 0.5f) Report(ReportKind.SentShort, n, shipment.To, shipment.Good, arrived);
            if (!shipment.Repeat) State.Shipments.Remove(shipment);
        }
    }
}
