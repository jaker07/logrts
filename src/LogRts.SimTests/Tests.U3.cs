using LogRts.Campaign;

namespace LogRts.SimTests;

/// <summary>Actions that explain themselves (STRATEGY_UI.md, U3).</summary>
public static partial class Tests
{
    public static void SpeedingUpConstructionNeedsSomethingBeingBuilt()
    {
        var sim = Quiet();
        int at = At("ironmoor");
        var speedup = new PlanOperation { Kind = OperationKind.Buildup, From = at };
        var view = sim.View(West);
        Check(view.Refusal(speedup) is { } no && no.Contains("Nothing is being built") && view.Speedups(at).Count == 0,
            "it is refused where nothing is being built");

        var road = new Build { Region = at, Kind = ProjectKind.Road };
        Check(sim.Give(West, road) == null, "a road is ordered");
        Check(view.Refusal(speedup) == null && view.Speedups(at).Count == 1, "an order to build that waits counts, as the computer gives both at once");

        sim.Withdraw(West, road);
        sim.State.Projects.Add(new Project { Id = ++sim.State.LastId, Nation = West, Place = at, Kind = ProjectKind.Road, TurnsLeft = 2 });
        Check(view.Refusal(speedup) == null, "so does a project already under way");
        sim.Give(West, new CancelProject { Project = sim.State.LastId });
        Check(view.Refusal(speedup) != null, "but not one that a waiting order gives up");
    }

    public static void SpeedingUpConstructionDoesMoreTurnsForLessOfTheGoods()
    {
        var sim = Quiet();
        int at = At("ironmoor");
        var rules = sim.Data.Rules.Operations.Buildup;
        var project = new Project { Id = ++sim.State.LastId, Nation = West, Place = at, Kind = ProjectKind.Fortification, TurnsLeft = rules.Speed + 1 };
        sim.State.Projects.Add(project);
        var usual = sim.View(West).Instalment(project);
        var preview = sim.View(West).Speedups(at).Single();
        Check(preview.Turns == rules.Speed, "as many turns' work as the rules give");
        for (int g = 0; g < usual.Length; g++)
        {
            Near(preview.Takes[g], usual[g] * rules.Speed * rules.Cost, 0.01f, "what it takes this turn");
            Near(preview.Takes[g] + preview.Saves[g], usual[g] * rules.Speed, 0.01f, "and with what it saves, the usual price");
        }

        for (int g = 0; g < usual.Length; g++) sim.State.Regions[at].Stock[g] = preview.Takes[g];
        Check(sim.Give(West, new PlanOperation { Kind = OperationKind.Buildup, From = at }) == null, "it is ordered");
        sim.EndTurn();
        Check(project.TurnsLeft == 1, $"the work is done at once ({project.TurnsLeft} turns left)");
    }

    public static void VehiclesFromReservesArriveBeforeTheTurnsMarches()
    {
        var sim = Quiet();
        int from = At("ironmoor"), tank = Unit("main_battle_tank");
        Army(sim, West, "ironmoor", 5);
        var force = sim.State.Forces.Single(f => f.Nation == West);
        sim.State.Nations[West].Pool[tank] = 3;
        var view = sim.View(West);
        int to = Enumerable.Range(0, view.Count).First(r => view.Refusal(new MoveForce { Force = force.Id, To = r }) == null);
        Check(sim.Give(West, new ReinforceForce { Force = force.Id, Unit = tank, Count = 3 }) == null
            && sim.Give(West, new MoveForce { Force = force.Id, To = to }) == null, "a force is reinforced and told to move");
        sim.EndTurn();
        Check(force.Region == to && force.Region != from && force.Units[tank] == 8, $"the new vehicles go with it ({force.Units[tank]} in region {force.Region})");
    }
}
