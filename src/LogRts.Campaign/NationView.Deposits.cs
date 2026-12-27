namespace LogRts.Campaign;

/// <summary>A deposit in a region. Level is what is dug there now, or -1 where that isn't known; Coming is what is being built or ordered;
/// Room says that the nation could build or raise a mine there now.</summary>
public sealed record DepositSite(int Good, int Building, int Size, int Level, int Coming, bool Room);

// Where there is something to dig, and where a mine can still be built.
public sealed partial class NationView
{
    public IReadOnlyList<DepositSite> Deposits(int region)
    {
        var sites = new List<DepositSite>();
        var deposits = Map(region).Deposits;
        for (int g = 0; g < deposits.Length; g++)
        {
            if (deposits[g] <= 0) continue;
            string good = Data.Game.Goods[g].Id;
            int mine = Data.Game.Buildings.FindIndex(b => b.Recipe != null && Data.Game.Recipe(b.Recipe).Deposit == good && Data.IsFacility(Data.Game.Building(b.Id)));
            int level = mine < 0 ? 0 : Region(region)?.Facilities[mine] ?? -1;
            int coming = mine < 0 ? 0 : Projects.Count(p => p.Place == region && p.Kind == ProjectKind.Facility && p.Building == mine)
                + WaitingFor<Build>().Count(o => o.Region == region && o.Kind == ProjectKind.Facility && o.Building == mine);
            bool room = mine >= 0 && level >= 0 && level + coming < MaxFacilityLevel(region, mine)
                && Refusal(new Build { Region = region, Kind = ProjectKind.Facility, Building = mine }) == null;
            sites.Add(new DepositSite(g, mine, deposits[g], level, coming, room));
        }
        return sites;
    }
}
