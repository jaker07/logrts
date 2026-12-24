using LogRts.Sim;
using LogRts.Campaign;
using OperationKind = LogRts.Campaign.OperationKind;

namespace LogRts.SimTests;

// Factory upgrades: the price, the output per level, the room they need, what a save and a campaign keep.
public static partial class Tests
{
    const string UpgShop = "machine_shop";

    /// <summary>A finished machine shop beside the headquarters, with the headquarters full of goods.</summary>
    static Building UpgFactory(BattleSim sim, string type = UpgShop)
    {
        Fill(sim);
        var shop = Place(sim, type, HqCell(sim));
        Run(sim, 40);
        Check(shop.Complete, $"the {type} wasn't built");
        return shop;
    }

    /// <summary>Runs until a building has reached a level, or fails after two minutes.</summary>
    static void UpgTo(BattleSim sim, Building b, int level)
    {
        for (int t = 0; b.Level < level; t++)
        {
            Check(t < 120, $"the upgrade to level {level} never finished (progress {b.UpgradeProgress:0.00})");
            Run(sim, 1);
        }
    }

    /// <summary>What a factory makes in a minute, with the headquarters filled up again first.</summary>
    static float UpgMade(BattleSim sim, Building factory, int good)
    {
        var hq = Hq(sim);
        Fill(sim);
        hq.Stock[good] = 0;
        Run(sim, 60);
        return hq.Stock[good];
    }

    public static void AnUpgradeCostsNinetyPercentOfThePriceAndIsPaidAtOnce()
    {
        var sim = Bare();
        var shop = UpgFactory(sim);
        var hq = Hq(sim);
        var price = sim.StatsFor(Owners.Player).Buildings[shop.Type].Cost;
        var before = (float[])hq.Stock.Clone();
        Check(sim.StartUpgrade(shop.Id, Owners.Player) == null, "the upgrade was refused");
        for (int g = 0; g < price.Length; g++)
            Near(before[g] - hq.Stock[g], price[g] * 0.9f, 0.01f, $"{Data.Goods[g].Id} for the upgrade (90% of {price[g]})");
        Check(shop.UpgradeTo == 2 && shop.Level == 1, "the level changed before the upgrade was done");
        Check(sim.StartUpgrade(shop.Id, Owners.Player) is { } again && again.Contains("already being upgraded"), "a second upgrade was taken");
    }

    public static void DemolishingAFactoryGivesBackItsUpgradesToo()
    {
        var sim = Bare();
        var shop = UpgFactory(sim);
        var price = sim.StatsFor(Owners.Player).Buildings[shop.Type].Cost;
        sim.StartUpgrade(shop.Id, Owners.Player);
        UpgTo(sim, shop, 2);
        Check(sim.StartUpgrade(shop.Id, Owners.Player) == null, "the second upgrade was refused");
        var shown = sim.DemolitionReturns(shop);
        var before = (float[])Hq(sim).Stock.Clone();
        Check(sim.Demolish(shop.Id, Owners.Player) == null, "couldn't demolish");
        for (int g = 0; g < price.Length; g++)
        {
            // Half of the building and its finished upgrade, and all of the one under way.
            float expected = MathF.Floor(price[g] * 1.9f * Data.Rules.DemolishReturn) + price[g] * 0.9f;
            Near(Hq(sim).Stock[g] - before[g], expected, 0.01f, $"{Data.Goods[g].Id} given back");
            Near(shown[g], expected, 0.01f, $"{Data.Goods[g].Id} said to come back");
        }
    }

