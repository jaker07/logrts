using System.Numerics;

namespace LogRts.Sim;

// A road over water is carried by a steel bridge, the map's or one that engineers built. Either side can shoot one down; a
// fallen span can't be crossed until engineering vehicles have put it back, which costs steel. A pontoon bridge that is shot to
// pieces is gone. Vehicles on a bridge when it falls go down with it.
public sealed partial class BattleSim
{
    int _deckSeen = -1;

    public Bridge? FindBridge(int id) => State.Bridges.Find(b => b.Id == id);
    public Bridge? BridgeAt(int cell) => Map.Deck[cell] == MapState.NoDeck ? null : State.Bridges.Find(b => b.Cells.Contains(cell));

    /// <summary>The middle of the span.</summary>
    public Vector2 BridgeCenter(Bridge bridge)
    {
        var mean = bridge.Cells.Aggregate(Vector2.Zero, (sum, c) => sum + Map.Center(c)) / bridge.Cells.Count;
        return Map.Center(bridge.Cells.MinBy(c => Vector2.DistanceSquared(Map.Center(c), mean)));
    }

    /// <summary>How many cells of road the bridge carries, which is what its repair is priced by.</summary>
    public int BridgeLength(Bridge bridge) => Math.Max(1, bridge.Cells.Count(c => Map.RoadCells[c] != 0));

    /// <summary>Whether a side knows of a bridge: the map's are on every map, those that were built have to be seen.</summary>
    public bool KnowsBridge(Bridge bridge, int owner) => bridge.Kind == BridgeKind.Steel || !FullSide(owner) || State.Memory(owner).Bridges.Exists(m => m.Id == bridge.Id);

    /// <summary>How many vehicles may be on a bridge at a time, 0 for any number.</summary>
    public int VehiclesAtOnce(Bridge bridge) => bridge.Kind == BridgeKind.Pontoon ? Data.Rules.Bridge.Pontoon.Vehicles : 0;

    float FullHealth(Bridge bridge) => bridge.Kind == BridgeKind.Pontoon ? Data.Rules.Bridge.Pontoon.Health : Data.Rules.Bridge.Health;

    /// <summary>The steel, and one engineer's time, for mending all of a bridge.</summary>
    (float Steel, float Seconds) FullRepair(Bridge bridge)
    {
        var rules = Data.Rules.Bridge;
        if (bridge.Kind != BridgeKind.Pontoon) return (BridgeLength(bridge) * rules.RepairSteelPerCell, BridgeLength(bridge) * rules.RepairSecondsPerCell);
        float meters = WaterMeters(bridge.Line);
        return (BridgeCost(bridge.Kind, meters)[_steel] * rules.Pontoon.RepairShare, BridgeSeconds(bridge.Kind, meters) * rules.Pontoon.RepairShare);
    }

    /// <summary>Steel needed to make good the damage done so far.</summary>
    public float RepairCost(Bridge bridge) => bridge.Funded ? 0 : MathF.Ceiling(FullRepair(bridge).Steel * (1 - bridge.Health));

    /// <summary>An engineer of the player's is at a damaged bridge, but no base of theirs has the steel to start.</summary>
    public bool BridgeNeedsSteel(Bridge bridge) => bridge.Stalled;

    /// <summary>Groups decked cells into bridges, keeping the ones already known.</summary>
    void SyncBridges()
    {
        if (_deckSeen == Map.DeckVersion) return;
        _deckSeen = Map.DeckVersion;
        var seen = new HashSet<int>();
        for (int start = 0; start < Map.Deck.Length; start++)
        {
            if (Map.Deck[start] == MapState.NoDeck || !seen.Add(start)) continue;
            var cells = new List<int> { start };
            for (int k = 0; k < cells.Count; k++)
            {
                int x = cells[k] % Map.Size, z = cells[k] / Map.Size;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (Map.InBounds(x + dx, z + dz) && Map.Index(x + dx, z + dz) is var n && Map.Deck[n] != MapState.NoDeck && seen.Add(n)) cells.Add(n);
            }
            var known = State.Bridges.Where(b => b.Cells.Any(cells.Contains)).ToList();
            var bridge = known.Count > 0 ? known[0] : new Bridge { Id = State.NextId++ };
            if (known.Count == 0)
            {
                if (cells.Any(c => Map.RoadCells[c] == (byte)RoadKind.Built)) bridge.Kind = BridgeKind.Built;
                State.Bridges.Add(bridge);
            }
            foreach (var other in known.Skip(1))
            {
                bridge.Health = MathF.Min(bridge.Health, other.Health);
                bridge.Down |= other.Down;
                State.Bridges.Remove(other);
            }
            bridge.Cells = cells;
            // Road laid onto a fallen bridge is no use until the whole of it is back.
            if (bridge.Down) SetDeck(bridge, MapState.FallenDeck);
        }
        RefreshPontoons();
    }

