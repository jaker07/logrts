using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>The campaign section and its steps. How the test works is in InputTest.cs.</summary>
public sealed partial class InputTest
{
    /// <summary>The money's tooltip says what pay takes, and it and "This turn" say when the money runs short (PHASE5.md, D2).</summary>
    async Task CrewPayTooltip(CampaignScreen screen)
    {
        var nation = screen.Sim.State.Nations[screen.Sim.State.PlayerNation];
        Control Money() => (Control)screen.FindChild("CampaignMoney", true, false);
        bool Warned() => screen.FindChild("TurnPay", true, false) is Button b && b.Text.Contains("crew pay");
        async Task Look(string name)
        {
            await Move(Money().GetGlobalRect().GetCenter());
            await Frames(60); // the tooltip waits a moment
            await Snap(name);
            await Move(screen.View.Size / 2);
        }

        var tip = Money().TooltipText;
        Check(tip.Contains("Income next turn") && tip.Contains("Crew pay") && tip.Contains("Left next turn") && !tip.Contains("can't all be paid") && !Warned(),
            "the money's tooltip shows income, pay and what is left");
        await Look("campaign_money");

        // More vehicles at home than the money carries, as a long war can leave it.
        float money = nation.Money;
        int truck = screen.Sim.Data.Game.Unit("cargo_truck"), trucks = nation.Pool[truck];
        nation.Money = 0;
        nation.Pool[truck] += 2000;
        await ClickNamed("ModeEconomy");
        Check(Money().TooltipText.Contains("At the end of this turn the crews can't all be paid") && Warned(), "and warns before the crews go unpaid");
        await Look("campaign_money_short");
        nation.Money = money;
        nation.Pool[truck] = trucks;
        await ClickNamed("ModeMilitary");
    }

