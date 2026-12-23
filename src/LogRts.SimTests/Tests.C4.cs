using System.Text.Json;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.SimTests;

// Phase 5, C4: custom battles and the short war.
public static partial class Tests
{
    static string Json<T>(T value) => JsonSerializer.Serialize(value, GameData.Json);

    public static void ACustomBattleIsACampaignBattle()
    {
        // The same setup from the same figures, and the region as the campaign's own battle there has it.
        var choice = new CustomBattle { Region = "ashfields" };
        var setup = CampaignSim.CustomSetup(Campaign, choice);
        Check(Json(setup) == Json(CampaignSim.CustomSetup(Campaign, choice)), "the same choice gives another setup");
        var war = AtBattle().BattleSetup();
        Check(setup.Id == CampaignSim.CustomId && Json(setup.Region.Deposits) == Json(war.Region.Deposits) && Json(setup.Structures) == Json(war.Structures)
            && setup.Region.Seed == war.Region.Seed && setup.Region.Terrain == war.Region.Terrain && setup.Goal!.Minutes == war.Goal!.Minutes, "it isn't the campaign's battle");

        // Each operation from both sides, and each can be fought.
        foreach (var kind in new[] { OperationKind.Offensive, OperationKind.Raid })
            foreach (bool attacking in new[] { true, false })
            {
                var it = CampaignSim.CustomSetup(Campaign, choice with { Kind = kind, Attacking = attacking });
                Check(it.Operation == (kind == OperationKind.Raid ? "raid" : attacking ? "offensive" : "defense") && it.Goal!.Attacker == (attacking ? Owners.Player : Owners.Enemy)
                    && it.PlayerRaided == (kind == OperationKind.Raid && !attacking), $"{kind}, attacking {attacking}: {it.Operation}");
                var battle = BattleSim.New(Data, it);
                Check(battle.Hubs.Any(h => h.Owner == Owners.Enemy) && battle.State.Outcome == BattleOutcome.None, $"{kind}, attacking {attacking} can't be fought");
            }

        // Sizes, supply and technology are what was asked for.
        int Tanks(BattleSetup s, int owner) => s.Forces.Where(f => f.Owner == owner && f.Unit == "main_battle_tank").Sum(f => f.Count);
        var uneven = CampaignSim.CustomSetup(Campaign, choice with { Attacking = false, Yours = CustomSize.Small, Enemy = CustomSize.Large });
        var armies = Campaign.Rules.Custom.Armies;
        Check(Tanks(uneven, Owners.Player) == armies["small"]["main_battle_tank"] && Tanks(uneven, Owners.Enemy) == armies["large"]["main_battle_tank"], "the armies aren't the sizes chosen");
        float Steel(CustomSupply supply) => CampaignSim.CustomSetup(Campaign, choice with { Supply = supply }).StrategicSupply.Where(l => l.Good == "steel").Sum(l => l.PerMinute);
        Check(Steel(CustomSupply.Poor) == Floor(Usual("steel")) * 2 && Steel(CustomSupply.Normal) == Usual("steel") * 2
            && Steel(CustomSupply.Rich) == MathF.Ceiling(Usual("steel") * BattleFigures.MostSupply) * 2, $"steel a minute: {Steel(CustomSupply.Poor)}, {Steel(CustomSupply.Normal)}, {Steel(CustomSupply.Rich)}");
        int Known(CustomTech tech) => CampaignSim.CustomSetup(Campaign, choice with { Tech = tech }).Tech.Count;
        int traits = Campaign.Nations[West].Def.Traits.Count;
        Check(Known(CustomTech.None) == traits && Known(CustomTech.Tier1) == traits + Data.Techs.Count(t => t.Tier == 1)
            && Known(CustomTech.All) == traits + Data.Techs.Count(t => t.Tier > 0), "the technologies aren't those chosen");

        // Every region that can be chosen gives a battle, taking the nations in turn.
        var places = CampaignSim.CustomRegions(Campaign);
        for (int r = 0; r < places.Count; r++)
            Check(CampaignSim.CustomSetup(Campaign, choice with { Region = places[r].Def.Id, Nation = r % 2 == 0 ? "west" : "east" }).Forces.Count > 0, $"no battle in {places[r].Def.Name}");
    }

    public static void AShortWarEndsSooner()
    {
        var victory = Campaign.Rules.Victory;
        Check(victory.Short.Turns < victory.Turns && victory.Short.LastTurn < victory.LastTurn, "a short war isn't shorter");
        var keys = Campaign.Theater.Regions.Where(r => r.Def.Key).Select(r => r.Index).ToList();
        CampaignSim War(int held)
        {
            var sim = CampaignSim.New(Campaign, 1, "west", "normal", shortWar: true);
            foreach (var nation in sim.State.Nations) nation.Level = null;
            foreach (int r in keys.Take(held)) sim.State.Regions[r].Controller = West;
            foreach (int r in keys.Skip(held)) sim.State.Regions[r].Controller = East;
            return CampaignSave.Read(CampaignSave.Write(sim), Campaign);
        }
        var won = War(victory.Keys);
        Turns(won, victory.Short.Turns - 1);
        Check(!won.State.Over, "it ended early");
        won.EndTurn();
        Check(won.State is { Over: true, End: WarEnd.KeyRegions } && won.State.Winner == West, "holding the key regions for a short war's turns didn't win");

        var last = War(victory.Keys - 1);
        last.State.Turn = victory.Short.LastTurn - 1;
        last.EndTurn();
        Check(last.State is { Over: true, End: WarEnd.Armistice } && last.State.Winner == West, "no armistice after the short war's last turn");
    }
}
