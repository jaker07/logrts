using System.Text.Json;
using LogRts.Sim;

namespace LogRts.Campaign;

/// <summary>game/data/campaign/rules.json. Later subjects each get a section of their own.</summary>
public sealed class CampaignRules
{
    /// <summary>One level of a facility makes in a turn what its building makes in this many minutes of battle.</summary>
    public int TurnMinutes { get; set; }
    /// <summary>Days of the war that one turn covers.</summary>
    public int TurnDays { get; set; }
}

/// <summary>A nation as it is written in nations.json.</summary>
public sealed class NationDef
{
    /// <summary>Never shown, so that the name can change.</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>One of the two sides of the war. The others are local nations of the theater.</summary>
    public bool Major { get; set; }
    /// <summary>The nation's own color. Not the map's blue and red, which say who is the player.</summary>
    public string Color { get; set; } = "";
    /// <summary>The home stock at the start.</summary>
    public Dictionary<string, float> Goods { get; set; } = new();
    /// <summary>Deposits at home, size 1 to 3 by good. A deposit's size caps the level of what extracts it.</summary>
    public Dictionary<string, int> Deposits { get; set; } = new();
    /// <summary>Facilities at home: level by building id.</summary>
    public Dictionary<string, int> Facilities { get; set; } = new();
    /// <summary>-100 to 100, by the other nation's id. It goes both ways, so writing it on one side is enough.</summary>
    public Dictionary<string, int> Relations { get; set; } = new();
    /// <summary>Technologies the nation starts with: its bonuses.</summary>
    public List<string> Traits { get; set; } = new();
}

/// <summary>A nation with its ids resolved to indices.</summary>
public sealed class Nation
{
    public required NationDef Def { get; init; }
    /// <summary>By good.</summary>
    public required float[] Goods { get; init; }
    /// <summary>Size of the home deposit by good; zero for none.</summary>
    public required int[] Deposits { get; init; }
    /// <summary>Level of the home facility by building type; zero for none.</summary>
    public required int[] Facilities { get; init; }
}

/// <summary>The shared definitions plus the campaign's own, validated, with string ids resolved to indices.</summary>
public sealed class CampaignData
{
    const string RulesFile = "campaign/rules.json", NationsFile = "campaign/nations.json";

    public GameData Game { get; }
    public CampaignRules Rules { get; }
    public IReadOnlyList<Nation> Nations { get; }
    /// <summary>Relations at the start, -100 to 100, by two nation indices. The same both ways round.</summary>
    public int[,] Relations { get; }

    readonly Dictionary<string, int> _nation = new();

    CampaignData(GameData game, CampaignRules rules, List<NationDef> nations)
    {
        Game = game;
        Rules = rules;
        if (rules.TurnMinutes < 1) throw Wrong(RulesFile, "turnMinutes must be at least 1");
        if (rules.TurnDays < 1) throw Wrong(RulesFile, "turnDays must be at least 1");

        for (int i = 0; i < nations.Count; i++)
            if (string.IsNullOrEmpty(nations[i].Id) || !_nation.TryAdd(nations[i].Id, i))
                throw Wrong(NationsFile, $"missing or duplicate nation id '{nations[i].Id}'");
        if (nations.Count(n => n.Major) != 2) throw Wrong(NationsFile, "there must be exactly two major nations");
        Nations = nations.Select(Resolve).ToList();
        Relations = ResolveRelations(nations);
    }

    /// <param name="read">Returns the text of a data file by its path under game/data, e.g. "campaign/rules.json".</param>
    public static CampaignData Load(Func<string, string> read, GameData data)
    {
        T Get<T>(string file)
        {
            try { return JsonSerializer.Deserialize<T>(read(file), GameData.Json) ?? throw Wrong(file, "file is empty"); }
            catch (JsonException e) { throw new InvalidDataException($"{file}: {e.Message}", e); }
        }
        return new CampaignData(data, Get<CampaignRules>(RulesFile), Get<List<NationDef>>(NationsFile));
    }

