using System.Text.Json;

namespace LogRts.Sim;

public enum BattleOutcome { None, Victory, Defeat, Withdrawn }

/// <summary>What a battle leaves behind (CAMPAIGN.md section 9). A campaign battle goes back into the campaign, which reads only part
/// of it so far; a battle on its own is written to a file.</summary>
public sealed class BattleResult
{
    public string Setup { get; set; } = "";
    public string Operation { get; set; } = "";
    public string Outcome { get; set; } = "";
    /// <summary>"held" or "lost": the player's hold on the region.</summary>
    public string RegionControl { get; set; } = "";
    public int Seconds { get; set; }
    public int EnemyOutposts { get; set; }
    public int EnemyOutpostsDestroyed { get; set; }
    public List<SurvivorResult> Survivors { get; set; } = new();
    public List<SurvivorResult> EnemySurvivors { get; set; } = new();
    public Dictionary<string, int> UnitsLost { get; set; } = new();
    public Dictionary<string, int> EnemyUnitsDestroyed { get; set; } = new();
    /// <summary>Goods in the player's buildings and trucks.</summary>
    public Dictionary<string, int> LeftoverGoods { get; set; } = new();
    /// <summary>Put up during this battle and still standing: they are there the next time.</summary>
    public List<BuiltResult> BuildingsBuilt { get; set; } = new();
    public Dictionary<string, int> BuildingsLost { get; set; } = new();
    public int RoadCellsBuilt { get; set; }
    /// <summary>The level the enemy commander played at; empty when there was none.</summary>
    public string Difficulty { get; set; } = "";
    /// <summary>Forces of the setup with an hour of their own, in its order. Those that arrived are among the survivors or the lost; those
    /// that didn't are in neither.</summary>
    public List<LateResult> Late { get; set; } = new();
    /// <summary>The enemy commander's main moves in order (at most a dozen), for the result screen.</summary>
    public List<TimelineEntry> EnemyTimeline { get; set; } = new();
    /// <summary>Times the enemy commander gave its side goods to get out of a hole.</summary>
    public int EnemyRescues { get; set; }
    /// <summary>The player's goods and the enemy's: what each had, got and used.</summary>
    public SideGoods Goods { get; set; } = new();
    public SideGoods EnemyGoods { get; set; } = new();
    /// <summary>What came in at each supply line, both sides'.</summary>
    public List<ArrivedResult> Arrivals { get; set; } = new();
    /// <summary>Every structure of the setup, in the setup's order, destroyed or not.</summary>
    public List<StructureResult> Structures { get; set; } = new();
    public Dictionary<string, int> EnemyBuildingsLost { get; set; } = new();
    /// <summary>Road cells laid during this battle, by either side.</summary>
    public List<RoadCellResult> Roads { get; set; } = new();
    /// <summary>Every bridge on the map as the battle left it.</summary>
    public List<BridgeResult> Bridges { get; set; } = new();

    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public string ToJson() => JsonSerializer.Serialize(this, Options);
}

public sealed class SurvivorResult
{
    public string Unit { get; set; } = "";
    /// <summary>Share of full health; below 1 costs goods to repair.</summary>
    public float Health { get; set; }
}

public sealed class LateResult
{
    public int Owner { get; set; }
    public string Unit { get; set; } = "";
    public int Count { get; set; }
    public bool Arrived { get; set; }
}

public sealed class TimelineEntry
{
    public int Seconds { get; set; }
    public string Text { get; set; } = "";
}

public sealed class BuiltResult
{
    public string Type { get; set; } = "";
    public int X { get; set; }
    public int Z { get; set; }
    public int Turn { get; set; }
    public float Health { get; set; } = 1;
    public int Level { get; set; } = 1;
}

/// <summary>One side's goods over a battle, by good. What it has is what is in its buildings, in its trucks, and in what its
/// support vehicles and engineers carry; what is in tanks and magazines counts as used. Used is Started + Arrived + Produced +
/// Granted - Left.</summary>
public sealed class SideGoods
{
    public Dictionary<string, float> Started { get; set; } = new();
    public Dictionary<string, float> Arrived { get; set; } = new();
    /// <summary>Made or dug up in the battle. What went into making it is in Used.</summary>
    public Dictionary<string, float> Produced { get; set; } = new();
    /// <summary>From nowhere: a commander's rescue, and what demolishing a building of the setup gave back.</summary>
    public Dictionary<string, float> Granted { get; set; } = new();
    public Dictionary<string, float> Left { get; set; } = new();
    public Dictionary<string, float> Used { get; set; } = new();
}

