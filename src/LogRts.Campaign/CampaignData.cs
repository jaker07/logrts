using System.Globalization;
using System.Text.Json;
using LogRts.Sim;

namespace LogRts.Campaign;

/// <summary>game/data/campaign/rules.json. Later subjects each get a section of their own.</summary>
public sealed partial class CampaignRules
{
    /// <summary>One level of a facility makes in a turn what its building makes in this many minutes of battle.</summary>
    public int TurnMinutes { get; set; }
    /// <summary>Days of the war that one turn covers.</summary>
    public int TurnDays { get; set; }
    /// <summary>The day the first turn begins, as yyyy-mm-dd.</summary>
    public string StartDate { get; set; } = "";
    public StorageRules Storage { get; set; } = new();
    /// <summary>Turns of inputs and fuel that the theater's facilities have in stock when a campaign starts.</summary>
    public float StartingStockTurns { get; set; }
    public LinkRules Links { get; set; } = new();
    public RelationRules Relations { get; set; } = new();
    public UpkeepRules Upkeep { get; set; } = new();
    public ManpowerRules Manpower { get; set; } = new();
    public ResearchRules Research { get; set; } = new();
    public MoneyRules Money { get; set; } = new();
    public ConstructionRules Construction { get; set; } = new();
    public RepairRules Repair { get; set; } = new();
    public ForceRules Forces { get; set; } = new();
    public ViewRules View { get; set; } = new();
    public CombatRules Combat { get; set; } = new();
    public OperationRules Operations { get; set; } = new();
    public GarrisonRules Garrison { get; set; } = new();
    public WarSupportRules WarSupport { get; set; } = new();
    public VictoryRules Victory { get; set; } = new();
    public EventRules Events { get; set; } = new();
    public CustomRules Custom { get; set; } = new();
}

public sealed class ConstructionRules
{
    /// <summary>A facility level costs its building's cost in a battle times this.</summary>
    public float Factor { get; set; }
    /// <summary>Turns a facility level takes.</summary>
    public int Turns { get; set; }
    public int MaxLevel { get; set; }
    public WorksDef Road { get; set; } = new();
    /// <summary>The first level of rail, which joins a region to the grid; <see cref="Rail"/> is for the others.</summary>
    public WorksDef FirstRail { get; set; } = new();
    public WorksDef Rail { get; set; } = new();
    public WorksDef Port { get; set; } = new();
    public WorksDef Fortification { get; set; } = new();
    public WorksDef Lab { get; set; } = new();
    /// <summary>Putting back all the fallen bridges of a region.</summary>
    public WorksDef Bridges { get; set; } = new();

