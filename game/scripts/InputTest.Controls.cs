using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>The controls section and its steps. How the test works is in InputTest.cs.</summary>
public sealed partial class InputTest
{
    /// <summary>Camera, box selection, orders, the fuel warning and active pause.</summary>
    async Task Controls()
    {
        // Started without anything asked for, the game offers what there is to play.
        _main.OpenFirst();
        await Frames(20);
        Check(Named("MenuCampaign") != null && Named("MenuCustom") != null, "the game opens with the menu, which offers the campaign and a custom battle");
        await Snap("start");
        await Press(Key.Escape);
        Check(Named("MenuCampaign") == null && _main.Hud.GoalText.Contains("no enemy"), $"the practice map behind it says that it has no enemy ({_main.Hud.GoalText})");
        await Snap("practice");
        await Start("skirmish");
        Check(_main.Hud.GoalText.Contains("outposts"), $"a skirmish says what to destroy ({_main.Hud.GoalText})");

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
            Sim.State.Units[picked[k]].Fuel = Sim.StatsOf(Sim.State.Units[picked[k]]).FuelCapacity * (k < 3 ? 0 : k < 8 ? 0.15f : 0.7f);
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
            Sim.State.Units[i].Fuel = Sim.StatsOf(Sim.State.Units[i]).FuelCapacity;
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
        await CustomBattles();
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
}