    public static void AFactoryUpgradedToLevelTwoMakesTwiceTheOutputFromTheSameInput()
    {
        var sim = Bare();
        var shop = UpgFactory(sim);
        int parts = Data.Good("parts");
        float one = UpgMade(sim, shop, parts);
        Check(one > 0, "the level one shop made nothing");
        Check(sim.StartUpgrade(shop.Id, Owners.Player) == null, "the upgrade was refused");
        UpgTo(sim, shop, 2);
        float two = UpgMade(sim, shop, parts);
        Check(MathF.Abs(two / one - 2) < 0.2f, $"level two made {two:0.0} a minute against {one:0.0}");
        Near(sim.StatsOf(shop).ProductionSpeed, 2, 0.001f, "production speed at level two");
        Near(sim.StatsOf(shop).Throughput, 2 * Data.Buildings[shop.Type].Throughput, 0.001f, "throughput at level two");
        Near(sim.StatsOf(shop).PowerUse, 2 * Data.Buildings[shop.Type].Power.Use, 0.001f, "power use at level two");
        Near(sim.StatsOf(shop).MaxHealth, 2 * Data.Buildings[shop.Type].Health, 0.001f, "health at level two");
    }

    public static void AnUpgradedFactoryKeepsItsLevelAndFootprintThroughASave()
    {
        var sim = Bare();
        var shop = UpgFactory(sim);
        var def = Data.Buildings[shop.Type];
        int x = shop.X, z = shop.Z, w = shop.W;
        Check(sim.StartUpgrade(shop.Id, Owners.Player) == null, "the upgrade was refused");
        UpgTo(sim, shop, 2);
        Check(sim.StartUpgrade(shop.Id, Owners.Player) == null, "the second upgrade was refused");
        UpgTo(sim, shop, 3);
        Check(sim.UpgradeRefusal(shop.Id, Owners.Player)?.Contains("highest level") == true, "a level beyond the highest was allowed");
        Check(shop.X == x && shop.Z == z && shop.W == w && shop.H == def.SizeAt(3)[1], $"footprint {shop.X},{shop.Z} {shop.W}x{shop.H}");
        var back = SaveGame.Read(SaveGame.Write(sim), Data);
        var loaded = back.State.Buildings.Find(b => b.Id == shop.Id)!;
        Check(loaded.Level == 3 && loaded.W == w && loaded.H == shop.H && loaded.X == x && loaded.Z == z, $"the save has level {loaded.Level} at {loaded.W}x{loaded.H}");
        Check(back.StatsOf(loaded).ProductionSpeed == sim.StatsOf(shop).ProductionSpeed, "the loaded factory works at another speed");
    }

    public static void AnUpgradeWaitsAndAlertsWhileThereIsNoRoom()
    {
        var sim = Bare();
        var shop = UpgFactory(sim);
        Check(sim.StartUpgrade(shop.Id, Owners.Player) == null, "the upgrade was refused");
        // Something stands on the first cell the upgrade needs.
        int blocked = sim.Map.Index(shop.X + 1, shop.Z + shop.H);
        sim.Map.Blocked[blocked] = 1;
        Run(sim, 40);
        Check(shop.Level == 1 && shop.UpgradeTo == 2 && shop.UpgradeProgress == 0, "the upgrade moved without room");
        Check(sim.State.Alerts.Count == 1 && sim.State.Alerts[0].Building == shop.Id && sim.State.Alerts[0].Kind == "upgrade-no-room", "no alert for the upgrade");
        Check(shop.Complete && shop.Hub != null && sim.StatsOf(shop).Recipe != null, "the factory stopped working");
        sim.Map.Blocked[blocked] = 0;
        UpgTo(sim, shop, 2);
        Check(sim.State.Alerts.Count == 0, "the alert stayed after the room was made");
        Check(shop.H == Data.Buildings[shop.Type].SizeAt(2)[1], "the footprint after the room was made");
    }

