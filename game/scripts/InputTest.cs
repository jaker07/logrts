using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>
/// Plays through the controls with real input events and checks what they did. Run with --inputtest.
/// Each section starts its own battle, so any of them can run alone: --only=combat+companies.
/// With --inputtest=FOLDER it also saves screenshots there, and plays the extra steps that only exist to be looked at.
/// Rules that don't involve input or the interface belong in the headless simulation tests, not here.
///
/// Adding a check:
/// - Put it in the section that already has the battle it needs. Add a section only for a new area of the
///   interface: its own method that begins with Start(...), listed in Run() and in CLAUDE.md.
/// - A section must not depend on another having run.
/// - Wait with Until, which runs the battle fast; never loop on frames until something happens in the battle.
/// - Set state up through the simulation and use real input only for what is being tested.
/// - Steps that exist to be photographed go behind "if (Looking)", with no checks of their own.
/// - Remove a check once another test covers it.
/// </summary>
public sealed class InputTest
{
    /// <summary>How fast the battle runs while a step waits for something to happen in it.</summary>
    const float WaitSpeed = 8;

    readonly Main _main;
    readonly string _shots, _only;
    int _failed;

    public InputTest(Main main, string shots, string only) { _main = main; _shots = shots; _only = only; }

    /// <summary>Marks the events the test makes, so that they can be told from the real mouse and keyboard.</summary>
    public const int Device = 99;

    BattleSim Sim => _main.Sim;
    bool Looking => _shots != "";

