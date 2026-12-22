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
            float points = Data.Rules.Research.Points * Stats(n).Campaign.Research;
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
    public bool Unlocked(int nation, string id, bool building)
    {
        bool held = false;
        for (int t = 0; t < Data.Game.Techs.Count; t++)
        {
            var unlocks = Data.Game.Techs[t].Unlocks;
            if (!(building ? unlocks.Buildings : unlocks.Units).Contains(id)) continue;
            if (State.Nations[nation].Techs.Contains(t)) return true;
            held = true;
        }
        return !held;
    }
}