    /// <param name="level">The level it is raised to.</param>
    public WorksDef Works(ProjectKind kind, int level) => kind switch
    {
        ProjectKind.Road => Road,
        ProjectKind.Rail => level <= 1 ? FirstRail : Rail,
        ProjectKind.Port => Port,
        ProjectKind.Fortification => Fortification,
        ProjectKind.Lab => Lab,
        ProjectKind.Bridges => Bridges,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}

/// <summary>What one level of a road, rail, port or fortification costs in all, and the turns it takes.</summary>
public sealed class WorksDef
{
    public Dictionary<string, float> Cost { get; set; } = new();
    public int Turns { get; set; }
}

public sealed class RepairRules
{
    /// <summary>The most damage mended in a turn, of 1.</summary>
    public float PerTurn { get; set; }
    /// <summary>What mending a wholly wrecked region's roads, rail and port takes.</summary>
    public Dictionary<string, float> Transport { get; set; } = new();
}

public sealed class ResearchRules
{
    /// <summary>What home gives a major nation each turn.</summary>
    public float Points { get; set; }
    /// <summary>The share of the home points that each research laboratory adds.</summary>
    public float LabShare { get; set; }
}

/// <summary>What a force uses in a turn.</summary>
public sealed class UpkeepRules
{
    /// <summary>Full tanks of fuel for each vehicle.</summary>
    public float Tanks { get; set; }
    /// <summary>Full loads of ammunition and drones for each vehicle that carries them.</summary>
    public float Loads { get; set; }
    /// <summary>The fuel that charging an electric vehicle burns, as a share of what the diesel version uses.</summary>
    public float Charge { get; set; }
}

public sealed class ManpowerRules
{
    /// <summary>What a major nation has at the start.</summary>
    public float Start { get; set; }
    /// <summary>What it gets from home each turn.</summary>
    public float Home { get; set; }
    /// <summary>What it gets each turn for each thousand people in the regions it holds.</summary>
    public float PerPopulation { get; set; }
}

/// <summary>What can go along a link in a turn, by the level of the lesser end: four figures, for levels 0 to 3.</summary>
public sealed class LinkRules
{
    public float[] Road { get; set; } = Array.Empty<float>();
    public float[] Rail { get; set; } = Array.Empty<float>();
    public float[] Sea { get; set; } = Array.Empty<float>();
    /// <summary>From home into an entry region, by its port level.</summary>
    public float[] EntryPort { get; set; } = Array.Empty<float>();
    /// <summary>The same by its rail level, for one at the edge of the map.</summary>
    public float[] EntryRail { get; set; } = Array.Empty<float>();
    /// <summary>The share of all that which gets through with a region's bridges down.</summary>
    public float BridgesOut { get; set; }
}

public sealed class RelationRules
{
    /// <summary>The relation at which a nation lets another's goods through.</summary>
    public int Transit { get; set; }
    /// <summary>The relation at which two nations will trade.</summary>
    public int Trade { get; set; }
    /// <summary>What a delivery, a broken agreement and an embargo do to relations.</summary>
    public int ForDelivery { get; set; }
    public int ForCancel { get; set; }
    public int ForEmbargo { get; set; }
}

public sealed class MoneyRules
{
    /// <summary>What a major nation has at the start.</summary>
    public float Start { get; set; }
    /// <summary>What it gets from home each turn.</summary>
    public float Home { get; set; }
    /// <summary>What it gets each turn for each thousand people in the regions it holds.</summary>
    public float PerPopulation { get; set; }
    /// <summary>What the crew of each vehicle of a major nation costs a turn, in a force or in the pool.</summary>
    public float CrewPay { get; set; }
    /// <summary>War support lost in a turn when no pay at all reaches the crews; less for the part that does.</summary>
    public float UnpaidSupport { get; set; }
}

/// <summary>The world market, local nations' offers and arms for sale: market.json.</summary>
public sealed class MarketDef
{
    public Dictionary<string, float> Prices { get; set; } = new();
    /// <summary>How far one unit bought or sold moves the price, as a share of the base.</summary>
    public float Swing { get; set; }
    /// <summary>The share of the way back to the base price each turn.</summary>
    public float Settle { get; set; }
    public float Lowest { get; set; }
    public float Highest { get; set; }
    public float SellShare { get; set; }
    public AgreementRules Agreement { get; set; } = new();
    public ArmsRules Arms { get; set; } = new();
}

public sealed class AgreementRules
{
    /// <summary>The share of what a nation has to spare that it offers.</summary>
    public float Share { get; set; }
    /// <summary>The price as a share of the market's.</summary>
    public float Price { get; set; }
    /// <summary>The same for what a local nation offers to buy.</summary>
    public float BuyPrice { get; set; }
    public int Turns { get; set; }
    /// <summary>Less than this each turn isn't worth offering.</summary>
    public float Least { get; set; }
}

public sealed class ArmsRules
{
    public float Chance { get; set; }
    /// <summary>Turns an offer stands.</summary>
    public int Lasts { get; set; }
    /// <summary>The price over what the goods in a vehicle would cost.</summary>
    public float Markup { get; set; }
    public List<ArmsDef> Offers { get; set; } = new();
}

public sealed class ArmsDef
{
    public string Unit { get; set; } = "";
    public int Count { get; set; }
}

/// <summary>How much of each good a place holds. What doesn't fit is lost.</summary>
public sealed class StorageRules
{
    public float Home { get; set; }
    public float Region { get; set; }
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
    /// <summary>What a local nation buys of the major ones: goods it doesn't make, with the amount for a turn.</summary>
    public Dictionary<string, float> Wants { get; set; } = new();
    /// <summary>Deposits at home, size 1 to 3 by good. A deposit's size caps the level of what extracts it.</summary>
    public Dictionary<string, int> Deposits { get; set; } = new();
    /// <summary>Facilities at home: level by building id.</summary>
    public Dictionary<string, int> Facilities { get; set; } = new();
    /// <summary>-100 to 100, by the other nation's id. It goes both ways, so writing it on one side is enough.</summary>
    public Dictionary<string, int> Relations { get; set; } = new();
    /// <summary>Technologies the nation starts with: its bonuses.</summary>
    public List<string> Traits { get; set; } = new();
    /// <summary>Shares of the home vehicle plant's time at the start, by unit id.</summary>
    public Dictionary<string, float> Lines { get; set; } = new();
    /// <summary>What is to be kept in stock at home, by good id.</summary>
    public Dictionary<string, float> Keep { get; set; } = new();
    /// <summary>What a local nation sends an ally every few turns: vehicles by unit id.</summary>
    public Dictionary<string, int> Aid { get; set; } = new();
    /// <summary>What stands in its regions at the start: vehicles by unit id, by region id.</summary>
    public Dictionary<string, Dictionary<string, int>> Forces { get; set; } = new();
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
    /// <summary>What it keeps in stock at home from the start, by good.</summary>
    public required float[] Keep { get; init; }
    /// <summary>What a local nation buys, by good and turn; zero for what it doesn't.</summary>
    public required float[] Wants { get; init; }
}

/// <summary>campaign/descriptions.json: one sentence for each, by id.</summary>
public sealed class Descriptions
{
    public Dictionary<string, string> Regions { get; set; } = new();
    public Dictionary<string, string> Facilities { get; set; } = new();
    /// <summary>By the name an order is saved under.</summary>
    public Dictionary<string, string> Orders { get; set; } = new();
    /// <summary>Roads, rail, ports, fortifications and research laboratories, by the build order's kind.</summary>
    public Dictionary<string, string> Infrastructure { get; set; } = new();
    /// <summary>What each window of the strategic screen is for, by its name.</summary>
    public Dictionary<string, string> Windows { get; set; } = new();
}

/// <summary>The shared definitions plus the campaign's own, validated, with string ids resolved to indices.</summary>
public sealed partial class CampaignData
{
    const string RulesFile = "campaign/rules.json", NationsFile = "campaign/nations.json", TheaterFile = "campaign/theater.json";
    const string MarketFile = "campaign/market.json", DescriptionsFile = "campaign/descriptions.json";

