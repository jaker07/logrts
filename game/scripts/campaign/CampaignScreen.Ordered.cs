using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// What the player has set in motion this turn, wherever a figure, button or list is about it. One way of saying it everywhere: the figure is what
// is left, and what is ordered stands after it in the color of waiting orders (UI_GUIDE.md, section 11).
public partial class CampaignScreen
{
    /// <summary>What is left of something, and what this turn's orders take from it and add to it.</summary>
    static string Left(float left, float taken, float coming = 0) =>
        $"{left:N0}" + (taken >= 0.5f ? $"  –{taken:N0}" : "") + (coming >= 0.5f ? $"  +{coming:N0}" : "");

    /// <summary>The treasury in a window's heading.</summary>
    string MoneyLeft => V.Own.Money - V.MoneyFree is >= 0.5f and var spent ? $"money {V.MoneyFree:N0} left, {spent:N0} ordered" : $"money {V.Own.Money:N0}";

    /// <summary>Why an order can't be given: by itself, or on top of those that wait.</summary>
    string? No(CampaignOrder order) => V.Refusal(order) ?? V.Uncovered(order);

    /// <summary>An order in the place of the waiting ones like it. If it is refused, those stay.</summary>
    bool Replace<T>(Func<T, bool> same, T order) where T : CampaignOrder
    {
        var old = V.WaitingFor<T>().Where(same).ToList();
        foreach (var one in old) Sim.Withdraw(Me, one);
        V = Sim.View(Me);
        if (Give(order)) return true;
        foreach (var one in old) Sim.Give(Me, one);
        Changed();
        return false;
    }

    /// <summary>A waiting order in words.</summary>
    string OrderText(CampaignOrder order) => order switch
    {
        BuyGoods o => $"Buying {o.Amount:N0} {Lower(o.Good)}",
        SellGoods o => $"Selling {o.Amount:N0} {Lower(o.Good)}",
        AcceptOffer o when V.Offers.FirstOrDefault(f => f.Id == o.Offer) is { } offer => CampaignSim.IsSale(offer, Me)
            ? $"Agreeing to sell {NationName(offer.Buyer)} {offer.Amount:N0} {Lower(offer.Good)} a turn"
            : offer.Unit >= 0 ? $"Buying {offer.Amount:N0} × {Data.Game.Units[offer.Unit].Name} from {NationName(offer.Seller)}"
            : $"Agreeing to buy {offer.Amount:N0} {Lower(offer.Good)} a turn from {NationName(offer.Seller)}",
        CancelAgreement o when V.Agreements.FirstOrDefault(a => a.Id == o.Agreement) is { } a =>
            $"Ending the agreement on {Lower(a.Good)} with {NationName(a.Seller == Me ? a.Buyer : a.Seller)}",
        GiveGift o => $"Giving {NationName(o.To)} {(o.Good < 0 ? $"{o.Money:N0} money" : $"{o.Amount:N0} {Lower(o.Good)}")}",
        SignTreaty o => $"Signing a treaty with {NationName(o.Nation)}",
        Embargo o => o.Lift ? $"Lifting the embargo on {NationName(o.Nation)}" : $"An embargo on {NationName(o.Nation)}",
        SendVehicles o => $"Sending {o.Count} × {Data.Game.Units[o.Unit].Name} to {NameOf(o.Region)}",
        FormForce o => $"A new force of {Forces(o.Units.Sum())} in {NameOf(o.Region)}",
        ReinforceForce o => $"Reinforcing with {o.Count} × {Data.Game.Units[o.Unit].Name}"
            + (V.Forces.FirstOrDefault(f => f.Id == o.Force) is { } force ? $" in {NameOf(force.Region)}" : ""),
        MoveForce o => $"Moving a force to {NameOf(o.To)}",
        PlanOperation { Kind: OperationKind.Buildup } o => $"Speeding up construction in {NameOf(o.From)}",
        PlanOperation o => $"{(o.Kind == OperationKind.Raid ? "The raid on" : "The attack on")} {NameOf(o.Target)}",
        Build o => $"Building in {NameOf(o.Region)}: {WorkName(o.Kind, o.Building).ToLowerInvariant()}",
        CancelProject o when V.Projects.FirstOrDefault(p => p.Id == o.Project) is { } p => $"Giving up the {WorkName(p.Kind, p.Building).ToLowerInvariant()} in {NameOf(p.Place)}",
        StartResearch o => $"Researching {Data.Game.Techs[o.Tech].Name}",
        StopResearch o => $"Setting {Data.Game.Techs[o.Tech].Name} aside",
        SetLine o => $"Production of {Data.Game.Units[o.Unit].Name} in {NameOf(o.Region)}",
        SetPriority o => $"{Data.Game.Buildings[o.Building].Name} in {NameOf(o.Region)} served {PriorityNames[Array.IndexOf(PriorityOrder, o.Priority)]}",
        SetUseOrder o => o.Order == null ? $"{GoodName(o.Good)} served in the usual order" : $"A new order for who gets {Lower(o.Good)} first",
        SetProjectPriority o when V.Projects.FirstOrDefault(p => p.Id == o.Project) is { } p =>
            $"{WorkName(p.Kind, p.Building)} in {NameOf(p.Place)} served {PriorityNames[Array.IndexOf(PriorityOrder, o.Priority)]}",
        ChooseEvent o when V.Events.FirstOrDefault(e => e.Id == o.Event) is { } e => $"{Data.Events[e.Event].Title}: {Data.Events[e.Event].Choices[o.Choice].Text}",
        _ => "An order",
    };

