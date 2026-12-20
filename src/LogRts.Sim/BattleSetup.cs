using System.Text.Json;

namespace LogRts.Sim;

/// <summary>Everything that defines the start of a battle. Hand-written files now; produced by the campaign later.</summary>
public sealed class BattleSetup
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Operation { get; set; } = "buildup";
    public RegionSpec Region { get; set; } = new();
    public List<ForceSpec> Forces { get; set; } = new();
    public Dictionary<string, float> StartingGoods { get; set; } = new();
    public List<SupplySpec> StrategicSupply { get; set; } = new();
    /// <summary>Set to have the supply rates rolled from the home economy instead of listed.</summary>
    public EconomySpec? Economy { get; set; }
    public List<string> Tech { get; set; } = new();
    /// <summary>The enemy follows the same rules as the player: it pays, hauls, builds and needs supply.</summary>
    public bool EqualSides { get; set; }
    /// <summary>The sides an AI commander plays. They need equal sides.</summary>
    public List<CommanderSpec> Commanders { get; set; } = new();
    /// <summary>Buildings already standing, besides the headquarters and entry points.</summary>
    public List<BuildingSpec> Buildings { get; set; } = new();

    /// <summary>Enemy raids arriving from the map edge.</summary>
    public List<RaidSpec> Raids { get; set; } = new();
    /// <summary>No new raid arrives while this many raiders are still about.</summary>
    public int MaxRaiders { get; set; } = 16;

    public static BattleSetup Parse(string json) =>
        JsonSerializer.Deserialize<BattleSetup>(json, GameData.Json) ?? throw new InvalidDataException("Battle setup is empty");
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
    public List<EntrySpec> EntryPoints { get; set; } = new();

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
    /// <summary>"near", "home" or "middle", and whose it is. Only the even layout reads them.</summary>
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
}

public sealed class RaidSpec
{
    public float FirstSeconds { get; set; } = 300;
    /// <summary>Zero means it happens once.</summary>
    public float EverySeconds { get; set; }
    /// <summary>"supply" goes for depots and convoy roads; "headquarters" for the base itself.</summary>
    public string Target { get; set; } = "supply";
    public List<ForceSpec> Units { get; set; } = new();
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
}
