namespace LogRts.Campaign;

/// <summary>
/// A new force from the reserves. Its vehicles travel to the region with the turn's supply; those there is no room for stay
/// in reserve.
/// </summary>
public sealed class FormForce : CampaignOrder
{
    public int Region { get; set; }
    /// <summary>By unit type.</summary>
    public int[] Units { get; set; } = Array.Empty<int>();

    public override string? Refusal(CampaignSim sim, int nation)
    {
        if (!sim.Data.Nations[nation].Def.Major) return "Only the major nations keep vehicles in reserve";
        if (Units.Length != sim.Data.Game.Units.Count || Units.Any(u => u < 0) || Units.Sum() == 0) return "Say which vehicles";
        for (int u = 0; u < Units.Length; u++)
            if (Units[u] > sim.State.Nations[nation].Pool[u]) return "There aren't that many in reserve";
        return Region == CampaignSim.Home ? "A force is formed in the theater" : NotYours(sim, nation, Region);
    }

    internal override void Apply(CampaignSim sim, int nation)
    {
        int id = ++sim.State.LastId;
        for (int u = 0; u < Units.Length; u++)
            if (Units[u] > 0) sim.State.Deployments.Add(new Deployment { Nation = nation, Region = Region, Unit = u, Count = Units[u], Force = id });
    }
}

/// <summary>Vehicles from the pool to a force, wherever it stands.</summary>
public sealed class ReinforceForce : CampaignOrder
{
    public int Force { get; set; }
    public int Unit { get; set; }
    public int Count { get; set; }

    public override string? Refusal(CampaignSim sim, int nation)
    {
        if (NotYourForce(sim, nation, Force) is { } no) return no;
        if (!sim.Data.Nations[nation].Def.Major) return "Only the major nations keep vehicles in reserve";
        if (Unit < 0 || Unit >= sim.Data.Game.Units.Count) return "There is no such vehicle";
        if (Count < 1) return "Say how many to send";
        if (Count > sim.State.Nations[nation].Pool[Unit]) return "There aren't that many in reserve";
        return NotYours(sim, nation, sim.FindForce(Force)!.Region);
    }

    internal override void Apply(CampaignSim sim, int nation) => sim.State.Deployments.Add(new Deployment
    {
        Nation = nation, Region = sim.FindForce(Force)!.Region, Unit = Unit, Count = Count, Force = Force,
    });
}

/// <summary>Join two forces in one region.</summary>
public sealed class MergeForces : CampaignOrder
{
    public int Into { get; set; }
    public int From { get; set; }

    public override string? Refusal(CampaignSim sim, int nation)
    {
        if ((NotYourForce(sim, nation, Into) ?? NotYourForce(sim, nation, From)) is { } no) return no;
        if (Into == From) return "That is one force already";
        return sim.FindForce(Into)!.Region == sim.FindForce(From)!.Region ? null : "They aren't in the same region";
    }

    internal override void Apply(CampaignSim sim, int nation) => sim.Merge(sim.FindForce(Into)!, sim.FindForce(From)!);
}

/// <summary>Take vehicles out of a force to make another beside it.</summary>
public sealed class SplitForce : CampaignOrder
{
    public int Force { get; set; }
    /// <summary>What goes into the new force, by unit type.</summary>
    public int[] Units { get; set; } = Array.Empty<int>();

    public override string? Refusal(CampaignSim sim, int nation)
    {
        if (NotYourForce(sim, nation, Force) is { } no) return no;
        var force = sim.FindForce(Force)!;
        if (Units.Length != force.Units.Length || Units.Any(u => u < 0) || Units.Sum() == 0) return "Say which vehicles";
        for (int u = 0; u < Units.Length; u++)
            if (Units[u] > force.Units[u]) return "The force hasn't that many";
        return Units.Sum() < force.Units.Sum() ? null : "Something has to stay behind";
    }

    internal override void Apply(CampaignSim sim, int nation) => sim.Split(sim.FindForce(Force)!, Units);
}

/// <summary>A force to a region next to its own, or up to three along rail, through land its side holds.</summary>
public sealed class MoveForce : CampaignOrder
{
    public int Force { get; set; }
    public int To { get; set; }
    public override TurnStep Step => TurnStep.Movement;

    public override string? Refusal(CampaignSim sim, int nation)
    {
        if (NotYourForce(sim, nation, Force) is { } no) return no;
        var force = sim.FindForce(Force)!;
        if (!sim.Data.Nations[nation].Def.Major) return "Local nations' forces stay where they are";
        if (To < 0 || To >= sim.State.Regions.Count) return "There is no such region";
        if (To == force.Region) return "It is there already";
        if (force.Moved) return "It has moved already";
        if (sim.State.Nations[nation].Operation is { } next && next.Forces.Contains(Force)) return "It is taking part in the operation";
        if (!sim.MayEnter(nation, To)) return $"{sim.Data.Theater.Regions[To].Def.Name} isn't held by your side and gives you no passage";
        return sim.MarchRoute(nation, force.Region, To) == null ? "That is too far for one turn" : null;
    }

    internal override void Apply(CampaignSim sim, int nation) => sim.March(sim.FindForce(Force)!, To);
}

