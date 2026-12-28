using LogRts.Campaign;

namespace LogRts.SimTests;

// CROSSINGS_AND_RAIL.md, R7: the computer lays rail, rebuilds bridges and changes who goes first.
public static partial class Tests
{
    /// <summary>What the computer orders for the west as things stand.</summary>
    static List<CampaignOrder> Thinks(CampaignSim sim)
    {
        sim.State.Nations[West].Level = "normal";
        var orders = new List<CampaignOrder>();
        new StrategicAi(sim.View(West), Campaign.Ai.Levels["normal"], order =>
        {
            if (sim.Give(West, order) is { } refused) return refused;
            orders.Add(order);
            return null;
        }, _ => { }).Think();
        return orders;
    }

    public static void ByTurnTenTheComputerHasJoinedAtLeastTwoRegionsToItsGrid()
    {
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var sim = CampaignSim.New(Campaign, seed, "west", "normal");
            foreach (int n in new[] { West, East }) sim.State.Nations[n].Level = "normal";
            var joined = new[] { new HashSet<int>(), new HashSet<int>() };
            var start = new[] { West, East }.Select(n => sim.View(n).Regions.Where(sim.View(n).OnGrid).ToHashSet()).ToArray();
            for (int t = 0; t < 10 && !sim.State.Over; t++)
            {
                sim.EndTurn();
                for (int i = 0; i < 2; i++)
                {
                    var view = sim.View(i == 0 ? West : East);
                    joined[i].UnionWith(view.Regions.Where(r => view.OnGrid(r) && !start[i].Contains(r)));
                }
            }
            Check(joined.All(j => j.Count >= 2), $"seed {seed}: the west joined {joined[0].Count} regions and the east {joined[1].Count}");
        }
    }

    public static void TheComputerRebuildsBridgesThatCutItsGridAtOnceAndFirst()
    {
        var sim = BridgeLine();
        Shoot(sim, 99);
        Check(sim.View(West).BridgesOut(At("brackenford")) && !sim.View(West).OnGrid(At("merrow")), "nothing was cut off");
        Check(Thinks(sim).OfType<Build>().Any(b => b.Kind == ProjectKind.Bridges && b.Region == At("brackenford")), "it doesn't order them rebuilt");
        sim.EndTurn();
        if (sim.State.Projects.FirstOrDefault(p => p.Kind == ProjectKind.Bridges) is { } project)
        {
            Thinks(sim);
            Check(sim.View(West).ProjectPriority(project.Id) == Priority.High, "other works go before the bridges");
        }
    }

    public static void TheComputerPutsFactoriesBeforeRepairsWhenTheyStopAndBackAfterward()
    {
        var sim = RailLine(5000);
        int refinery = Enumerable.Range(0, Data.Buildings.Count).First(b => Data.Buildings[b].Recipe != null);
        void Lacks(ReportKind kind, int item) => sim.State.Reports.Add(new TurnReport { Turn = sim.State.Turn, Kind = kind, Nation = West, Region = At("brackenford"), Good = Steel, Item = item, Amount = 0.2f });
        int Rank(SupplyUse use) => sim.View(West).UseOrderOf(Steel).ToList().IndexOf(use);

        Lacks(ReportKind.Short, refinery);
        Thinks(sim);
        Check(Rank(SupplyUse.Factories) < Rank(SupplyUse.Repairs) && Rank(SupplyUse.Forces) < Rank(SupplyUse.Factories), "factories that stop don't go before repairs, or go before the forces");

        // Forces going short count for more.
        Lacks(ReportKind.Unsupplied, -1);
        Thinks(sim);
        Check(sim.View(West).UseOrderOf(Steel).SequenceEqual(CampaignSim.DefaultUseOrder), "the usual order isn't back while forces go short");
    }
}
