using System.Text.Json.Serialization;

namespace LogRts.Campaign;

/// <summary>The steps of a turn, in the order they are run.</summary>
public enum TurnStep { Orders, Production, Research, Trade, Supply, Upkeep, Movement, Operations, Control, Events }

/// <summary>
/// Something a nation wants done. The player, the AI and tests all give these through <see cref="CampaignSim.Give"/>.
/// Each kind is listed here so that a saved campaign can hold the ones still to be carried out.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "order")]
[JsonDerivedType(typeof(SetPriority), "priority")]
[JsonDerivedType(typeof(SendVehicles), "sendVehicles")]
[JsonDerivedType(typeof(SetLine), "line")]
[JsonDerivedType(typeof(StartResearch), "research")]
[JsonDerivedType(typeof(StopResearch), "stopResearch")]
[JsonDerivedType(typeof(BuyGoods), "buy")]
[JsonDerivedType(typeof(SellGoods), "sell")]
[JsonDerivedType(typeof(AcceptOffer), "accept")]
[JsonDerivedType(typeof(CancelAgreement), "cancel")]
[JsonDerivedType(typeof(Embargo), "embargo")]
[JsonDerivedType(typeof(GiveGift), "gift")]
[JsonDerivedType(typeof(SignTreaty), "treaty")]
[JsonDerivedType(typeof(Build), "build")]
[JsonDerivedType(typeof(CancelProject), "cancelProject")]
[JsonDerivedType(typeof(SetUseOrder), "useOrder")]
[JsonDerivedType(typeof(SetProjectPriority), "projectPriority")]
[JsonDerivedType(typeof(FormForce), "form")]
[JsonDerivedType(typeof(ReinforceForce), "reinforce")]
[JsonDerivedType(typeof(MergeForces), "merge")]
[JsonDerivedType(typeof(SplitForce), "split")]
[JsonDerivedType(typeof(MoveForce), "move")]
[JsonDerivedType(typeof(PlanOperation), "operation")]
[JsonDerivedType(typeof(CancelOperation), "cancelOperation")]
[JsonDerivedType(typeof(ChooseEvent), "choose")]
public abstract class CampaignOrder
{
    /// <summary>The step of the turn it is carried out in, before the step's own work.</summary>
    [JsonIgnore]
    public virtual TurnStep Step => TurnStep.Orders;

    /// <returns>Why the nation can't give the order, or null if it can.</returns>
    public abstract string? Refusal(CampaignSim sim, int nation);

    private protected static string? NotYourForce(CampaignSim sim, int nation, int id) =>
        sim.FindForce(id) is { } force && force.Nation == nation ? null : "There is no such force";

    /// <returns>Why a nation can't do something at a place, or null. Home is only a major nation's.</returns>
    private protected static string? NotYours(CampaignSim sim, int nation, int place)
    {
        if (place == CampaignSim.Home) return sim.Data.Nations[nation].Def.Major ? null : "There is no home economy";
        if (place < 0 || place >= sim.State.Regions.Count) return "There is no such region";
        return sim.State.Regions[place].Controller == nation ? null : $"{sim.Data.Theater.Regions[place].Def.Name} isn't yours";
    }

    /// <summary>Only called when <see cref="Refusal"/> has just said nothing.</summary>
    internal abstract void Apply(CampaignSim sim, int nation);
}

/// <summary>Which facility gets its inputs first when there aren't enough for all.</summary>
public sealed class SetPriority : CampaignOrder
{
    /// <summary>A region, or -1 for home.</summary>
    public int Region { get; set; } = -1;
    public int Building { get; set; }
    public Priority Priority { get; set; }

    public override string? Refusal(CampaignSim sim, int nation)
    {
        if (Building < 0 || Building >= sim.Data.Game.Buildings.Count) return "There is no such building";
        if (!Enum.IsDefined(Priority)) return "There is no such priority";
        if (NotYours(sim, nation, Region) is { } no) return no;
        int[] facilities = Region == CampaignSim.Home ? sim.State.Nations[nation].Facilities : sim.State.Regions[Region].Facilities;
        return facilities[Building] > 0 ? null : $"There is no {sim.Data.Game.Buildings[Building].Name.ToLowerInvariant()} there";
    }

    internal override void Apply(CampaignSim sim, int nation) =>
        (Region == -1 ? sim.State.Nations[nation].Priorities : sim.State.Regions[Region].Priorities)[Building] = Priority;
}

/// <summary>
/// Vehicles from the pool to a region, once. They come in from home over the same links as goods, and those there is no
/// room for stay in the pool.
/// </summary>
public sealed class SendVehicles : CampaignOrder
{
    public int Region { get; set; }
    public int Unit { get; set; }
    public int Count { get; set; }

    public override string? Refusal(CampaignSim sim, int nation)
    {
        if (!sim.Data.Nations[nation].Def.Major) return "Only the major nations keep vehicles in reserve";
        if (Unit < 0 || Unit >= sim.Data.Game.Units.Count) return "There is no such vehicle";
        if (Count < 1) return "Say how many to send";
        if (Count > sim.State.Nations[nation].Pool[Unit]) return "There aren't that many in reserve";
        if (Region == CampaignSim.Home) return "They are at home already";
        return NotYours(sim, nation, Region);
    }