    /// <summary>A sentence for each region, facility type and order, for tooltips.</summary>
    public Descriptions Descriptions { get; private set; } = new();

    public GameData Game { get; }
    public CampaignRules Rules { get; }
    public IReadOnlyList<Nation> Nations { get; }
    public Theater Theater { get; }
    /// <summary>The day the first turn begins.</summary>
    public DateOnly Start { get; }
    /// <summary>Relations at the start, -100 to 100, by two nation indices. The same both ways round.</summary>
    public int[,] Relations { get; }

    readonly Dictionary<string, int> _nation = new();

    public MarketDef Market { get; }
    /// <summary>By good.</summary>
    public float[] BasePrice { get; }

    CampaignData(GameData game, CampaignRules rules, List<NationDef> nations, TheaterDef theater, MarketDef market, List<EventDef> events, StrategicAiRules ai)
    {
        Game = game;
        Rules = rules;
        if (rules.TurnMinutes < 1) throw Wrong(RulesFile, "turnMinutes must be at least 1");
        if (rules.TurnDays < 1) throw Wrong(RulesFile, "turnDays must be at least 1");
        if (!DateOnly.TryParseExact(rules.StartDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start))
            throw Wrong(RulesFile, $"startDate '{rules.StartDate}' is not a date written as yyyy-mm-dd");
        Start = start;
        if (!(rules.Storage.Home > 0 && rules.Storage.Region > 0)) throw Wrong(RulesFile, "storage must be more than zero");
        if (!(rules.Upkeep.Tanks >= 0 && rules.Upkeep.Loads >= 0)) throw Wrong(RulesFile, "upkeep can't be below zero");
        if (!(rules.Manpower.Start >= 0 && rules.Manpower.Home >= 0 && rules.Manpower.PerPopulation >= 0)) throw Wrong(RulesFile, "manpower can't be below zero");
        if (!(rules.Money.Start >= 0 && rules.Money.Home >= 0 && rules.Money.PerPopulation >= 0 && rules.Money.CrewPay >= 0
            && rules.Money.UnpaidSupport >= 0)) throw Wrong(RulesFile, "money can't be below zero");
        Market = market;
        BasePrice = new float[game.Goods.Count];
        foreach (var (id, price) in market.Prices)
        {
            if (!(price > 0)) throw Wrong(MarketFile, $"the price of '{id}' must be more than zero");
            BasePrice[Known(game.Good, id, what => Wrong(MarketFile, what))] = price;
        }
        for (int g = 0; g < BasePrice.Length; g++)
            if (BasePrice[g] == 0) throw Wrong(MarketFile, $"'{game.Goods[g].Id}' has no price");
        if (!(market.Swing >= 0 && market.Settle is >= 0 and <= 1 && market.Lowest > 0 && market.Lowest <= 1 && market.Highest >= 1 && market.SellShare is > 0 and <= 1))
            throw Wrong(MarketFile, "swing, settle, lowest, highest or sellShare is out of range");
        if (!(market.Agreement.BuyPrice > 0)) throw Wrong(MarketFile, "agreement.buyPrice must be more than zero");
        foreach (var arms in market.Arms.Offers)
        {
            Known(game.Unit, arms.Unit, what => Wrong(MarketFile, what));
            if (arms.Count < 1) throw Wrong(MarketFile, $"an offer of '{arms.Unit}' needs a count");
        }
        var construction = rules.Construction;
        if (!(construction.Factor > 0 && construction.Turns >= 1 && construction.MaxLevel >= 1)) throw Wrong(RulesFile, "construction needs a factor, turns and maxLevel above zero");
        foreach (var works in new[] { construction.Road, construction.FirstRail, construction.Rail, construction.Port, construction.Fortification, construction.Lab, construction.Bridges })
        {
            if (works.Turns < 1) throw Wrong(RulesFile, "every work takes at least one turn");
            foreach (var id in works.Cost.Keys) Known(game.Good, id, what => Wrong(RulesFile, what));
        }
        if (!(rules.Repair.PerTurn is > 0 and <= 1)) throw Wrong(RulesFile, "repair.perTurn must be above 0 and at most 1");
        foreach (var id in rules.Repair.Transport.Keys) Known(game.Good, id, what => Wrong(RulesFile, what));
        if (!(rules.Research.Points >= 0 && rules.Research.LabShare >= 0)) throw Wrong(RulesFile, "research points and labShare can't be below zero");
        if (!(rules.StartingStockTurns >= 0)) throw Wrong(RulesFile, "startingStockTurns can't be below zero");
        foreach (var (what, levels) in new[] { ("road", rules.Links.Road), ("rail", rules.Links.Rail), ("sea", rules.Links.Sea),
            ("entryPort", rules.Links.EntryPort), ("entryRail", rules.Links.EntryRail) })
            if (levels is not { Length: 4 } || levels.Any(v => !(v >= 0))) throw Wrong(RulesFile, $"links.{what} needs four figures, for levels 0 to 3");

        if (!(rules.Links.BridgesOut is >= 0 and <= 1)) throw Wrong(RulesFile, "links.bridgesOut must be from 0 to 1");

        for (int i = 0; i < nations.Count; i++)
            if (string.IsNullOrEmpty(nations[i].Id) || !_nation.TryAdd(nations[i].Id, i))
                throw Wrong(NationsFile, $"missing or duplicate nation id '{nations[i].Id}'");
        if (nations.Count(n => n.Major) != 2) throw Wrong(NationsFile, "there must be exactly two major nations");
        Nations = nations.Select(Resolve).ToList();
        Relations = ResolveRelations(nations);
        Theater = ResolveTheater(theater);

        Generator = game.Buildings.FindIndex(b => b.Power.Source == "diesel" && b.Power.Fuel != null && b.Power.Output > 0);
        if (Generator < 0) throw new InvalidDataException("buildings.json: the campaign needs a diesel generator to work out what power costs");
        FuelGood = game.Good(game.Buildings[Generator].Power.Fuel!);

        foreach (var recipe in game.Recipes) SetDepth(recipe, 0);
        MarkFuelChain(FuelGood);
        LoadWar(events, ai);
        if (!(rules.Gifts.PerPoint > 0 && rules.Gifts.Falloff is > 0 and <= 1 && rules.Gifts.Turns >= 1 && rules.Gifts.Cap >= 1))
            throw Wrong(RulesFile, "gifts need perPoint, falloff, turns and cap above zero");
        var treaties = rules.Treaties;
        if (!(treaties.Trade <= treaties.Passage && treaties.Passage <= treaties.Alliance && treaties.Slack >= 0 && treaties.Better is >= 0 and < 1
            && treaties.Longer >= 1 && treaties.AidTurns >= 1)) throw Wrong(RulesFile, "treaties are out of order or out of range");
        foreach (var nation in nations)
            foreach (var (id, count) in nation.Aid)
            {
                Known(game.Unit, id, what => Wrong(NationsFile, what));
                if (count < 1) throw Wrong(NationsFile, $"'{nation.Id}' sends no '{id}'");
            }
        for (int n = 0; n < Nations.Count; n++) _ = StartingForces(n).ToList(); // refuses what is written wrong
    }

