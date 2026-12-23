using System.Numerics;
using LogRts.Campaign;
using LogRts.Sim;
using LogRts.Sim.Ai;

namespace LogRts.SimTests;

// Phase 5, A2: each side fights with its own technologies, and they decide what it may make.
public static partial class Tests
{
    /// <summary>Data in which improved trucks unlock something.</summary>
    static GameData Unlocking(string what) => DataWith("tech.json", "\"text\": \"Cargo trucks carry", $"\"unlocks\": {{ {what} }}, \"text\": \"Cargo trucks carry");

    public static void EachSideHasItsOwnTechnology()
    {
        var setup = Setup("sandbox");
        setup.Tech.Add("composite_armor");
        setup.EnemyTech = new() { "precision_optics", "improved_trucks" };
        var sim = BattleSim.New(Data, setup);
        int tank = Data.Unit("main_battle_tank"), scout = Data.Unit("recon_vehicle"), truck = Data.Unit("cargo_truck");
        var plain = new ResolvedStats(Data, Array.Empty<string>());
        var at = FromHq(sim, 300, 0);
        int ours = Add(sim, "main_battle_tank", Owners.Player, at), theirs = Add(sim, "main_battle_tank", Owners.Enemy, at + new Vector2(60, 0));
        Check(sim.StatsOf(Get(sim, ours)).Armor > plain.Units[tank].Armor || sim.StatsOf(Get(sim, ours)).MaxHealth > plain.Units[tank].MaxHealth, "our tank has no better armor");
        Check(sim.StatsOf(Get(sim, theirs)).Armor == plain.Units[tank].Armor && sim.StatsOf(Get(sim, theirs)).MaxHealth == plain.Units[tank].MaxHealth, "our technology made the enemy's tank better");
        Near(sim.StatsFor(Owners.Enemy).Units[scout].Sight, plain.Units[scout].Sight * 1.2f, 0.01f, "the enemy's scout");
        Near(sim.StatsFor(Owners.Player).Units[scout].Sight, plain.Units[scout].Sight, 0.01f, "ours");
        Near(sim.StatsFor(Owners.Enemy).Units[truck].Cargo, plain.Units[truck].Cargo * 1.25f, 0.01f, "the enemy's trucks");

        // The commander counts its own by its own figures and what it sees by the other side's.
        var view = new SideView(sim, Owners.Enemy);
        Check(view.OwnStats == sim.StatsFor(Owners.Enemy) && view.EnemyStats == sim.StatsFor(Owners.Player), "the commander reads the wrong side's figures");

        var copy = SaveGame.Read(SaveGame.Write(sim), Data);
        Near(copy.StatsFor(Owners.Enemy).Units[scout].Sight, plain.Units[scout].Sight * 1.2f, 0.01f, "a loaded battle has them too");

        setup.EnemyTech = null;
        Check(BattleSim.New(Data, setup).StatsFor(Owners.Enemy).Units[tank].Armor == sim.StatsFor(Owners.Player).Units[tank].Armor, "unset, both sides have the same");
    }

    public static void ACampaignBattleBringsBothNationsTechnologies()
    {
        var campaign = AtBattle();
        campaign.State.Nations[West].Techs.Add(Tech("composite_armor"));
        campaign = CampaignSave.Read(CampaignSave.Write(campaign), Campaign); // its figures are made again, as when research finishes
        var setup = campaign.BattleSetup();
        List<string> Of(int nation) => campaign.State.Nations[nation].Techs.Select(t => Data.Techs[t].Id).ToList();
        Check(setup.Tech.SequenceEqual(Of(West)) && setup.Tech.Contains("composite_armor") && setup.Tech.Contains("precision_optics"), $"ours: {string.Join(" ", setup.Tech)}");
        Check(setup.EnemyTech != null && setup.EnemyTech.SequenceEqual(Of(East)) && setup.EnemyTech.Contains("swarm_drones"), $"theirs: {string.Join(" ", setup.EnemyTech ?? new())}");

        // Both layers go by the same figures, so they count strength alike.
        var battle = BattleSim.New(Data, setup);
        foreach (var (owner, nation) in new[] { (Owners.Player, West), (Owners.Enemy, East) })
            for (int u = 0; u < Data.Units.Count; u++)
                Near(Strength.Full(battle.StatsFor(owner).Units[u], Data), campaign.StrengthOf(nation, u), 0.001f, $"{Data.Units[u].Name} of side {owner}");
    }

    public static void ALockedUnitCantBeBuilt()
    {
        var data = Unlocking("\"units\": [ \"armed_robot\" ], \"buildings\": [ \"warehouse\" ]");
        int robot = data.Unit("armed_robot"), tank = data.Unit("main_battle_tank"), warehouse = data.Building("warehouse");
        BattleSim With(params string[] tech)
        {
            var setup = Setup("sandbox");
            setup.Tech = tech.ToList();
            var sim = BattleSim.New(data, setup);
            Fill(sim);
            return sim;
        }
        var without = With();
        var plant = Place(without, "vehicle_plant", HqCell(without));
        Run(without, 60);
        Check(plant.Complete, "the plant isn't finished");
        float steel = Hq(without).Stock[data.Good("steel")];
        Check(without.QueueUnit(plant.Id, robot, Owners.Player) is { } refusal && refusal.Contains("Improved trucks"), "a locked vehicle was ordered, or the refusal doesn't name what it needs");
        Check(plant.Queue.Count == 0 && Hq(without).Stock[data.Good("steel")] == steel, "it was paid for");
        Check(without.QueueUnit(plant.Id, tank, Owners.Player) == null, "one that isn't locked was refused");

        var with = With("improved_trucks");
        int spot = with.Map.Nearest(HqCell(with), 40, i => with.CheckPlacement(warehouse, i % with.Map.Size, i / with.Map.Size, Owners.Player) == null);
        Check(spot >= 0 && with.UnitLocked(robot, Owners.Player) == null, "the technology unlocks nothing");
        Check(without.PlaceBuilding(warehouse, spot % with.Map.Size, spot / with.Map.Size, Owners.Player)?.Contains("Improved trucks") == true, "a locked building was placed");
        Check(with.PlaceBuilding(warehouse, spot % with.Map.Size, spot / with.Map.Size, Owners.Player) == null, "an unlocked one was refused");
    }

    public static void TheCommanderSkipsWhatIsLocked()
    {
        // Its opening has a refinery in the middle, and its groups are to have robots.
        var data = Unlocking("\"units\": [ \"armed_robot\" ], \"buildings\": [ \"refinery\" ]");
        var setup = Steady();
        setup.Tech = new() { "improved_trucks" };
        setup.EnemyTech = new();
        foreach (var c in setup.Commanders) c.Opening = "test";
        var sim = BattleSim.New(data, setup);
        Run(sim, 360);
        int refinery = data.Building("refinery"), robot = data.Unit("armed_robot");
        Check(!sim.State.Buildings.Exists(b => b.Owner == Owners.Enemy && b.Type == refinery), "it built what it can't");
        Check(!CommanderOf(sim).Wants.Exists(w => w.Kind == WantKind.Building && w.Type == refinery || w.Kind == WantKind.Unit && w.Type == robot), $"it still waits for it: {Wants(sim)}");
        Check(sim.State.Buildings.Exists(b => b.Owner == Owners.Enemy && b.Complete && sim.Def(b).Id == "vehicle_plant"), $"its opening stuck: {LogText(sim)}");
        Check(LogText(sim).Contains("a technology this side doesn't have"), "the log doesn't say so");
    }
}
