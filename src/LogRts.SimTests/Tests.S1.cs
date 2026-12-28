using System.Text.Json;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.SimTests;

public static partial class Tests
{
    public static void AKeptMapReachesEachBattleAsGenerated()
    {
        var region = Setup("sandbox").Region;
        region.Seed = 90210; // no other test's
        var first = MapOfItsOwn(region, Data);
        // As a battle might change it, and every other way there is: each array and list, whatever they are called.
        foreach (var field in typeof(MapState).GetFields(Fields))
            if (field.GetValue(first) is Array { Length: > 0 } array) array.SetValue(Convert.ChangeType(7, array.GetType().GetElementType()!), 0);
        first.Neutrals[0].X += 3;
        first.Neutrals.RemoveAt(first.Neutrals.Count - 1);
        first.EntryPoints[0].X += 3;
        first.Reshaped.Add(5);
        first.StartX += 3;
        first.DirtyChunks.Add(9999);

        static string All(MapState map) => JsonSerializer.Serialize(map, new JsonSerializerOptions { IncludeFields = true }) + Convert.ToHexString(map.Cost);
        string fresh = All(MapGenerator.Generate(region, Data));
        Check(All(MapOfItsOwn(region, Data)) == fresh, "what one battle changed reached the next");
        Check(All(first) != fresh, "nothing was changed");
        Check(!MapOfItsOwn(region, Data).DirtyChunks.Contains(9999), "a changed chunk reached the next");
        // A region that differs in anything is another map's.
        region.ExactDeposits = true;
        Check(All(MapOfItsOwn(region, Data)) == All(MapGenerator.Generate(region, Data)), "the kept map of another region");
    }

    public static void VehiclesSentToAnAttackBringItsGoods()
    {
        foreach (var kind in new[] { OperationKind.Offensive, OperationKind.Raid })
        {
            var sim = NewCampaign();
            sim.PlayBattles = true; // the turn stops before the attack, with the goods still there
            int from = At("merrow"), tank = Data.Unit("main_battle_tank");
            var force = sim.View(West).ForcesIn(from).First();
            // Little enough for a raid to take them all, so that more vehicles are more that go.
            foreach (var other in sim.State.Forces.Where(f => f.Nation == West && f.Region == from).ToList()) Array.Clear(other.Units);
            force.Units[tank] = 2;
            Give(sim, CampaignSim.Home, ("fuel", 9000), ("ammunition", 9000));
            ByRoad(sim, "merrow"); // on the rail grid the goods are there already
            sim.State.Nations[West].Pool[tank] = 6;
            Check(sim.Give(West, new PlanOperation { Kind = kind, From = from, Target = At("ashfields"), Forces = new[] { force.Id } }) == null, "refused");
            var planned = sim.OperationNeeds(West, sim.Committed(kind, new[] { force }, 0));
            Check(sim.Give(West, new ReinforceForce { Force = force.Id, Unit = tank, Count = 6 }) == null, "reinforcement refused");
            sim.EndTurn();

            Check(sim.State.Battle != null && force.Units[tank] == 8, $"{kind}: {force.Units[tank]} tanks at the battle");
            var needs = sim.OperationNeeds(West, sim.Committed(kind, new[] { force }, 0));
            var op = sim.State.Nations[West].Operation!;
            foreach (string id in new[] { "fuel", "ammunition" })
            {
                int g = Good(id);
                Check(needs[g] > planned[g], $"{kind}: the six take no more {id}");
                Near(op.Goods[g], needs[g], 0.5f, $"{kind}: {id} asked for the attack");
                Check(sim.State.Regions[from].Stock[g] >= needs[g] - 0.5f, $"{kind}: {sim.State.Regions[from].Stock[g]:0} {id} there, {needs[g]:0} needed");
            }
        }
    }
}