    /// <summary>The generator whose fuel for its output says what power costs a facility.</summary>
    public int Generator { get; }
    public int FuelGood { get; }

    readonly Dictionary<string, int> _depth = new();
    readonly HashSet<string> _fuelChain = new();

    /// <summary>How far down the chain a recipe is: 0 for extraction, one more than whatever makes its inputs.</summary>
    public int Depth(string recipe) => _depth[recipe];
    /// <summary>Whether a recipe makes fuel or something fuel is made of.</summary>
    public bool IsFuelChain(string recipe) => _fuelChain.Contains(recipe);

    int SetDepth(RecipeDef recipe, int seen)
    {
        if (_depth.TryGetValue(recipe.Id, out int known)) return known;
        if (seen > Game.Recipes.Count) throw new InvalidDataException($"recipes.json: '{recipe.Id}' needs its own product");
        int depth = 0;
        foreach (var input in recipe.Inputs.Keys)
            foreach (var maker in Game.Recipes.Where(r => r.Outputs.ContainsKey(input)))
                depth = Math.Max(depth, SetDepth(maker, seen + 1) + 1);
        return _depth[recipe.Id] = depth;
    }

    void MarkFuelChain(int good)
    {
        foreach (var recipe in Game.Recipes.Where(r => r.Outputs.ContainsKey(Game.Goods[good].Id)))
            if (_fuelChain.Add(recipe.Id))
                foreach (var input in recipe.Inputs.Keys) MarkFuelChain(Game.Good(input));
    }

