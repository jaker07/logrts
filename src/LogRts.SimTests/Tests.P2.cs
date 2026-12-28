using LogRts.Campaign;

namespace LogRts.SimTests;

/// <summary>Research laboratories, and the account of what changes a nation's figures (PLAYTEST_FIXES.md, P2).</summary>
public static partial class Tests
{
    static readonly (string, float)[] LabGoods = { ("steel", 800), ("parts", 400), ("electronics", 200) };

    public static void AResearchLabAddsATenthAndGoesWithItsRegion()
    {
        var sim = Quiet();
        int ironmoor = At("ironmoor");
        Give(sim, ironmoor, LabGoods);
        var order = new Build { Region = ironmoor, Kind = ProjectKind.Lab };
        Check(sim.Give(West, new Build { Region = CampaignSim.Home, Kind = ProjectKind.Lab }) != null, "none at home");
        Check(sim.Give(West, order) == null, "one is ordered in a region that is held");
        order.Apply(sim, West);
        sim.State.Orders.Clear();
        Check(sim.Give(West, new Build { Region = ironmoor, Kind = ProjectKind.Lab }) != null, "no second one while it is being built");
        float home = sim.ResearchPointsOf(West);
        for (int t = 0; t < Campaign.Rules.Construction.Lab.Turns; t++) sim.Upkeep();
        var region = sim.State.Regions[ironmoor];
        Check(region.Lab == 1 && sim.State.Projects.Count == 0, "it is finished after its turns");
        Near(Stock(sim, "ironmoor", "electronics"), 0, 0.1f, "having taken what it costs");
        Check(sim.Give(West, new Build { Region = ironmoor, Kind = ProjectKind.Lab }) != null, "and one is all a region takes");
        Near(sim.ResearchPointsOf(West), home * 1.1f, 0.01f, "it adds a tenth of the home points");
        region.LabDamage = 0.5f;
        Near(sim.ResearchPointsOf(West), home * 1.05f, 0.01f, "half of that when half wrecked");

        Give(sim, ironmoor, LabGoods);
        sim.Upkeep();
        Check(region.LabDamage < 0.5f && Stock(sim, "ironmoor", "steel") < 800, "and it is mended like a facility");

        region.LabDamage = 0;
        float east = sim.ResearchPointsOf(East);
        sim.State.Turn = 7;
        sim.Take(ironmoor, East);
        Check(region.Lab == 1 && region.Since == 7, "it is taken with the region");
        Near(sim.ResearchPointsOf(West), home, 0.01f, "the loser has it no longer");
        Check(sim.ResearchPointsOf(East) > east && sim.ResearchPointsOf(East) < east * 1.1f, "the taker gets less of it until the region settles");
        region.Unsettled = 0;
        Near(sim.ResearchPointsOf(East), east * 1.1f, 0.01f, "and all of it after");
    }

    public static void TheComputerBuildsResearchLabsAndTheAccountOfEveryTurnAddsUp()
    {
        // A war that lasts longer than the account goes back.
        var sim = CampaignSim.New(Campaign, 36, "west", "normal");
        foreach (int n in new[] { West, East }) sim.State.Nations[n].Level = "normal";
        Rails(sim, RailBeforeR3);
        var seen = new HashSet<LedgerCause>();
        string wrong = "";
        for (int t = 0; t < 36 && !sim.State.Over; t++)
        {
            sim.EndTurn();
            var before = sim.State.History[^2];
            var after = sim.State.History[^1];
            var turn = sim.State.Ledger[^1];
            foreach (var e in turn.Entries) seen.Add(e.Cause);
            foreach (int n in new[] { West, East })
                foreach (var (figure, change) in new[]
                {
                    (LedgerFigure.Money, after.Money[n] - before.Money[n]),
                    (LedgerFigure.Manpower, after.Manpower[n] - before.Manpower[n]),
                    (LedgerFigure.WarSupport, after.WarSupport[n] - before.WarSupport[n]),
                })
                {
                    float sum = turn.Entries.Where(e => e.Nation == n && e.Figure == figure).Sum(e => e.Amount);
                    if (MathF.Abs(sum - change) > 0.5f && wrong == "") wrong = $"turn {turn.Turn}, {n} {figure}: causes {sum:0.0}, change {change:0.0}";
                }
        }
        Check(wrong == "", "the causes of each turn add up to the change: " + wrong);
        foreach (var cause in new[] { LedgerCause.HomeEconomy, LedgerCause.Taxes, LedgerCause.CrewPay, LedgerCause.Crews, LedgerCause.Recruits, LedgerCause.Drift })
            Check(seen.Contains(cause), $"the war recorded {cause}");
        Check(sim.State.Turn > CampaignSim.LedgerTurns && sim.State.Ledger.Count == CampaignSim.LedgerTurns, $"the last turns are kept ({sim.State.Ledger.Count})");
        Check(sim.State.Regions.Any(r => r.Lab > 0), "and the computer built a laboratory");

        var loaded = CampaignSave.Read(CampaignSave.Write(sim), Campaign);
        Near(loaded.View(West).Ledger(LedgerFigure.Money).Sum(e => e.Amount), sim.View(West).Ledger(LedgerFigure.Money).Sum(e => e.Amount), 0.01f, "the account is saved");
        Check(loaded.State.Regions.Count(r => r.Lab > 0) == sim.State.Regions.Count(r => r.Lab > 0), "as the laboratories are");
    }
}
