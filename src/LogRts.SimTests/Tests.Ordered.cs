using LogRts.Campaign;

namespace LogRts.SimTests;

public static partial class Tests
{
    public static void WhatIsOrderedIsTakenOffWhatIsLeftToSpend()
    {
        var sim = Quiet();
        var west = sim.State.Nations[West];
        var view = sim.View(West);
        int steel = Data.Good("steel"), parts = Data.Good("parts"), stonefell = At("stonefell"), mill = Data.Building("steel_mill");
        west.Money = 1000;
        west.Goods[steel] = 800;
        west.Goods[parts] = 0;
        Check(view.MoneyFree == 1000 && view.TotalFree()[steel] == view.Total()[steel], "nothing is ordered yet");

        // Two purchases that can each be paid for, but not both.
        var buy = new BuyGoods { Good = parts, Amount = 600 / view.PriceOf(parts) };
        float cost = view.Cost(parts, buy.Amount);
        Check(cost is > 500 and < 1000 && view.Uncovered(buy) == null && sim.Give(West, buy) == null, $"it costs {cost}");
        Near(view.MoneyFree, 1000 - cost, 0.01f, "the money left");
        Near(view.Incoming(parts), buy.Amount, 0.01f, "what is bought is on its way");
        var gift = new GiveGift { To = Campaign.Nation("local_c"), Money = 600 };
        Check(sim.View(West).Uncovered(gift) != null, "more was spent than there is");
        Check(view.Uncovered(new GiveGift { To = gift.To, Money = 100 }) == null, "and what is left can't be spent");

        // Goods: sold at home, sent from there, and the first part of a work.
        sim.Give(West, new SellGoods { Good = steel, Amount = 300 });
        Near(view.TotalFree()[steel], view.Total()[steel] - 300, 0.01f, "sold steel");
        sim.Give(West, new Send { To = stonefell, Good = steel, Amount = 200 });
        Near(view.TotalFree()[steel], view.Total()[steel] - 300, 0.01f, "a shipment uses nothing up");
        Near(view.StockFree(CampaignSim.Home)[steel], 300, 0.01f, "but it leaves its place");
        Check(view.Uncovered(new SellGoods { Good = steel, Amount = 400 }) != null && view.Uncovered(new SellGoods { Good = steel, Amount = 300 }) == null, "sold twice");
        Give(sim, stonefell, ("steel", 500));
        sim.Give(West, new Build { Region = stonefell, Building = mill });
        Near(view.StockFree(stonefell)[steel], 375, 0.5f, "a quarter of a mill's steel goes in the first turn");
        Check(view.LevelsComing(stonefell, ProjectKind.Facility, mill) == 1 && view.LevelsComing(stonefell, ProjectKind.Road) == 0, "a level is on its way");
        // On the rail grid it comes out of the one stock.
        var works = new Build { Region = At("ironmoor"), Building = mill };
        sim.Give(West, works);
        Near(view.StockFree(CampaignSim.Home)[steel], 175, 0.5f, "a mill on the grid takes from home");
        Near(view.StockFree(At("merrow"))[steel], 175, 0.5f, "and so from every place on it");
        sim.Withdraw(West, works);

        // What an attack takes is off the total, also where it has to be brought to the place it starts from.
        var army = Army(sim, West, "tarn", 10);
        int fuel = Data.Good("fuel");
        west.Goods[fuel] = 5000;
        float before = view.TotalFree()[fuel];
        var attack = new PlanOperation { Kind = OperationKind.Offensive, From = army.Region, Target = At("mallow"), Forces = new[] { army.Id } };
        Check(sim.Give(West, attack) == null && view.TotalFree()[fuel] < before - 1, "an attack takes fuel");
        sim.Withdraw(West, attack);

        // What is shown is what happens.
        float free = view.MoneyFree;
        sim.Withdraw(West, sim.State.Orders.Select(o => o.Order).OfType<SellGoods>().Single());
        foreach (var order in sim.State.Orders.Where(o => o.Order.Step == TurnStep.Trade).ToList()) order.Order.Apply(sim, West);
        Near(west.Money, free, 0.5f, "the money after the orders");
    }

    public static void VehiclesOnTheirWayAreCountedWhereTheyGo()
    {
        var sim = Quiet();
        int tank = Unit("main_battle_tank"), ironmoor = At("ironmoor");
        var force = Army(sim, West, "ironmoor", 5);
        sim.State.Nations[West].Pool[tank] = 10;
        var view = sim.View(West);
        var units = new int[Data.Units.Count];
        units[tank] = 2;
        sim.Give(West, new ReinforceForce { Force = force.Id, Unit = tank, Count = 3 });
        sim.Give(West, new FormForce { Region = ironmoor, Units = units });
        Check(view.ComingToForce(force.Id) == 3 && view.ComingTo(ironmoor) == 5 && view.PoolFree(tank) == 5, $"{view.ComingToForce(force.Id)}, {view.ComingTo(ironmoor)}, {view.PoolFree(tank)}");
    }
}