    /// <param name="read">Returns the text of a data file by its path under game/data, e.g. "campaign/rules.json".</param>
    public static CampaignData Load(Func<string, string> read, GameData data)
    {
        T Get<T>(string file)
        {
            try { return JsonSerializer.Deserialize<T>(read(file), GameData.Json) ?? throw Wrong(file, "file is empty"); }
            catch (JsonException e) { throw new InvalidDataException($"{file}: {e.Message}", e); }
        }
        var campaign = new CampaignData(data, Get<CampaignRules>(RulesFile), Get<List<NationDef>>(NationsFile), Get<TheaterDef>(TheaterFile), Get<MarketDef>(MarketFile),
            Get<List<EventDef>>(EventsFile), Get<StrategicAiRules>(AiFile));
        campaign.Descriptions = Get<Descriptions>(DescriptionsFile);
        return campaign;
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
        if (n.Goods == null || n.Deposits == null || n.Facilities == null || n.Relations == null || n.Traits == null || n.Lines == null || n.Forces == null || n.Wants == null || n.Aid == null) throw Bad("a list is null");

        var goods = new float[Game.Goods.Count];
        foreach (var (id, amount) in n.Goods)
        {
            if (!float.IsFinite(amount) || amount < 0) throw Bad($"goods '{id}' can't be {amount}");
            goods[Known(Game.Good, id, Bad)] = amount;
        }

        var deposits = Deposits(n.Deposits, Bad);
        var facilities = Facilities(n.Facilities, deposits, Bad);

        foreach (var id in n.Traits)
            if (Game.Techs.Find(t => t.Id == id) is not { } trait) throw Bad($"unknown tech '{id}'");
            else if (trait.Tier != 0) throw Bad($"a trait is a technology of tier 0, and '{id}' isn't");
        foreach (var (unit, share) in n.Lines)
        {
            if (!Game.Units.Any(u => u.Id == unit)) throw Bad($"unknown unit '{unit}'");
            if (!(share >= 0)) throw Bad($"the line for '{unit}' can't have a share below zero");
        }

        var keep = new float[Game.Goods.Count];
        foreach (var (id, amount) in n.Keep)
        {
            if (!float.IsFinite(amount) || amount < 0) throw Bad($"keep '{id}' can't be {amount}");
            keep[Known(Game.Good, id, Bad)] = amount;
        }

        var wants = new float[Game.Goods.Count];
        foreach (var (id, amount) in n.Wants)
        {
            if (n.Major) throw Bad("only a local nation has wants: a major one buys by order");
            if (!float.IsFinite(amount) || amount <= 0) throw Bad($"the want of '{id}' can't be {amount}");
            wants[Known(Game.Good, id, Bad)] = amount;
        }

        return new Nation { Def = n, Goods = goods, Deposits = deposits, Facilities = facilities, Keep = keep, Wants = wants };
    }