/// <summary>The one operation a nation has in a turn.</summary>
public sealed class PlanOperation : CampaignOrder
{
    public OperationKind Kind { get; set; }
    /// <summary>The region it starts from, or the one that is built up.</summary>
    public int From { get; set; }
    /// <summary>A neighbor of it that isn't on your side; nothing for a buildup.</summary>
    public int Target { get; set; } = -1;
    /// <summary>By id. All must stand in the region it starts from.</summary>
    public int[] Forces { get; set; } = Array.Empty<int>();
    /// <summary>The share of them that stays behind to hold the region, for an offensive.</summary>
    public float Leave { get; set; }
    /// <summary>By good; null for what it is worked out to need.</summary>
    public float[]? Goods { get; set; }
    /// <summary>What to buy for the battle, by good; null for nothing. It is paid for only if the battle is played, by what arrives.</summary>
    public float[]? Supplies { get; set; }

    public override string? Refusal(CampaignSim sim, int nation)
    {
        if (!sim.Data.Nations[nation].Def.Major) return "Local nations only defend themselves";
        if (!Enum.IsDefined(Kind)) return "There is no such operation";
        if (sim.State.Nations[nation].Operation != null || sim.PlannedBefore(nation, this)) return "There is an operation planned already";
        if (From == CampaignSim.Home || From < 0 || From >= sim.State.Regions.Count) return "There is no such region";
        if (Kind == OperationKind.Buildup)
            return NotYours(sim, nation, From)
                ?? (sim.BeingBuilt(nation, From, this).Count > 0 ? null : $"Nothing is being built in {sim.Data.Theater.Regions[From].Def.Name}");
        if (!sim.MayStartFrom(nation, From)) return $"{sim.Data.Theater.Regions[From].Def.Name} isn't held by your side or an ally";
        if (!sim.Data.Theater.Regions[From].Neighbors.Contains(Target)) return "It has to go into a region next to it";
        if (sim.Friendly(sim.State.Regions[Target].Controller, nation)) return $"{sim.Data.Theater.Regions[Target].Def.Name} is held by your side";
        if (Kind == OperationKind.Offensive && sim.TurnsToLaunch(From) is > 0 and var wait)
            return $"{sim.Data.Theater.Regions[From].Def.Name} was only just taken: an offensive can start from it in {wait} {(wait == 1 ? "turn" : "turns")}";
        if (!(Leave >= 0 && Leave < 1)) return "Something has to go";
        if (Goods != null && (Goods.Length != sim.Data.Game.Goods.Count || Goods.Any(g => !float.IsFinite(g) || g < 0))) return "Say how much of each good";
        if (Supplies != null)
        {
            var most = sim.BoughtLimit(Kind, nation == sim.State.PlayerNation);
            if (Supplies.Length != most.Length || Supplies.Any(g => !float.IsFinite(g) || g < 0)) return "Say how much of each good to buy";
            for (int g = 0; g < most.Length; g++)
                if (Supplies[g] > most[g] + 0.5f) return $"No more than {most[g]:0} {sim.Data.Game.Goods[g].Name.ToLowerInvariant()} can be brought in during the battle";
        }
        if (Forces.Length == 0 || Forces.Distinct().Count() != Forces.Length) return "Say which forces take part";
        foreach (int id in Forces)
        {
            if (NotYourForce(sim, nation, id) is { } no) return no;
            if (sim.FindForce(id)!.Region != From) return $"A force isn't in {sim.Data.Theater.Regions[From].Def.Name}";
        }
        return Forces.Sum(id => sim.StrengthOf(sim.FindForce(id)!)) > 0 ? null : "They have nothing to fight with";
    }

    internal override void Apply(CampaignSim sim, int nation) => sim.State.Nations[nation].Operation = new OperationStore
    {
        Kind = Kind, Region = From, Target = Kind == OperationKind.Buildup ? -1 : Target, Leave = Kind == OperationKind.Offensive ? Leave : 0,
        Forces = Kind == OperationKind.Buildup ? new List<int>() : Forces.ToList(),
        Goods = Kind == OperationKind.Buildup ? new float[sim.Data.Game.Goods.Count]
            : Goods ?? sim.OperationNeeds(nation, sim.Committed(Kind, Forces.Select(id => sim.FindForce(id)!), Leave), From),
        Supplies = Kind == OperationKind.Buildup || Supplies == null ? Array.Empty<float>() : Supplies,
    };
}

/// <summary>Give up the operation planned for this turn.</summary>
public sealed class CancelOperation : CampaignOrder
{
    public override string? Refusal(CampaignSim sim, int nation) =>
        sim.State.Nations[nation].Operation != null || sim.PlannedBefore(nation, this) ? null : "There is no operation planned";

    internal override void Apply(CampaignSim sim, int nation) => sim.State.Nations[nation].Operation = null;
}

/// <summary>What to do about an event.</summary>
public sealed class ChooseEvent : CampaignOrder
{
    public int Event { get; set; }
    public int Choice { get; set; }

    public override string? Refusal(CampaignSim sim, int nation)
    {
        var pending = sim.State.Events.Find(e => e.Id == Event && e.Nation == nation);
        if (pending == null) return "That is settled already";
        var choices = sim.Data.Events[pending.Event].Choices;
        if (Choice < 0 || Choice >= choices.Count) return "There is no such choice";
        return sim.CanAfford(nation, choices[Choice]) ? null : "You can't afford that";
    }

    internal override void Apply(CampaignSim sim, int nation) => sim.Choose(sim.State.Events.Find(e => e.Id == Event && e.Nation == nation)!, Choice);
}
