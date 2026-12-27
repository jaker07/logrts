namespace LogRts.Campaign;

/// <summary>What speeding up construction would do to one project: the turns' work it does at once, what that takes this turn
/// and what it saves against doing them one by one, by good.</summary>
public sealed record Speedup(Project Project, int Turns, float[] Takes, float[] Saves);

public sealed partial class CampaignSim
{
    /// <summary>
    /// A nation's projects in a region as they will be when an order is carried out: those there, without those a waiting
    /// order before it gives up, and those a waiting order before it starts.
    /// </summary>
    internal List<Project> BeingBuilt(int nation, int region, CampaignOrder? before = null)
    {
        var projects = State.Projects.Where(p => p.Nation == nation && p.Place == region).ToList();
        foreach (var pending in State.Orders)
        {
            if (ReferenceEquals(pending.Order, before)) break;
            if (pending.Nation != nation) continue;
            if (pending.Order is CancelProject cancel) projects.RemoveAll(p => p.Id == cancel.Project);
            else if (pending.Order is Build build && build.Region == region)
                projects.Add(new Project
                {
                    Nation = nation, Place = region, Kind = build.Kind, Building = build.Kind == ProjectKind.Facility ? build.Building : -1,
                    TurnsLeft = TurnsFor(build.Kind),
                });
        }
        return projects;
    }

    internal Speedup SpeedupOf(Project project)
    {
        var rules = Data.Rules.Operations.Buildup;
        int turns = Math.Min(project.TurnsLeft, rules.Speed);
        var one = OneTurn(project);
        float part = turns * rules.Cost; // as Instalment counts it
        return new Speedup(project, turns, one.Select(g => g * part).ToArray(), one.Select(g => g * (turns - part)).ToArray());
    }
}
