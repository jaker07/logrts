namespace LogRts.Campaign;

public sealed partial class CampaignSim
{
    public const int ResearchSlots = 2;

    /// <summary>Step 3: each nation's points are split between what it is researching.</summary>
    void Research()
    {
        for (int n = 0; n < State.Nations.Count; n++)
        {
            var nation = State.Nations[n];
            if (nation.Researching.Count == 0) continue;
            float points = ResearchPointsOf(n);
            var active = nation.Researching.ToList();
            float share = points / active.Count, over = 0;
            foreach (int tech in active)
            {
                nation.Progress[tech] += share;
                over += Math.Max(0, nation.Progress[tech] - Data.Game.Techs[tech].Cost);
            }
            // What one had no use for goes to the other.
            foreach (int tech in active)
                if (nation.Progress[tech] < Data.Game.Techs[tech].Cost)
                {
                    nation.Progress[tech] += over;
                    break;
                }
            foreach (int tech in active)
            {
                if (nation.Progress[tech] < Data.Game.Techs[tech].Cost - 0.01f) continue;
                nation.Researching.Remove(tech);
                nation.Techs.Add(tech);
                if (_stats != null) _stats[n] = null!; // made again with the new technology when next asked for
                Report(ReportKind.Researched, n, item: tech);
            }
        }
    }

    /// <summary>The laboratories a nation has at work: each one it holds, less for damage and a region just taken.</summary>
    public float LabsOf(int nation) => Held(nation).Sum(r => State.Regions[r].Lab * (1 - State.Regions[r].LabDamage) * Yield(State.Regions[r]));

    /// <summary>The research points a nation has in a turn: its home's, and a share of them again for each laboratory.</summary>
    public float ResearchPointsOf(int nation) =>
        Data.Rules.Research.Points * Stats(nation).Campaign.Research * (1 + Data.Rules.Research.LabShare * LabsOf(nation));

    /// <summary>What a nation will be researching when an order is carried out: now, and as the orders before it change that.</summary>
    internal HashSet<int> ResearchingBefore(int nation, CampaignOrder order)
    {
        var active = State.Nations[nation].Researching.ToHashSet();
        foreach (var pending in State.Orders)
        {
            if (ReferenceEquals(pending.Order, order)) break;
            if (pending.Nation != nation) continue;
            if (pending.Order is StartResearch start) active.Add(start.Tech);
            else if (pending.Order is StopResearch stop) active.Remove(stop.Tech);
        }
        return active;
    }

    /// <summary>Whether a nation may make a unit or building: no technology holds it back, or it has one that unlocks it.</summary>
    public bool Unlocked(int nation, string id, bool building) =>
        Data.Game.LockedBy(id, building, tech => State.Nations[nation].Techs.Exists(t => Data.Game.Techs[t].Id == tech)) == null;
}
