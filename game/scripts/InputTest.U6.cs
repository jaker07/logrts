using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

/// <summary>The turn report by importance (STRATEGY_UI.md, U6).</summary>
public sealed partial class InputTest
{
    /// <summary>
    /// The report's sections stand in their order, what a battle cost is under it, and a region the player lost comes first. Starts and ends with the report open.
    /// </summary>
    async Task ReportSections()
    {
        var screen = _main.Campaign!;
        var state = screen.Sim.State;
        int me = state.PlayerNation;
        Control? Part(string name) => screen.FindChild(name, true, false) as Control;
        bool Below(string upper, string lower) => Part(upper) is not { } a || Part(lower) is not { } b || a.GlobalPosition.Y < b.GlobalPosition.Y;
        Button[] Rows() => screen.FindChildren("Report*", "Button", true, false).OfType<Button>().Where(b => b.Text != "").OrderBy(b => b.GlobalPosition.Y).ToArray();

        // The screen looks at the campaign anew when its mode changes.
        async Task Reopen()
        {
            await Press(Key.Escape);
            await ClickNamed("ModeEconomy");
            await ClickNamed("ModeMilitary");
            await ClickNamed("CampaignReports");
        }

        // What a turn can bring, added to what this one did: a key region lost without a battle, a shortage, and vehicles.
        int lost = screen.Sim.View(me).Regions.First(r => screen.Sim.Data.Theater.Regions[r].Def.Key), enemy = screen.Sim.Data.Nation(screen.Sim.Data.Nations[me].Def.Id == "west" ? "east" : "west");
        var made = new[]
        {
            new TurnReport { Kind = ReportKind.Built, Nation = me, Item = 0, Amount = 3 },
            new TurnReport { Kind = ReportKind.Unsupplied, Nation = me, Region = lost, Good = 0, Amount = 0.4f },
            new TurnReport { Kind = ReportKind.Taken, Nation = enemy, Region = lost, Item = me },
        };
        state.Reports.AddRange(made);
        await Reopen();
        await Frames(10);
        string name = screen.Sim.Data.Theater.Regions[lost].Def.Name;
        var rows = Rows();
        Check(rows.Length > 0 && rows[0].Text == $"You lost {name}, a key region" && rows.Count(r => r.Text.Contains(name) && r.Text.Contains("lost")) == 1,
            $"a region that was lost comes first in the turn report, once ({rows.FirstOrDefault()?.Text})");
        Check(Part("ReportBattles") != null && Part("ReportProblems") != null && Part("ReportNews") != null && Below("ReportBattles", "ReportDecisions")
            && Below("ReportBattles", "ReportProblems") && Below("ReportDecisions", "ReportProblems") && Below("ReportProblems", "ReportNews"), "its sections stand by importance");
        var battle = rows.FirstOrDefault(r => r.Text.StartsWith("Your attack on"));
        var losses = battle?.GetParent().FindChild("BattleLosses", false, false) as Control;
        Check(battle != null && losses != null && losses.GlobalPosition.Y > battle.GlobalPosition.Y, $"what a battle cost is told under it ({battle?.Text})");
        Check(rows.Any(r => r.Text == "Finished, now in reserve"), "finished vehicles are one row");
        await Snap("campaign_report_sections");

        foreach (var report in made) state.Reports.Remove(report);
        await Reopen();
        await Frames(5);
    }
}
