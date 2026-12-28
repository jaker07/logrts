using System.Text.Json;

namespace LogRts.Sim;

/// <summary>Everything that defines the start of a battle: written by hand, or produced by the campaign. A field left empty changes
/// nothing.</summary>
public sealed class BattleSetup
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Operation { get; set; } = "buildup";
    public RegionSpec Region { get; set; } = new();
    public List<ForceSpec> Forces { get; set; } = new();
    public Dictionary<string, float> StartingGoods { get; set; } = new();
    /// <summary>What the enemy starts with; unset, the same as the player.</summary>
    public Dictionary<string, float>? EnemyStartingGoods { get; set; }
    /// <summary>What decides the battle besides a headquarters falling; unset for nothing.</summary>
    public GoalSpec? Goal { get; set; }
    /// <summary>The supply lines of both sides: an entry point belongs to a side, so each line does too.</summary>
    public List<SupplySpec> StrategicSupply { get; set; } = new();
    /// <summary>Set to have the supply rates rolled from the home economy instead of listed.</summary>
    public EconomySpec? Economy { get; set; }
    /// <summary>The player's technologies; with <see cref="EnemyTech"/> unset, both sides'.</summary>
    public List<string> Tech { get; set; } = new();
    /// <summary>The enemy's technologies; unset, the same as <see cref="Tech"/>, and empty for none.</summary>
    public List<string>? EnemyTech { get; set; }
    /// <summary>The enemy follows the same rules as the player: it pays, hauls, builds and needs supply.</summary>
    public bool EqualSides { get; set; }
    /// <summary>The sides an AI commander plays. They need equal sides.</summary>
    public List<CommanderSpec> Commanders { get; set; } = new();
    /// <summary>Buildings already standing, besides the headquarters and entry points.</summary>
    public List<BuildingSpec> Buildings { get; set; } = new();
    /// <summary>Buildings that stand for something outside the battle, such as a region's facility or a base saved there. The
    /// result says what became of each, by its tag. A raid's goal doesn't count them.</summary>
    public List<StructureSpec> Structures { get; set; } = new();
    /// <summary>Road cells the player built here before, to be there again. Over water they make bridges.</summary>
    public List<CellSpec> Roads { get; set; } = new();
    /// <summary>The bridges of those roads that aren't whole; the others are.</summary>
    public List<BridgeSpec> Bridges { get; set; } = new();
    /// <summary>The player is the one raided: the goal's bases to destroy are the player's, and the battle is won early by
    /// destroying the force the raid came with.</summary>
    public bool PlayerRaided { get; set; }

    public static BattleSetup Parse(string json) =>
        JsonSerializer.Deserialize<BattleSetup>(json, GameData.Json) ?? throw new InvalidDataException("Battle setup is empty");
}

public sealed class GoalSpec
{
    /// <summary>The side that attacks. When time runs out the other has held, and wins.</summary>
    public int Attacker { get; set; } = 1;
    /// <summary>How long the attacker has.</summary>
    public float Minutes { get; set; }
    /// <summary>How many of the raided side's first buildings must fall for the raider to win without taking the headquarters; 0 when
    /// only the headquarters counts.</summary>
    public int Raid { get; set; }
}

/// <summary>The region data the map generator reads.</summary>
public sealed class RegionSpec
{
    public int Seed { get; set; } = 1;
    /// <summary>Map width and height in cells (a multiple of 32).</summary>
    public int Size { get; set; } = 256;
    public string Terrain { get; set; } = "industrial_mixed";
    public float Urbanization { get; set; } = 0.5f;
    public float Hilliness { get; set; } = 0.5f;
    public float Water { get; set; } = 0.5f;
    /// <summary>"frontier": the enemy holds country the player pushes into. "even": two matching sides.</summary>
    public string Layout { get; set; } = "frontier";
    public List<DepositSpec> Deposits { get; set; } = new();
    /// <summary>For a map made by hand: it has the deposits listed and no others. Otherwise each base is given what it lacks of
    /// the usual start: oil and iron in the headquarters' reach, and one more of each a short drive away.</summary>
    public bool ExactDeposits { get; set; }
    public List<EntrySpec> EntryPoints { get; set; } = new();
    /// <summary>The region's road and rail levels, 0 to 3. They never move the ground. Roads of level 2, or unset, are the map as
    /// the generator makes it; no rail line without a level.</summary>
    public int? RoadLevel { get; set; }
    public int? RailLevel { get; set; }

    /// <summary>The same region from another seed, for when a seed gives an unfair even map.</summary>
    public RegionSpec Variation(int offset)
    {
        var copy = (RegionSpec)MemberwiseClone();
        copy.Seed += offset;
        return copy;
    }
}