    /// <param name="directory">game/data.</param>
    public static CampaignData LoadFrom(string directory, GameData data) =>
        Load(f => File.ReadAllText(Path.Combine(directory, f)), data);

    public int Nation(string id) => _nation.TryGetValue(id, out int i) ? i : throw new InvalidDataException($"Unknown nation '{id}'");

    static InvalidDataException Wrong(string file, string what) => new($"{file}: {what}");

    Nation Resolve(NationDef n)
    {
        InvalidDataException Bad(string what) => Wrong(NationsFile, $"nation '{n.Id}': {what}");

        if (string.IsNullOrWhiteSpace(n.Name)) throw Bad("needs a name");
        if (n.Color is not ['#', _, _, _, _, _, _] || !n.Color.Skip(1).All(char.IsAsciiHexDigit)) throw Bad($"color '{n.Color}' is not #RRGGBB");
        if (n.Goods == null || n.Deposits == null || n.Facilities == null || n.Relations == null || n.Traits == null) throw Bad("a list is null");

        // GameData names the id it doesn't know; the file and the nation are added here.
        int Known(Func<string, int> find, string id)
        {
            try { return find(id); }
            catch (InvalidDataException e) { throw Bad(e.Message); }
        }

        var goods = new float[Game.Goods.Count];
        foreach (var (id, amount) in n.Goods)
        {
            if (!float.IsFinite(amount) || amount < 0) throw Bad($"goods '{id}' can't be {amount}");
            goods[Known(Game.Good, id)] = amount;
        }

        var deposits = new int[Game.Goods.Count];
        foreach (var (id, size) in n.Deposits)
        {
            int good = Known(Game.Good, id);
            if (!Game.Recipes.Any(r => r.Deposit == id)) throw Bad($"nothing is extracted from a deposit of '{id}'");
            if (size is < 1 or > 3) throw Bad($"deposit '{id}' needs a size of 1 to 3, not {size}");
            deposits[good] = size;
        }

        var facilities = new int[Game.Buildings.Count];
        foreach (var (id, level) in n.Facilities)
        {
            int type = Known(Game.Building, id);
            var building = Game.Buildings[type];
            if (!building.Buildable || (building.Recipe == null && building.Produces.Count == 0)) throw Bad($"'{id}' is not a facility");
            if (level < 1) throw Bad($"facility '{id}' needs a level of at least 1, not {level}");
            string? deposit = building.Recipe == null ? null : Game.Recipe(building.Recipe).Deposit;
            if (deposit != null && level > deposits[Game.Good(deposit)])
                throw Bad($"facility '{id}' at level {level} needs a deposit of '{deposit}' at least that large");
            facilities[type] = level;
        }

        foreach (var id in n.Traits)
            if (!Game.Techs.Any(t => t.Id == id)) throw Bad($"unknown tech '{id}'");

        return new Nation { Def = n, Goods = goods, Deposits = deposits, Facilities = facilities };
    }

    int[,] ResolveRelations(List<NationDef> nations)
    {
        var relations = new int[nations.Count, nations.Count];
        var written = new bool[nations.Count, nations.Count];
        for (int a = 0; a < nations.Count; a++)
            foreach (var (id, value) in nations[a].Relations)
            {
                InvalidDataException Bad(string what) => Wrong(NationsFile, $"nation '{nations[a].Id}': {what}");
                if (!_nation.TryGetValue(id, out int b)) throw Bad($"unknown nation '{id}' in relations");
                if (a == b) throw Bad("has relations with itself");
                if (value is < -100 or > 100) throw Bad($"relations with '{id}' must be -100 to 100, not {value}");
                if (written[a, b] && relations[a, b] != value) throw Bad($"relations with '{id}' differ from what '{id}' says");
                relations[a, b] = relations[b, a] = value;
                written[a, b] = written[b, a] = true;
            }
        return relations;
    }
}