    // GameData names the id it doesn't know; the file and what it is in are added here.
    static int Known(Func<string, int> find, string id, Func<string, InvalidDataException> bad)
    {
        try { return find(id); }
        catch (InvalidDataException e) { throw bad(e.Message); }
    }

    int[] Deposits(Dictionary<string, int> byId, Func<string, InvalidDataException> bad)
    {
        var deposits = new int[Game.Goods.Count];
        foreach (var (id, size) in byId)
        {
            int good = Known(Game.Good, id, bad);
            if (!Game.Recipes.Any(r => r.Deposit == id)) throw bad($"nothing is extracted from a deposit of '{id}'");
            if (size is < 1 or > 3) throw bad($"deposit '{id}' needs a size of 1 to 3, not {size}");
            deposits[good] = size;
        }
        return deposits;
    }

    /// <summary>A recon vehicle, whatever drives it.</summary>
    public bool IsRecon(int unit) => Game.Units[Game.BaseOf(unit)].Id == "recon_vehicle";
    /// <summary>What a vehicle burns on the same drive, as a share of what the one it is a variant of does.</summary>
    public float Thrift(int unit) =>
        Game.Units[Game.BaseOf(unit)].Drive is { PerKm: > 0 } plain && Game.Units[unit].Drive is { Supply: "fuel" } own ? own.PerKm / plain.PerKm : 1;
    /// <summary>Whether a building stands for itself in the campaign: it makes something, or power without fuel.</summary>
    public bool IsFacility(int building) => Game.Buildings[building] is { Buildable: true } b && (b.Recipe != null || b.Produces.Count > 0 || IsSolar(building));
    /// <summary>Solar only stands in regions, where it spares the fuel that is hard to bring.</summary>
    public bool IsSolar(int building) => Game.Buildings[building].Power.Source == "solar";

