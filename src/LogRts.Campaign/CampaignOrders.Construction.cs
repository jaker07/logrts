namespace LogRts.Campaign;

/// <summary>Raise a facility, or a region's road, rail, port or fortification, by one level.</summary>
public sealed class Build : CampaignOrder
{
    /// <summary>A region, or -1 for home, which only has facilities.</summary>
    public int Region { get; set; } = -1;
    public ProjectKind Kind { get; set; }
    /// <summary>The building, for a facility.</summary>
    public int Building { get; set; } = -1;

    public override string? Refusal(CampaignSim sim, int nation)
    {
        if (NotYours(sim, nation, Region) is { } no) return no;
        int most = CampaignSim.MaxTransportLevel;
        if (Kind == ProjectKind.Facility)
        {
            if (Building < 0 || Building >= sim.Data.Game.Buildings.Count) return "There is no such building";
            var def = sim.Data.Game.Buildings[Building];
            if (!sim.Data.IsFacility(Building)) return $"A {def.Name.ToLowerInvariant()} can't be built in the campaign";
            if (Region == CampaignSim.Home && sim.Data.IsSolar(Building)) return "That is built in the theater";
            if (!sim.Unlocked(nation, def.Id, true)) return "That hasn't been developed yet";
            most = sim.MaxFacilityLevel(nation, Region, Building);
            if (most == 0) return "There is no deposit there";
        }
        else
        {
            if (!Enum.IsDefined(Kind)) return "There is no such work";
            if (Region == CampaignSim.Home) return "That is built in the theater";
            if (Kind == ProjectKind.Port && !sim.Data.Theater.Regions[Region].Coastal) return "A port needs a coast";
            if (Kind == ProjectKind.Bridges && !sim.State.Regions[Region].BridgesOut) return "The bridges there are standing";
            if (Kind is ProjectKind.Lab or ProjectKind.Bridges) most = 1;
        }
        int queued = sim.State.Projects.Count(p => p.Nation == nation && p.Place == Region && p.Kind == Kind && p.Building == ProjectBuilding);
        if (sim.LevelOf(nation, Region, Kind, Building) + queued < most) return null;
        return Kind == ProjectKind.Bridges ? "The bridges are being rebuilt already" : "It can't be raised any further";
    }

    int ProjectBuilding => Kind == ProjectKind.Facility ? Building : -1;

    internal override void Apply(CampaignSim sim, int nation)
    {
        var project = sim.Begin(nation, this, sim.State.Projects);
        project.Id = ++sim.State.LastId;
        sim.State.Projects.Add(project);
    }
}

/// <summary>Give up a project; what has gone into it is lost.</summary>
public sealed class CancelProject : CampaignOrder
{
    public int Project { get; set; }

    public override string? Refusal(CampaignSim sim, int nation) =>
        sim.State.Projects.Any(p => p.Id == Project && p.Nation == nation) ? null : "There is no such project";

    internal override void Apply(CampaignSim sim, int nation) => sim.State.Projects.RemoveAll(p => p.Id == Project && p.Nation == nation);
}
