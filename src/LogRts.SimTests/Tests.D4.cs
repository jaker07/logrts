using LogRts.Campaign;

namespace LogRts.SimTests;

/// <summary>Balance of the campaign (PHASE5.md, D4).</summary>
public static partial class Tests
{
    /// <summary>The two halves of the theater mirror each other, borders as the game counts them included.</summary>
    public static void TheTheaterIsFair()
    {
        var pairs = new Dictionary<string, string>
        {
            ["cadmere"] = "dunmarrow", ["averil"] = "ysolde", ["norvale"] = "eskar", ["brackenford"] = "vantor", ["ironmoor"] = "corvin", ["stonefell"] = "greyhorn",
            ["merrow"] = "ashfields", ["tarn"] = "mallow", ["gullstrand"] = "ambercoast", ["ursk"] = "mirosawa", ["pinewold"] = "takenami", ["vessle"] = "oruhama",
        };
        foreach (var (a, b) in pairs.ToList()) pairs[b] = a;
        var regions = Campaign.Theater.Regions;
        string Other(int region) => pairs.GetValueOrDefault(regions[region].Def.Id, regions[region].Def.Id);
        foreach (var region in regions)
        {
            var mirror = regions[At(Other(region.Index))];
            Check(region.Neighbors.Select(Other).Order().SequenceEqual(mirror.Neighbors.Select(n => regions[n].Def.Id).Order()), $"{region.Def.Id} and {mirror.Def.Id} have the same neighbors");
            Check(region.SeaLinks.Select(Other).Order().SequenceEqual(mirror.SeaLinks.Select(n => regions[n].Def.Id).Order()), $"{region.Def.Id} and {mirror.Def.Id} reach the same ports");
        }
    }

    /// <summary>The computer buys everything it is short of, not only the worst, and nothing twice.</summary>
    public static void TheComputerBuysAllItLacks()
    {
        var sim = NewCampaign();
        var west = sim.State.Nations[West];
        west.Money = 100000;
        void Empty()
        {
            foreach (string good in new[] { "steel", "iron_ore", "fuel", "crude_oil", "copper" }) west.Goods[Good(good)] = 0;
        }
        // A turn in which nobody does anything about it: the computer goes by what it is told has run short.
        west.Level = null;
        Empty();
        sim.EndTurn();
        Empty();
        west.Level = "normal";
        sim.EndTurn();
        var bought = sim.State.Reports.Where(r => r.Kind == ReportKind.Reason && r.Nation == West && r.Note!.StartsWith("Buys ") && !r.Note.Contains("vehicle"))
            .Select(r => r.Note!.Split(' ', 3)[2]).ToList();
        var taken = sim.State.Reports.Where(r => r.Kind == ReportKind.Reason && r.Nation == West && r.Note!.StartsWith("Takes up ")).Select(r => r.Note!.Split(' ', 4)[3]).ToList();
        Check(bought.Count + taken.Count >= 3, $"it sees to several goods (buys {string.Join(", ", bought)}; takes up {string.Join(", ", taken)})");
        Check(bought.Contains("steel"), "steel is one of them");
        Check(bought.Distinct().Count() == bought.Count, "and none twice");
    }

    /// <summary>Who gives orders first has the pick of what local nations offer, so the nations take turns.</summary>
    public static void TheNationsTakeTurnsAtGoingFirst()
    {
        int First(int turn)
        {
            var sim = NewCampaign();
            sim.State.Nations[West].Level = sim.State.Nations[East].Level = "normal";
            sim.State.Turn = turn;
            sim.GiveAiOrders();
            return sim.State.Orders[0].Nation;
        }
        Check(First(0) != First(1), "the other one goes first the next turn");
    }
}