    internal override void Apply(CampaignSim sim, int nation) =>
        sim.State.Deployments.Add(new Deployment { Nation = nation, Region = Region, Unit = Unit, Count = Count });
}

/// <summary>Who comes first when a good doesn't reach. It stays until changed; none goes back to the usual order.</summary>
public sealed class SetUseOrder : CampaignOrder
{
    public int Good { get; set; }
    /// <summary>All six uses, the first to be served first; null for the usual order.</summary>
    public SupplyUse[]? Order { get; set; }

    public override string? Refusal(CampaignSim sim, int nation)
    {
        if (!sim.Data.Nations[nation].Def.Major) return "Only the major nations set priorities";
        if (Good < 0 || Good >= sim.Data.Game.Goods.Count) return "There is no such good";
        return Order == null || Order.Length == CampaignSim.DefaultUseOrder.Count && CampaignSim.DefaultUseOrder.All(Order.Contains)
            ? null : "Every use needs its place, once";
    }

    internal override void Apply(CampaignSim sim, int nation)
    {
        var orders = sim.State.Nations[nation].UseOrder;
        if (Order == null || Order.SequenceEqual(CampaignSim.DefaultUseOrder)) orders.Remove(Good);
        else orders[Good] = (SupplyUse[])Order.Clone();
    }
}

/// <summary>Marks a project first or last among those that want the same goods.</summary>
public sealed class SetProjectPriority : CampaignOrder
{
    public int Project { get; set; }
    public Priority Priority { get; set; }

    public override string? Refusal(CampaignSim sim, int nation)
    {
        if (Priority is not (Priority.High or Priority.Normal or Priority.Low)) return "There is no such priority";
        return sim.State.Projects.Any(p => p.Id == Project && p.Nation == nation) ? null : "There is no such project";
    }

    internal override void Apply(CampaignSim sim, int nation) =>
        sim.State.Projects.First(p => p.Id == Project && p.Nation == nation).Priority = Priority;
}

/// <summary>How much of a place's vehicle plants goes to one kind of vehicle. A share of zero stops it.</summary>
public sealed class SetLine : CampaignOrder
{
    /// <summary>A region, or -1 for home.</summary>
    public int Region { get; set; } = -1;
    public int Unit { get; set; }
    public float Share { get; set; }

    public override string? Refusal(CampaignSim sim, int nation)
    {
        if (Unit < 0 || Unit >= sim.Data.Game.Units.Count) return "There is no such vehicle";
        if (!float.IsFinite(Share) || Share < 0) return "A share can't be below zero";
        if (NotYours(sim, nation, Region) is { } no) return no;
        if (!sim.Unlocked(nation, sim.Data.Game.Units[Unit].Id, false)) return "That vehicle hasn't been developed yet";
        return sim.PlantFor(nation, Region, Unit) >= 0 ? null : $"Nothing there makes a {sim.Data.Game.Units[Unit].Name.ToLowerInvariant()}";
    }

    internal override void Apply(CampaignSim sim, int nation)
    {
        var line = sim.State.Lines.Find(l => l.Nation == nation && l.Place == Region && l.Unit == Unit);
        if (line == null) sim.State.Lines.Add(line = new ProductionLine { Nation = nation, Place = Region, Unit = Unit });
        line.Share = Share;
    }
}

/// <summary>Begin, or take up again, the research of a technology.</summary>
public sealed class StartResearch : CampaignOrder
{
    public int Tech { get; set; }

    public override string? Refusal(CampaignSim sim, int nation)
    {
        if (!sim.Data.Nations[nation].Def.Major) return "Only the major nations do research";
        if (Tech < 0 || Tech >= sim.Data.Game.Techs.Count) return "There is no such technology";
        var tech = sim.Data.Game.Techs[Tech];
        var state = sim.State.Nations[nation];
        if (tech.Tier == 0) return "That is a nation's own trait";
        if (state.Techs.Contains(Tech)) return $"{tech.Name} is already known";
        var active = sim.ResearchingBefore(nation, this);
        if (active.Contains(Tech)) return $"{tech.Name} is being researched already";
        foreach (var need in tech.Needs)
        {
            int index = sim.Data.Game.Techs.FindIndex(t => t.Id == need);
            if (!state.Techs.Contains(index)) return $"{tech.Name} needs {sim.Data.Game.Techs[index].Name} first";
        }
        return active.Count < CampaignSim.ResearchSlots ? null : "Two things are being researched already";
    }

    internal override void Apply(CampaignSim sim, int nation) => sim.State.Nations[nation].Researching.Add(Tech);
}

/// <summary>Set a technology aside; what has been spent on it is kept.</summary>
public sealed class StopResearch : CampaignOrder
{
    public int Tech { get; set; }

    public override string? Refusal(CampaignSim sim, int nation) =>
        sim.ResearchingBefore(nation, this).Contains(Tech) ? null : "That isn't being researched";

    internal override void Apply(CampaignSim sim, int nation) => sim.State.Nations[nation].Researching.Remove(Tech);
}

/// <summary>An order waiting for the end of the turn.</summary>
public sealed class PendingOrder
{
    public int Nation { get; set; }
    public CampaignOrder Order { get; set; } = null!;
}
