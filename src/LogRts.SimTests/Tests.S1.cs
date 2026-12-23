using LogRts.Campaign;

namespace LogRts.SimTests;

public static partial class Tests
{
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
            Give(sim, from, ("fuel", 0), ("ammunition", 0));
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
