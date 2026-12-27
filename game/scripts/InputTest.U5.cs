using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

/// <summary>The threats on the map, "This turn" as a checklist and "Are you sure?" (STRATEGY_UI.md, U5).</summary>
public sealed partial class InputTest
{
    /// <summary>A campaign of its own: what is changed here to set the scene is thrown away.</summary>
    async Task ThreatsAndChecklist()
    {
        _main.StartCampaign(1);
        await Frames(20);
        var screen = _main.Campaign!;
        var view = screen.View;
        var theater = screen.Sim.Data.Theater;
        var state = screen.Sim.State;
        int me = state.PlayerNation;
        NationView Mine() => screen.Sim.View(me);
        Label Question() => screen.FindChildren("*", "Label", true, false).OfType<Label>().FirstOrDefault(l => l.Text == "Are you sure?" && l.IsVisibleInTree())!;
        void Sighted(int region, float strength) => state.Nations[me].Seen[region] = new Sighting { Turn = 0, Strength = strength, Error = 0.3f };

        // Nothing serious: every project busy, every decision answered, and nobody seen beside the player.
        for (int k = 0; k < CampaignSim.ResearchSlots; k++)
        {
            int free = Enumerable.Range(0, screen.Sim.Data.Game.Techs.Count).First(t => Mine().Refusal(new StartResearch { Tech = t }) == null);
            screen.Sim.Give(me, new StartResearch { Tech = free });
        }
        for (int r = 0; r < theater.Regions.Count; r++) Sighted(r, 0);
        await ClickNamed("ModeEconomy");
        await ClickNamed("ModeMilitary");
        Check(Named("TurnResearch") == null && Named("TurnThreats") == null && Named("TurnThreat0") == null && screen.FindChild("TurnResearch", true, false) != null,
            "what is settled is ticked, not a button");
        Check(!Mine().Unanswered.Any() && !Mine().Lapsing.Any() && !Mine().ResearchIdle, "nothing serious is open");
        float top = Named("CampaignEndTurn")!.GetGlobalRect().Position.Y;

        // A key region with nobody in it, and the enemy next door.
        int key = Enumerable.Range(0, theater.Regions.Count).First(r => theater.Regions[r].Def.Key && state.Regions[r].Controller == me);
        int beside = theater.Regions[key].Neighbors.OrderByDescending(n => Mine().IsEnemy(n)).First();
        state.Regions[beside].Controller = Mine().Enemy;
        state.Forces.RemoveAll(f => f.Nation == me && f.Region == key);
        Sighted(beside, 80);
        await ClickNamed("ModeEconomy");
        await ClickNamed("ModeMilitary");
        string name = theater.Regions[key].Def.Name;
        Check(Mine().Threats().Any(t => t.Region == key && t.Level == ThreatLevel.Empty && t.Serious), $"{name} is an empty key region beside the enemy");
        var row = Named("TurnThreat0") ?? Named("TurnThreats");
        Check(row != null && row.TooltipText.Contains(name), "\"This turn\" lists it");
        var tip = view._GetTooltip(view.OnScreen(key));
        Check(tip.Contains("Empty") && tip.Contains("±30%") && tip.Contains("seen this turn") && tip.Contains("can bring more"), $"and its tooltip says what is known ({tip})");
        Check(Mathf.IsEqualApprox(Named("CampaignEndTurn")!.GetGlobalRect().Position.Y, top), "End turn hasn't moved");
        await Snap("campaign_threats");
        for (int i = 0; i < 4; i++) await Click(view.OnScreen(key), MouseButton.WheelUp);
        await Snap("campaign_threats_close");
        for (int i = 0; i < 6; i++) await Click(view.Size / 2, MouseButton.WheelDown);

        await ClickNamed("CampaignEndTurn");
        await Frames(5);
        var serious = Named("Serious0");
        Check(Question() != null && serious != null && serious.Text.Contains(name) && serious.Text.Contains("empty"), $"ending the turn asks about it ({serious?.Text})");
        await Snap("campaign_sure");
        await ClickNamed("Serious0");
        await Frames(5);
        Check(Question() == null && view.Selected == key && state.Turn == 0, "pressing a row leads there instead");

        // An attack where nobody was seen is not promised a battle.
        var force = Mine().Forces.First(f => theater.Regions[f.Region].Neighbors.Any(Mine().IsEnemy));
        int target = theater.Regions[force.Region].Neighbors.First(Mine().IsEnemy);
        Sighted(target, 0);
        screen.Sim.Give(me, new PlanOperation { Kind = OperationKind.Offensive, From = force.Region, Target = target, Forces = new[] { force.Id } });
        await ClickNamed("ModeEconomy");
        Check(Named("CampaignEndTurn")?.Text == "End turn and attack", "with nobody seen there, the button promises no battle");
        await Snap("campaign_unseen");
        await ClickNamed("OperationCancel");
        Check(Mine().Planned == null && Named("CampaignEndTurn")?.Text == "End turn", "the cross calls it off");

        Sighted(beside, 80); // the target above may have been the same region
        await ClickNamed("CampaignEndTurn");
        await Frames(5);
        Check(Question() != null && state.Turn == 0, "the question comes again");
        await ClickNamed("CampaignConfirm");
        await Frames(10);
        Check(state.Turn == 1 || state.Battle != null, "and the question can be confirmed");

        // Nothing serious: no question.
        _main.StartCampaign(1);
        await Frames(20);
        screen = _main.Campaign!;
        state = screen.Sim.State;
        for (int k = 0; k < CampaignSim.ResearchSlots; k++)
        {
            int free = Enumerable.Range(0, screen.Sim.Data.Game.Techs.Count).First(t => screen.Sim.View(me).Refusal(new StartResearch { Tech = t }) == null);
            screen.Sim.Give(me, new StartResearch { Tech = free });
        }
        for (int r = 0; r < theater.Regions.Count; r++) Sighted(r, 0);
        await ClickNamed("CampaignEndTurn");
        await Frames(10);
        Check(Named("CampaignConfirm") == null && (state.Turn == 1 || state.Battle != null), "with nothing serious the turn ends without a question");
    }
}