public sealed class ArrivedResult
{
    public string EntryPoint { get; set; } = "";
    public int Owner { get; set; }
    public string Good { get; set; } = "";
    public string Source { get; set; } = "";
    public float Amount { get; set; }
}

public sealed class StructureResult
{
    public string Tag { get; set; } = "";
    public string Type { get; set; } = "";
    public int Owner { get; set; }
    public int X { get; set; }
    public int Z { get; set; }
    public int Turn { get; set; }
    public float StartHealth { get; set; }
    /// <summary>0 when destroyed.</summary>
    public float Health { get; set; }
    public int Level { get; set; } = 1;
}

public sealed class RoadCellResult
{
    public int X { get; set; }
    public int Z { get; set; }
    public int Owner { get; set; }
}

public sealed class BridgeResult
{
    /// <summary>The middle of the span, in cells.</summary>
    public int X { get; set; }
    public int Z { get; set; }
    /// <summary>Cells of road it carries.</summary>
    public int Length { get; set; }
    public float Health { get; set; }
    /// <summary>Can't be crossed.</summary>
    public bool Down { get; set; }
    /// <summary>It carries a road that was built, not one the map had.</summary>
    public bool Built { get; set; }
}

public sealed partial class BattleSim
{
    /// <summary>Enemy buildings still standing; clearing them all wins.</summary>
    public int OutpostsLeft => State.Buildings.Count(b => b.Owner == Owners.Enemy);

    /// <summary>Stops the battle from the menu.</summary>
    public void Withdraw()
    {
        if (State.Outcome == BattleOutcome.None) State.Outcome = BattleOutcome.Withdrawn;
    }

    /// <summary>The raided side's first depots and works that still stand, for a raid.</summary>
    public int RaidTargetsLeft => State.Buildings.Count(b => b.Owner == Raided && Counts(b));
    int Raided => State.Setup.PlayerRaided ? Owners.Player : Owners.Enemy;
    bool Counts(Building b) => (State.FirstBuiltId == 0 || b.Id < State.FirstBuiltId) && b.EntryPoint == null && Def(b).Id != "headquarters" && !State.Structures.Exists(s => s.Id == b.Id);
    /// <summary>For the raided side's forward operating bases in a raid: whether this one counts. Null for everything else. Those that
    /// don't are the industry's, those of earlier battles and those built in this one.</summary>
    public bool? RaidTarget(Building b) => State.Setup.Goal is { Raid: > 0 } && b.Owner == Raided && b.EntryPoint == null && Def(b).Id == "depot" ? Counts(b) : null;
    /// <summary>The raided side's forward operating bases that were destroyed without counting.</summary>
    public int OtherBasesLost => State.Setup.Goal is not { Raid: > 0 } ? 0
        : Math.Max(0, (State.Setup.PlayerRaided ? State.BuildingsLost : State.EnemyBuildingsLost).Count(t => Data.Buildings[t].Id == "depot") - (State.RaidTargets - RaidTargetsLeft));
    /// <summary>Whether the player built it here in an earlier battle.</summary>
    public bool Restored(int building) => State.Structures.FindIndex(s => s.Id == building) is >= 0 and var k && State.Setup.Structures[k].Tag == StructureSpec.RestoredTag;
    /// <summary>In a raid, a base that looks like the others but isn't one of those that count: the one of the region's own industry,
    /// and those the player built in earlier battles, so that nobody is easier to beat for having built more.</summary>
    public bool NoRaidTarget(Building b) => State.Setup.Goal is { Raid: > 0 } && Def(b).Id == "depot" && State.Structures.Exists(s => s.Id == b.Id);
    /// <summary>How many more a raid has to destroy.</summary>
    public int RaidLeft => State.Setup.Goal is { Raid: > 0 } goal ? Math.Max(0, goal.Raid - (State.RaidTargets - RaidTargetsLeft)) : 0;
    /// <summary>The armed vehicles an enemy raid came with that are left. Those it has built since don't count.</summary>
    public int RaidersLeft
    {
        get
        {
            int left = 0;
            for (int i = 0; i < State.UnitCount; i++)
            {
                ref var u = ref State.Units[i];
                if (u.Owner == Owners.Enemy && u.Id < State.FirstBuiltId && (Data.Units[u.Type].Weapon != null || Data.Units[u.Type].Drones != null)) left++;
            }
            return left;
        }
    }
    /// <summary>What the attacker has left, or null when there is no limit.</summary>
    public float? SecondsLeft => State.Setup.Goal is { Minutes: > 0 } goal ? Math.Max(0, goal.Minutes * 60 - State.Tick * TickSeconds) : null;

