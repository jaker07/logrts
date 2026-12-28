using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

/// <summary>The Supplies window, how a place is supplied, and what a waiting work says (CROSSINGS_AND_RAIL.md, R4).</summary>
public sealed partial class InputTest
{
    async Task Supplies(CampaignScreen screen)
    {
        var sim = screen.Sim;
        var data = sim.Data;
        int me = sim.State.PlayerNation;
        var nation = sim.State.Nations[me];
        NationView Mine() => sim.View(me);
        Label Text(string name) => (Label)screen.FindChild(name, true, false);
        string Held() => string.Join(" ", screen.FindChildren("WorkHeld*", "Label", true, false).OfType<Label>().Where(l => l.IsVisibleInTree()).Select(l => l.Text));

        // At the size the interface is drawn for, then back as the test found the window.
        var mode = DisplayServer.WindowGetMode();
        var size = DisplayServer.WindowGetSize();
        DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        DisplayServer.WindowSetSize(new Vector2I(1920, 1080));
        await Frames(10);
        void Restore()
        {
            DisplayServer.WindowSetSize(size);
            DisplayServer.WindowSetMode(mode);
        }

        // No steel in stock and nothing that makes it: a work that needs it has to wait.
        int steel = data.Game.Good("steel");
        var mills = Enumerable.Range(0, data.Game.Buildings.Count)
            .Where(b => data.Game.Buildings[b].Recipe is { } r && data.Game.Recipe(r).Outputs.ContainsKey("steel")).ToArray();
        var places = sim.State.Regions.Where(r => r.Controller == me).Select(r => r.Facilities).Append(nation.Facilities).ToList();
        var were = places.Select(f => (int[])f.Clone()).ToList();
        float stock = nation.Goods[steel];
        var projects = sim.State.Projects.ToList();
        nation.Goods[steel] = 0;
        foreach (var facilities in places)
            foreach (int b in mills) facilities[b] = 0;
        sim.State.Projects.RemoveAll(p => p.Nation == me);

        await ClickNamed("PlaceHome");
        await ClickNamed("ModeEconomy");
        await ClickNamed("CampaignBuild");
        var work = Enumerable.Range(0, data.Game.Buildings.Count).First(b => data.Game.Buildings[b].Buildable && data.IsFacility(b)
            && Mine().Refusal(new Build { Region = CampaignSim.Home, Kind = ProjectKind.Facility, Building = b }) == null
            && Mine().Instalment(Mine().AsProject(new Build { Region = CampaignSim.Home, Kind = ProjectKind.Facility, Building = b }))[steel] > 0
            && !mills.Contains(b));
        string id = data.Game.Buildings[work].Id;
        await ClickNamed($"Build_{id}");
        Check(Mine().WaitingFor<Build>().Any() && Held().Contains("steel"), $"an ordered work that can't go forward names its good ({Held()})");
        Check(Text("BuildFrom").Text.Contains("rail grid"), "and the window says where its goods come from");

        // A project is marked first, and taken back.
        var project = new Project { Id = ++sim.State.LastId, Nation = me, Place = CampaignSim.Home, Kind = ProjectKind.Facility, Building = work, TurnsLeft = 3, Level = 9 };
        sim.State.Projects.Add(project);
        await Press(Key.Escape);
        await ClickNamed("ModeEconomy");
        await ClickNamed("CampaignBuild");
        await ClickNamed("WorkFirst1");
        Check(Mine().ProjectPriority(project.Id) == Priority.High, "a project can be marked first");
        await Snap("R4_build");
        await ClickNamed("WorkFirst1");
        Check(Mine().ProjectPriority(project.Id) == Priority.Normal && !Mine().WaitingFor<SetProjectPriority>().Any(), "and pressing again takes it back");
        await Press(Key.Escape);

        await ClickNamed("CampaignSupplies");
        Check(Text("ShortTitle_steel")?.Text.StartsWith("Steel: you make 0") == true, $"the short good comes first ({Text("ShortTitle_steel")?.Text})");
        await ClickNamed("Down_steel_Forces");
        Check(Mine().UseOrderOf(steel)[2] == SupplyUse.Forces && Mine().WaitingFor<SetUseOrder>().Count() == 1, "an arrow moves a use down, at once");
        await Snap("R4_supplies");
        await ClickNamed("Up_steel_Forces");
        Check(Mine().UseOrderOf(steel).SequenceEqual(CampaignSim.DefaultUseOrder) && !Mine().WaitingFor<SetUseOrder>().Any(), "and moving it back leaves no order waiting");
        await ClickNamed("Down_steel_Forces");
        await ClickNamed("Usual_steel");
        Check(!Mine().WaitingFor<SetUseOrder>().Any(), "Usual order takes the change back");
        await Press(Key.Escape);
        foreach (var order in Mine().WaitingFor<Build>().ToList()) sim.Withdraw(me, order);

        nation.Goods[steel] = stock;
        for (int i = 0; i < places.Count; i++) were[i].CopyTo(places[i], 0);
        sim.State.Projects.Clear();
        sim.State.Projects.AddRange(projects);

        // The three ways a place is supplied.
        var own = Mine().Regions.ToList();
        int grid = own.FirstOrDefault(Mine().OnGrid, -1);
        int road = own.FirstOrDefault(r => Mine().StandingOf(r)!.Way == SupplyWay.Road, -1);
        Check(grid >= 0 && road >= 0, "there is a region on the grid and one off it");
        if (grid < 0 || road < 0) { Restore(); return; }
        async Task<string> Look(int region)
        {
            screen.View.Select(-1);
            screen.View.GoTo(region);
            await Frames(10);
            var bar = ((Control)screen.FindChild("CampaignBar", true, false)).GetGlobalRect();
            Check(bar.Size.Y <= 200, $"the bar keeps its height ({bar.Size.Y:0})");
            return Text("PlaceSupply")?.Text ?? "";
        }
        Check(await Look(grid) == "On the rail grid", "a region on the grid says so");
        string said = await Look(road);
        Check(said.StartsWith("By ") && said.Contains("a turn, one turn on the way"), $"one off it says how much a turn brings ({said})");
        await Snap("R4_road");
        var state = sim.State.Regions[road];
        var levels = (state.Road, state.Rail, state.Port);
        (state.Road, state.Rail, state.Port) = (0, 0, 0);
        said = await Look(road);
        Check(said.StartsWith("Cut off: "), $"one with no way to it says why ({said})");
        await Snap("R4_cutoff");
        (state.Road, state.Rail, state.Port) = levels;
        await Look(road);
        await ClickNamed("PlaceHome");
        Restore();
        await Frames(10);
    }
}