    public static void AnUpgradeIsRefusedWithAReasonWhenItCannot()
    {
        var sim = Bare();
        var hq = Hq(sim);
        Check(sim.UpgradeRefusal(hq.Id, Owners.Player)?.Contains("can't be upgraded") == true, "the headquarters can be upgraded");
        Fill(sim);
        var unfinished = Place(sim, UpgShop, HqCell(sim));
        Check(sim.UpgradeRefusal(unfinished.Id, Owners.Player)?.Contains("Finish the machine shop first") == true, "an unfinished factory was upgraded");
        Run(sim, 40);
        var shop = unfinished;
        hq.Stock[Data.Good("steel")] = 0;
        Check(sim.UpgradeRefusal(shop.Id, Owners.Player)?.StartsWith("Not enough steel") == true, $"no reason for want of steel: {sim.UpgradeRefusal(shop.Id, Owners.Player)}");
        Check(sim.StartUpgrade(shop.Id, Owners.Player) != null && shop.UpgradeTo == 0, "an upgrade was started without the goods");
        Fill(sim);
        Check(sim.StartUpgrade(shop.Id, Owners.Player) == null, "an affordable upgrade was refused");
        Check(sim.UpgradeRefusal(shop.Id, Owners.Player)?.Contains("already being upgraded") == true, "a factory was upgraded twice at once");
    }

    public static void TheOutlineShownAtPlacementIsTheFootprintTheUpgradesUse()
    {
        var def = Data.Buildings[Data.Building(UpgShop)];
        Check(def.MaxLevel == 3 && def.SizeAt(1).SequenceEqual(def.Size), "levels of the machine shop");
        // The outline is the highest level's footprint: the same cells as the upgrades take up, growing south only.
        var outline = def.SizeAt(def.MaxLevel);
        Check(outline[0] == def.Size[0] && outline[1] > def.Size[1], "the outline grows in one direction only");
        var sim = Bare();
        var shop = UpgFactory(sim);
        Check(sim.StartUpgrade(shop.Id, Owners.Player) == null, "the upgrade was refused");
        UpgTo(sim, shop, 2);
        Check(shop.H == Data.Buildings[shop.Type].SizeAt(2)[1], "level two's footprint");
        Check(sim.StartUpgrade(shop.Id, Owners.Player) == null, "the second upgrade was refused");
        UpgTo(sim, shop, 3);
        Check(shop.W == outline[0] && shop.H == outline[1], $"the upgraded footprint {shop.W}x{shop.H} isn't the outline {outline[0]}x{outline[1]}");
        for (int z = shop.Z; z < shop.Z + shop.H; z++)
            for (int x = shop.X; x < shop.X + shop.W; x++)
                Check(sim.Map.Occupant[sim.Map.Index(x, z)] == shop.Id, $"cell {x},{z} of the outline isn't the factory's");
    }

    public static void AFactoryComesBackFromABattleAtItsLevel()
    {
        // The campaign keeps a level three factory (the player's, standing in a region).
        var war = AtBattle(OperationKind.Offensive);
        int region = At("ashfields");
        var there = new BattleResult { Outcome = "victory", Seconds = 600 };
        there.BuildingsBuilt.Add(new BuiltResult { Type = UpgShop, X = 60, Z = 60, Level = 3 });
        war.EndBattle(there);
        var kept = war.StandingIn(region).Single();
        Check(kept.Type == UpgShop && kept.Level == 3, $"the campaign kept level {kept.Level}");
        // And a battle starts with it at that level, on its footprint.
        var setup = Setup("sandbox");
        setup.Forces.Clear();
        setup.Region.ExactDeposits = true;
        setup.Structures.Add(new StructureSpec { Owner = Owners.Player, Type = UpgShop, Tag = StructureSpec.RestoredTag, X = 60, Z = 60, Health = 1, Level = 3 });
        var sim = BattleSim.New(Data, setup);
        var b = Restored(sim).Single();
        Check(b.Level == 3 && b.W == 3 && b.H == Data.Buildings[b.Type].SizeAt(3)[1], $"a restored factory at level {b.Level}, {b.W}x{b.H}");
        // The battle reports it at its level as well.
        var result = sim.Result();
        Check(result.Structures.Any(s => s.Tag == StructureSpec.RestoredTag && s.Level == 3), "the battle's report lost the level");
    }
}
