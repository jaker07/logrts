using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

/// <summary>The rail grid on the map, and the mark and window of fallen bridges (CROSSINGS_AND_RAIL.md, R5).</summary>
public sealed partial class InputTest
{
    async Task GridOnTheMap(CampaignScreen screen)
    {
        var sim = screen.Sim;
        int me = sim.State.PlayerNation;
        NationView Mine() => sim.View(me);
        string Text(string name) => ((Node?)screen.FindChild(name, true, false)) switch
        {
            Label l => l.Text,
            { } box => box.GetChildren().OfType<Label>().FirstOrDefault()?.Text ?? "",
            _ => "",
        };

        await ClickNamed("ModeMilitary");
        Check(!screen.View.GridMarks, "military mode doesn't mark the rail grid");
        await ClickNamed("ModeEconomy");
        await Frames(5);
        Check(screen.View.GridMarks && Mine().Regions.Any(Mine().OnGrid), "economy mode marks the regions on the rail grid");
        await Snap("R5_grid");

        // Rail: the build window names what it would join, and the map lights it.
        int next = Mine().Regions.FirstOrDefault(r => !Mine().OnGrid(r) && Mine().JoinsWithRail(r).Count > 0 && Mine().Refusal(new Build { Region = r, Kind = ProjectKind.Rail }) == null, -1);
        Check(next >= 0, "there is a region that rail would bring onto the grid");
        if (next >= 0)
        {
            screen.View.Select(next);
            await Frames(5);
            await ClickNamed("CampaignBuild");
            await Frames(5);
            var joins = Mine().JoinsWithRail(next);
            string name = sim.Data.Theater.Regions[next].Def.Name;
            Check(Text("GridEffect_rail").Contains("Brings onto the rail grid") && Text("GridEffect_rail").Contains(name), $"its rail row says what it brings ({Text("GridEffect_rail").Trim()})");
            Check(screen.View.Joining.ToHashSet().SetEquals(joins), "and the map lights those regions");
            await Snap("R5_rail_window");
            await ClickNamed("Build_rail");
            await Press(Key.Escape);
            await Frames(5);
            Check(Mine().WaitingFor<Build>().Count() == 1 && screen.View.Joining.ToHashSet().SetEquals(joins), "they stay lit while the order waits");
            await Snap("R5_rail_ordered");
            sim.Withdraw(me, Mine().WaitingFor<Build>().Single());
            screen.View.Select(-1);
            await Frames(5);
            Check(screen.View.Joining.Count == 0, "and no longer when it is taken back");
        }

        // All bridges of a region on the grid down.
        int cut = Mine().Regions.First(Mine().OnGrid);
        var stock = sim.State.Nations[me].Goods.ToArray();
        sim.State.Regions[cut].BridgesOut = true;
        sim.Settle();
        screen.View.GoTo(cut);
        await Frames(5);
        Check(!Mine().OnGrid(cut) && screen.View.BridgeBoxes.ContainsKey(cut), "a region with its bridges down has a mark");
        screen.View.Select(-1);
        await Frames(5);
        await Click(screen.View.BridgeBoxes[cut].GetCenter());
        await Frames(5);
        Check(screen.Place == cut && Text("BridgesJoin").Contains(sim.Data.Theater.Regions[cut].Def.Name), $"pressing it opens its window, with what comes back ({Text("BridgesJoin")})");
        await Snap("R5_bridges");
        await ClickNamed("BridgesRebuild");
        await Frames(5);
        bool Ordered() => Mine().WaitingFor<Build>().Any(o => o.Kind == ProjectKind.Bridges && o.Region == cut);
        Check(Ordered() && Text("BridgesState").StartsWith("Ordered"), $"the button orders them rebuilt ({Text("BridgesState")})");
        await ClickNamed("BridgesTakeBack");
        await Frames(5);
        Check(!Ordered(), "and it can be taken back");

        var project = new Project { Id = ++sim.State.LastId, Nation = me, Place = cut, Kind = ProjectKind.Bridges, Building = -1, TurnsLeft = 1, Level = 1 };
        sim.State.Projects.Add(project);
        screen.View.Select(cut);
        await Frames(5);
        Check(Text("BridgesState").StartsWith("Being rebuilt"), $"under way it says when it is done ({Text("BridgesState")})");
        await ClickNamed("BridgesCancel");
        await Frames(5);
        Check(Mine().GivenUp(project.Id) && Text("BridgesState").StartsWith("Given up"), "and can be given up");
        await ClickNamed("BridgesKeep");
        await Frames(5);
        Check(!Mine().GivenUp(project.Id), "or gone on with");
        await Press(Key.Escape);
        sim.State.Projects.Remove(project);

        await ClickNamed("CampaignBuild");
        Check(screen.FindChild("Build_bridges", true, false) is Button { Disabled: false }, "the build window offers it too");
        await Snap("R5_build");
        await Press(Key.Escape);

        sim.State.Regions[cut].BridgesOut = false;
        sim.Settle();
        stock.CopyTo(sim.State.Nations[me].Goods, 0);
        await ClickNamed("PlaceHome");
        await Frames(5);
        Check(!screen.View.BridgeBoxes.ContainsKey(cut), "with the bridges back the mark is gone");
    }
}