    void CheckOutcome()
    {
        if (State.Setup.Goal is { } goal)
        {
            if (goal.Raid > 0 && RaidLeft == 0) State.Outcome = State.Setup.PlayerRaided ? BattleOutcome.Defeat : BattleOutcome.Victory;
            else if (goal.Raid > 0 && State.Setup.PlayerRaided && RaidersLeft == 0) State.Outcome = BattleOutcome.Victory;
            else if (SecondsLeft <= 0) State.Outcome = goal.Attacker == Owners.Player ? BattleOutcome.Defeat : BattleOutcome.Victory;
        }
        if (!_hubs.Any(h => h.Owner == Owners.Player && Def(h).Id == "headquarters")) State.Outcome = BattleOutcome.Defeat;
        else if (State.EnemyHeadquarters)
        {
            if (!_hubs.Any(h => h.Owner == Owners.Enemy && Def(h).Id == "headquarters")) State.Outcome = BattleOutcome.Victory;
        }
        else if (State.Outposts > 0 && OutpostsLeft == 0) State.Outcome = BattleOutcome.Victory;
    }

    public BattleResult Result()
    {
        var result = new BattleResult
        {
            Setup = State.Setup.Id, Operation = State.Setup.Operation, Outcome = State.Outcome.ToString().ToLowerInvariant(),
            RegionControl = State.Outcome == BattleOutcome.Defeat ? "lost" : "held",
            Seconds = (int)(State.Tick * TickSeconds),
            EnemyOutposts = State.Outposts, EnemyOutpostsDestroyed = State.Outposts > 0 ? State.Outposts - OutpostsLeft : 0,
            RoadCellsBuilt = State.RoadsBuilt,
        };
        var goods = new float[Data.Goods.Count];
        for (int i = 0; i < State.UnitCount; i++)
        {
            ref var u = ref State.Units[i];
            if (u.Owner == Owners.Enemy) result.EnemySurvivors.Add(new SurvivorResult { Unit = Data.Units[u.Type].Id, Health = MathF.Round(u.Health, 2) });
            if (u.Owner != Owners.Player) continue;
            result.Survivors.Add(new SurvivorResult { Unit = Data.Units[u.Type].Id, Health = MathF.Round(u.Health, 2) });
            if (u.Cargo > 0) goods[u.CargoGood] += u.Cargo;
        }
        foreach (var b in State.Buildings.Where(b => b.Owner == Owners.Player))
        {
            if (b.Stock != null)
                for (int g = 0; g < goods.Length; g++) goods[g] += b.Stock[g];
            if (b.Id >= State.FirstBuiltId && b.Complete) result.BuildingsBuilt.Add(new BuiltResult { Type = Data.Buildings[b.Type].Id, X = b.X, Z = b.Z, Turn = b.Turn, Health = MathF.Round(b.Health, 2), Level = b.Level });
        }
        for (int g = 0; g < goods.Length; g++)
            if (goods[g] >= 1) result.LeftoverGoods[Data.Goods[g].Id] = (int)goods[g];
        for (int t = 0; t < Data.Units.Count; t++)
        {
            if (State.UnitsLost[t] > 0) result.UnitsLost[Data.Units[t].Id] = State.UnitsLost[t];
            if (State.EnemyUnitsLost[t] > 0) result.EnemyUnitsDestroyed[Data.Units[t].Id] = State.EnemyUnitsLost[t];
        }
        foreach (var group in State.BuildingsLost.GroupBy(t => t)) result.BuildingsLost[Data.Buildings[group.Key].Id] = group.Count();
        foreach (var group in State.EnemyBuildingsLost.GroupBy(t => t)) result.EnemyBuildingsLost[Data.Buildings[group.Key].Id] = group.Count();
        ReportGoods(result);
        ReportGround(result);
        for (int i = 0; i < State.Setup.Forces.Count; i++)
            if (State.Setup.Forces[i] is { Minutes: > 0 } late)
                result.Late.Add(new LateResult { Owner = late.Owner, Unit = late.Unit, Count = late.Count, Arrived = State.LateArrived.Contains(i) });
        if (State.Commanders.Find(c => c.Owner == Owners.Enemy) is { } enemy)
        {
            result.Difficulty = enemy.Difficulty;
            result.EnemyTimeline = enemy.Timeline.Select(m => new TimelineEntry { Seconds = (int)(m.Tick * TickSeconds), Text = m.Text }).ToList();
            result.EnemyRescues = enemy.Rescues.Select(r => r.Tick).Distinct().Count();
        }
        return result;
    }
}
