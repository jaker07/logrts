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
public abstract class CampaignOrder
{
    /// <summary>The step of the turn it is carried out in, before the step's own work.</summary>
    [JsonIgnore]
    public virtual TurnStep Step => TurnStep.Orders;

    /// <returns>Why the nation can't give the order, or null if it can.</returns>
    public abstract string? Refusal(CampaignSim sim, int nation);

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
        int[] facilities;
        if (Region == -1) facilities = sim.State.Nations[nation].Facilities;
        else
        {
            if (Region < 0 || Region >= sim.State.Regions.Count) return "There is no such region";
            if (sim.State.Regions[Region].Controller != nation) return $"{sim.Data.Theater.Regions[Region].Def.Name} isn't yours";
            facilities = sim.State.Regions[Region].Facilities;
        }
        return facilities[Building] > 0 ? null : $"There is no {sim.Data.Game.Buildings[Building].Name.ToLowerInvariant()} there";
    }

    internal override void Apply(CampaignSim sim, int nation) =>
        (Region == -1 ? sim.State.Nations[nation].Priorities : sim.State.Regions[Region].Priorities)[Building] = Priority;
}

/// <summary>An order waiting for the end of the turn.</summary>
public sealed class PendingOrder
{
    public int Nation { get; set; }
    public CampaignOrder Order { get; set; } = null!;
}
