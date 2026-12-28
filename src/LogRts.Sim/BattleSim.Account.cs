namespace LogRts.Sim;

// What the battle result says of goods, structures, roads and bridges, and the running counts it takes that from.
public sealed partial class BattleSim
{
    /// <summary>A side's counts of goods, started if it has none yet.</summary>
    GoodsAccount Account(int owner)
    {
        foreach (var a in State.Accounts)
            if (a.Owner == owner) return a;
        var account = new GoodsAccount { Owner = owner, Started = new double[Data.Goods.Count], Produced = new double[Data.Goods.Count], Granted = new double[Data.Goods.Count] };
        State.Accounts.Add(account);
        return account;
    }

    /// <summary>The goods a side has: in its buildings, its trucks, and what its support vehicles and engineers carry.</summary>
    double[] OnHand(int owner)
    {
        var goods = new double[Data.Goods.Count];
        foreach (var b in State.Buildings)
            if (b.Owner == owner)
                for (int g = 0; g < b.Stock.Length; g++) goods[g] += b.Stock[g];
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Owner != owner) continue;
            if (u.Cargo > 0) goods[u.CargoGood] += u.Cargo;
            if (Data.Units[u.Type].Tender is { } tender)
            {
                if (TenderGood(tender) != ChargeGood) goods[TenderGood(tender)] += u.Store;
                if (tender.Good2 != null) goods[Data.Good(tender.Good2)] += u.Store2;
            }
            else if (u.Store > 0) goods[_steel] += u.Store; // an engineer's, for repairs
        }
        return goods;
    }

    /// <summary>Called once everything stands and everyone has arrived.</summary>
    void OpenAccounts()
    {
        foreach (int owner in Sides) Account(owner).Started = OnHand(owner);
    }

    Dictionary<string, float> ById(double[] amounts)
    {
        var goods = new Dictionary<string, float>();
        for (int g = 0; g < amounts.Length; g++)
            if (Math.Abs(amounts[g]) >= 0.005) goods[Data.Goods[g].Id] = (float)Math.Round(amounts[g], 2);
        return goods;
    }

    void ReportGoods(BattleResult result)
    {
        foreach (int owner in Sides)
        {
            var account = Account(owner);
            var arrived = new double[Data.Goods.Count];
            for (int i = 0; i < _supply.Length; i++)
                if (_supply[i].Entry.Owner == owner) arrived[_supply[i].Good] += State.Arrived[i];
            var left = OnHand(owner);
            var used = left.Select((v, g) => account.Started[g] + arrived[g] + account.Produced[g] + account.Granted[g] - v).ToArray();
            var side = new SideGoods
            {
                Started = ById(account.Started), Arrived = ById(arrived), Produced = ById(account.Produced), Granted = ById(account.Granted),
                Left = ById(left), Used = ById(used),
            };
            if (owner == Owners.Player) result.Goods = side;
            else result.EnemyGoods = side;
        }
        for (int i = 0; i < _supply.Length; i++)
        {
            var line = _supply[i];
            result.Arrivals.Add(new ArrivedResult
            {
                EntryPoint = line.Entry.EntryPoint!, Owner = line.Entry.Owner, Good = Data.Goods[line.Good].Id, Source = line.Source,
                Amount = (float)Math.Round(State.Arrived[i], 2),
            });
        }
    }

    void ReportGround(BattleResult result)
    {
        for (int i = 0; i < State.Structures.Count; i++)
        {
            var spec = State.Setup.Structures[i];
            var placed = State.Structures[i];
            var b = FindBuilding(placed.Id);
            result.Structures.Add(new StructureResult
            {
                Tag = spec.Tag, Type = spec.Type, Owner = spec.Owner, X = b?.X ?? placed.X, Z = b?.Z ?? placed.Z, Turn = spec.Turn, StartHealth = Math.Clamp(spec.Health, 0.05f, 1),
                Level = b?.Level ?? spec.Level,
                // One there was no room for is as it was. One that still stands is never rounded to destroyed.
                Health = placed.Id == 0 ? Math.Clamp(spec.Health, 0.05f, 1) : b == null ? 0 : MathF.Max(0.01f, MathF.Round(b.Health, 2)),
            });
        }
        foreach (var road in State.RoadsLaid)
            result.Roads.Add(new RoadCellResult { X = road.Cell % Map.Size, Z = road.Cell / Map.Size, Owner = road.Owner });
        // A pontoon bridge is taken up again when the battle ends.
        foreach (var bridge in State.Bridges.Where(b => b.Kind != BridgeKind.Pontoon))
        {
            int middle = Map.CellAt(BridgeCenter(bridge));
            result.Bridges.Add(new BridgeResult
            {
                X = middle % Map.Size, Z = middle / Map.Size, Length = BridgeLength(bridge), Health = MathF.Round(bridge.Health, 2), Down = bridge.Down,
                Built = bridge.Cells.Any(c => Map.RoadCells[c] == (byte)RoadKind.Built),
            });
        }
    }
}
