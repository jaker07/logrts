using LogRts.Campaign;

namespace LogRts.SimTests;

public static partial class Tests
{
    static int Leon => Campaign.Nation("local_c");

    static void Relate(CampaignSim sim, int major, int local, int to) =>
        sim.ChangeRelations(major, local, to - sim.State.Nations[major].Relations[local], RelationCause.Event);

    /// <summary>Signs treaties with a local nation up to a level, a step at a time.</summary>
    static void Ally(CampaignSim sim, int major, int local, TreatyLevel level)
    {
        Relate(sim, major, local, 90);
        while (sim.TreatyLevelWith(major, local) < level)
        {
            string? no = sim.Give(major, new SignTreaty { Nation = local });
            Check(no == null, $"signing refused: {no}");
            Carry(sim);
        }
    }

    /// <summary>A region of one nation next to a region of another.</summary>
    static (int Mine, int Theirs) Border(CampaignSim sim, int mine, int theirs)
    {
        for (int r = 0; r < sim.State.Regions.Count; r++)
            if (sim.State.Regions[r].Controller == mine)
                foreach (int o in Campaign.Theater.Regions[r].Neighbors)
                    if (sim.State.Regions[o].Controller == theirs) return (r, o);
        throw new Exception("no such border");
    }

    /// <summary>A border of the west with some local nation.</summary>
    static (int Mine, int Theirs, int Local) LocalBorder(CampaignSim sim)
    {
        for (int r = 0; r < sim.State.Regions.Count; r++)
            if (sim.State.Regions[r].Controller == West)
                foreach (int o in Campaign.Theater.Regions[r].Neighbors)
                    if (!Campaign.Nations[sim.State.Regions[o].Controller].Def.Major) return (r, o, sim.State.Regions[o].Controller);
        throw new Exception("the west borders no local nation");
    }

    public static void DiplomacyRelationChangesAreKeptByCauseAndTurn()
    {
        var sim = NewCampaign();
        sim.ChangeRelations(West, Leon, 2, RelationCause.Delivery);
        sim.ChangeRelations(Leon, West, 3, RelationCause.Delivery);
        sim.ChangeRelations(West, Leon, -5, RelationCause.Embargo);
        var changes = sim.ChangesBetween(West, Leon).ToList();
        Check(changes.Count == 2 && changes[0].Amount == 5 && changes[1].Amount == -5, "one entry for each cause in a turn");
        for (int turn = 1; turn <= 40; turn++)
        {
            sim.State.Turn = turn;
            sim.ChangeRelations(West, Leon, turn % 2 == 0 ? 1 : -1, RelationCause.Event);
        }
        Check(sim.ChangesBetween(West, Leon).Count() == 30, "only the latest are kept");
    }

    public static void DiplomacyGiftsWarmRelationsLessEachTimeAndOnlySoMuchInATurn()
    {
        var sim = NewCampaign();
        var west = sim.State.Nations[West];
        float money = west.Money = 20000;
        int before = west.Relations[Leon];
        Check(sim.Give(West, new GiveGift { To = Leon, Money = 1000 }) == null, "a gift was refused");
        Carry(sim);
        Check(west.Relations[Leon] == before + 10 && west.Money == money - 1000, "a gift of 1,000 is worth ten");
        Check(sim.GiftGain(West, Leon, 5000) == 0, "no more in the same turn");
        sim.State.Turn = 1;
        int second = sim.GiftGain(West, Leon, 500);
        Check(second is > 0 and < 5, $"the next is worth less ({second})");
        sim.State.Turn = 10;
        Check(sim.GiftGain(West, Leon, 500) == 5, "in time it counts in full again");
        Check(sim.State.Gifts.Count == 1 && sim.ChangesBetween(West, Leon).Single().Cause == RelationCause.Gift, "it is on record");

        Check(sim.Give(West, new GiveGift { To = Leon, Money = 1e7f }) != null, "more money than there is");
        Check(sim.Give(West, new GiveGift { To = East, Money = 100 }) != null, "the enemy takes no gifts");
        sim.State.Nations[Leon].AttackedBy[West] = true;
        Check(sim.Give(West, new GiveGift { To = Leon, Money = 100 }) != null, "nor does one that was attacked");
    }