    public async Task Run()
    {
        (string Name, Func<Task> Play)[] sections =
        {
            ("controls", Controls), ("base", Base), ("combat", Combat), ("operation", Operation), ("engineers", Engineers), ("companies", Companies), ("campaign", CampaignMap),
        };
        var wanted = _only.Split(new[] { '+', ',' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (string name in wanted)
            Check(sections.Any(s => s.Name == name), $"'{name}' is a section ({string.Join(", ", sections.Select(s => s.Name))})");
        // Whoever is at the PC may move the mouse meanwhile; a stray movement between a press and its release loses the click.
        _main.GetTree().Root.CallDeferred(Node.MethodName.AddChild, new OwnInputOnly());
        await Frames(30);
        foreach (var (name, play) in sections)
        {
            if (wanted.Length > 0 && !wanted.Contains(name)) continue;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try { await play(); }
            catch (Exception e) { _failed++; GD.Print($"FAIL  exception in {name}: {e}"); }
            GD.Print($"----  {name} took {clock.Elapsed.TotalSeconds:0} s");
        }
        GD.Print(_failed == 0 ? "Input test passed." : $"{_failed} input check(s) failed.");
        _main.GetTree().Quit(_failed == 0 ? 0 : 1);
    }

    /// <summary>
    /// The campaign through its interface: the map, a production line, a technology, an agreement and an operation over five
    /// turns, saving and loading, the end of a war and starting another from a battle's menu.
    /// </summary>
    async Task CampaignMap()
    {
        // Its own files, so that the player's campaign is left alone.
        _main.CampaignPath = "user://inputtest.campaign";
        _main.AutosavePath = "user://inputtest-auto.campaign";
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
        await Snap("campaign_map");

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
        foreach (string overlay in new[] { "Supply", "Resources", "Industry", "Intelligence" })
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
        int tank = data.Game.Unit("main_battle_tank");
        float share = Mine().ShareOf(CampaignSim.Home, tank);
        await ClickNamed("LineUp_main_battle_tank");
        Check(Mine().ShareOf(CampaignSim.Home, tank) == share + 1, "a line can be given more of the plant");
        int plant = Array.FindIndex(Mine().FacilitiesOf(CampaignSim.Home), l => l > 0);
        await ClickNamed($"Facility_{data.Game.Buildings[plant].Id}");
        Check(Mine().PriorityOf(CampaignSim.Home, plant) == Priority.High, "pressing a facility changes who is served first");
        await Snap("campaign_economy");
        await ClickNamed("CampaignBuild");
        await Snap("campaign_build");
        await Press(Key.Escape);
        await ClickNamed("CampaignSend");
        await Snap("campaign_send");
        await Press(Key.Escape);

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
        await ClickNamed("CampaignOperation");
        int against = theater.Regions[from].Neighbors.First(n => Mine().IsEnemy(n));
        Check(view.Targets.Contains(against), "Attack lights the regions that can be attacked");
        await Snap("campaign_targets");
        await Click(view.OnScreen(against));
        Check(screen.FindChild("OperationChance", true, false) != null, "the operation window forecasts it");
        await Snap("campaign_operation");
        await Press(Key.Escape);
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

        // The enemy may have come first; that battle is left to the computer.
        for (int k = 0; k < 2 && !screen.Sim.PlayerAttacks && Named("BattleAuto") != null; k++) { await ClickNamed("BattleAuto"); await Frames(10); }
        Check(Named("BattleFight") != null && screen.Sim.State.Turn == 0, "the turn stops at the battle");
        await Press(Key.Escape);
        await Press(Key.Escape);
        await Frames(5);
        Check(Named("BattleFight") != null, "Esc doesn't lead past it");
        await Snap("campaign_battle");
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
        await ClickNamed("Retreat");
        await Snap("campaign_retreat");
        await ClickNamed("RetreatConfirm");
        await Until(() => _main.Hud.ResultShown);
        await Frames(5);
        await Snap("campaign_battle_result");
        await ClickNamed("ResultCampaign");
        await Frames(20);
        screen = _main.Campaign!;
        view = screen.View;
        if (Named("BattleAuto") != null) { await ClickNamed("BattleAuto"); await Frames(10); }
        Check(screen.Sim.State.Results.Any(r => r.Played && !r.Captured), "what came of it is brought back to the campaign");
        Check(screen.Sim.State.Turn == 1 && Text("CampaignTurn").Text.StartsWith("Turn 2") && Text("CampaignTurn").Text.Contains("19 March 2035"),
            $"and the turn goes on to its end, two weeks later ({Text("CampaignTurn").Text})");
        Check(Named("ReportWindowClose") != null, "with the turn report");
        await Snap("campaign_report");
        await Press(Key.Escape);
        await ClickNamed("ModeMilitary");
        await ClickNamed("CampaignResults");
        await Snap("campaign_results");
        await Press(Key.Escape);

        // More turns, taking the agreement the market offers on the way.
        bool agreed = false, asked = false;
        for (int turn = 1; turn < 5; turn++)
        {
            if (!agreed && Mine().Offers.FirstOrDefault(o => o.Unit < 0 && Mine().Refusal(new AcceptOffer { Offer = o.Id }) == null) is { } offer)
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
            for (int k = 0; k < 3 && Named("BattleAuto") != null; k++) { await ClickNamed("BattleAuto"); await Frames(10); }
            if (Named("ReportWindowClose") != null || Named("ResultWindowClose") != null) await Press(Key.Escape);
        }
        Check(screen.Sim.State.Turn == 5, $"five turns are played ({screen.Sim.State.Turn})");
        Check(agreed, "an agreement is taken up in the market");
        await ClickNamed("ModeEconomy");
        await ClickNamed("CampaignShortages");
        await Snap("campaign_shortages");
        await Press(Key.Escape);

        // An event's choice, a new force from the pool, and a force on the march.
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
            Check(Mine().WaitingFor<FormForce>().Any(), "a force is formed from the pool");
            if (Named("ForceMove") == null) await ClickNamed($"Force{marcher.Id}");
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
        await Press(Key.F9);
        await Frames(20);
        screen = _main.Campaign!;
        Check(screen.Sim.State.Turn == 5, $"F5 saves and F9 loads ({screen.Sim.State.Turn})");
        await Press(Key.Escape);
        Check(Named("MenuSave") != null, "Esc opens the menu");
        await Snap("campaign_menu");
        await Press(Key.Escape);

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
        await Press(Key.Escape);
        await ClickNamed("MenuCampaign");
        Check(_main.Hud.CampaignWindowOpen && Named("Nation_east") != null && Named("CampaignContinue") != null, "a battle's menu offers a new campaign or the saved one");
        await Snap("campaign_start");
        await ClickNamed("Nation_east");
        await ClickNamed("CampaignLevel_hard");
        await Frames(20);
        Check(_main.Campaign is { } east && east.Sim.Data.Nations[east.Sim.State.PlayerNation].Def.Id == "east" && east.Sim.State.Difficulty == "hard",
            "it starts with the nation and level chosen");
    }

    /// <summary>A fresh battle, running at normal speed with the camera on the base.</summary>
    async Task Start(string setup)
    {
        _main.StartSetup(setup);
        _main.Paused = false;
        _main.Speed = 1;
        _main.Rig.Set(420, 0);
        await Frames(20);
    }

    void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "ok  " : "FAIL")}  {what}");
        if (!ok) _failed++;
    }

    /// <summary>Camera, box selection, orders, the fuel warning and active pause.</summary>
    async Task Controls()
    {
        await Start("sandbox");
        var hq = Sim.Hubs[0];

        // Turning and tilting the camera
        var middle = _main.GetViewport().GetVisibleRect().Size / 2;
        float yaw = _main.Rig.Yaw, pitch = _main.Rig.Pitch;
        var focus = _main.Rig.Focus;
        await MiddleDrag(middle, middle + new Vector2(150, 0));
        Check(_main.Rig.Yaw != yaw && Mathf.IsEqualApprox(_main.Rig.Pitch, pitch), "dragging sideways with the middle button turns the camera");
        await MiddleDrag(middle, middle + new Vector2(0, -100));
        Check(_main.Rig.Pitch < pitch - 10, $"dragging up lowers the view ({pitch:0} to {_main.Rig.Pitch:0} degrees)");
        Check(_main.Rig.Focus.IsEqualApprox(focus), "without moving the point it looks at");
        await MiddleDrag(middle, middle + new Vector2(0, -900));
        await MiddleDrag(middle, middle + new Vector2(0, 100));
        Check(_main.Rig.Pitch is > 40 and < 50, $"the tilt stops at its limit and comes straight back ({_main.Rig.Pitch:0} degrees)");
        await MiddleDrag(middle, middle + new Vector2(150, 0), shift: true);
        Check(!_main.Rig.Focus.IsEqualApprox(focus), "Shift and middle drag moves the camera");
        // Put the view back for the steps below.
        await MiddleDrag(middle, middle + new Vector2(0, 50));
        _main.Rig.LookAtPoint(new Vector2(focus.X, focus.Z));
        _main.Rig.Set(420, 0);
        await Frames(5);

        // Selection and movement
        var screen = _main.GetViewport().GetVisibleRect().Size;
        await Drag(new Vector2(screen.X * 0.2f, screen.Y * 0.1f), new Vector2(screen.X * 0.8f, screen.Y * 0.9f));
        Check(_main.Input.Units.Count == 17, $"dragging a box selects the 16 combat units and the command post (got {_main.Input.Units.Count})");
        Check(AudioDirector.Current?.LastLine.EndsWith("_select") == true, $"one of them answers the selection over the radio ('{AudioDirector.Current?.LastLine}')");
        await Click(OnScreen(hq.Center + new System.Numerics.Vector2(-110, 60)), MouseButton.Right);
        Check(Units(UnitMode.Moving) >= 12, $"right-click sends them off ({Units(UnitMode.Moving)} moving)");
        Check(AudioDirector.Current?.LastLine.EndsWith("_move") == true, $"and one acknowledges the order ('{AudioDirector.Current?.LastLine}')");
        await Press(Key.X);
        Check(Units(UnitMode.Moving) == 0, "X stops them");

        // Fuel: with nothing to refill from, low and empty vehicles show bars and a warning.
        int fuel = Sim.Data.Good("fuel");
        float stored = hq.Stock[fuel];
        hq.Stock[fuel] = 0;
        var picked = _main.Input.Units.Select(Sim.UnitIndex).ToList();
        for (int k = 0; k < picked.Count; k++)
            Sim.State.Units[picked[k]].Fuel = Sim.Stats.Units[Sim.State.Units[picked[k]].Type].FuelCapacity * (k < 3 ? 0 : k < 8 ? 0.15f : 0.7f);
        // Some damage too, to show the health bar; nothing in the game causes any yet.
        for (int k = 0; k < picked.Count; k++) Sim.State.Units[picked[k]].Health = k % 4 == 1 ? 0.4f : k % 4 == 2 ? 0.2f : 1;
        await Frames(15);
        Check(_main.Hud.FuelWarning.Contains("out and crawling"), $"empty vehicles raise a warning ('{_main.Hud.FuelWarning}')");
        _main.Rig.Set(220, 0);
        await Snap("fuel");
        _main.Rig.Set(420, 0);
        hq.Stock[fuel] = stored;
        foreach (int i in picked)
        {
            Sim.State.Units[i].Fuel = Sim.Stats.Units[Sim.State.Units[i].Type].FuelCapacity;
            Sim.State.Units[i].Health = 1;
        }
        await Frames(15);
        Check(_main.Hud.FuelWarning == "", "the warning clears once they are fueled");

        // Sound: the window from the menu sets each volume, and the music makes room for a voice.
        var kept = SoundSettings.Names.ToDictionary(n => n, SoundSettings.Get);
        _main.Hud.ToggleMenu();
        await ClickNamed("MenuSound");
        Check(_main.Hud.SoundOpen, "the menu's Sound button opens the sound window");
        async Task SetVolume(string bus, float at)
        {
            var slider = (Control)_main.Hud.FindChild($"Volume{bus}", true, false);
            var rect = slider.GetGlobalRect();
            await Click(new Vector2(rect.Position.X + rect.Size.X * at, rect.GetCenter().Y));
        }
        await Snap("sound");
        await SetVolume(SoundSettings.Music, 0.25f);
        Check(Mathf.Abs(SoundSettings.Get(SoundSettings.Music) - 0.25f) < 0.1f, $"clicking the music slider sets the music volume ({SoundSettings.Get(SoundSettings.Music):0.00})");
        Check(SoundSettings.Get(SoundSettings.Voices) == kept[SoundSettings.Voices], "and leaves the others alone");
        await SetVolume(SoundSettings.Master, 0.02f);
        Check(SoundSettings.Get(SoundSettings.Master) < 0.1f, "the master volume turns everything down");
        await Press(Key.Escape);
        Check(!_main.Hud.SoundOpen, "Esc closes the window");
        foreach (var (bus, share) in kept) SoundSettings.Set(bus, share);
        _main.Hud.ToggleMenu();
        AudioDirector.Current?.Say("main_battle_tank", "select");
        await Frames(30);
        Check(MusicDirector.Current != null && MusicDirector.Current.Ducked < -4, $"the music is turned down while a voice speaks ({MusicDirector.Current?.Ducked:0.0} dB)");
        // Active pause
        await Press(Key.Space);
        long tick = Sim.State.Tick;
        await Click(OnScreen(hq.Center + new System.Numerics.Vector2(-110, -60)), MouseButton.Right);
        await Frames(30);
        Check(_main.Paused && Sim.State.Tick == tick, "Space pauses the simulation");
        Check(Units(UnitMode.Moving) > 0, "orders are accepted while paused");
        await Press(Key.Space);
        await Frames(30);
        Check(Sim.State.Tick > tick, "Space resumes it");
        await Press(Key.Bracketright);
        Check(_main.Speed == 2, "] speeds up");
        await Press(Key.Bracketleft);

        var army = _main.Input.Units.ToList();
        await TruckLoads(hq);
        _main.Input.Select(0);
        _main.Input.Units.UnionWith(army);
        await Frames(10);

        await ModesAndMinimap();
        await OpponentView();
        await Levels();
    }

    /// <summary>A selected truck says what it has aboard, and shows the good above it.</summary>
    async Task TruckLoads(Building hq)
    {
        _main.Paused = true;
        int Put(string type, float offset, string good, float cargo)
        {
            var at = hq.Center + new System.Numerics.Vector2(offset, 70);
            int index = Sim.AddUnit(Sim.Data.Unit(type), Owners.Player, at, 0);
            Sim.State.Units[index].CargoGood = Sim.Data.Good(good);
            Sim.State.Units[index].Cargo = cargo;
            return Sim.State.Units[index].Id;
        }
        string Said(string name) => (_main.Hud.FindChildren(name, "Label", true, false).OfType<Label>().FirstOrDefault(l => l.IsVisibleInTree()))?.Text ?? "";
        async Task Pick(int id)
        {
            _main.Input.Select(0);
            _main.Input.Units.Add(id);
            _main.Hud.Mode = HudMode.Fight;
            await Frames(20);
        }
        int loaded = Put("cargo_truck", -40, "steel", 14), empty = Put("cargo_truck", 0, "steel", 0), tanker = Put("fuel_tanker", 40, "crude_oil", 22);
        _main.Rig.LookAtPoint(new Vector2(hq.Center.X, hq.Center.Y + 70));
        _main.Rig.Set(260, 0);
        await Pick(loaded);
        Check(Said("LoadName") == "Steel" && Said("LoadAmount") == "14/20", $"a selected truck says what it carries ('{Said("LoadName")} {Said("LoadAmount")}')");
        Check(_main.Hud.CargoMarks.SequenceEqual(new[] { (loaded, Sim.Data.Good("steel")) }), "and shows the good's icon above it");
        BarFits("a truck");
        await Snap("truck_loaded");
        await Pick(empty);
        Check(Said("LoadName") == "Empty" && Said("LoadAmount") == "0/20" && _main.Hud.CargoMarks.Count == 0, $"an empty one says so ('{Said("LoadName")} {Said("LoadAmount")}')");
        await Pick(tanker);
        Check(Said("LoadName") == "Crude oil" && Said("LoadAmount") == "22/40", $"a hauling tanker shows its load ('{Said("LoadName")} {Said("LoadAmount")}')");
        BarFits("a hauling tanker");
        await Snap("truck_tanker");
        _main.Rig.Set(420, 0);
        _main.Paused = false;
    }

    /// <summary>The top bar: all bases together, or the base that is selected.</summary>
    async Task TopBarTotals(Building hq, Building depot)
    {
        int steel = Sim.Data.Good("steel");
        var rail = Sim.Hubs.First(h => h.EntryPoint == "south_rail");
        _main.Paused = true;
        bool built = depot.Complete;
        float home = hq.Stock[steel];
        depot.Complete = true;
        depot.Stock[steel] = 30;
        rail.Stock[steel] = 17;
        _main.Input.Select(0);
        await Frames(20);
        string total = $"{home + 30:0}";
        Check(_main.Hud.TopBarPlace == "All bases" && _main.Hud.TopBarAmount(steel) == total, $"with nothing selected the top bar totals the bases ({_main.Hud.TopBarPlace}, {_main.Hud.TopBarAmount(steel)} of {total})");
        string tip = _main.Hud.TopBarTooltip(steel);
        Check(tip.Contains("Headquarters:") && tip.Contains("Forward Operating Base: 30") && tip.IndexOf("entry points") > 0 && tip.IndexOf("South rail: 17") > tip.IndexOf("entry points"),
            $"its tooltip lists each, and the entry points apart ('{tip.Replace("\n", " | ")}')");
        await Snap("topbar_total");
        _main.Input.Select(depot.Id);
        await Frames(20);
        Check(_main.Hud.TopBarPlace == "Forward Operating Base" && _main.Hud.TopBarAmount(steel) == "30", $"a selected base shows its own stock ({_main.Hud.TopBarPlace}, {_main.Hud.TopBarAmount(steel)})");
        await Snap("topbar_base");
        _main.Input.Select(0);
        depot.Complete = built;
        depot.Stock[steel] = rail.Stock[steel] = 0;
        _main.Paused = false;
    }

    /// <summary>A mine's supply line: sending it elsewhere, deleting it and making a new one.</summary>
    async Task MineLine(Building hq, Building depot)
    {
        var map = Sim.Map;
        int mine = Sim.Data.Building("iron_mine");
        _main.Paused = true;
        hq.Stock[Sim.Data.Good("steel")] = 400;
        hq.Stock[Sim.Data.Good("parts")] = 200;
        int spot = map.Nearest(map.Index(map.StartX, map.StartZ), map.Size, i => Sim.CheckPlacement(mine, i % map.Size, i / map.Size, Owners.Player) == null
            && map.DepositGood[i + 1 + map.Size] != 0 && System.Numerics.Vector2.Distance(map.Center(i), hq.Center) > 300);
        Check(spot >= 0 && Sim.PlaceBuilding(mine, spot % map.Size, spot / map.Size, Owners.Player) == null, "a remote mine can be put up");
        var site = Sim.State.Buildings[^1];
        site.Complete = true;
        depot.Complete = true;
        for (int t = 0; t < 10; t++) Sim.Tick();
        var line = Sim.CollectionRoute(site);
        Check(line != null, "it gets a line of its own");
        if (line == null) return;
        var other = line.To == hq.Id ? depot : hq;
        async Task ClickBuilding(Building b)
        {
            _main.Rig.LookAtPoint(new Vector2(b.Center.X, b.Center.Y));
            _main.Rig.Set(420, 0);
            await Frames(10);
            await Click(OnScreen(b.Center));
            await Frames(10);
        }
        _main.Input.SelectRoute(line.Id);
        await Frames(20);
        Check(Named("ChangeDestination") != null && Named("DeleteLine") != null, "a mine's line can be sent elsewhere or deleted");
        BarFits("a mine's line");
        await Snap("line_buttons");
        await ClickNamed("ChangeDestination");
        Check(_main.Input.Tool == Tool.LineTo, "Change destination asks for a base");
        await ClickBuilding(other);
        Check(line.To == other.Id && line.Chosen && _main.Input.Tool == Tool.None, "clicking one sends the line there");
        Check(_main.Input.RouteId == line.Id, "and the line stays selected");
        await Press(Key.Delete);
        Check(!Sim.State.Routes.Contains(line) && site.NoLine && _main.Input.RouteId == 0, "Delete deletes the line");
        await ClickBuilding(site);
        Check(_main.Input.BuildingId == site.Id && Named("MakeLine") != null, "its mine then says it has none, and offers to make one");
        await Snap("mine_no_line");
        await ClickNamed("MakeLine");
        Check(_main.Input.Tool == Tool.RouteTo, "the button asks where to");
        await ClickBuilding(hq);
        line = Sim.CollectionRoute(site);
        Check(line != null && line.To == hq.Id && line.Chosen, "and a click makes the line");
        // The convoy tool, starting at the mine.
        _main.Input.Select(0);
        await Press(Key.C);
        await ClickBuilding(site);
        await ClickBuilding(depot);
        Check(line != null && line.To == depot.Id && !_main.Hud.ListOpen && Sim.State.Routes.Count(r => r.From == site.Id) == 1,
            "the convoy tool from a mine moves its line, with no good to choose");
        _main.Input.Select(0);
        Sim.Demolish(site.Id, Owners.Player);
        _main.Paused = false;
    }

    /// <summary>A row for each fight out of sight, made by hand so that none depends on how a battle goes.</summary>
    async Task FightRows()
    {
        await Start("skirmish");
        _main.Paused = true;
        float world = Sim.Map.WorldSize;
        System.Numerics.Vector2 west = new(world * 0.12f, world * 0.15f), east = new(world * 0.88f, world * 0.85f), middle = new(world * 0.5f, world * 0.5f);
        int tank = Sim.Data.Unit("main_battle_tank");
        BattleEvent Hit(System.Numerics.Vector2 at) => new(BattleEventKind.UnitHit, tank, Owners.Player, at);
        BattleEvent Shot(System.Numerics.Vector2 at) => new(BattleEventKind.Shot, tank, Owners.Player, at, at);
        async Task Look(System.Numerics.Vector2 at)
        {
            _main.Rig.LookAtPoint(new Vector2(at.X, at.Y));
            await Frames(20);
        }
        bool At(System.Numerics.Vector2 p) => new Vector2(_main.Rig.Focus.X, _main.Rig.Focus.Z).DistanceTo(new Vector2(p.X, p.Y)) < 5;
        void Wait(int ticks)
        {
            for (int t = 0; t < ticks; t++) Sim.Tick();
            _main.Alerts.Take(Array.Empty<BattleEvent>());
        }
        await Look(middle);
        _main.Alerts.Take(new[] { Hit(west), Shot(east) });
        _main.Alerts.Take(new[] { Hit(west), Shot(west), Shot(east) });
        Check(_main.Alerts.Fights.Count == 2 && _main.Alerts.Sounds.Count == 2, $"each fight sounds once ({_main.Alerts.Fights.Count} fights, {_main.Alerts.Sounds.Count} sounds)");
        await Frames(20);
        Check(Named("Fight0")?.Text.Contains("under attack") == true && Named("Fight1")?.Text.Contains("firing") == true,
            $"two fights give two rows ('{Named("Fight0")?.Text}', '{Named("Fight1")?.Text}')");
        float second = Named("Fight1")?.GlobalPosition.Y ?? 0;
        await Snap("fights");
        await Look(west);
        Check(Named("Fight0") == null && Named("Fight1")?.GlobalPosition.Y == second, "one on screen hides, and the other keeps its place");
        await Look(middle);
        Check(Named("Fight0") != null, "it comes back when the camera leaves");
        await ClickNamed("Fight1");
        Check(At(east), "a click on a row goes to its fight");
        await Look(middle);
        await Press(Key.J);
        bool first = At(west);
        await Frames(20);
        await Press(Key.J);
        Check(first ? At(east) : At(west), "J goes from one fight to the next");
        await Look(middle);
        Wait(150);
        _main.Alerts.Take(new[] { Shot(east) });
        Wait(60);
        await Frames(20);
        Check(Named("Fight0") == null && Named("Fight1") != null, "a fight is gone 20 seconds after its last shot");
        Wait(150);
        await Frames(20);
        Check(Named("Fight1") == null && _main.Alerts.Fights.Count == 0, "and so is the other");
        _main.Paused = false;
    }

    /// <summary>Base against base asks how strong the enemy is; the choice starts that battle, and Play again keeps it.</summary>
    async Task Levels()
    {
        await Start("sandbox");
        _main.Hud.ToggleMenu();
        await ClickNamed("MenuBaseAgainstBase");
        Check(_main.Hud.LevelsOpen && Named("LevelEasy") != null && Named("LevelNormal") != null && Named("LevelHard") != null, "Base against base offers Easy, Normal and Hard");
        Check(Named("LevelExact") == null, "the level for tests isn't offered");
        await Snap("levels");
        await Press(Key.Escape);
        Check(!_main.Hud.LevelsOpen && Sim.State.Setup.Id == "sandbox", "Esc closes the window and starts nothing");
        await ClickNamed("MenuBaseAgainstBase");
        await ClickNamed("LevelHard");
        await Frames(10);
        var enemy = Sim.State.Commanders.Single(c => c.Owner == Owners.Enemy);
        Check(!_main.Hud.LevelsOpen && Sim.State.Setup.Id == "base_vs_base" && enemy.Difficulty == "hard", $"choosing Hard starts base against base at Hard ({Sim.State.Setup.Id}, {enemy.Difficulty})");
        // The result tells what the enemy did, and at what level.
        Sim.Commanders[0].Log.Moment("Attacked your forward operating base; withdrew with 3 of 9 vehicles");
        _main.ResultFolder = "user://test_results";
        Sim.Withdraw();
        await Frames(5);
        Check(_main.Hud.ResultShown && _main.Hud.FindChild("EnemyAccount", true, false) is ScrollContainer, "the result lists what the enemy did");
        await Snap("result_enemy");
        await ClickNamed("ResultAgain");
        await Frames(10);
        Check(!_main.Hud.ResultShown && Sim.State.Commanders.Single(c => c.Owner == Owners.Enemy).Difficulty == "hard", "Play again keeps the level");
    }

    /// <summary>F4, the look into the opponent's commander. Takes a battle that has one.</summary>
    async Task OpponentView()
    {
        await Start("base_vs_base");
        await Press(Key.F4);
        Check(_main.CommanderView.Text.Contains("stance Open"), "F4 shows the opponent's commander and names its stance");
        if (Looking)
        {
            // Ten minutes on, run straight through: by then it has a base and convoys to look at.
            for (int tick = 0; tick < 6000; tick++) Sim.Tick();
            var hq = Sim.State.Buildings.First(b => b.Owner == Owners.Enemy && Sim.Def(b).Id == "headquarters");
            _main.Rig.LookAtPoint(new Vector2(hq.Center.X, hq.Center.Y));
            _main.Rig.Set(520, 0);
            await Frames(90);
            await Snap("opponent_view");
            await Press(Key.F4);
            // Eyes of the player's own over the base, for a picture of it without the markers.
            Sim.NoDeaths = true;
            int recon = Sim.Data.Unit("recon_vehicle");
            foreach (var offset in new[] { new System.Numerics.Vector2(-90, -90), new(90, -90), new(-90, 90), new(90, 90), new(0, 0) })
                Sim.AddUnit(recon, Owners.Player, Sim.Map.Center(Sim.Map.Nearest(Sim.Map.CellAt(hq.Center + offset), 20, Sim.Map.Passable)), 0);
            for (int tick = 0; tick < 20; tick++) Sim.Tick();
            await Frames(90);
            await Snap("opponent_base");
            await Press(Key.F4);
        }
        await Press(Key.F4);
        Check(_main.CommanderView.Text == "", "and F4 again puts it away");
    }

    /// <summary>The bar's two modes, how they follow what is selected, and the minimap. The army is still selected.</summary>
    async Task ModesAndMinimap()
    {
        var hud = _main.Hud;
        Check(hud.Mode == HudMode.Fight && Named("AttackMove") != null && Named("ToolRoad") == null, "selecting the army puts the bar in fight mode");
        await Snap("fight_mixed");
        await Press(Key.Tab);
        Check(hud.Mode == HudMode.Build && Named("ToolRoad") != null && Named("AttackMove") == null, "Tab switches to build mode");
        Check(_main.Input.Units.Count > 0, "and keeps the selection");
        await ClickNamed("Category_arms");
        await Frames(15);
        Check(Named("Build_vehicle_plant") != null && Named("Build_depot") == null, "a build group shows its own buildings only");
        await Snap("build_arms");
        await ClickNamed("Category_arms");
        await Frames(15);
        Check(Named("Build_vehicle_plant") != null, "pressing the open group again leaves it open");
        foreach (string group in new[] { "materials", "extraction", "base" })
        {
            await ClickNamed("Category_" + group);
            await Frames(15);
            BarFits(group);
            await Snap("build_" + group);
        }
        await ClickNamed("ModeFight");
        Check(hud.Mode == HudMode.Fight, "clicking the switch goes back to fight mode");
        await ClickNamed("Group_main_battle_tank");
        Check(_main.Input.Units.Count > 0 && _main.Input.Units.All(id => Sim.Data.Units[Sim.State.Units[Sim.UnitIndex(id)].Type].Id == "main_battle_tank"), "clicking a kind of vehicle narrows the selection to it");
        await Snap("fight_tanks");

        var map = hud.Minimap.GetGlobalRect();
        float world = Sim.Map.WorldSize;
        var focus = _main.Rig.Focus;
        Vector2 OnMap(Vector2 p) => map.Position + p / world * map.Size;
        await Press(Key.X);
        await Click(OnMap(new Vector2(focus.X + 120, focus.Z)), MouseButton.Right);
        Check(Units(UnitMode.Moving) > 0 && _main.Rig.Focus.IsEqualApprox(focus), "right-clicking the minimap sends the selection there");
        await Click(OnMap(new Vector2(world * 0.5f, world * 0.5f)));
        Check(new Vector2(_main.Rig.Focus.X, _main.Rig.Focus.Z).DistanceTo(Vector2.One * world / 2) < world / 100, "clicking the minimap moves the camera there");
        await ClickNamed("LayerSupply");
        await ClickNamed("LayerNetwork");
        await ClickNamed("LayerDeposits");
        Check(_main.Overlay.Visible && _main.Network.Pinned && !hud.Minimap.Deposits, "the buttons beside it switch the overlays");
        await ClickNamed("LayerDeposits");
        await Snap("overlays");
    }

    void BarFits(string showing)
    {
        var bar = ((Control)_main.Hud.FindChild("Bar", true, false)).GetGlobalRect();
        Check(bar.Size.X <= Hud.BarWidth + 1 && bar.Size.Y <= Hud.BarHeight + 1, $"the bar keeps its size with {showing} in it ({bar.Size})");
    }

    /// <summary>Where a good is stored, and the question before a demolition. The site is gone afterwards.</summary>
    async Task StoresAndDemolition(Building hq, Building site)
    {
        await ClickNamed("Good_steel");
        await Frames(15);
        Check(_main.Hud.OpenGood == Sim.Data.Good("steel") && Named($"Store{hq.Id}") != null, "clicking a material lists the buildings that hold it");
        await Snap("stores");
        int steel = Sim.Data.Good("steel");
        Check(BattleSim.Minimum(hq, steel) == 0, "a minimum starts at zero");
        await ClickNamed($"MinUp{hq.Id}");
        Check(BattleSim.Minimum(hq, steel) == 10 && Named($"Store{hq.Id}") != null, "plus raises the minimum and keeps the list open");
        await ClickNamed($"MinDown{hq.Id}");
        await ClickNamed($"MinDown{hq.Id}");
        Check(BattleSim.Minimum(hq, steel) == 0, "minus doesn't go below zero");
        await Frames(15);
        var edit = _main.Hud.FindChild($"MinEdit{hq.Id}", true, false) as LineEdit;
        Check(edit != null && edit.IsVisibleInTree(), "there is a number to type the minimum in");
        if (edit != null) await Click(edit.GetGlobalRect().GetCenter());
        // The test's key events carry no characters, so the digits are put in directly; Enter is a real press.
        if (edit != null) { Check(edit.HasFocus(), "clicking the number gives it the keys"); edit.Text = "42"; }
        int seen = 0;
        if (edit != null) edit.GuiInput += _ => seen++;
        foreach (bool down in new[] { true, false })
        {
            Godot.Input.ParseInputEvent(new InputEventKey { Device = Device, Keycode = Key.Enter, PhysicalKeycode = Key.Enter, KeyLabel = Key.Enter, Unicode = 13, Pressed = down });
            await Frames(2);
        }
        Check(BattleSim.Minimum(hq, steel) == 42 && _main.Hud.OpenGood == steel, $"a typed minimum is kept, and the list stays open (seen {seen}, min {BattleSim.Minimum(hq, steel)}, open {_main.Hud.OpenGood}, text {edit?.Text})");
        Sim.SetMinimum(hq.Id, steel, 0, Owners.Player);
        _main.Rig.LookAtPoint(new Vector2(300, 300));
        await ClickNamed($"Store{hq.Id}");
        Check(new Vector2(_main.Rig.Focus.X, _main.Rig.Focus.Z).DistanceTo(new Vector2(hq.Center.X, hq.Center.Y)) < 5 && _main.Hud.OpenGood < 0, "choosing one goes there and closes the list");
        await ClickNamed("Good_fuel");
        Check(_main.Hud.OpenGood >= 0, "another material opens its own list");
        await Press(Key.Escape);
        Check(_main.Hud.OpenGood < 0, "Esc closes the list");

        _main.Input.Select(site.Id);
        await Press(Key.Delete);
        await Frames(15);
        Check(_main.Hud.DemolishAsked == site.Id && Sim.FindBuilding(site.Id) != null, "Delete asks before demolishing");
        await Snap("demolish_site");
        await ClickNamed("DemolishCancel");
        Check(_main.Hud.DemolishAsked == 0 && Sim.FindBuilding(site.Id) != null, "Cancel keeps the building");
        await ClickNamed("Demolish");
        await ClickNamed("DemolishConfirm");
        Check(Sim.FindBuilding(site.Id) == null && _main.Input.BuildingId == 0, "confirming demolishes it");
    }

    /// <summary>Building, roads and convoy routes by mouse, then saving, loading and the menu.</summary>
    /// <summary>Clicking a deposit says what it is and what is left in it.</summary>
    async Task Deposits(Building hq)
    {
        int iron = Sim.Data.Good("iron_ore");
        // The nearest iron out of the headquarters' reach, where nothing else is in the way of the click.
        var deposit = Enumerable.Range(0, Sim.Map.DepositGood.Length).Where(c => Sim.Map.DepositGood[c] == iron + 1).Select(c => Sim.DepositAt(c)!)
            .Where(d => d.Base == null).MinBy(d => System.Numerics.Vector2.Distance(d.Center, hq.Center))!;
        _main.Rig.LookAtPoint(new Vector2(deposit.Center.X, deposit.Center.Y));
        float height = _main.Rig.Distance;
        _main.Rig.Set(300, 0);
        await Frames(10);
        await Click(OnScreen(deposit.Center));
        await Frames(15);
        string Left() => (_main.Hud.FindChild("DepositLeft", true, false) as Label)?.Text ?? "";
        Check(_main.Input.DepositCell >= 0 && Left().StartsWith($"{9000:N0} left"), $"clicking a deposit says what is left in it ('{Left()}')");
        await Snap("deposit");
        await Press(Key.Escape);
        await Frames(15);
        Check(_main.Input.DepositCell < 0 && Left() == "", "Esc clears it");
        _main.Rig.Set(height, 0);
        _main.Rig.LookAtPoint(new Vector2(hq.Center.X, hq.Center.Y));
        await Frames(10);
    }

    async Task Base()
    {
        await Start("sandbox");
        var map = Sim.Map;
        var hq = Sim.Hubs[0];

        await Deposits(hq);

        // Building from the panel
        int shop = Sim.Data.Building("machine_shop");
        int spot = map.Nearest(map.Index(map.StartX - 6, map.StartZ - 4), 14, i => Sim.CheckPlacement(shop, i % map.Size, i / map.Size, Owners.Player) == null);
        int before = Sim.State.Buildings.Count;
        await ClickNamed("Category_materials");
        await ClickNamed("Build_machine_shop");
        Check(_main.Input.Tool == Tool.Build, "the build button starts placement");
        await Click(OnScreen(hq.Center));
        Check(Sim.State.Buildings.Count == before && _main.Input.Tool == Tool.Build, "placing on top of the headquarters is refused");
        await Click(OnScreen(new System.Numerics.Vector2(spot % map.Size + 1.5f, spot / map.Size + 1.5f) * MapState.CellSize));
        Check(Sim.State.Buildings.Count == before + 1, "clicking a free spot places the building");
        Check(_main.Input.Tool == Tool.None, "placement ends after one building");
        await StoresAndDemolition(hq, Sim.State.Buildings[^1]);
        await RallyPoints(hq);

        // A depot, a road to it, and a convoy route, all by mouse
        int depotType = Sim.Data.Building("depot");
        int depotSpot = map.Nearest(map.Index(map.StartX + 26, map.StartZ), 40, i => Sim.CheckPlacement(depotType, i % map.Size, i / map.Size, Owners.Player) == null);
        _main.Rig.LookAtPoint(new Vector2((map.StartX + depotSpot % map.Size) / 2f, (map.StartZ + depotSpot / map.Size) / 2f) * MapState.CellSize);
        _main.Rig.Set(700, 0);
        await Frames(5);
        await ClickNamed("Category_base");
        await ClickNamed("Build_depot");
        await Click(OnScreen(new System.Numerics.Vector2(depotSpot % map.Size + 1.5f, depotSpot / map.Size + 1.5f) * MapState.CellSize));
        var depot = Sim.State.Buildings[^1];
        await ClickNamed("Build_warehouse");
        await Move(OnScreen(hq.Center + new System.Numerics.Vector2(70, 50)));
        await Snap("placement");
        await Press(Key.Escape);
        Check(depot.Type == depotType, "the depot is placed");
        await Press(Key.R);
        await Click(OnScreen(map.Center(map.Index(map.StartX, map.StartZ + 2))));
        await Click(OnScreen(map.Center(map.Index(depot.X + 1, depot.Z + depot.H))));
        Check(Sim.PlannedRoad(Owners.Player).Count > 0, $"the road tool queues a road ({Sim.PlannedRoad(Owners.Player).Count} cells)");
        await Press(Key.Escape);
        await Click(OnScreen(hq.Center));
        Check(_main.Input.BuildingId == hq.Id, "clicking the headquarters selects it");
        await Snap("range");

        // Ordering a vehicle and taking it back off the queue, then running out of steel.
        await Press(Key.Space);
        int steel = Sim.Data.Good("steel");
        float held = hq.Stock[steel];
        await ClickNamed("Order_engineering_vehicle");
        await Frames(15);
        Check(hq.Queue.Count == 1 && hq.Stock[steel] < held, "ordering a vehicle queues it and takes its steel");
        await ClickNamed("PauseProduction");
        Check(hq.Paused, "the pause button stops production");
        await ClickNamed("PauseProduction");
        Check(!hq.Paused, "pressing it again resumes");
        await Snap("queue");
        await ClickNamed("Queued0");
        await Frames(15);
        Check(hq.Queue.Count == 0 && Mathf.IsEqualApprox(hq.Stock[steel], held), "clicking it in the queue takes it off and gives the steel back");
        hq.Stock[steel] = 0;
        await Frames(15);
        Check(Named("Order_engineering_vehicle")?.Disabled == true, "without steel no vehicle can be ordered");
        await ClickNamed("Category_materials");
        await Frames(15);
        Check(_main.Input.BuildingId == 0 && Named("Build_machine_shop") is { Disabled: true } greyed && greyed.TooltipText.Contains("steel"), "nor a building placed, and its tooltip says why");
        await Snap("no_steel");
        _main.Input.Select(hq.Id);
        hq.Stock[steel] = held;
        await Press(Key.Space);
        await Frames(15);
        await Press(Key.C);
        Check(_main.Input.Tool == Tool.RouteTo, "C starts a route from the selected base");
        await Click(OnScreen(depot.Center));
        await Frames(10);
        Check(_main.Hud.ListOpen && Offered().Count > 1, "the goods are listed to choose from");
        await Snap("new_line_goods");
        await ClickNamed($"Good{Offered()[0]}");
        Check(Sim.State.Routes.Count == 1 && Sim.State.Routes[0].To == depot.Id, "choosing a good creates the route");
        // From an entry point, only what home sends there is offered.
        var rail = Sim.Hubs.First(h => h.EntryPoint == "south_rail");
        var arriving = Sim.Arrivals(rail).Select(a => a.Good).ToHashSet();
        _main.Input.Select(rail.Id);
        await Press(Key.C);
        await Click(OnScreen(hq.Center));
        await Frames(10);
        var offered = Offered();
        Check(_main.Hud.ListOpen && offered.Count > 0 && offered.All(g => arriving.Contains(g) || rail.Stock[g] >= 1),
            $"a route from the rail entry offers only what arrives there ({offered.Count} goods offered)");
        await Snap("entry_goods");
        await Press(Key.Escape);
        Check(!_main.Hud.ListOpen && _main.Input.Tool == Tool.RouteTo, "Esc closes the list first");
        _main.Input.SetTool(Tool.None);
        // A line whose trucks gave up for want of anything to load is shown at the top.
        int parts = Sim.Data.Good("parts");
        rail.Stock[parts] = 0;
        Sim.CreateRoute(rail.Id, hq.Id, parts, 0, Owners.Player);
        var dry = Sim.State.Routes[^1];
        dry.Status = RouteStatus.OriginEmpty;
        await Frames(15);
        Check(Named("WarnRoute") is { Visible: true } warn && warn.TooltipText.Contains("Nothing to load"), "a line with nothing to load is warned of");
        await Snap("route_warning");
        Sim.DeleteRoute(dry.Id, Owners.Player);

        await TopBarTotals(hq, depot);

        if (Looking)
        {
            await Until(() => Sim.State.Routes.Sum(r => r.Delivered) >= 40);
            await Snap("convoys");
        }

        // Save and load. Uses its own file so a player's quicksave is never touched.
        _main.SavePath = "user://inputtest.battle";
        await Press(Key.Space);
        await Press(Key.F5);
        long saved = Sim.State.Tick;
        await Press(Key.Space);
        await Frames(60);
        await Press(Key.Space);
        Check(Sim.State.Tick > saved, "the battle went on after saving");
        await Press(Key.F9);
        await Frames(5);
        Check(Sim.State.Tick == saved && Sim.State.Routes.Count == 1, "loading returns to the saved moment");
        DirAccess.RemoveAbsolute(_main.SavePath);
        // The game was paused to make that check, and loading leaves it paused.
        await Press(Key.Space);
        Check(!_main.Paused, "Space resumes the loaded battle");

        await Press(Key.Escape);
        await Frames(5);
        await ClickButton("Resume");

        await ConvoyDesign();
        await MineLine(hq, depot);
        await RepairDepot(hq);
        if (!Looking) return;
        await VehiclePlant();
        await RemoteMine();
    }

    /// <summary>A Vehicle Repair Depot: the menu, sending a vehicle with a right click, and its panel while it works.</summary>
    async Task RepairDepot(Building hq)
    {
        var map = Sim.Map;
        int type = Sim.Data.Building("vehicle_repair_depot"), size = map.Size;
        foreach (string good in new[] { "steel", "parts" }) hq.Stock[Sim.Data.Good(good)] = 400;
        string Said(string name) => (_main.Hud.FindChild(name, true, false) as Label)?.Text ?? "";
        bool Shows(string text) => _main.Hud.FindChildren("*", "Label", true, false).OfType<Label>().Any(l => l.IsVisibleInTree() && l.Text == text);

        _main.Input.Select(0);
        _main.Paused = true;
        await ClickNamed("Category_base");
        await ClickNamed("Build_vehicle_repair_depot");
        Check(_main.Input.Tool == Tool.Build && _main.Input.BuildType == type, "the depot is in the base group of the build menu");
        BarFits("the base group of the build menu");
        await Snap("depot_menu");
        await Press(Key.Escape);

        int spot = map.Nearest(map.Index(map.StartX - 10, map.StartZ + 8), 30, i => Sim.CheckPlacement(type, i % size, i / size, Owners.Player) == null);
        Sim.PlaceBuilding(type, spot % size, spot / size, Owners.Player);
        var depot = Sim.State.Buildings[^1];
        (depot.Complete, depot.Progress) = (true, 1);

        // Two damaged tanks beside it, and a recon vehicle farther off than it would come from by itself.
        int Damaged(string unit, float health, System.Numerics.Vector2 at)
        {
            int i = Sim.AddUnit(Sim.Data.Unit(unit), Owners.Player, map.Center(map.Nearest(map.CellAt(at), 12, map.Passable)), 0);
            Sim.State.Units[i].Health = health;
            return Sim.State.Units[i].Id;
        }
        // On the headquarters' side of it, so that they are within the base's reach.
        var homeward = System.Numerics.Vector2.Normalize(hq.Center - depot.Center);
        var aside = new System.Numerics.Vector2(-homeward.Y, homeward.X);
        var tanks = new[] { Damaged("main_battle_tank", 0.3f, depot.Center + homeward * 30 + aside * 10), Damaged("main_battle_tank", 0.4f, depot.Center + homeward * 30 - aside * 10) };
        int recon = Damaged("recon_vehicle", 0.5f, hq.Center + new System.Numerics.Vector2(0, hq.H * MapState.CellSize + 130));
        Unit It(int id) => Sim.State.Units[Sim.UnitIndex(id)];
        _main.Paused = false;
        await Until(() => tanks.All(id => It(id).ArrivedAt > 0));
        _main.Paused = true;
        Check(tanks.All(id => It(id).RepairAt == depot.Id) && It(recon).RepairAt == 0, "idle damaged vehicles in the base's reach come by themselves");

        _main.Input.SelectUnit(recon);
        _main.Rig.LookAtPoint(new Vector2((depot.Center.X + It(recon).Pos.X) / 2, (depot.Center.Y + It(recon).Pos.Y) / 2));
        _main.Rig.Set(520, 0);
        await Frames(10);
        await Click(OnScreen(depot.Center), MouseButton.Right);
        Check(It(recon).RepairAt == depot.Id, $"a right click on the depot sends a damaged vehicle to it ('{_main.Hud.MessageText}')");
        await Frames(20);
        Check(Shows("1 for repair"), "and the selection says it is going to be repaired");

        _main.Paused = false;
        await Until(() => It(recon).ArrivedAt > 0);
        _main.Paused = true;
        _main.Input.Select(0);
        _main.Rig.LookAtPoint(new Vector2(depot.Center.X, depot.Center.Y));
        _main.Rig.Set(170, 0);
        await Frames(10);
        await Click(OnScreen(depot.Center));
        await Frames(20);
        Check(_main.Input.BuildingId == depot.Id && Shows("Repairing 2 vehicles") && Said("RepairQueue") == "1 waiting"
            && Said("BayHealth0") == $"{It(tanks[0]).Health * 100:0}%" && Said("Depot_steel").EndsWith("/60") && Said("Depot_parts").EndsWith("/40"),
            $"the depot's panel shows its two bays, who waits and its stock ({Said("BayHealth0")}, {Said("BayHealth1")}, {Said("RepairQueue")}, {Said("Depot_steel")} {Said("Depot_parts")})");
        BarFits("a repair depot");
        await Snap("depot_working");
        await ClickNamed("Bay0");
        Check(_main.Input.Units.SetEquals(new[] { tanks[0] }), "a press on a bay selects the vehicle in it");
        await Frames(20);
        await Snap("depot_vehicle");

        // The base keeps its parts to itself, and the depot's own are gone.
        int parts = Sim.Data.Good("parts");
        Sim.SetMinimum(hq.Id, parts, 100000, Owners.Player);
        depot.Stock[parts] = 0;
        Sim.State.Units[Sim.UnitIndex(tanks[0])].Health = 0.3f;
        Sim.SendToRepair(new[] { tanks[0] }, depot.Id, Owners.Player);
        _main.Input.Select(0);
        await Click(OnScreen(depot.Center));
        _main.Paused = false;
        await Until(() => depot.Status == BuildingStatus.MissingInputs);
        _main.Paused = true;
        await Frames(20);
        Check(Shows("Waiting for parts"), "without parts it says what it waits for");
        await Snap("depot_waiting");
        Sim.SetMinimum(hq.Id, parts, 0, Owners.Player);
        _main.Paused = false;
    }

    /// <summary>Clicking a supply line on the ground, then designing its convoy and putting one on it.</summary>
    async Task ConvoyDesign()
    {
        var line = Sim.State.Routes[0];
        var middle = _main.Lines.Middle(line.Id) ?? default;
        _main.Rig.LookAtPoint(new Vector2(middle.X, middle.Y));
        _main.Rig.Set(420, 0);
        // Off with the trucks, so that nothing but the line is under the mouse.
        Sim.SetRouteTrucks(line.Id, 0, Owners.Player);
        _main.Input.Select(0);
        await Until(() => Sim.CountTrucks(Owners.Player, u => u.Route == line.Id) == 0);
        await Frames(40);
        await Click(OnScreen(_main.Lines.Middle(line.Id) ?? default));
        await Frames(15);
        Check(_main.Input.RouteId == line.Id, "clicking a supply line selects it");
        await ClickNamed("AddVehicle");
        await ClickNamed("Morecargo_truck");
        await ClickNamed("AddVehicle");
        await Snap("vehicle_list");
        await ClickNamed("Moremain_battle_tank");
        int good = line.Good;
        Check(line.Design.Count == 2 && line.Max == 0, $"the + lists vehicles to add, and no maximum is set at first ({line.Design.Count})");
        await ClickNamed("RulesOut");
        await ClickNamed($"MaxUp{good}");
        Check(line.Max == 10, "plus sets a maximum for the destination");
        await ClickNamed($"MaxDown{good}");
        Check(line.Max == 0 && _main.Input.RouteId == line.Id && _main.Hud.ListOpen, "minus takes it off again, and the list stays open");
        await Press(Key.Escape);
        Check(!_main.Hud.ListOpen && _main.Input.RouteId == line.Id, "Esc closes it and leaves the line selected");
        await ClickNamed("MoreConvoys");
        Check(line.Convoys.Count == 2, "plus puts another convoy on the line");
        await ClickNamed("FewerConvoys");
        Check(line.Design.Count == 2 && line.Convoys.Count == 1 && Sim.ConvoyMembers(line, line.Convoys[0]).Count == 2,
            $"the panel designs a convoy and puts it on the line ({line.Design.Count} vehicles, {line.Convoys.Count} convoys)");
        BarFits("a convoy");
        await Snap("convoy_panel");
        // The convoy tool used the other way round gives the same line a load to bring back.
        Building near = Sim.FindBuilding(line.From)!, far = Sim.FindBuilding(line.To)!;
        int copper = Sim.Data.Good("copper"), lines = Sim.State.Routes.Count;
        far.Stock[copper] = 90;
        _main.Input.Select(far.Id);
        await Press(Key.C);
        await Click(OnScreen(near.Center));
        await ClickNamed($"Good{copper}");
        await Frames(10);
        Check(Sim.State.Routes.Count == lines && line.TwoWay && line.IsBack(copper), "a route back along a line becomes its load for the way back");
        _main.Input.SelectRoute(line.Id);
        await Frames(15);
        // A second truck, given another load there: two goods out and one back.
        int parts = Sim.Data.Good("parts"), truck = Sim.Data.Unit("cargo_truck");
        await ClickNamed("AddVehicle");
        await ClickNamed("Morecargo_truck");
        await ClickNamed("Out1");
        await Snap("load_list");
        await ClickNamed($"Good{parts}");
        Check(line.Places[1].Out == parts && line.Places[0].Out == good && line.Goods.Count == 3 && !_main.Hud.ListOpen,
            "a vehicle's load is chosen from a list: two goods out and one back");
        await ClickNamed("RulesOut");
        await ClickNamed($"Wait{parts}");
        Check(line.WaitsUntilFull(parts) && !line.WaitsUntilFull(good), "\"wait until full\" is switched on for one good");
        await Snap("rules_list");
        await ClickNamed("RulesOut");
        Check(!_main.Hud.ListOpen, "pressing what opened a list closes it");
        await ClickNamed("Back1");
        await ClickNamed("GoodNone");
        Check(line.Places[1].Back < 0 && line.Places[0].Back == copper, "one vehicle can be told to bring nothing back");
        await ClickNamed("Drop1");
        Check(line.Places.Count == 2 && line.Places.All(p => p.Out != parts) && Sim.State.Units.Take(Sim.State.UnitCount).Count(u => u.Route == line.Id && u.Type == truck && u.Place >= 0) <= 1,
            "its cross takes that truck out of the convoy");
        await Frames(15);
        BarFits("a line with loads both ways");
        await Snap("convoy_two_way");
        // The most a convoy has.
        Sim.SetDesign(line.Id, Sim.Data.Unit("main_battle_tank"), 6, Owners.Player);
        await Frames(15);
        Check(line.Places.Count == BattleSim.ConvoyLimit && Named("Drop6") != null && Named("AddVehicle") is { Disabled: true }, "seven vehicles fill the convoy");
        BarFits("a convoy of seven");
        await Snap("convoy_seven");
        Sim.SetDesign(line.Id, Sim.Data.Unit("main_battle_tank"), 1, Owners.Player);
        await Frames(15);
        if (!Looking) return;
        // With every other tank spoken for, losing the escort leaves the line short.
        var tank = Sim.Data.Unit("main_battle_tank");
        for (int i = 0; i < Sim.State.UnitCount; i++)
            if (Sim.State.Units[i].Type == tank && Sim.State.Units[i].Route == 0) Sim.State.Units[i].Company = 1;
        foreach (int id in Sim.ConvoyMembers(line, line.Convoys[0]))
            if (Sim.UnitIndex(id) is >= 0 and var i && Sim.State.Units[i].Type == tank) Sim.State.Units[i].Health = 0;
        await Frames(90);
        await Snap("convoy_short");
    }

    /// <summary>The goods an open list offers, as they stand in it.</summary>
    List<int> Offered() => _main.Hud.FindChildren("Good*", "Button", true, false).OfType<Button>().Where(b => b.IsVisibleInTree())
        .Select(b => int.TryParse(b.Name.ToString()[4..], out int good) ? good : -1).Where(good => good >= 0).ToList();

    Button? Named(string name) => ((Node?)_main.Campaign ?? _main.Hud).FindChildren(name, "Button", true, false).OfType<Button>().FirstOrDefault(b => b.IsVisibleInTree());

    async Task ClickNamed(string name)
    {
        await Frames(15);
        if (Named(name) is not { } button) { Check(false, $"there is a visible button {name}"); return; }
        await Click(button.GetGlobalRect().GetCenter());
    }

    /// <summary>The company out in the field with its convoy on the way to it, to be photographed.</summary>
    async Task CompanyRun(ConvoyRoute line)
    {
        var home = Sim.FindBuilding(line.From)!.Center;
        var members = Sim.CompanyMembers(line.Company, Owners.Player).Select(Sim.UnitIndex).Where(i => Sim.State.Units[i].Route == 0).ToList();
        for (int k = 0; k < members.Count; k++)
        {
            ref var u = ref Sim.State.Units[members[k]];
            var at = Sim.Map.Center(Sim.Map.Nearest(Sim.Map.CellAt(home + new System.Numerics.Vector2(250 + k % 4 * 20, 110 + k / 4 * 20)), 20, Sim.Map.Passable));
            u.Pos = u.PrevPos = at;
            u.Mode = UnitMode.Idle;
            u.Fuel *= 0.3f;
        }
        _main.Paused = false;
        await Until(() => line.Convoys[0].Phase == ConvoyPhase.Out);
        await Frames(240);
        _main.Rig.LookAtPoint(new Vector2(home.X + 140, home.Y + 60));
        _main.Rig.Set(560, 0);
        await Frames(10);
        await Snap("company_line");
        _main.Paused = true;
    }

    /// <summary>The headquarters' rally point, by right click, with its button and on the minimap.</summary>
    async Task RallyPoints(Building hq)
    {
        bool paused = _main.Paused;
        _main.Paused = true;
        var map = Sim.Map;
        int Of(string type) => Sim.State.Units.Take(Sim.State.UnitCount).First(u => u.Owner == Owners.Player && u.Type == Sim.Data.Unit(type)).Id;
        System.Numerics.Vector2 Place(int id) => Sim.State.Units[Sim.UnitIndex(id)].Pos;
        int lead = Of("main_battle_tank");
        Sim.FormCompany(3, new[] { lead }, Owners.Player);
        // Open ground with nobody on it, near enough to be on screen with the headquarters.
        int spot = map.Nearest(map.CellAt(hq.Center + new System.Numerics.Vector2(30, 90)), 20, c => map.Passable(c) && map.Occupant[c] == 0
            && Enumerable.Range(0, Sim.State.UnitCount).All(i => System.Numerics.Vector2.Distance(Sim.State.Units[i].Pos, map.Center(c)) > 25));
        var ground = map.Center(spot);
        async Task Look(System.Numerics.Vector2 at)
        {
            var middle = (hq.Center + at) / 2;
            _main.Rig.LookAtPoint(new Vector2(middle.X, middle.Y));
            _main.Rig.Set(300, 0);
            await Frames(5);
        }
        await Look(ground);
        _main.Input.Select(hq.Id);
        _main.Hud.Mode = HudMode.Build;
        await Frames(20);
        await Click(OnScreen(ground), MouseButton.Right);
        await Frames(5);
        Check(hq.Rally is { Unit: 0 } r && System.Numerics.Vector2.Distance(r.At, ground) < 8, "right-clicking the map with the headquarters selected sets its rally point");
        Check(_main.Input.BuildingId == hq.Id && _main.Rally.Visible && _main.Rally.Text == "", "the headquarters stays selected, and its rally point is shown");
        BarFits("a headquarters with a rally point");
        await Snap("rally_place");
        await Click(OnScreen(hq.Center), MouseButton.Right);
        await Frames(2);
        Check(hq.Rally == null && !_main.Rally.Visible, "right-clicking the building takes it away");

        // The button, onto a company's vehicle.
        await Look(Place(lead));
        await ClickNamed("RallyPoint");
        Check(_main.Input.Tool == Tool.Rally, "the flag starts placing it");
        _main.Input.TestMouse = OnScreen(Place(lead));
        await Frames(3);
        Check(_main.Input.Hint.Contains("company 3"), $"over a vehicle the hint names the company ({_main.Input.Hint})");
        _main.Input.TestMouse = null;
        await Click(OnScreen(Place(lead)));
        await Frames(5);
        Check(hq.Rally is { Company: 3 } u && u.Unit == lead && _main.Input.Tool == Tool.None && _main.Rally.Text == "Company 3", "clicking a vehicle has new ones join its company");
        await Snap("rally_company");
        _main.Input.Select(0);
        await Frames(3);
        Check(!_main.Rally.Visible, "it is shown only with its building selected");
        // With nothing that makes vehicles selected, a right click sets nothing.
        await Click(OnScreen(ground), MouseButton.Right);
        Check(hq.Rally!.Unit == lead, "a right click with nothing selected did something");

        // On the minimap, where it is always a place.
        _main.Input.Select(hq.Id);
        await Frames(3);
        Check(_main.Input.MapOrder(ground, true) && hq.Rally is { Unit: 0 }, "a right click on the minimap sets it too");
        Sim.ClearRally(hq.Id, Owners.Player);
        Sim.Disband(3, Owners.Player);
        _main.Input.Select(0);
        _main.Paused = paused;
    }

    /// <summary>The fullest panel: a vehicle plant with things in its queue, and a tooltip.</summary>
    async Task VehiclePlant()
    {
        var map = Sim.Map;
        int plant = Sim.Data.Building("vehicle_plant");
        var hq = Sim.Hubs[0];
        foreach (string good in new[] { "steel", "parts", "electronics" }) hq.Stock[Sim.Data.Good(good)] = 400;
        int spot = map.Nearest(map.Index(map.StartX, map.StartZ), 20, i => Sim.CheckPlacement(plant, i % map.Size, i / map.Size, Owners.Player) == null);
        Sim.PlaceBuilding(plant, spot % map.Size, spot / map.Size, Owners.Player);
        var site = Sim.State.Buildings[^1];
        site.Complete = true;
        await Frames(30);
        foreach (string id in new[] { "main_battle_tank", "main_battle_tank", "recon_vehicle", "mobile_command_post" }) Sim.QueueUnit(site.Id, Sim.Data.Unit(id), Owners.Player);
        _main.Input.Select(site.Id);
        _main.Hud.Mode = HudMode.Build;
        await Frames(20);
        if (Named("Order_main_battle_tank") is { } order) await Move(order.GetGlobalRect().GetCenter());
        await Frames(60);
        BarFits("a full vehicle plant");
        await Snap("plant");
        _main.Input.AskDemolish(site.Id);
        await Frames(15);
        await Snap("demolish_plant");
        site.Queue.Clear();
        await Frames(15);
        await Snap("demolish_finished");
        _main.Hud.CloseDemolish();
    }

    /// <summary>A mine far from the base with a road to it, to be photographed with its truck on the way.</summary>
    async Task RemoteMine()
    {
        var map = Sim.Map;
        var hq = Sim.Hubs[0];
        int mine = Sim.Data.Building("iron_mine");
        hq.Stock[Sim.Data.Good("steel")] = 400;
        hq.Stock[Sim.Data.Good("parts")] = 200;
        int spot = map.Nearest(map.Index(map.StartX, map.StartZ), map.Size, i => Sim.CheckPlacement(mine, i % map.Size, i / map.Size, Owners.Player) == null
            && map.DepositGood[i + 1 + map.Size] != 0 && System.Numerics.Vector2.Distance(map.Center(i), hq.Center) > 200);
        if (spot < 0 || Sim.PlaceBuilding(mine, spot % map.Size, spot / map.Size, Owners.Player) != null) return;
        var site = Sim.State.Buildings[^1];
        site.Complete = true;
        var road = Sim.PlanRoad(map.Index(map.StartX, map.StartZ + 2), map.Nearest(map.Index(site.X - 1, site.Z + 1), 4, c => map.Occupant[c] == 0 && map.Passable(c)));
        foreach (int c in road ?? Array.Empty<int>()) map.SetRoad(c, RoadKind.Built);
        _main.Terrain.Refresh();
        await Until(() => Enumerable.Range(0, Sim.State.UnitCount).Any(i => Sim.State.Units[i].Route != 0 && Sim.State.Units[i].Cargo > 0));
        await Frames(40);
        await Click(OnScreen(hq.Center + new System.Numerics.Vector2(-90, -60)));
        _main.Rig.LookAtPoint(new Vector2(site.Center.X, site.Center.Y));
        _main.Rig.Set(260, 0);
        await Frames(5);
        await Click(OnScreen(site.Center));
        await Frames(30);
        await Snap("remote");
    }

    /// <summary>Attack-move and attack orders, in the skirmish.</summary>
    async Task Combat()
    {
        await FightRows();
        await Start("skirmish");
        // The score: calm before any contact, urgent once the player is hit again and again.
        var music = MusicDirector.Current;
        Check(music != null && music.Weights[0] > 0.99f, $"before any contact only the calm music plays ({string.Join(", ", music?.Weights ?? Array.Empty<float>())})");
        var hit = new List<BattleEvent> { new(BattleEventKind.UnitHit, 0, Owners.Player, default) };
        for (int s = 0; s < 40; s++) { for (int k = 0; k < 6; k++) _main.Mood.Take(hit); _main.Mood.Advance(1); }
        await Frames(3);
        Check(music != null && music.Weights[0] < 0.01f && music.Weights[2] > 0.5f, $"under sustained attack the urgent music takes over ({string.Join(", ", music?.Weights ?? Array.Empty<float>())})");
        // The army could flatten the enemy depot and win before the checks are done, so make it last.
        foreach (var b in Sim.State.Buildings.Where(b => b.Owner == Owners.Enemy)) b.Health = 1000;
        var screen = _main.GetViewport().GetVisibleRect().Size;
        var enemies = Enumerable.Range(0, Sim.State.UnitCount).Where(i => Sim.State.Units[i].Owner == Owners.Enemy).Select(i => Sim.State.Units[i].Pos).ToList();
        var them = enemies.Aggregate(System.Numerics.Vector2.Zero, (a, b) => a + b) / enemies.Count;
        var home = Sim.Hubs[0].Center;
        var view = (home + them) / 2;
        _main.Rig.LookAtPoint(new Vector2(view.X, view.Y));
        _main.Rig.Set(850, 0);
        await Frames(5);
        await Drag(new Vector2(screen.X * 0.05f, screen.Y * 0.08f), new Vector2(screen.X * 0.95f, screen.Y * 0.95f));
        Check(_main.Input.Units.Count > 0, $"the army is selected ({_main.Input.Units.Count})");
        await Press(Key.F);
        Check(_main.Input.Tool == Tool.AttackMove, "F starts an attack-move");
        // Open ground just beside them: clicking on an enemy would order an attack instead.
        var away = System.Numerics.Vector2.Normalize(them - home);
        await Click(OnScreen(them + new System.Numerics.Vector2(-away.Y, away.X) * 110));
        Check(Enumerable.Range(0, Sim.State.UnitCount).Any(i => Sim.State.Units[i].Order == UnitOrder.AttackMove), "clicking sends them to fight");
        bool Spotted(int i) => Sim.State.Units[i].Owner == Owners.Enemy && Sim.State.Units[i].Spotted;
        await Until(() => Enumerable.Range(0, Sim.State.UnitCount).Any(Spotted));
        int foe = Enumerable.Range(0, Sim.State.UnitCount).FirstOrDefault(Spotted, -1);
        Check(foe >= 0, "an enemy comes into sight");
        if (foe < 0) return;
        await Press(Key.Space);
        _main.Rig.LookAtPoint(new Vector2(Sim.State.Units[foe].Pos.X, Sim.State.Units[foe].Pos.Y));
        await Frames(5);
        await Click(OnScreen(Sim.State.Units[foe].Pos), MouseButton.Right);
        Check(Enumerable.Range(0, Sim.State.UnitCount).Any(i => Sim.State.Units[i].Order == UnitOrder.Attack), "right-clicking an enemy orders an attack");
        Check(AudioDirector.Current?.LastLine.EndsWith("_attack") == true, $"and one of them answers it ('{AudioDirector.Current?.LastLine}')");
        await Press(Key.Space);

        if (Looking)
        {
            // Picture the thick of it: once the enemy has taken a few losses' worth of damage.
            float EnemyHealth() => Enumerable.Range(0, Sim.State.UnitCount).Where(i => Sim.State.Units[i].Owner == Owners.Enemy).Sum(i => Sim.State.Units[i].Health);
            long limit = Sim.State.Tick + 2400; // four minutes of battle
            await Until(() => Sim.State.Tick >= limit || EnemyHealth() <= 8);
            _main.Rig.LookAtPoint(new Vector2(them.X, them.Y));
            _main.Rig.Set(420, 0);
            await Snap("battle");
            // From high up: in sight, seen before and never seen.
            _main.Rig.Set(1000, 0);
            await Snap("fog");
        }
    }

    /// <summary>
    /// One base-against-base battle for several things: hidden enemies and the control network, a drone strike, the
    /// supply view and an attack alert, and finally the battle result.
    /// </summary>
    async Task Operation()
    {
        if (Looking) await HiddenRoad();
        await Start("base_vs_base");
        await NetworkControls();
        await DroneStrike();
        await SupplyAndRaid();
        await EndBattle();
    }

    /// <summary>An enemy road and depot, only to be photographed: before and after a scout has passed.</summary>
    async Task HiddenRoad()
    {
        await Start("base_vs_base");
        var map = Sim.Map;
        var theirs = Sim.Hubs.First(h => h.Owner == Owners.Enemy && h.EntryPoint == null);
        int n = map.Size, from = map.Index(theirs.X + 1, theirs.Z + theirs.H + 1);
        int to = map.Nearest(map.CellAt((theirs.Center * 3 + Sim.Hubs[0].Center) / 4), 20, i => Sim.PlanRoad(from, i, Owners.Enemy) != null);
        foreach (int c in Sim.PlanRoad(from, to, Owners.Enemy)!) map.SetRoad(c, RoadKind.Built);
        var middle = map.Center(Sim.PlanRoad(from, to, Owners.Enemy)![^12]);
        _main.Rig.LookAtPoint(new Vector2(middle.X, middle.Y));
        _main.Rig.Set(500, 0);
        Sim.NoDeaths = true;
        await Frames(20);
        await Snap("enemy_road_unseen");
        Sim.AddUnit(Sim.Data.Unit("recon_vehicle"), Owners.Player, middle, 0);
        long start = Sim.State.Tick;
        await Until(() => Sim.State.Tick >= start + 6);
        int scout = Sim.State.UnitCount - 1;
        Sim.State.Units[scout].Pos = Sim.State.Units[scout].PrevPos = Sim.State.Units[0].Pos;
        await Until(() => Sim.State.Tick >= start + 12);
        await Snap("enemy_road_seen");
    }

    async Task NetworkControls()
    {
        var hq = Sim.Hubs[0];
        int hidden = Enumerable.Range(0, Sim.State.UnitCount).Count(i => !Sim.IsVisible(Sim.State.Units[i]));
        Check(hidden > 0 && Sim.State.Buildings.All(b => b.Owner == Owners.Player || !Sim.IsVisible(b)), $"the enemy starts out of sight ({hidden} units)");
        await Press(Key.N);
        await Frames(5);
        Check(_main.Network.Visible && Sim.Coverage.Count == 2, $"N shows coverage from the headquarters and command post ({Sim.Coverage.Count})");
        await Press(Key.N);

        // Put a robot and a tank well outside coverage, and try to order them home.
        // Away from the enemy as well, or it gets shot before it can be ordered.
        var enemies = Enumerable.Range(0, Sim.State.UnitCount).Where(i => Sim.State.Units[i].Owner == Owners.Enemy).Select(i => Sim.State.Units[i].Pos).ToList();
        float edge = Sim.Map.WorldSize - 60;
        var there = Enumerable.Range(0, 36).Select(k => hq.Center + new System.Numerics.Vector2(MathF.Cos(k * MathF.Tau / 36), MathF.Sin(k * MathF.Tau / 36)) * 640)
            .Where(p => p.X > 60 && p.Y > 60 && p.X < edge && p.Y < edge)
            .Select(p => Sim.Map.Center(Sim.Map.Nearest(Sim.Map.CellAt(p), 30, Sim.Map.Passable)))
            .MaxBy(p => enemies.Min(e => System.Numerics.Vector2.Distance(e, p)));
        int robot = Sim.AddUnit(Sim.Data.Unit("armed_robot"), Owners.Player, there, 0);
        int id = Sim.State.Units[robot].Id;
        await Frames(40);
        _main.Rig.LookAtPoint(new Vector2(there.X, there.Y));
        _main.Rig.Set(300, 0);
        await Frames(5);
        await Click(OnScreen(there));
        Check(_main.Input.Units.Contains(id), "the stranded robot can be selected");
        Check(_main.Network.Visible, "selecting a robot shows coverage");
        await Click(OnScreen(there + new System.Numerics.Vector2(40, 40)), MouseButton.Right);
        Check(Sim.State.Units[Sim.UnitIndex(id)].Mode != UnitMode.Moving, "it takes no orders");
        Check(_main.Hud.FuelWarning.Contains("Out of network"), $"and a warning says why ('{_main.Hud.FuelWarning}')");
        _main.Rig.Set(1100, 0);
        _main.Rig.LookAtPoint(new Vector2((hq.Center.X + there.X) / 2, (hq.Center.Y + there.Y) / 2));
        await Snap("network");
        await Press(Key.Escape); // drop the selection
    }

    /// <summary>Select the launch vehicle, aim with G, and send a salvo.</summary>
    async Task DroneStrike()
    {
        var hq = Sim.Hubs[0];
        // The setup has none; put one beside the headquarters.
        var beside = Sim.Map.Center(Sim.Map.Nearest(Sim.Map.CellAt(hq.Center + new System.Numerics.Vector2(70, 70)), 30, Sim.Map.Passable));
        int launcher = Sim.AddUnit(Sim.Data.Unit("drone_launcher"), Owners.Player, beside, 0);
        int id = Sim.State.Units[launcher].Id;
        var from = Sim.State.Units[launcher].Pos;
        // A target for them, a little way off.
        var inward = System.Numerics.Vector2.Normalize(new System.Numerics.Vector2(Sim.Map.WorldSize / 2) - hq.Center);
        var there = Sim.Map.Center(Sim.Map.Nearest(Sim.Map.CellAt(hq.Center + inward * 380), 30, Sim.Map.Passable));
        for (int k = 0; k < 3; k++) Sim.AddUnit(Sim.Data.Unit("cargo_truck"), Owners.Enemy, there + new System.Numerics.Vector2(k * 14, 0), 0);
        _main.Rig.LookAtPoint(new Vector2(from.X, from.Y));
        _main.Rig.Set(260, 0);
        await Frames(10);
        await Click(OnScreen(from));
        Check(_main.Input.Units.Contains(id), "the launch vehicle can be selected");
        await Press(Key.G);
        Check(_main.Input.Tool == Tool.Strike, "G aims a drone strike");
        _main.Rig.LookAtPoint(new Vector2((from.X + there.X) / 2, (from.Y + there.Y) / 2));
        _main.Rig.Set(850, 0);
        await Frames(5);
        await Move(OnScreen(there));
        await Snap("aim");
        _main.Speed = 1;
        await Click(OnScreen(there));
        await Until(() => Sim.State.Drones.Count >= 4);
        Check(Sim.State.Drones.Count == 4, $"a salvo of four takes off ({Sim.State.Drones.Count})");
        if (!Looking) return;
        long sent = Sim.State.Tick;
        await Until(() => Sim.State.Tick >= sent + 40);
        await Press(Key.Space);
        _main.Rig.Set(420, 0);
        await Snap("drones");
        await Press(Key.Space);
    }

    async Task SupplyAndRaid()
    {
        var hq = Sim.Hubs[0];
        _main.Speed = 1;
        var map = Sim.Map;
        var west = Sim.Hubs.First(h => h.EntryPoint == "west_road");
        int depotType = Sim.Data.Building("depot");
        int spot = map.Nearest(map.Index(map.StartX + 30, map.StartZ), 60, i => Sim.CheckPlacement(depotType, i % map.Size, i / map.Size, Owners.Player) == null);
        Sim.PlaceBuilding(depotType, spot % map.Size, spot / map.Size, Owners.Player);
        var depot = Sim.State.Buildings[^1];
        Sim.BuildRoad(map.Index(map.StartX, map.StartZ + 2), map.Index(depot.X + 1, depot.Z + depot.H), Owners.Player);
        Sim.CreateRoute(west.Id, hq.Id, Sim.Data.Good("steel"), 3, Owners.Player);
        Sim.CreateRoute(hq.Id, depot.Id, Sim.Data.Good("fuel"), 3, Owners.Player);
        // Run ahead a minute, so that the convoys are rolling.
        while (Sim.State.Tick < 600) Sim.Tick();
        await Press(Key.L);
        await Frames(40);
        Check(_main.Overlay.Visible && _main.Overlay.Texts.Any(t => t.StartsWith("Steel")) && _main.Overlay.Texts.Any(t => t.Contains("ammunition")),
            $"L shows routes and depot stock ({string.Join(" | ", _main.Overlay.Texts)})");
        // Enemy vehicles come up beside a truck, and shoot whatever is near.
        var truck = Enumerable.Range(0, Sim.State.UnitCount).First(i => Sim.State.Units[i].Owner == Owners.Player && Sim.Stats.Units[Sim.State.Units[i].Type].IsTruck);
        var beside = Sim.Map.Center(Sim.Map.Nearest(Sim.Map.CellAt(Sim.State.Units[truck].Pos + new System.Numerics.Vector2(40, 40)), 20, Sim.Map.Passable));
        Sim.AddUnit(Sim.Data.Unit("main_battle_tank"), Owners.Enemy, beside, 0);
        Sim.AddUnit(Sim.Data.Unit("armed_robot"), Owners.Enemy, beside + new System.Numerics.Vector2(14, 0), 0);
        _main.Speed = 3;
        await Until(() => _main.Alerts.Fights.Any(f => f.Hit));
        Check(_main.Alerts.Fights.Any(f => f.Hit && f.What == "Convoy"), $"an enemy attack on a convoy raises an alert ({string.Join(", ", _main.Alerts.Fights.Select(f => f.What))})");
        // Let the fight develop for a few seconds before looking.
        long seen = Sim.State.Tick;
        await Until(() => Sim.State.Tick >= seen + 60);
        await Press(Key.Space);
        // Looking well away, so that every fight is out of sight.
        _main.Rig.LookAtPoint(new Vector2(Sim.Map.WorldSize - 100, Sim.Map.WorldSize - 100));
        await Frames(20);
        await Snap("alerts");
        await Press(Key.J);
        Check(_main.Alerts.Fights.Any(f => new Vector2(_main.Rig.Focus.X, _main.Rig.Focus.Z).DistanceTo(new Vector2(f.At.X, f.At.Y)) < 5), "J jumps to the fight");
        _main.Rig.Set(600, 0);
        await Snap("raid");
        _main.Rig.LookAtPoint(new Vector2((hq.Center.X + west.Center.X) / 2, hq.Center.Y));
        _main.Rig.Set(1300, 0);
        await Snap("supply");
        await Press(Key.L);
        await Press(Key.Space);
    }

    async Task EndBattle()
    {
        _main.ResultFolder = "user://test_results";
        Sim.Withdraw();
        await Frames(5);
        Check(_main.Hud.ResultShown, "ending the battle shows the result");
        Check(System.IO.File.Exists(_main.ResultPath) && System.IO.File.ReadAllText(_main.ResultPath).Contains("\"withdrawn\""), "the battle result file is written");
        await Snap("result");
    }

    /// <summary>A road at an angle and a building, put up by engineering vehicles; then the status badges.</summary>
    async Task Engineers()
    {
        await Start("sandbox");
        await Bridge();
        var hq = Sim.Hubs[0];
        var map = Sim.Map;
        int size = map.Size;
        // The two the sandbox starts with: the bridge's one has a job of its own.
        var engineers = Enumerable.Range(0, Sim.State.UnitCount).Where(i => Sim.IsEngineer(Sim.State.Units[i]) && Sim.State.Units[i].BuildJob == 0)
            .Select(i => Sim.State.Units[i].Id).Take(2).ToList();

        int shop = Sim.Data.Building("machine_shop");
        int spot = map.Nearest(map.Index(map.StartX - 8, map.StartZ - 5), 14, i => Sim.CheckPlacement(shop, i % size, i / size, Owners.Player) == null);
        Sim.PlaceBuilding(shop, spot % size, spot / size, Owners.Player);
        var site = Sim.State.Buildings[^1];
        await Until(() => engineers.Any(id => Sim.State.Units[Sim.UnitIndex(id)].BuildJob == site.Id));
        int second = engineers.First(id => Sim.State.Units[Sim.UnitIndex(id)].BuildJob != site.Id);

        // Send the other one to help, by selecting it and right-clicking the site.
        var at = Sim.State.Units[Sim.UnitIndex(second)].Pos;
        _main.Rig.LookAtPoint(new Vector2(at.X, at.Y));
        _main.Rig.Set(220, 0);
        await Frames(5);
        await Click(OnScreen(at));
        Check(_main.Input.Units.SetEquals(new[] { second }), "an engineering vehicle can be selected");
        _main.Rig.LookAtPoint(new Vector2(site.Center.X, site.Center.Y));
        await Frames(5);
        await Click(OnScreen(site.Center), MouseButton.Right);
        Check(Sim.State.Units[Sim.UnitIndex(second)].BuildJob == site.Id, "right-clicking a site sends an engineer to it");

        // A planned road is a job of its own: a right-click sends engineers to it, a click shows it.
        var ahead = hq.Center + new System.Numerics.Vector2(70, 90);
        int begin = map.Nearest(map.CellAt(ahead), 10, i => Sim.PlanRoad(i, i) != null && map.RoadCells[i] == 0);
        int end = map.Nearest(map.CellAt(ahead + new System.Numerics.Vector2(120, 0)), 14, i => Sim.PlanRoad(begin, i) != null && map.RoadCells[i] == 0);
        _main.Paused = true;
        Sim.BuildRoad(begin, end, Owners.Player);
        var road = Sim.Roads(Owners.Player).Single();
        var far = map.Center(road.Queue[^2]);
        _main.Rig.LookAtPoint(new Vector2(far.X, far.Y));
        await Frames(5);
        await Click(OnScreen(far), MouseButton.Right);
        Check(Sim.State.Units[Sim.UnitIndex(second)].BuildJob == road.Id, "right-clicking a planned road sends an engineer to that road");
        _main.Input.Select(0);
        await Click(OnScreen(far));
        await Frames(15);
        string Said(string name) => (_main.Hud.FindChild(name, true, false) as Label)?.Text ?? "";
        Check(_main.Input.RoadId == road.Id, "clicking a planned road selects it");
        Check(Said("RoadLength").EndsWith("m left to lay") && Said("RoadCost").Contains("steel") && Said("RoadCrew").StartsWith("1 engineering vehicle on it"),
            $"and shows its length, cost and engineers ({Said("RoadLength")}; {Said("RoadCost")}; {Said("RoadCrew")})");
        await Snap("road_selected");
        await ClickNamed("CancelRoad");
        await Frames(15);
        Check(!Sim.Roads(Owners.Player).Any() && _main.Input.RoadId == 0, "its button calls it off");
        Sim.BuildRoad(begin, end, Owners.Player);
        await Frames(5);
        await Click(OnScreen(far));
        await Press(Key.Delete);
        await Frames(5);
        Check(!Sim.Roads(Owners.Player).Any(), "and so does the Delete key");
        _main.Paused = false;
        if (Looking) await EngineersAtWork(second, site);
        await Repair(second);
    }

    /// <summary>Only to be looked at: a building and a road going up, then the status badges.</summary>
    async Task EngineersAtWork(int second, Building site)
    {
        var hq = Sim.Hubs[0];
        var map = Sim.Map;
        Sim.AssignBuild(new[] { second }, site.Id, Owners.Player);

        await Until(() => Sim.Builders(site.Id, Owners.Player) == 2);
        await Snap("building");
        await Until(() => site.Complete);

        // A road off at an angle from the base's own.
        var start = hq.Center + new System.Numerics.Vector2(40, -40);
        int from = map.Nearest(map.CellAt(start), 10, i => Sim.PlanRoad(i, i) != null && map.RoadCells[i] == 0);
        int to = map.Nearest(map.CellAt(start + new System.Numerics.Vector2(200, -120)), 14, i => Sim.PlanRoad(from, i) != null && map.RoadCells[i] == 0);
        Sim.BuildRoad(from, to, Owners.Player);
        _main.Rig.LookAtPoint(new Vector2((map.Center(from).X + map.Center(to).X) / 2, (map.Center(from).Y + map.Center(to).Y) / 2));
        _main.Rig.Set(330, 0);
        await Until(() => Sim.PlannedRoad(Owners.Player).Count <= 14);
        await Snap("road_building");
        await Until(() => Sim.PlannedRoad(Owners.Player).Count == 0);
        await Snap("road_built");

        // Badges and bars: low, empty, hurt and badly hurt.
        var tanks = Enumerable.Range(0, Sim.State.UnitCount).Where(i => Sim.Data.Units[Sim.State.Units[i].Type].Id == "main_battle_tank").Take(4).ToList();
        _main.Input.Select(0);
        _main.Paused = true;
        Sim.State.Units[tanks[0]].Fuel *= 0.2f;
        Sim.State.Units[tanks[1]].Fuel = 0;
        Sim.State.Units[tanks[1]].Ammo = 0;
        Sim.State.Units[tanks[2]].Ammo *= 0.2f;
        Sim.State.Units[tanks[3]].Health = 0.3f;
        var middle = tanks.Aggregate(System.Numerics.Vector2.Zero, (sum, i) => sum + Sim.State.Units[i].Pos) / tanks.Count;
        _main.Rig.LookAtPoint(new Vector2(middle.X, middle.Y));
        _main.Rig.Set(170, 0);
        await Frames(5);
        Sim.State.Units[tanks[0]].Health = 0.8f;
        await Frames(3);
        await Snap("badges");
    }

    /// <summary>A damaged building: right-clicked, an engineering vehicle repairs it with the steel it takes on; a headquarters can't be.</summary>
    async Task Repair(int engineer)
    {
        var map = Sim.Map;
        var hq = Sim.Hubs[0];
        int type = Sim.Data.Building("vehicle_plant"), size = map.Size;
        int spot = map.Nearest(map.Index(map.StartX + 9, map.StartZ - 8), 20, i => Sim.CheckPlacement(type, i % size, i / size, Owners.Player, paid: true) == null);
        Sim.PlaceBuilding(type, spot % size, spot / size, Owners.Player);
        var plant = Sim.State.Buildings[^1];
        _main.Paused = true;
        (plant.Complete, plant.Progress, plant.Health) = (true, 1, 0.3f);
        Unit It() => Sim.State.Units[Sim.UnitIndex(engineer)];
        string Said(string name) => (_main.Hud.FindChild(name, true, false) as Label)?.Text ?? "";
        bool Shows(Func<string, bool> text) => _main.Hud.FindChildren("*", "Label", true, false).OfType<Label>().Any(l => l.IsVisibleInTree() && text(l.Text));

        _main.Input.Select(0);
        _main.Input.Units.Add(engineer);
        _main.Rig.LookAtPoint(new Vector2(plant.Center.X, plant.Center.Y));
        _main.Rig.Set(220, 0);
        await Frames(10);
        await Click(OnScreen(plant.Center), MouseButton.Right);
        Check(It() is { Repairing: true } && It().BuildJob == plant.Id, $"right-clicking a damaged building sends an engineer to repair it ('{_main.Hud.MessageText}')");
        // A click on it, so that the bar turns to it.
        async Task SelectEngineer()
        {
            _main.Input.Select(0);
            _main.Rig.LookAtPoint(new Vector2(It().Pos.X, It().Pos.Y));
            await Frames(10);
            await Click(OnScreen(It().Pos));
            await Frames(20);
        }
        await SelectEngineer();
        Check(_main.Input.Units.SetEquals(new[] { engineer }) && Shows(t => t.EndsWith("/20")), "the engineer's panel shows the steel aboard");

        hq.Health = 0.5f;
        _main.Rig.LookAtPoint(new Vector2(hq.Center.X, hq.Center.Y));
        await Frames(10);
        await Click(OnScreen(hq.Center), MouseButton.Right);
        Check(_main.Hud.MessageText == "A headquarters can't be repaired" && It().BuildJob == plant.Id, $"the headquarters is refused, and says why ('{_main.Hud.MessageText}')");
        hq.Health = 1;

        _main.Paused = false;
        await Until(() => plant.Health > 0.55f);
        _main.Paused = true;
        _main.Input.Select(0);
        _main.Rig.LookAtPoint(new Vector2(plant.Center.X, plant.Center.Y));
        _main.Rig.Set(170, 0);
        await Frames(10);
        await Click(OnScreen(plant.Center));
        await Frames(20);
        Check(Said("RepairSteel") == $"{MathF.Ceiling(Sim.RepairCost(plant)):0}" && Shows(t => t == "Being repaired, 1 on it"),
            $"the building's panel shows the steel still needed and who is on it ({Said("RepairSteel")})");
        await Snap("repairing");
        if (Looking)
        {
            await SelectEngineer();
            await Snap("repairing_engineer");
        }
        _main.Paused = false;
        await Until(() => plant.Health >= 1);
        _main.Paused = true;
        _main.Input.Select(0);
    }

    /// <summary>Attack-move onto the bridge near the base, bring it down, and send an engineer to put it back.</summary>
    async Task Bridge()
    {
        var map = Sim.Map;
        var bridge = Sim.State.Bridges.MinBy(b => System.Numerics.Vector2.Distance(Sim.BridgeCenter(b), Sim.Hubs[0].Center));
        var middle = Sim.BridgeCenter(bridge);
        // Dry land near a point, for putting vehicles on.
        System.Numerics.Vector2 Bank(System.Numerics.Vector2 near) => map.Center(map.Nearest(map.CellAt(near), 30, c => map.Passable(c) && map.Deck[c] == 0));
        var toHq = System.Numerics.Vector2.Normalize(Sim.Hubs[0].Center - middle);
        var guns = Enumerable.Range(0, 3).Select(k => Sim.State.Units[Sim.AddUnit(Sim.Data.Unit("main_battle_tank"), Owners.Player,
            Bank(middle + toHq * 90 + new System.Numerics.Vector2(-toHq.Y, toHq.X) * (k - 1) * 20), 0)].Id).ToList();
        _main.Rig.LookAtPoint(new Vector2(middle.X, middle.Y));
        _main.Rig.Set(260, 0);
        await Frames(10);
        await Snap("bridge");

        _main.Input.Select(0);
        _main.Input.Units.UnionWith(guns);
        bool Attacking() => guns.All(id => Sim.State.Units[Sim.UnitIndex(id)].OrderTarget == bridge.Id);
        // The deck is drawn past its last cell, over the bank: a click there means the bridge too.
        var end = bridge.Cells.Where(c => map.RoadCells[c] != 0).Select(map.Center).MaxBy(p => System.Numerics.Vector2.Distance(p, middle));
        await Press(Key.F);
        await Click(OnScreen(end + System.Numerics.Vector2.Normalize(end - middle) * 9));
        Check(Attacking(), "F and a click at the end of a bridge attacks it");
        await Click(OnScreen(middle), MouseButton.Right);
        Check(!Attacking(), "a right click only moves onto it");
        await Press(Key.F);
        _main.Input.MapOrder(middle + new System.Numerics.Vector2(16, 0), right: false);
        Check(Attacking(), "F and a click near a bridge on the minimap attacks it");
        await Click(OnScreen(middle), MouseButton.Right);
        await Press(Key.F);
        _main.Input.TestMouse = OnScreen(middle);
        await Frames(5);
        Check(_main.Input.Hint.Contains("destroy this bridge"), $"aiming at a bridge says what a click does ('{_main.Input.Hint}')");
        await Snap("bridge_aim");
        _main.Input.TestMouse = null;
        await Click(OnScreen(middle));
        Check(Attacking(), "F and a click on a bridge attacks it");
        await Until(() => bridge.Down);
        if (Looking)
        {
            long fell = Sim.State.Tick; // let the smoke clear
            await Until(() => Sim.State.Tick >= fell + 80);
            await Frames(30);
        }
        await Frames(30); // the panels only update a few times a second
        await Snap("bridge_down");
        Check(_main.Hud.AlertText.Contains("Bridge"), $"a fallen bridge raises an alert ('{_main.Hud.AlertText}')");

        int engineer = Sim.State.Units[Sim.AddUnit(Sim.Data.Unit("engineering_vehicle"), Owners.Player, Bank(middle + toHq * 60), 0)].Id;
        _main.Input.Select(0);
        _main.Input.Units.Add(engineer);
        await Frames(5);
        await Click(OnScreen(middle), MouseButton.Right);
        Check(Sim.State.Units[Sim.UnitIndex(engineer)].BuildJob == bridge.Id, "right-clicking a fallen bridge sends an engineer to repair it");
        if (Looking)
        {
            await Until(() => !bridge.Down);
            await Snap("bridge_repaired");
        }
        _main.Input.Select(0);
    }

    async Task Companies()
    {
        await Start("sandbox");
        List<int> Of(string type) => Enumerable.Range(0, Sim.State.UnitCount)
            .Where(i => Sim.State.Units[i].Owner == Owners.Player && Sim.State.Units[i].Type == Sim.Data.Unit(type)).Select(i => Sim.State.Units[i].Id).ToList();
        List<int> Members(int n) => Sim.CompanyMembers(n, Owners.Player);
        var tanks = Of("main_battle_tank");
        var scouts = Of("recon_vehicle");
        var first = tanks.Take(3).Concat(scouts.Take(2)).ToList();
        var middle = first.Aggregate(System.Numerics.Vector2.Zero, (sum, id) => sum + Sim.State.Units[Sim.UnitIndex(id)].Pos) / first.Count;
        _main.Rig.LookAtPoint(new Vector2(middle.X, middle.Y));
        _main.Rig.Set(260, 0);

        _main.Input.Select(0);
        _main.Input.Units.UnionWith(first);
        await Press(Key.Key1, ctrl: true);
        Check(Members(1).Count == 5, "Ctrl+1 makes the selection a company");
        _main.Input.Select(0);
        _main.Input.Units.UnionWith(Of("armed_robot").Take(3));
        _main.Hud.Mode = HudMode.Fight;
        await ClickNamed("NewCompany");
        Check(Members(2).Count == 3, "the open place beside the companies makes the selection the next one");
        await Press(Key.Escape);
        await Press(Key.Key1);
        Check(_main.Input.Units.SetEquals(first), "pressing 1 selects company 1 again");
        await Frames(20);
        Button? Card(int n) => Named($"Company{n}");
        Check(Card(1) != null && Card(2) != null, "each company has a card");
        await ClickNamed("Company2");
        Check(_main.Input.Units.SetEquals(Members(2)), "clicking a card selects its company");
        await Frames(20);
        Check(Named("AddTo1") == null, "no + while a whole company is selected");
        // Into a company that exists, and out of it again, by selection.
        _main.Input.Select(0);
        _main.Input.Units.Add(tanks[3]);
        await Press(Key.Key1, shift: true);
        Check(Members(1).Count == 6 && Members(1).Contains(tanks[3]), "Shift+1 adds the selection to company 1");
        await Frames(20);
        Check(Named("AddTo1") == null && Named("AddTo2") != null, "a card has a + only while the selection could join");
        await Snap("company_add");
        await ClickNamed("AddTo2");
        Check(Members(2).Contains(tanks[3]) && Members(1).Count == 5, "the + on a card moves the selection to that company");
        Check(_main.Input.Units.SetEquals(new[] { tanks[3] }), "and leaves the selection as it was");
        await ClickNamed("LeaveCompany");
        await Frames(20);
        Check(Members(2).Count == 3 && Named("LeaveCompany") == null, "the selection can leave its company");

        _main.Paused = true; // or the headquarters fills them up again
        // Three field maintenance vehicles to spare beside the company, one more than it may have.
        int kit = Sim.Data.Unit("field_maintenance_vehicle");
        var kits = Enumerable.Range(0, 3).Select(k => Beside(kit, middle + new System.Numerics.Vector2(k * 16, 40))).ToList();
        Sim.State.Units[Sim.UnitIndex(tanks[0])].Fuel *= 0.2f;
        Sim.State.Units[Sim.UnitIndex(tanks[1])].Ammo = 0;
        await Frames(30);
        await Snap("cards");

        await ClickNamed("Company1");
        await ClickNamed("Open");
        await Frames(20);
        Check(_main.Hud.OpenCompany == 1, "a selected company's details can be opened");
        await Snap("company");
        int robot = Sim.Data.Unit("armed_robot");
        await ClickNamed($"Add{robot}");
        await Frames(20);
        Check(Members(1).Count == 6 && Members(1).Any(id => Sim.State.Units[Sim.UnitIndex(id)].Type == robot), "a type the company had none of can be added");
        await ClickNamed($"Remove{Members(1).First(id => Sim.State.Units[Sim.UnitIndex(id)].Type == robot)}");
        string add = $"Add{Sim.Data.Unit("main_battle_tank")}";
        await ClickNamed(add);
        Check(Members(1).Count == 6, "+ adds a tank to the company");
        await Frames(20);
        await ClickNamed(add);
        await ClickNamed(add);
        await ClickNamed(add);
        await ClickNamed(add);
        await Frames(20);
        Check(Named(add)?.Disabled == true, "+ is disabled once no tank is left");
        // Support vehicles go in through their cards at the top of the panel.
        int post = Sim.Data.Unit("mobile_command_post"), tanker = Sim.Data.Unit("fuel_tanker"), supply = Sim.Data.Unit("supply_truck");
        await ClickNamed($"Slot{post}_0");
        await ClickNamed($"Slot{tanker}_0");
        await ClickNamed($"Slot{supply}_0");
        await ClickNamed($"Slot{supply}_1");
        Check(Members(1).Count(id => Sim.State.Units[Sim.UnitIndex(id)].Type == supply) == 2 && Members(1).Any(id => Sim.State.Units[Sim.UnitIndex(id)].Type == post)
            && Members(1).Any(id => Sim.State.Units[Sim.UnitIndex(id)].Type == tanker), "the support cards add a command post, a tanker and supply trucks");
        await ClickNamed($"Slot{kit}_0");
        await ClickNamed($"Slot{kit}_1");
        await Frames(15);
        Check(Members(1).Count(kits.Contains) == 2 && Named($"Slot{kit}_2") == null, "two field maintenance vehicles have places in the company");
        await Snap("support");

        // The company's own supply line, opened from its panel.
        await ClickNamed("CompanyLine");
        await Frames(20);
        var line = Sim.CompanyLine(1)!;
        Check(line != null && _main.Input.RouteId == line.Id && _main.Hud.OpenCompany == 0, "the panel's button opens the company's supply line");
        await ClickNamed("AddVehicle");
        Check(Named("Morefield_maintenance_vehicle") == null && Named("Supportfield_maintenance_vehicle") == null, "it stays off the company's line");
        await ClickNamed("Morefuel_tanker");
        await ClickNamed("AddVehicle");
        await ClickNamed("Moresupply_truck");
        await ClickNamed("MoreConvoys");
        Check(line!.Convoys.Count == 1 && Sim.ConvoyMembers(line, line.Convoys[0]).Count == 2, $"a convoy is made of the company's tanker and supply truck (design {line.Design.Count}, convoys {line.Convoys.Count}, {Sim.ConvoyShortfall(line)})");
        BarFits("a company's line");
        await Snap("company_convoy");
        if (Looking) await CompanyRun(line);
        await Press(Key.Key1); // back to fight mode, with the company selected
        await ClickNamed("Open");
        int before = Members(1).Count;
        await ClickNamed($"Remove{scouts[0]}");
        Check(Members(1).Count == before - 1 && !Members(1).Contains(scouts[0]), "its cross takes one vehicle out");
        await ClickNamed("Disband");
        await Frames(20);
        Check(Members(1).Count == 0 && _main.Hud.OpenCompany == 0, "Disband removes the company");
        await Maintenance(kit, kits[0], tanks[1]);

        if (!Looking) return;

        // A mixed company driving off and drawing up.
        var all = tanks.Take(3).Concat(scouts.Take(3)).Concat(Of("fuel_tanker")).Concat(Of("supply_truck")).Concat(Of("mobile_command_post")).ToList();
        Sim.FormCompany(1, all, Owners.Player);
        _main.Paused = false;
        _main.Speed = 3;
        var goal = Sim.Hubs[0].Center + new System.Numerics.Vector2(150, 60);
        Sim.MoveUnits(all, goal, Owners.Player);
        _main.Rig.LookAtPoint(new Vector2(goal.X - 40, goal.Y));
        _main.Rig.Set(300, 0);
        await Frames(120);
        await Snap("marching");
        await Until(() => all.All(id => Sim.State.Units[Sim.UnitIndex(id)].Mode == UnitMode.Idle));
        var halted = all.Aggregate(System.Numerics.Vector2.Zero, (sum, id) => sum + Sim.State.Units[Sim.UnitIndex(id)].Pos) / all.Count;
        _main.Rig.LookAtPoint(new Vector2(halted.X, halted.Y));
        _main.Rig.Set(200, 0);
        await Frames(40);
        await Snap("formation");
    }

    int Beside(int type, System.Numerics.Vector2 at)
    {
        int i = Sim.AddUnit(type, Owners.Player, Sim.Map.Center(Sim.Map.Nearest(Sim.Map.CellAt(at), 20, Sim.Map.Passable)), 0);
        return Sim.State.Units[i].Id;
    }

    /// <summary>A field maintenance vehicle's panel while it works on a tank, and one in an ordinary line's convoy.</summary>
    async Task Maintenance(int kit, int repairer, int tank)
    {
        var hq = Sim.Hubs[0];
        var spot = hq.Center + new System.Numerics.Vector2(170, 90);
        void Stand(int id, System.Numerics.Vector2 at)
        {
            ref var u = ref Sim.State.Units[Sim.UnitIndex(id)];
            u.Pos = u.PrevPos = Sim.Map.Center(Sim.Map.Nearest(Sim.Map.CellAt(at), 20, Sim.Map.Passable));
            u.Mode = UnitMode.Idle;
            (u.SupplyNeed, u.SupplyFrom, u.SupplyDeclined) = (SupplyNeed.None, 0, false); // not back to where it was before
        }
        Stand(repairer, spot);
        Stand(tank, spot + new System.Numerics.Vector2(18, 4));
        Sim.State.Units[Sim.UnitIndex(tank)].Health = 0.3f;
        _main.Paused = false;
        await Until(() => Sim.State.Units[Sim.UnitIndex(repairer)].Serving);
        await Frames(120);
        _main.Paused = true;
        _main.Input.Select(0);
        _main.Input.Units.Add(repairer);
        _main.Hud.Mode = HudMode.Fight;
        _main.Rig.LookAtPoint(new Vector2(spot.X, spot.Y));
        _main.Rig.Set(120, 0);
        await Frames(30);
        var note = _main.Hud.FindChildren("RepairingNote", "Label", true, false).OfType<Label>().FirstOrDefault(l => l.IsVisibleInTree());
        Check(note?.Text == "Repairing main battle tank", $"its panel says what it is repairing: {note?.Text}");
        BarFits("a field maintenance vehicle");
        await Snap("maintenance_vehicle");

        // In a company with it, a damaged vehicle standing out of its reach goes there by itself, and says so.
        Sim.FormCompany(1, new[] { repairer, tank }, Owners.Player);
        Stand(tank, spot + new System.Numerics.Vector2(75, 4));
        Sim.State.Units[Sim.UnitIndex(tank)].Health = 0.3f;
        _main.Input.Select(0);
        _main.Input.Units.Add(tank);
        _main.Paused = false;
        await Until(() => Sim.State.Units[Sim.UnitIndex(tank)].SupplyNeed == SupplyNeed.Repair);
        await Frames(30);
        Check(_main.Hud.FindChildren("*", "Label", true, false).OfType<Label>().Any(l => l.IsVisibleInTree() && l.Text == "1 for repair"), "a vehicle off to be repaired says so");
        BarFits("a vehicle off to be repaired");
        await Snap("fetching_repair");
        _main.Hud.ShowCompany(1);
        await Frames(20);
        BarFits("a company with a vehicle off to be repaired");
        await Snap("fetching_company");
        _main.Paused = true;
        await ClickNamed("Disband");

        // In a convoy it has the support place.
        int fob = Sim.Data.Building("depot"), copper = Sim.Data.Good("copper");
        var map = Sim.Map;
        foreach (string good in new[] { "steel", "parts" }) hq.Stock[Sim.Data.Good(good)] = 400;
        int cell = map.Nearest(map.CellAt(hq.Center + new System.Numerics.Vector2(150, -60)), 40, i => Sim.CheckPlacement(fob, i % map.Size, i / map.Size, Owners.Player) == null);
        Check(Sim.PlaceBuilding(fob, cell % map.Size, cell / map.Size, Owners.Player) == null, "a second base for a line");
        var far = Sim.State.Buildings[^1];
        far.Complete = true;
        await Frames(5);
        Check(Sim.CreateRoute(hq.Id, far.Id, copper, 2, Owners.Player) == null, "a line to it");
        var line = Sim.State.Routes[^1];
        _main.Input.SelectRoute(line.Id);
        _main.Hud.Mode = HudMode.Build;
        await ClickNamed("AddVehicle");
        await ClickNamed("Supportfield_maintenance_vehicle");
        await Frames(15);
        Check(line.Places.Count == 3 && line.Places[2].Type == kit, "a convoy takes one as its support vehicle");
        BarFits("a convoy with a field maintenance vehicle");
        await Snap("maintenance_convoy");
        if (!Looking) return;
        _main.Input.Select(hq.Id);
        await Frames(20);
        await Frames(20);
        await Snap("maintenance_hq");
        if (Named("Order_field_maintenance_vehicle") is { } order) await Move(order.GetGlobalRect().GetCenter());
        await Frames(60);
        BarFits("the headquarters' vehicles");
        await Snap("maintenance_build");
    }

    int Units(UnitMode mode) => Enumerable.Range(0, Sim.State.UnitCount).Count(i => Sim.State.Units[i].Mode == mode);

    Vector2 OnScreen(System.Numerics.Vector2 p) => _main.Rig.Camera.UnprojectPosition(UnitsView.Ground(Sim.Map, p));

    async Task Snap(string name)
    {
        if (_shots == "") return;
        await Frames(15); // let the panels catch up
        await _main.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        _main.GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_shots, name + ".png"));
    }

    /// <summary>Waits for something to happen in the battle, giving up after two minutes of real time.</summary>
    async Task Until(Func<bool> done)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        float speed = _main.Speed;
        _main.Speed = WaitSpeed;
        // A finished battle stands still, so nothing more will happen in it: say so instead of waiting.
        while (!done() && Sim.State.Outcome == BattleOutcome.None && clock.Elapsed.TotalSeconds < 60) await Frames(1);
        if (!done()) Check(false, Sim.State.Outcome != BattleOutcome.None ? $"the battle ended ({Sim.State.Outcome}) while a step was waiting"
            : "a step gave up waiting after a minute");
        _main.Speed = speed;
    }

    async Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await _main.ToSignal(_main.GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    async Task Move(Vector2 to, MouseButtonMask held = 0)
    {
        Godot.Input.ParseInputEvent(new InputEventMouseMotion { Device = Device, Position = to, GlobalPosition = to, ButtonMask = held });
        await Frames(2);
    }

    async Task Button(Vector2 at, MouseButton button, bool pressed)
    {
        Godot.Input.ParseInputEvent(new InputEventMouseButton { Device = Device, Position = at, GlobalPosition = at, ButtonIndex = button, Pressed = pressed });
        await Frames(2);
    }

    async Task Click(Vector2 at, MouseButton button = MouseButton.Left)
    {
        await Move(at);
        await Button(at, button, true);
        await Button(at, button, false);
    }

    async Task Drag(Vector2 from, Vector2 to)
    {
        await Move(from);
        await Button(from, MouseButton.Left, true);
        await Move((from + to) / 2, MouseButtonMask.Left);
        await Move(to, MouseButtonMask.Left);
        await Button(to, MouseButton.Left, false);
    }

    async Task MiddleDrag(Vector2 from, Vector2 to, bool shift = false)
    {
        await Button(from, MouseButton.Middle, true);
        Godot.Input.ParseInputEvent(new InputEventMouseMotion
        { Device = Device,
            Position = to, GlobalPosition = to, Relative = to - from, ButtonMask = MouseButtonMask.Middle, ShiftPressed = shift,
        });
        await Frames(2);
        await Button(to, MouseButton.Middle, false);
    }

    async Task Press(Key key, bool ctrl = false, bool shift = false)
    {
        foreach (bool pressed in new[] { true, false })
        {
            Godot.Input.ParseInputEvent(new InputEventKey { Device = Device, Keycode = key, PhysicalKeycode = key, Pressed = pressed, CtrlPressed = ctrl, ShiftPressed = shift });
            await Frames(2);
        }
    }

    /// <summary>The visible button whose first line is the text.</summary>
    Button? HudButton(string text) =>
        _main.Hud.FindChildren("*", "Button", true, false).OfType<Button>().FirstOrDefault(b => b.Text.Split('\n')[0] == text && b.IsVisibleInTree());

    async Task ClickButton(string text)
    {
        var button = HudButton(text);
        if (button == null) { Check(false, $"there is a visible '{text}' button"); return; }
        await Click(button.GetGlobalRect().GetCenter());
    }
}

/// <summary>Swallows input the test didn't make, before the interface or the game sees it.</summary>
public partial class OwnInputOnly : Node
{
    public override void _Input(InputEvent e)
    {
        if (e is InputEventMouse or InputEventKey && e.Device != InputTest.Device) GetViewport().SetInputAsHandled();
    }
}
