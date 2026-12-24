using System.Numerics;

namespace LogRts.Sim;

// Factories can be upgraded one level at a time (BuildingDef.Levels). The goods are paid when the upgrade starts, and engineers
// do the work as they do construction. The building works as it did until the upgrade is done. The upgrade adds rows to the
// south of the footprint: it waits, with an alert, while those cells are not free.
public sealed partial class BattleSim
{
    /// <summary>The goods an upgrade of a building to its next level costs: a share of its price.</summary>
    public float[] UpgradeCost(Building b)
    {
        float share = Def(b).Levels[b.Level - 1].CostShare;
        return StatsFor(b.Owner).Buildings[b.Type].Cost.Select(c => c * share).ToArray();
    }

    /// <summary>Why a building can't be upgraded now, or null if it can.</summary>
    public string? UpgradeRefusal(int id, int owner)
    {
        if (FindBuilding(id) is not { } b || b.Owner != owner) return "No such building";
        var def = Def(b);
        string name = def.Name.ToLowerInvariant();
        if (def.Levels.Count == 0) return $"{def.Name} can't be upgraded";
        if (!b.Complete) return $"Finish the {name} first";
        if (b.UpgradeTo > 0) return $"The {name} is already being upgraded";
        if (b.Level >= def.MaxLevel) return $"The {name} is at its highest level";
        if (!FullSide(owner)) return null;
        if (b.Hub == null) return "Not connected to a base";
        return ShortAt(b.Hub, UpgradeCost(b), owner);
    }

    /// <summary>Starts a factory's upgrade to its next level: pays for it now, and engineers do the work.</summary>
    public string? StartUpgrade(int id, int owner)
    {
        if (UpgradeRefusal(id, owner) is { } refusal) return refusal;
        var b = FindBuilding(id)!;
        if (FullSide(owner)) Pay(b.Hub!, UpgradeCost(b));
        b.UpgradeTo = b.Level + 1;
        b.UpgradeProgress = 0;
        return null;
    }

    /// <summary>The footprint of a building at the level its upgrade is taking it to.</summary>
    public int[] UpgradeSize(Building b) => Def(b).SizeAt(b.UpgradeTo > 0 ? b.UpgradeTo : b.Level);

    /// <summary>Whether the cells an upgrade adds are free: nothing built or planned there, no road, water or rock.</summary>
    public bool HasRoomToUpgrade(Building b)
    {
        int depth = UpgradeSize(b)[1];
        if (b.X < 1 || b.Z < 1 || b.X + b.W >= Map.Size || b.Z + depth >= Map.Size) return false;
        for (int z = b.Z + b.H; z < b.Z + depth; z++)
            for (int x = b.X; x < b.X + b.W; x++)
            {
                int i = Map.Index(x, z);
                if (Map.Occupant[i] != 0 || Map.Blocked[i] != 0 || Map.RoadCells[i] != 0 || Planned(i, b.Owner) || IsRoadCorner(x, z, b.Owner)) return false;
                if (Map.GroundAt(i) is Ground.Water or Ground.Rock) return false;
            }
        return true;
    }

    /// <summary>Upgrades advance while engineers work on them, and wait with an alert while there is no room.</summary>
    void TickUpgrades()
    {
        if (State.Alerts.Count > 0) State.Alerts.RemoveAll(a => FindBuilding(a.Building) is not { UpgradeTo: > 0 });
        foreach (var b in State.Buildings)
        {
            if (b.UpgradeTo == 0 || !b.Complete) continue;
            if (!HasRoomToUpgrade(b))
            {
                if (!State.Alerts.Exists(a => a.Building == b.Id))
                    State.Alerts.Add(new BuildingAlert { Kind = "upgrade-no-room", Building = b.Id, Owner = b.Owner, Tick = State.Tick });
                continue;
            }
            State.Alerts.RemoveAll(a => a.Building == b.Id);
            b.UpgradeProgress += Builders(b.Id, b.Owner) * TickSeconds / Def(b).BuildSeconds;
            if (b.UpgradeProgress >= 1) FinishUpgrade(b);
        }
    }

    void FinishUpgrade(Building b)
    {
        int depth = UpgradeSize(b)[1];
        Map.Level(b.X, b.Z + b.H, b.W, depth - b.H);
        for (int z = b.Z + b.H; z < b.Z + depth; z++)
            for (int x = b.X; x < b.X + b.W; x++)
            {
                Map.Occupant[Map.Index(x, z)] = b.Id;
                Map.RefreshCost(Map.Index(x, z));
            }
        b.H = depth;
        b.Level = b.UpgradeTo;
        b.UpgradeTo = 0;
        b.UpgradeProgress = 0;
        State.Alerts.RemoveAll(a => a.Building == b.Id);
        RefreshNetworks();
    }
}