    public static void DiplomacyGiftsOfGoodsGoToTheirLandFromWhatIsSpare()
    {
        var sim = NewCampaign();
        var (_, _, local) = LocalBorder(sim);
        int steel = Good("steel");
        sim.State.Nations[West].Goods[steel] = 3000;
        Check(sim.Give(West, new GiveGift { To = local, Good = steel, Amount = 100000 }) != null, "more than there is to spare");
        string? no = sim.Give(West, new GiveGift { To = local, Good = steel, Amount = 500 });
        Check(no == null, $"a gift of steel was refused: {no}");
        float had = sim.State.Nations[West].Goods[steel];
        int before = sim.State.Nations[West].Relations[local];
        Carry(sim);
        Check(had - sim.State.Nations[West].Goods[steel] is > 0 and <= 500, "the steel left home");
        Check(sim.State.Nations[West].Relations[local] > before, "and warmed relations");
    }

    public static void DiplomacyTreatiesAreSignedOneStepAtATimeWithOneSideOnly()
    {
        var sim = NewCampaign();
        Relate(sim, West, Leon, 10);
        Check(sim.Give(West, new SignTreaty { Nation = Leon }) == "Relations must be 25; they are 10", "too cool for a treaty");
        Relate(sim, West, Leon, 90);
        Relate(sim, East, Leon, 90);
        Ally(sim, East, Leon, TreatyLevel.Trade);
        Ally(sim, West, Leon, TreatyLevel.Passage);
        Check(sim.TreatyLevelWith(East, Leon) == TreatyLevel.Trade, "both may trade and pass");
        Ally(sim, West, Leon, TreatyLevel.Alliance);
        Check(sim.AllyOf(Leon) == West && sim.TreatyLevelWith(East, Leon) == TreatyLevel.None, "an alliance ends the other side's treaties");
        Check(sim.Give(East, new SignTreaty { Nation = Leon })!.Contains("allied to"), "and lets it sign none");
        Check(sim.Give(East, new GiveGift { To = Leon, Money = 10 })!.Contains("allied to"), "or give");
        Check(sim.Give(West, new SignTreaty { Nation = Leon }) != null, "there is nothing beyond an alliance");

        var saved = CampaignSave.Read(CampaignSave.Write(sim), Campaign);
        Check(saved.TreatyLevelWith(West, Leon) == TreatyLevel.Alliance && saved.ChangesBetween(West, Leon).Any(), "treaties and records are saved");
    }

    public static void DiplomacyTradeTreatyBettersPricesAndLength()
    {
        var sim = NewCampaign();
        var (_, _, local) = LocalBorder(sim);
        Relate(sim, West, local, 30);
        Offer Sale() => sim.State.Offers.First(o => CampaignSim.IsSale(o, West) && o.Buyer == local);
        sim.MakeOffers();
        var plain = Sale();
        Ally(sim, West, local, TreatyLevel.Trade);
        sim.MakeOffers();
        var better = Sale();
        Near(better.Price, plain.Price * (1 + Campaign.Rules.Treaties.Better), 0.01f, "they pay more");
        Check(better.Turns > plain.Turns, "for longer");
        var buying = sim.State.Offers.FirstOrDefault(o => o.Buyer == West && o.Seller == local && o.Unit < 0);
        if (buying != null) Near(buying.Price, sim.PriceOf(buying.Good) * Campaign.Market.Agreement.Price * (1 - Campaign.Rules.Treaties.Better), 0.01f, "and ask less");
    }

    public static void DiplomacyPassageLetsForcesThroughAndTheyGoHomeWhenItEnds()
    {
        var sim = NewCampaign();
        var (mine, theirs, local) = LocalBorder(sim);
        var force = Army(sim, West, Campaign.Theater.Regions[mine].Def.Id, 4);
        Check(sim.Give(West, new MoveForce { Force = force.Id, To = theirs }) != null, "no way in without passage");
        Ally(sim, West, local, TreatyLevel.Passage);
        Check(sim.CanUse(local, West) && sim.MayEnter(West, theirs) && !sim.MayStartFrom(West, theirs), "passage, and no more");
        Check(sim.Give(West, new MoveForce { Force = force.Id, To = theirs }) == null, "passage lets it in");
        Carry(sim);
        Check(force.Region == theirs, "it is there");
        Check(!sim.View(West).Attacks().Any(a => a.From == theirs), "no attack starts from there");

        // An embargo ends it, and nothing is lost on the way home.
        Check(sim.Give(West, new Embargo { Nation = local }) == null, "embargo refused");
        Carry(sim);
        Check(sim.TreatyLevelWith(West, local) == TreatyLevel.None, "the treaties are gone");
        Check(sim.State.Forces.Contains(force) && sim.State.Regions[force.Region].Controller == West && force.Units.Sum() == 4, "the force marched home");
    }