public sealed class DepositSpec
{
    public string Good { get; set; } = "";
    public float Amount { get; set; }
    /// <summary>"near" (in the headquarters' reach), "close" (a short drive beyond it), "home" or "middle", and whose it is.
    /// The frontier layout knows only near and close, and otherwise goes by the order: two near, two at home, the rest anywhere.</summary>
    public string? Place { get; set; }
    public int Owner { get; set; } = 1;
}

public sealed class EntrySpec
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "road";
    /// <summary>"north", "south", "east" or "west".</summary>
    public string Edge { get; set; } = "west";
    public int Owner { get; set; } = 1;
    /// <summary>What comes in there, when that isn't always the same: another kind, or "" when nothing does and it isn't there. The
    /// map is made for <see cref="Kind"/> all the same, so the ground doesn't change with it. Unset: as the kind.</summary>
    public string? Opens { get; set; }

    /// <summary>Its id in the battle: the edge and the kind when something else comes in there, such as "south_port".</summary>
    public string OpenId => Opens is null or "" || Opens == Kind ? Id : $"{Edge}_{Opens}";
}

public sealed class ForceSpec
{
    public int Owner { get; set; } = 1;
    public string Unit { get; set; } = "";
    public int Count { get; set; } = 1;
    /// <summary>Where they start: 0 is the headquarters, 1 the enemy's corner. Unset means the owner's own end.</summary>
    public float? At { get; set; }
    /// <summary>Offset to one side of that line, as a share of its length.</summary>
    public float Side { get; set; }
    /// <summary>The minute they arrive, at their side's entry points; 0 for those who are there when it begins. <see cref="At"/> and
    /// <see cref="Side"/> mean nothing for them.</summary>
    public float Minutes { get; set; }
    /// <summary>The health they come with, 0 to 1.</summary>
    public float Health { get; set; } = 1;
    /// <summary>How full their tanks and magazines are, 0 to 1.</summary>
    public float Fuel { get; set; } = 1;
    public float Ammunition { get; set; } = 1;
}

public sealed class BuildingSpec
{
    public int Owner { get; set; } = 2;
    public string Type { get; set; } = "";
    public float At { get; set; } = 1;
    public float Side { get; set; }
}

public sealed class CommanderSpec
{
    public int Owner { get; set; } = 2;
    /// <summary>One of the difficulties in ai.json.</summary>
    public string Difficulty { get; set; } = "normal";
    /// <summary>One of the openings in ai.json. Unset: drawn.</summary>
    public string? Opening { get; set; }
    /// <summary>Unset: from the map's seed.</summary>
    public int? Seed { get; set; }
    /// <summary>The share more goods its side gets. Unset: what its difficulty says.</summary>
    public float? GoodsBonus { get; set; }
}

public sealed class EconomySpec
{
    /// <summary>1 is an ordinary home economy; zero means roll it.</summary>
    public float Strength { get; set; }
    /// <summary>Unset rolls from the map's seed.</summary>
    public int? Seed { get; set; }
}

public sealed class SupplySpec
{
    public string EntryPoint { get; set; } = "";
    public string Good { get; set; } = "";
    public float PerMinute { get; set; }
    /// <summary>The line stops once this much has arrived; 0 for no limit.</summary>
    public float Total { get; set; }
    /// <summary>What the goods are, for the battle result, such as ones that were bought. A line with a source is kept when
    /// the home economy's lines are rolled.</summary>
    public string Source { get; set; } = "";
}

/// <summary>A building that the battle reports on by its tag.</summary>
public sealed class StructureSpec
{
    /// <summary>The tag of what the player built here in an earlier battle. It counts as the player's own, not as part of the region's
    /// industry, and when it finds its place taken it is left out of the battle, unharmed.</summary>
    public const string RestoredTag = "restored";

    public int Owner { get; set; } = 2;
    public string Type { get; set; } = "";
    public string Tag { get; set; } = "";
    /// <summary>The lowest corner of the footprint, in cells, for one that must stand exactly there. Unset, it is put at the
    /// nearest free spot to <see cref="At"/> and <see cref="Side"/>.</summary>
    public int? X { get; set; }
    public int? Z { get; set; }
    /// <summary>Quarter turns it stands at (see <see cref="Building.Turn"/>); for one with a place of its own.</summary>
    public int Turn { get; set; }
    public float At { get; set; } = 1;
    public float Side { get; set; }
    public float Health { get; set; } = 1;
    /// <summary>The level it stands at when it is restored; its footprint is that level's.</summary>
    public int Level { get; set; } = 1;
}

public sealed class CellSpec
{
    public int X { get; set; }
    public int Z { get; set; }
}

public sealed class BridgeSpec
{
    public BridgeKind Kind { get; set; }
    /// <summary>One of its cells.</summary>
    public int X { get; set; }
    public int Z { get; set; }
    public float Health { get; set; } = 1;
    public bool Down { get; set; }
}