    /// <summary>A facility is a building that makes something. One that extracts needs a deposit at least as large as its level.</summary>
    int[] Facilities(Dictionary<string, int> byId, int[] deposits, Func<string, InvalidDataException> bad)
    {
        var facilities = new int[Game.Buildings.Count];
        foreach (var (id, level) in byId)
        {
            int type = Known(Game.Building, id, bad);
            var building = Game.Buildings[type];
            if (!IsFacility(type)) throw bad($"'{id}' is not a facility");
            if (level < 1) throw bad($"facility '{id}' needs a level of at least 1, not {level}");
            string? deposit = building.Recipe == null ? null : Game.Recipe(building.Recipe).Deposit;
            if (deposit != null && level > deposits[Game.Good(deposit)])
                throw bad($"facility '{id}' at level {level} needs a deposit of '{deposit}' at least that large");
            facilities[type] = level;
        }
        return facilities;
    }

    Theater ResolveTheater(TheaterDef def)
    {
        if (def.Rows == null || def.Regions == null) throw Wrong(TheaterFile, "needs rows and regions");
        var regions = def.Regions.Select(ResolveRegion).ToList();
        var theater = new Theater(def.Rows, regions, what => Wrong(TheaterFile, what));
        foreach (var r in theater.Regions)
        {
            InvalidDataException Bad(string what) => Wrong(TheaterFile, $"region '{r.Def.Id}': {what}");
            if (r.Def.Port > 0 && !r.Coastal) throw Bad("has a port but no coast");
            if (r.Entry >= 0 && !(r.Coastal && r.Def.Port > 0) && !(r.AtMapEdge && r.Def.Rail > 0))
                throw Bad("is an entry region, so it needs a port on the coast or rail at the edge of the map");
        }
        return theater;
    }

    Region ResolveRegion(RegionDef r, int index)
    {
        InvalidDataException Bad(string what) => Wrong(TheaterFile, $"region '{r.Id}': {what}");

        if (string.IsNullOrWhiteSpace(r.Name)) throw Bad("needs a name");
        if (!Theater.Terrains.Contains(r.Terrain)) throw Bad($"unknown terrain '{r.Terrain}'");
        if (!Game.Terrain.ContainsKey(r.Terrain)) throw Bad($"terrain.json has nothing for '{r.Terrain}'");
        if (r.Urbanization is not (>= 0 and <= 1)) throw Bad($"urbanization must be 0 to 1, not {r.Urbanization}");
        foreach (var (what, level) in new[] { ("fortification", r.Fortification), ("road", r.Road), ("rail", r.Rail), ("port", r.Port) })
            if (level is < 0 or > 3) throw Bad($"{what} must be 0 to 3, not {level}");
        if (r.Population < 0) throw Bad($"population can't be {r.Population}");
        if (r.Deposits == null || r.Facilities == null) throw Bad("a list is null");

        int owner = Known(Nation, r.Owner, Bad);
        int entry = r.Entry == null ? -1 : Known(Nation, r.Entry, Bad);
        if (entry >= 0 && !Nations[entry].Def.Major) throw Bad($"only a major nation has entry regions, not '{r.Entry}'");
        if (entry >= 0 && entry != owner) throw Bad("an entry region must be owned by the nation it supplies");

        var deposits = Deposits(r.Deposits, Bad);
        return new Region { Def = r, Index = index, Owner = owner, Entry = entry, Deposits = deposits, Facilities = Facilities(r.Facilities, deposits, Bad) };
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
