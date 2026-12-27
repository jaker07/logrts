using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// The dropdown of the reserves: what is at home, what the plants finish next turn, where vehicles come from and how to send them out.
public partial class CampaignScreen
{
    void ReservesDrop(VBoxContainer into)
    {
        var kinds = Enumerable.Range(0, Data.Game.Units.Count).Where(u => V.PoolFree(u) > 0).OrderByDescending(V.PoolFree).ToList();
        if (kinds.Count == 0)
            Say(into, "None in reserve. To get some, give a vehicle plant at home a share, or take an offer of vehicles on the market.", 15, Ui.Warn, "ReservesNone");
        var list = Ui.Spaced(new GridContainer { Columns = 2 }, 4);
        list.AddThemeConstantOverride("h_separation", 24);
        into.AddChild(list);
        foreach (int u in kinds)
        {
            var row = Line(UnitIcon(u), $"{Data.Game.Units[u].Name}  {V.PoolFree(u):N0}");
            row.Name = $"ReserveKind{list.GetChildCount()}";
            list.AddChild(row);
        }

        var next = V.NextVehicles();
        into.AddChild(Ui.Text("Finished next turn", 14, Ui.Dim));
        if (next.Count == 0) Say(into, "No vehicle plant is working.", 15, Ui.Warn, "Next0");
        int n = 0;
        foreach (var line in next)
        {
            string what = line.Count > 0 ? $"{line.Count:N0} × {Data.Game.Units[line.Unit].Name}" : $"0 × {Data.Game.Units[line.Unit].Name}";
            string? why = line.Hold switch
            {
                LineHold.Unpaid => "crews unpaid, the plants stand still",
                LineHold.Off => "the plant is switched off",
                LineHold.NoCrews => "too little manpower for more",
                LineHold.Short => $"short of {GoodName(line.Good).ToLowerInvariant()}",
                LineHold.Building => line.Turns > 0 ? $"first in about {line.Turns} turns" : "being built",
                _ => null,
            };
            var row = Line(UnitIcon(line.Unit), $"{what}  ·  {NameOf(line.Place)}{(why == null ? "" : $": {why}")}",
                line.Hold is LineHold.None or LineHold.Building ? null : Ui.Warn, FigureWidth - 30);
            row.Name = $"Next{n++}";
            into.AddChild(row);
        }

        into.AddChild(Ui.Text("Where vehicles come from", 14, Ui.Dim));
        int coming = next.Sum(l => l.Count);
        var offers = V.Offers.Where(o => o.Unit >= 0 && o.Buyer == Me && !V.WaitingFor<AcceptOffer>().Any(a => a.Offer == o.Id)).ToList();
        int bought = (int)V.Offers.Where(o => o.Unit >= 0 && V.WaitingFor<AcceptOffer>().Any(a => a.Offer == o.Id)).Sum(o => o.Amount);
        var allies = Enumerable.Range(0, Data.Nations.Count)
            .Where(c => !Data.Nations[c].Def.Major && Data.Nations[c].Def.Aid.Count > 0 && V.TreatyWith(c) == TreatyLevel.Alliance).ToList();
        int captured = V.Results.Where(r => r.Attacker.Nation == Me && r.Captured).Sum(r => r.VehiclesCaptured.Sum());
        Source(into, "SourcePlants", "bld_vehicle_plant", next.Count == 0 ? "Your vehicle plants: none working"
            : $"Your vehicle plants: {coming:N0} finished next turn");
        Source(into, "SourceMarket", "money", "Arms offers on the market: " + (offers.Count == 0 ? "none now" : $"{offers.Count} now")
            + (bought > 0 ? $", {bought:N0} bought arrive at the end of the turn" : ""));
        Source(into, "SourceAllies", "flag", "Allies: " + (allies.Count == 0 ? "none sends vehicles. An alliance with a small nation brings some."
            : string.Join(", ", allies.Select(c => $"{NationName(c)} sends more in {Math.Max(1, V.Treaty(c)!.NextAid - V.Turn + 1)} turns"))));
        Source(into, "SourceCaptured", "attack_move", $"Captured: some enemy vehicles destroyed are yours when you take a region. Last turn: {captured:N0}");

        var buttons = Ui.Spaced(new HBoxContainer(), 8);
        into.AddChild(buttons);
        buttons.AddChild(Act("ReservesProduction", "Production at home", "bld_vehicle_plant", () => { _list.Close(); GoTo(CampaignSim.Home); SetMode(Mode.Economy); },
            "The vehicle plants at home, and their shares"));
        buttons.AddChild(Act("ReservesMarket", "Market", "money", () => { _list.Close(); _market.Show(); }, "Offers of vehicles, and goods to build them with"));
        buttons.AddChild(Act("ReservesForce", "New force", "plus", NewForceFromDrop, Data.Descriptions.Orders.GetValueOrDefault("form", ""),
            V.Reserves == 0 ? "None in reserve" : null));
        buttons.AddChild(Act("ReservesReinforce", "Reinforce", "plus", ReinforceFromDrop, Data.Descriptions.Orders.GetValueOrDefault("reinforce", ""),
            V.Reserves == 0 ? "None in reserve" : !V.Forces.Any(f => V.Controller(f.Region) == Me) ? "You have no force in a region of yours" : null));
    }

    void Source(VBoxContainer into, string name, string icon, string text)
    {
        var row = Line(icon, text, null, FigureWidth - 30, 14);
        row.Name = name;
        into.AddChild(row);
    }

    /// <summary>To the New force window: of the region shown if it is the player's, or else of the one pressed next on the map.</summary>
    void NewForceFromDrop() => PickFor(Enumerable.Range(0, V.Count).Where(r => V.Controller(r) == Me), "Press a lit region to form the force there", () => OpenUnits(UnitsFor.Form));

    /// <summary>To the Reinforce window, for the chosen force or for the one in the region pressed next.</summary>
    void ReinforceFromDrop()
    {
        if (Chosen is { } chosen && V.Controller(chosen.Region) == Me) { _list.Close(); SetMode(Mode.Military); OpenUnits(UnitsFor.Reinforce); return; }
        PickFor(V.Forces.Where(f => V.Controller(f.Region) == Me).Select(f => f.Region).Distinct(), "Press a lit region to reinforce the force there", () =>
        {
            _force = V.ForcesIn(Place).First().Id;
            Changed();
            OpenUnits(UnitsFor.Reinforce);
        });
    }

    void PickFor(IEnumerable<int> regions, string hint, Action then)
    {
        _list.Close();
        SetMode(Mode.Military);
        var targets = regions.ToList();
        // Where the shown region will do, there is nothing to ask.
        if (targets.Contains(Place)) { then(); return; }
        View.Targets.Clear();
        foreach (int r in targets) View.Targets.Add(r);
        View.Pick = region =>
        {
            if (region >= 0 && !targets.Contains(region)) { Message(hint); return; }
            CancelPick();
            if (region < 0) return;
            View.GoTo(region);
            V = Sim.View(Me);
            then();
        };
        Message(hint);
        View.Redraw();
    }
}