    /// <summary>
    /// The campaign through its interface: the map, a production line, a technology, an agreement and an operation over five
    /// turns, saving and loading, the end of a war and starting another from a battle's menu.
    /// </summary>
    async Task CampaignMap()
    {
        await ThreatsAndChecklist();
        await FirstTurnTour();
        // Its own files, so that the player's campaign is left alone.
        _main.StartCampaign(1);
        await Frames(20);
        var screen = _main.Campaign!;
        var view = screen.View;
        var theater = screen.Sim.Data.Theater;
        var data = screen.Sim.Data;
        int me = screen.Sim.State.PlayerNation;
        NationView Mine() => screen.Sim.View(me);
        Label Text(string name) => (Label)screen.FindChild(name, true, false);
        Check(view.Unfilled.Count == 0, $"every region's shape can be filled ({string.Join(", ", view.Unfilled)})");
        Check(Named("CampaignEndTurn")?.Text == "End turn" && view.Attacks.Count > 0, $"the map shows what can be attacked ({view.Attacks.Count})");
        // Deposits are marked from the start, each clear of the others, with a plus where a mine can go.
        var sites = Enumerable.Range(0, theater.Regions.Count).Where(r => Mine().Deposits(r).Count > 0).ToList();
        var boxes = view.DepositBoxes;
        Check(view.Deposits && sites.Count > 10 && sites.All(boxes.ContainsKey) && boxes.Count == sites.Count, $"the map marks every deposit ({boxes.Count} of {sites.Count})");
        var clash = sites.SelectMany(a => sites.Where(b => b > a && boxes[a].Intersects(boxes[b])), (a, b) => $"{theater.Regions[a].Def.Name} and {theater.Regions[b].Def.Name}").ToList();
        Check(clash.Count == 0, $"and no two marks overlap ({string.Join(", ", clash)})");
        int room = sites.Find(r => Mine().Deposits(r).Any(d => d.Room));
        Check(view._GetTooltip(view.OnScreen(room)).Contains("You can "), $"the tooltip says that a mine can be built in {theater.Regions[room].Def.Name}");
        await ClickNamed("OverlayDeposits");
        await Frames(3);
        Check(!view.Deposits && view.DepositBoxes.Count == 0, "a switch takes the marks away");
        await ClickNamed("OverlayDeposits");
        await Frames(3);
        Check(view.DepositBoxes.Count == sites.Count, "and brings them back");
        await Snap("campaign_map");
        await CrewPayTooltip(screen);
        await MarketSales(screen);
        await DiplomacyScreen(screen);

        int valdoro = theater.Region("valdoro");
        await Move(view.OnScreen(valdoro));
        Check(view.Hovered == valdoro, "the region under the mouse is outlined");
        Check(view._GetTooltip(view.OnScreen(valdoro)).StartsWith("Valdoro"), "and its tooltip names it");
        await Click(view.OnScreen(valdoro));
        await Frames(5);
        Check(view.Selected == valdoro && screen.Place == valdoro && Text("CampaignPlace").Text == "Valdoro", "a click selects it, and the bar shows it");

        var before = view.OnScreen(valdoro);
        for (int i = 0; i < 3; i++) await Click(before, MouseButton.WheelUp);
        Check(view.Zoom > 1.5f && view.OnScreen(valdoro).DistanceTo(before) < 2, $"the wheel zooms about the mouse ({view.Zoom:0.00})");
        var looked = view.Looking;
        await MiddleDrag(before, before + new Vector2(120, 40));
        Check(view.Looking.X < looked.X && view.Looking.Y < looked.Y && view.Selected == valdoro, "dragging with the middle button moves the map");
        await Snap("campaign_zoomed");
        for (int i = 0; i < 6; i++) await Click(view.Size / 2, MouseButton.WheelDown);

        await ClickNamed("Stock_steel");
        Check(Named("Store0") != null, "a stock in the top bar lists the places that hold it");
        await Snap("campaign_stores");
        await Press(Key.Escape);
        foreach (string overlay in new[] { "Supply", "Industry", "Intelligence" })
        {
            await ClickNamed("Overlay" + overlay);
            Check(view.Shown.ToString() == overlay, $"the {overlay.ToLowerInvariant()} overlay is shown");
            await Snap("campaign_overlay_" + overlay.ToLowerInvariant());
        }
        await ClickNamed("OverlayIntelligence");
        Check(view.Shown == Overlay.None, "pressing it again takes it away");

        // A production line at home.
        await ClickNamed("PlaceHome");
        await ClickNamed("ModeEconomy");
        await ProductionAndBar(screen);
        int plant = Array.FindIndex(Mine().FacilitiesOf(CampaignSim.Home), l => l > 0);
        await ClickNamed($"Facility_{data.Game.Buildings[plant].Id}");
        Check(Mine().PriorityOf(CampaignSim.Home, plant) == Priority.High, "pressing a facility changes who is served first");
        await Snap("campaign_economy");
        await ClickNamed("CampaignBuild");
        await Snap("campaign_build");
        await Press(Key.Escape);
        await ClickNamed("ModeMilitary");
        await ClickNamed("CampaignSend");
        await Snap("campaign_send");
        await Press(Key.Escape);
        await ClickNamed("ModeEconomy");

        await WhatIsOrdered(screen);

        // A technology.
        await ClickNamed("ModeResearch");
        await ClickNamed("CampaignTree");
        int tech = Enumerable.Range(0, data.Game.Techs.Count).First(t => Mine().Refusal(new StartResearch { Tech = t }) == null);
        await ClickNamed($"Tech_{data.Game.Techs[tech].Id}");
        Check(Mine().Researching.Contains(tech), $"a technology is chosen in the tree ({data.Game.Techs[tech].Name})");
        await Snap("campaign_tree");
        await Press(Key.Escape);
        await Snap("campaign_research");

        // An operation from a region where one of its forces stands next to the other side.
        await ClickNamed("ModeMilitary");
        int from = Mine().Forces.Select(f => f.Region).Where(r => theater.Regions[r].Neighbors.Any(n => !Mine().IsFriendly(n)))
            .OrderByDescending(Mine().StrengthIn).DefaultIfEmpty(-1).First();
        Check(from >= 0, "a force stands at the front from the start");
        await Click(view.OnScreen(from));
        await Snap("campaign_military");
        var force = Mine().ForcesIn(from).First();
        if (Named("ForceMove") == null) await ClickNamed($"Force{force.Id}");
        Check(Named("ForceMove") != null, "a force shows its orders");
        await ActionsExplained(screen, force);
        await ClickNamed("CampaignOperation");
        int against = theater.Regions[from].Neighbors.First(n => Mine().IsEnemy(n));
        Check(view.Targets.Contains(against), "Attack lights the regions that can be attacked");
        await Snap("campaign_targets");
        await Click(view.OnScreen(against));
        Check(screen.FindChild("OperationChance", true, false) != null, "the operation window forecasts it");
        await Snap("campaign_operation");
        await ChargingForAnOperation(screen, force);
        await BuyForAnOperation(screen);
        int far = Enumerable.Range(0, theater.Regions.Count).First(r => Mine().IsEnemy(r) && !theater.Regions[r].Neighbors.Any(Mine().IsFriendly));
        await Click(view.OnScreen(far));
        await Frames(5);
        Check(Named("CampaignOperation")?.Disabled == true, "a region out of reach can't be attacked");
        await Snap("campaign_far");
        await Click(view.OnScreen(against), MouseButton.Right);
        await Frames(5);
        Check(Named("OperationFight") != null, "a right click on an enemy region opens the attack");
        await ClickNamed("OperationConfirm");
        await Frames(5);
        Check(Mine().Planned != null && Named("CampaignEndTurn")?.Text == "End turn and fight", "it is ordered, and the end of the turn leads into the battle");
        await Snap("campaign_ordered");
        await ClickNamed("CampaignEndTurn");
        await Frames(10);
        if (Named("CampaignConfirm") != null) await ClickNamed("CampaignConfirm");
        await Frames(10);
        await PassNews();

        // The enemy may have come first; that battle is left to the computer.
        for (int k = 0; k < 2 && !screen.Sim.PlayerAttacks && Named("BattleAuto") != null; k++) { await ClickNamed("BattleAuto"); await Frames(10); await PassNews(); }
        Check(Named("BattleFight") != null && screen.Sim.State.Turn == 0, "the turn stops at the battle");
        await Press(Key.Escape);
        await Press(Key.Escape);
        await Frames(5);
        Check(Named("BattleFight") != null, "Esc doesn't lead past it");
        await BattleSupplyRows(screen);
        await Snap("campaign_battle");
        GiveThemAMill();
        await ClickNamed("BattleFight");
        await Frames(30);
        int tanks = Enumerable.Range(0, Sim.State.UnitCount).Count(i => Sim.State.Units[i].Owner == Owners.Player && Sim.State.Units[i].Type == data.Game.Unit("main_battle_tank"));
        Check(_main.Campaign == null && _main.War != null && tanks == force.Units[data.Game.Unit("main_battle_tank")], $"it opens in real time with the forces that were sent ({tanks} tanks)");
        long begun = Sim.State.Tick;
        await Until(() => Sim.State.Tick > begun + 20);
        await Snap("campaign_fighting");
        await Press(Key.F5);
        long saved = Sim.State.Tick;
        await Until(() => Sim.State.Tick > saved + 40);
        await Press(Key.F9);
        await Frames(20);
        Check(_main.War != null && Sim.State.Tick < saved + 40, $"F5 and F9 save and load in the middle of it ({saved}, {Sim.State.Tick})");
        await WreckIndustry();
        await ClickNamed("Retreat");
        await Snap("campaign_retreat");
        await ClickNamed("RetreatConfirm");
        await Until(() => _main.Hud.ResultShown);
        await Frames(5);
        await Snap("campaign_battle_result");
        await ClickNamed("ResultCampaign");
        await Frames(20);
        await PassNews();
        screen = _main.Campaign!;
        view = screen.View;
        if (Named("BattleAuto") != null) { await ClickNamed("BattleAuto"); await Frames(10); await PassNews(); }
        Check(screen.Sim.State.Results.Any(r => r.Played && !r.Captured), "what came of it is brought back to the campaign");
        Check(screen.Sim.State.Turn == 1 && Text("CampaignTurn").Text.StartsWith("Turn 2") && Text("CampaignTurn").Text.Contains("19 March 2035"),
            $"and the turn goes on to its end, two weeks later ({Text("CampaignTurn").Text})");
        Check(Named("ReportWindowClose") != null, "with the turn report");
        await Snap("campaign_report");
        await ReportSections();
        await WreckageRows();
        await Press(Key.Escape);
        await ClickNamed("ModeMilitary");
        await ClickNamed("CampaignResults");
        await Snap("campaign_results");
        await Press(Key.Escape);

        // More turns, taking the agreement the market offers on the way.
        bool agreed = false, asked = false;
        for (int turn = 1; turn < 5; turn++)
        {
            if (!agreed && Mine().Offers.FirstOrDefault(o => o.Unit < 0 && o.Buyer == me && Mine().Refusal(new AcceptOffer { Offer = o.Id }) == null) is { } offer)
            {
                await ClickNamed("ModeEconomy");
                await ClickNamed("CampaignMarket");
                await Snap("campaign_market");
                await ClickNamed($"Accept{offer.Id}");
                agreed = Mine().WaitingFor<AcceptOffer>().Any(o => o.Offer == offer.Id);
                await Press(Key.Escape);
            }
            await ClickNamed("CampaignEndTurn");
            await Frames(10);
            if (Named("CampaignConfirm") != null)
            {
                if (!asked) await Snap("campaign_question");
                asked = true;
                await ClickNamed("CampaignConfirm");
            }
            await Frames(10);
            await PassNews();
            for (int k = 0; k < 3 && Named("BattleAuto") != null; k++) { await ClickNamed("BattleAuto"); await Frames(10); await PassNews(); }
            if (Named("ReportWindowClose") != null || Named("ResultWindowClose") != null) await Press(Key.Escape);
        }
        Check(screen.Sim.State.Turn == 5, $"five turns are played ({screen.Sim.State.Turn})");
        Check(agreed, "an agreement is taken up in the market");
        await Dropdowns(screen);
        await LabInARegion(screen);
        await ClickNamed("ModeEconomy");
        await Supplies(screen);
        await GridOnTheMap(screen);

        // An event's choice, a new force from the reserves, and a force on the march.
        if (Mine().Unanswered.FirstOrDefault() is { } pending)
        {
            await ClickNamed("CampaignReports");
            await Snap("campaign_event");
            await ClickNamed($"Choice{pending.Id}_0");
            Check(!Mine().Unanswered.Any(e => e.Id == pending.Id), "an event is answered in the turn report");
            await Press(Key.Escape);
        }
        await ClickNamed("ModeMilitary");
        var marcher = Mine().Forces.FirstOrDefault(f => Enumerable.Range(0, screen.Sim.State.Regions.Count)
            .Any(r => Mine().Refusal(new MoveForce { Force = f.Id, To = r }) == null));
        Check(marcher != null, "a force has somewhere to go");
        if (marcher != null)
        {
            await Click(view.OnScreen(marcher.Region));
            await ClickNamed("CampaignForm");
            await ClickNamed("UnitsAll");
            await Snap("campaign_form");
            await ClickNamed("UnitsConfirm");
            Check(Mine().WaitingFor<FormForce>().Any(), "a force is formed from the reserves");
            Check(screen.FindChildren("Coming*", "Button", true, false).Any() && Named("CampaignReserves")!.Text.Contains('–'), "and stands beside the forces here as on its way");
            if (Named("ForceMove") == null) await ClickNamed($"Force{marcher.Id}");
            // Splitting and merging show at once.
            int whole = marcher.Units.Sum(), here = Mine().ForcesIn(marcher.Region).Count(), kind = Array.FindIndex(marcher.Units, n => n > 0);
            if (whole > 1)
            {
                await ClickNamed("ForceSplit");
                await ClickNamed($"UnitsUp_{data.Game.Units[kind].Id}");
                await ClickNamed("UnitsConfirm");
                await Frames(5);
                var part = Mine().ForcesIn(marcher.Region).MaxBy(f => f.Id)!;
                Check(Mine().ForcesIn(marcher.Region).Count() == here + 1 && marcher.Units.Sum() + part.Units.Sum() == whole && Named($"Force{part.Id}") != null,
                    $"Split makes a second force beside it at once ({marcher.Units.Sum()} and {part.Units.Sum()})");
                await Snap("campaign_split");
                await ClickNamed("ForceMerge");
                await Frames(5);
                Check(Mine().ForcesIn(marcher.Region).Count() == 1 && marcher.Units.Sum() >= whole, "and Merge joins them again");
            }
            await ClickNamed("ForceMove");
            await Snap("campaign_move");
            await Click(view.OnScreen(view.Targets.First()));
            Check(Mine().Moving(marcher.Id) != null, "and a force is ordered to another region");
            int goal = Enumerable.Range(0, screen.Sim.State.Regions.Count).Last(r => Mine().Refusal(new MoveForce { Force = marcher.Id, To = r }) == null);
            await Click(view.OnScreen(goal), MouseButton.Right);
            Check(Mine().Moving(marcher.Id)?.To == goal, "a right click sends the chosen force there instead");
            await Snap("campaign_moved");
        }

        await Press(Key.F5);
        await ClickNamed("CampaignEndTurn");
        await Frames(10);
        if (Named("CampaignConfirm") != null) await ClickNamed("CampaignConfirm");
        await Frames(10);
        await PassNews();
        await Press(Key.F9);
        await Frames(20);
        screen = _main.Campaign!;
        Check(screen.Sim.State.Turn == 5, $"F5 saves and F9 loads ({screen.Sim.State.Turn})");
        await Press(Key.Escape);
        Check(Named("MenuSave") != null, "Esc opens the menu");
        await Snap("campaign_menu");
        await Press(Key.Escape);

        await EnemyRaid();
        await UndefendedRegion();
        await AnswerAnAttack();
        await WhatWasBuiltStays();
        screen = _main.Campaign!;

        // The end of a war, as a saved one would show it.
        screen.Sim.State.Over = true;
        screen.Sim.State.Winner = me;
        screen.Sim.State.End = WarEnd.KeyRegions;
        _main.SaveCampaign();
        _main.LoadCampaign();
        await Frames(20);
        Check(Named("EndNew") != null, "a finished war shows its account");
        await Snap("campaign_end");

        // And from a battle's menu.
        await ClickNamed("EndSandbox");
        await Frames(30);
        await ClickNamed("MenuCampaign");
        Check(_main.Hud.CampaignWindowOpen && Named("Nation_east") != null && Named("CampaignContinue") != null, "a battle's menu offers a new campaign or the saved one");
        await Snap("campaign_start");
        await ClickNamed("Nation_east");
        await ClickNamed("WarShort");
        await ClickNamed("CampaignLevel_hard");
        await Frames(20);
        Check(_main.Campaign is { } east && east.Sim.Data.Nations[east.Sim.State.PlayerNation].Def.Id == "east" && east.Sim.State.Difficulty == "hard",
            "it starts with the nation and level chosen");
        Check(_main.Campaign!.Sim is { State.ShortWar: true } brief && brief.Victory.LastTurn == brief.Data.Rules.Victory.Short.LastTurn, "and the short war");
        if (Looking) await Terrains();
        if (Looking) await WhatStandsThere();
    }
}
