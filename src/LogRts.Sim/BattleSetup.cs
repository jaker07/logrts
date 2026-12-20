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
    public List<string> Tech { get; set; } = new();
    /// <summary>Buildings already standing, besides the headquarters and entry points.</summary>
    public List<BuildingSpec> Buildings { get; set; } = new();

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
    public List<DepositSpec> Deposits { get; set; } = new();
    public List<EntrySpec> EntryPoints { get; set; } = new();
}

public sealed class DepositSpec
{
    public string Good { get; set; } = "";
    public float Amount { get; set; }
}

public sealed class EntrySpec
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "road";
    /// <summary>"north", "south", "east" or "west".</summary>
    public string Edge { get; set; } = "west";
}

public sealed class ForceSpec
{
    public int Owner { get; set; } = 1;
    public string Unit { get; set; } = "";
    public int Count { get; set; } = 1;
    /// <summary>Where they start: 0 is the headquarters, 1 the enemy's corner. Unset means the owner's own end.</summary>
    public float? At { get; set; }
}

public sealed class BuildingSpec
{
    public int Owner { get; set; } = 2;
    public string Type { get; set; } = "";
    public float At { get; set; } = 1;
}

public sealed class SupplySpec
{
    public string EntryPoint { get; set; } = "";
    public string Good { get; set; } = "";
    public float PerMinute { get; set; }
}
