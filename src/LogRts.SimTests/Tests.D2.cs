using LogRts.Campaign;

namespace LogRts.SimTests;

/// <summary>Crew pay (PHASE5.md, D2).</summary>
public static partial class Tests
{
    static float Pay => Campaign.Rules.Money.CrewPay;

    public static void EveryVehicleCostsPay()
    {
        var sim = Quiet();
        Army(sim, West, "ironmoor", 10);
        Army(sim, West, "tarn", 4, "cargo_truck");
        sim.State.Nations[West].Pool[Unit("armed_robot")] = 5;
        int local = Campaign.Nation("local_a");
        Army(sim, local, "ironmoor", 6);
        sim.State.Nations[West].Money = sim.State.Nations[East].Money = 1000;

        var outlook = sim.View(West).MoneyOutlook();
        Check(outlook.Vehicles == 19, $"forces and pool are counted ({outlook.Vehicles})");
        Near(outlook.Left, 1000 + outlook.Income - 19 * Pay, 0.01f, "what is left next turn is told");
        sim.PayCrews();
        Near(sim.State.Nations[West].Money, 1000 - 19 * Pay, 0.01f, "every vehicle is paid for, unarmed ones too");
        Near(sim.State.Nations[East].Money, 1000, 0, "a side with none pays nothing");
        Near(sim.State.Nations[local].Money, 0, 0, "local nations see to their own");
        Check(sim.State.Reports.All(r => r.Kind != ReportKind.CrewsUnpaid), "and nothing is reported when all are paid");
    }

    public static void UnpaidCrewsCostWarSupport()
    {
        var sim = Plant(1000);
        var line = Line(sim, "main_battle_tank");
        Give(sim, CampaignSim.Home, ("fuel", 9000), ("steel", 100), ("parts", 50), ("electronics", 20)); // the force lives on the same fuel
        Army(sim, West, "ironmoor", 100);
        var west = sim.State.Nations[West];
        west.Money = 50 * Pay;
        float support = west.WarSupport;

        sim.Upkeep();
        Near(west.Money, 0, 0.01f, "the nation pays what it can");
        Near(west.CrewsUnpaid, 0.5f, 0.001f, "half goes unpaid");
        Near(west.WarSupport, support - Campaign.Rules.Money.UnpaidSupport / 2, 0.001f, "war support falls by that share of the most");
        Check(sim.State.Reports.Any(r => r.Kind == ReportKind.CrewsUnpaid && r.Nation == West && r.Amount is > 0.49f and < 0.51f), "the turn report says so");
        Check(west.Pool[Unit("main_battle_tank")] == 0 && line.Progress == 0 && Home(sim, "steel") == 100, "and the vehicle plants stand");

        west.Money = 1000;
        sim.Upkeep();
        Check(west.CrewsUnpaid == 0 && west.Pool[Unit("main_battle_tank")] == 2, "until all are paid again");

        var outlook = sim.View(West).MoneyOutlook();
        Check(outlook.ShortIn == 0, "with money enough there is no warning");
        west.Money = 0;
        Army(sim, West, "tarn", (int)(outlook.Income / Pay)); // more than the income pays for, with what there is already
        Check(sim.View(West).MoneyOutlook().ShortIn == 1, "a turn ahead");
        west.Money = sim.View(West).MoneyOutlook().Pay - outlook.Income;
        Check(sim.View(West).MoneyOutlook().ShortIn == 2, "and two turns ahead");
    }

    public static void NoVehicleIsLostForWantOfPay()
    {
        var sim = Quiet();
        var force = Army(sim, West, "ironmoor", 2000);
        sim.State.Nations[West].Pool[Unit("armed_robot")] = 7;
        sim.State.Nations[West].Money = 0;
        for (int turn = 0; turn < 3; turn++) sim.Upkeep();
        Check(sim.State.Nations[West].CrewsUnpaid > 0, "they went unpaid");
        Check(force.Units[Unit("main_battle_tank")] == 2000 && sim.State.Forces.Contains(force) && sim.State.Nations[West].Pool[Unit("armed_robot")] == 7,
            "and every vehicle is still there");
    }

    public static void TheAiKeepsMoneyForItsCrews()
    {
        var sim = Quiet();
        Build(sim, "vehicle_plant");
        int plant = Data.Building("vehicle_plant");
        var west = sim.State.Nations[West];
        // More crews than the income pays for, and not the money to carry them for long.
        float income = sim.IncomeOf(West);
        Army(sim, West, "ironmoor", (int)(income / Pay) + 200);
        west.Money = 1500;
        var (orders, reasons) = Thoughts(sim, West);
        Check(orders.Any(o => o is SetPriority { Priority: Priority.Off } p && p.Building == plant), $"the plants stop ({string.Join("; ", reasons)})");
        Check(!orders.Any(o => o is BuyGoods), "and nothing is bought with what the crews will need");

        west.Money = 50000;
        Check(!Thoughts(sim, West).Orders.Any(o => o is SetPriority { Priority: Priority.Off }), "with money for many turns they go on");
    }
}
