using System;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// What the military actions say for themselves: what each does, what it costs, when it happens and what it rules out
// (STRATEGY_UI.md, U3). Every figure comes from the rules.
public partial class CampaignScreen
{
    /// <summary>A button of the military bar. An unavailable one says why before what it is for.</summary>
    static Button BarAct(string name, string text, string icon, Action pressed, string tooltip, string? refusal = null)
    {
        var button = Act(name, text, icon, pressed, tooltip, refusal);
        if (refusal != null) button.TooltipText = $"{refusal}\n{tooltip}";
        button.SizeFlagsHorizontal = Control.SizeFlags.Fill;
        return button;
    }

    /// <summary>Why construction can't be sped up in a place, or null.</summary>
    string? CantSpeedUp(int place) => place == CampaignSim.Home ? "Choose one of your regions"
        : V.Controller(place) != Me ? $"{NameOf(place)} isn't yours"
        : V.Speedups(place).Count == 0 ? $"Nothing is being built in {NameOf(place)}" : null;

    string SpeedUpText()
    {
        var rules = Data.Rules.Operations.Buildup;
        return $"Every project in a region does up to {rules.Speed} turns' work in one, at {rules.Cost * 100:0}% of the price in goods";
    }

    string OperationIntro(OperationKind kind)
    {
        var rules = Data.Rules.Operations;
        string from = NameOf(_from);
        return kind switch
        {
            OperationKind.Offensive => "A battle for the region: destroy the enemy headquarters there and it is yours. It is this turn's one operation, "
                + "so no raid or speed-up besides, and it is fought when you end the turn. It takes the goods below on top of upkeep. "
                + $"What you hold back stays to guard {from}. A region just taken can't start an offensive for {rules.Capture.Hold} turns.",
            OperationKind.Raid => $"A short strike that takes no ground. At most about {rules.Raid.Vehicles} armed vehicles go, and only {rules.Raid.Met * 100:0}% "
                + $"of the garrison meets them. In the battle, destroy {rules.Battle.DepotsToDestroy} of {rules.Battle.Depots} forward operating bases "
                + $"within {rules.Battle.Raid:0} minutes. If the computer decides it, a raid that gets through damages {rules.Raid.Facilities} facilities "
                + $"and the roads and rail, and burns {rules.Raid.Stock * 100:0}% of the stock. It is this turn's one operation.",
            _ => $"Puts this turn's one operation into the works here, so no attack or raid. {SpeedUpText()}. It happens when you end the turn.",
        };
    }

    /// <summary>What speeding up would do, project by project.</summary>
    void SpeedUpContent(VBoxContainer into)
    {
        var speedups = V.Speedups(_from);
        if (speedups.Count == 0)
        {
            into.AddChild(Line("alert", $"Nothing is being built in {NameOf(_from)}. Order something under Economy, Build, first.", Ui.Warn, 780));
            return;
        }
        var stock = V.StockOf(_from);
        var list = Ui.Spaced(new VBoxContainer { Name = "SpeedUpList" }, 8);
        float[] taken = new float[Data.Game.Goods.Count], saved = new float[Data.Game.Goods.Count];
        foreach (var speedup in speedups)
        {
            var project = speedup.Project;
            int with = project.TurnsLeft - speedup.Turns, without = project.TurnsLeft - 1;
            static string After(int left) => left == 0 ? "finished this turn" : $"{Turns(left)} left";
            var box = Ui.Spaced(new VBoxContainer(), 2);
            list.AddChild(box);
            box.AddChild(Line("wrench", $"{WorkName(project.Kind, project.Building)}: {Turns(project.TurnsLeft)} left now. With this: {After(with)}."
                + (without == with ? "" : $" Without: {After(without)}.")));
            var row = Ui.Spaced(new HBoxContainer(), 8);
            box.AddChild(row);
            Cell(row, "takes now", 80, Ui.Dim, 14);
            // Red where there isn't that much there yet, the projects above having had theirs.
            var had = (float[])taken.Clone();
            row.AddChild(Goods(speedup.Takes, g => stock[g] < had[g] + speedup.Takes[g] - 0.5f, 14));
            Cell(row, "saves", 50, Ui.Dim, 14);
            row.AddChild(Goods(speedup.Saves, size: 14));
            for (int g = 0; g < taken.Length; g++) { taken[g] += speedup.Takes[g]; saved[g] += speedup.Saves[g]; }
        }
        into.AddChild(speedups.Count > 3 ? Scroll(list, 180) : list);
        if (Enumerable.Range(0, taken.Length).Any(g => stock[g] < taken[g] - 0.5f))
            into.AddChild(Line("alert", "What is red isn't there yet. It has to come with this turn's supply, or that project waits.", Ui.Warn, 780));
    }

    static string Turns(int count) => count == 1 ? "1 turn" : $"{count} turns";

    string UnitsIntro(UnitsFor what) => what switch
    {
        UnitsFor.Form => $"A new force from your reserves, the vehicles at home without a force. They travel to {NameOf(Place)} when you end the turn and "
            + "arrive before that turn's fights, as far as the roads, rail and port have room; the rest stay in reserve. "
            + "The new force can't move or attack until the next turn.",
        UnitsFor.Reinforce => "Vehicles from your reserves, those at home without a force. They arrive when you end the turn, before that turn's fights, "
            + "so they go with the force if it moves or attacks. The roads, rail and port limit how many get through; the rest stay in reserve.",
        _ => "Makes a second force beside this one out of the vehicles you pick. It costs nothing and happens when you end the turn.",
    };

    /// <summary>For a window that sends vehicles when there are none to send: where they come from, and the way there.</summary>
    void NoReserves(VBoxContainer into)
    {
        var none = Line("alert", V.Own.Pool.Sum() > 0 ? "All your reserves are already ordered out this turn." : "Your reserves are empty.", Ui.Warn, 440);
        none.Name = "NoReserves";
        into.AddChild(none);
        into.AddChild(Line("", "Vehicles join the reserves from your vehicle plants, from arms offers on the market, from allies "
            + $"(every {Data.Rules.Treaties.AidTurns} turns) and from those captured when you take a region.", null, 440));
        var row = Ui.Spaced(new HBoxContainer(), 10);
        row.Alignment = BoxContainer.AlignmentMode.End;
        into.AddChild(row);
        row.AddChild(Act("UnitsProduction", "Production", "mode_economy", () =>
        {
            GoTo(CampaignSim.Home);
            SetMode(Mode.Economy);
        }, "Your home economy, where the vehicle plants are set"));
        row.AddChild(Act("UnitsMarket", "Market", "money", () => _market.Show(), "Arms offers are made here"));
    }
}