    public static void DiplomacyTreatiesLapseAfterAWarningAndAtOnceOnAnAttack()
    {
        var sim = NewCampaign();
        var (_, theirs, local) = LocalBorder(sim);
        Ally(sim, West, local, TreatyLevel.Passage);
        Relate(sim, West, local, Campaign.Rules.Treaties.Passage - Campaign.Rules.Treaties.Slack);
        sim.Treaties();
        Check(sim.TreatyLevelWith(West, local) == TreatyLevel.Passage && !sim.TreatyWith(West, local)!.Warned, "a little below is bearable");
        Relate(sim, West, local, 5);
        sim.Treaties();
        Check(sim.TreatyLevelWith(West, local) == TreatyLevel.Passage && sim.State.Reports.Any(r => r.Kind == ReportKind.TreatyWarned), "first a warning");
        sim.Treaties();
        Check(sim.TreatyLevelWith(West, local) == TreatyLevel.Trade, "then the highest part ends");
        Relate(sim, West, local, 90);
        Ally(sim, West, local, TreatyLevel.Passage);
        sim.State.Nations[West].AttackedBy[local] = false;
        var force = Army(sim, West, Campaign.Theater.Regions[Border(sim, West, local).Mine].Def.Id, 20);
        Check(sim.Give(West, new PlanOperation { Kind = OperationKind.Offensive, From = force.Region, Target = theirs, Forces = new[] { force.Id } }) == null, "attacking refused");
        sim.EndTurn();
        Check(sim.TreatyLevelWith(West, local) == TreatyLevel.None, "an attack ends them at once");
    }

    public static void DiplomacyAnAllySendsVehiclesAndComesIntoTheWarWhenAttacked()
    {
        var sim = NewCampaign();
        var west = sim.State.Nations[West];
        Ally(sim, West, Leon, TreatyLevel.Alliance);
        int tank = Data.Unit("main_battle_tank"), pool = west.Pool[tank];
        float people = west.Manpower = 500;
        sim.Treaties();
        Check(west.Pool[tank] == pool, "not at once");
        sim.State.Turn += Campaign.Rules.Treaties.AidTurns;
        sim.Treaties();
        Check(west.Pool[tank] == pool + Campaign.Nations[Leon].Def.Aid["main_battle_tank"] && west.Manpower < people, "vehicles, with crews from your people");
        Check(sim.SideOf(Leon) < 0, "and it stays out of the war");

        var (from, target) = Border(sim, East, Leon);
        var force = Army(sim, East, Campaign.Theater.Regions[from].Def.Id, 30);
        Check(sim.Give(East, new PlanOperation { Kind = OperationKind.Offensive, From = from, Target = target, Forces = new[] { force.Id } }) == null, "attacking refused");
        sim.EndTurn();
        Check(sim.SideOf(Leon) == West, "attacked, it joins your side");
    }

    public static void DiplomacyTheComputerSignsAndGivesWhenItCanSpareIt()
    {
        var sim = NewCampaign();
        var east = sim.State.Nations[East];
        east.Level = "normal";
        east.Money = 40000;
        for (int n = 0; n < Campaign.Nations.Count; n++)
            if (!Campaign.Nations[n].Def.Major) Relate(sim, East, n, 30);
        sim.EndTurn();
        Check(sim.State.Treaties.Any(t => t.Major == East), "it signs what it can");
        Check(sim.State.Gifts.Any(g => g.From == East), "and courts one with its spare money");

        var poor = NewCampaign();
        poor.State.Nations[East].Level = "normal";
        poor.State.Nations[East].Money = 500;
        poor.EndTurn();
        Check(!poor.State.Gifts.Any(), "not when the money is for the crews");
    }
}