    string Lower(int good) => GoodName(good).ToLowerInvariant();

    /// <summary>In a dropdown: the orders of this turn that take from a figure or add to it, each to be taken back by pressing it.</summary>
    void OrderedRows(VBoxContainer into, IReadOnlyList<(CampaignOrder Order, float Amount)> orders)
    {
        if (orders.Count == 0) return;
        into.AddChild(Ui.Text("Ordered this turn (press to take back)", 14, Ui.Dim));
        var list = Ui.Spaced(new VBoxContainer(), 0);
        foreach (var (order, amount) in orders)
        {
            // An attack and a decision are more than what they cost, so these lead to where they were ordered.
            bool leads = order is PlanOperation or ChooseEvent;
            list.AddChild(Row($"Ordered{list.GetChildCount()}", leads ? "arrow" : "close", Ui.Accent, $"{OrderText(order)}    {Signed(amount, "N0")}", () =>
            {
                if (order is PlanOperation plan) { _list.Close(); OpenOperation(plan.Target < 0 ? plan.From : plan.Target, plan); }
                else if (order is ChooseEvent) { _list.Close(); _reports.Show(); }
                else { Sim.Withdraw(Me, order); Changed(); }
            }, leads ? "Go there to change it" : "Take this order back"));
        }
        if (list.GetChildCount() > 5) into.AddChild(Scroll(list, 5 * 30));
        else into.AddChild(list);
    }

    /// <summary>In the military bar: vehicles on their way that will make a force of their own or join one, in the look of a force.</summary>
    void ComingCards(Container row, bool home, float width)
    {
        var coming = V.WaitingFor<FormForce>().Where(o => home || o.Region == Place).Select(o => (Order: (CampaignOrder)o, o.Region, o.Units))
            .Concat(V.WaitingFor<SendVehicles>().Where(o => home || o.Region == Place)
                .Select(o => (Order: (CampaignOrder)o, o.Region, Units: Enumerable.Range(0, Data.Game.Units.Count).Select(u => u == o.Unit ? o.Count : 0).ToArray()))).ToList();
        foreach (var (order, region, units) in coming)
        {
            var (slot, column) = Ui.Slot($"Coming{row.GetChildCount()}", new Vector2(width, 100), () => { Sim.Withdraw(Me, order); Changed(); },
                $"{OrderText(order)}\nThey arrive when the turn ends, as far as roads, rail and port have room.\nPress to take the order back.");
            foreach (int u in Enumerable.Range(0, units.Length).Where(u => units[u] > 0).OrderByDescending(u => units[u]).Take(2))
            {
                var line = Ui.Spaced(new HBoxContainer(), 4);
                line.Alignment = BoxContainer.AlignmentMode.Center;
                line.AddChild(Ui.Picture(UnitIcon(u), 20, Ui.Accent));
                line.AddChild(Ui.Text($"+{units[u]}", 14, Ui.Accent));
                column.AddChild(line);
            }
            var where = Ui.Text(home ? $"→ {NameOf(region)}" : "on the way", 13, Ui.Accent);
            where.HorizontalAlignment = HorizontalAlignment.Center;
            where.ClipText = true;
            column.AddChild(where);
            row.AddChild(slot);
        }
    }
}