    void SetDeck(Bridge bridge, byte state)
    {
        foreach (int c in bridge.Cells)
        {
            Map.Deck[c] = state;
            Map.RefreshCost(c);
        }
    }

    void DamageBridge(Bridge bridge, float damage, float piercing)
    {
        if (bridge.Health <= 0) return;
        var rules = Data.Rules.Bridge;
        bridge.Health = MathF.Max(NoDeaths ? 0.05f : 0, bridge.Health - damage * ArmorFactor(rules.Armor, piercing) / FullHealth(bridge));
        bridge.Funded = false;
        if (bridge.Health <= 0 && !bridge.Down) Collapse(bridge);
    }

    void Collapse(Bridge bridge)
    {
        bridge.Down = true;
        bool known = KnowsBridge(bridge, Owners.Player);
        var center = BridgeCenter(bridge);
        if (bridge.Kind != BridgeKind.Pontoon) SetDeck(bridge, MapState.FallenDeck);
        else
        {
            State.Bridges.Remove(bridge);
            Map.RemoveDeck(bridge.Cells);
            // Another laid here later has to be found anew.
            foreach (int owner in Sides)
                if (State.Memory(owner).Roads is { Length: > 0 } roads)
                    foreach (int c in bridge.Cells) roads[c] = 0;
            RefreshPontoons();
            KnownVersion++;
        }
        var span = bridge.Cells.ToHashSet();
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Mode != UnitMode.Docked && span.Contains(Map.CellAt(u.Pos))) u.Health = 0;
        }
        if (known) Events.Add(new BattleEvent(BattleEventKind.BridgeDestroyed, 0, Owners.Player, center));
        RoadsChanged();
    }

    /// <summary>Trucks drive cell by cell along a remembered path, so they have to look again.</summary>
    void RoadsChanged()
    {
        Map.RoadVersion++;
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Mode != UnitMode.Road) continue;
            u.Path = null;
            u.Timer = 0;
        }
    }

    /// <summary>Engineers at a damaged bridge: the steel is paid when work starts, then the span goes back up.</summary>
    void TickBridges()
    {
        SyncBridges();
        foreach (var bridge in State.Bridges)
        {
            bridge.Stalled = false;
            if (bridge.Health >= 1) continue;
            // Both sides' engineers work on it together; the side with more of them there pays.
            int ours = Builders(bridge.Id, Owners.Player), theirs = Builders(bridge.Id, Owners.Enemy);
            int builders = Math.Min(ours + theirs, Data.Rules.Construction.MaxBuilders);
            if (builders == 0) continue;
            int payer = theirs > ours ? Owners.Enemy : Owners.Player;
            if (!bridge.Funded)
            {
                var cost = new float[Data.Goods.Count];
                cost[Data.Good("steel")] = RepairCost(bridge);
                if (!PayFromNearestHub(BridgeCenter(bridge), payer, cost)) { bridge.Stalled = payer == Owners.Player; continue; }
                bridge.Funded = true;
            }
            bridge.Health = MathF.Min(1, bridge.Health + builders * TickSeconds / FullRepair(bridge).Seconds);
            if (bridge.Health < 1) continue;
            bridge.Funded = false;
            if (!bridge.Down) continue;
            bridge.Down = false;
            SetDeck(bridge, MapState.StandingDeck);
            RoadsChanged();
        }
    }
}
