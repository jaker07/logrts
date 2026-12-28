using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// Fallen bridges: the window their mark on the map opens, and what the map shows of the rail grid.
public partial class CampaignScreen
{
    Sheet _bridges = null!;

    /// <summary>Opens the window about a region's fallen bridges.</summary>
    void ShowBridges(int region)
    {
        if (V.Controller(region) != Me) return;
        Place = region;
        _bridges.Show();
    }

    static Build Rebuild(int region) => new() { Region = region, Kind = ProjectKind.Bridges, Building = -1 };

    string Names(IEnumerable<int> regions) => string.Join(", ", regions.Select(NameOf));

    void BridgesContent(VBoxContainer into)
    {
        if (Place == CampaignSim.Home) return;
        Title(into, "bridge_broken", $"Bridges in {NameOf(Place)}", _bridges);
        if (!Mine(Place) || !V.BridgesOut(Place)) { into.AddChild(Ui.Text("The bridges there are standing", 16, Ui.Dim)); return; }
        Intro(into, "All bridges of the region came down in battle. Until they are rebuilt no rail goes through it, its roads and port carry "
            + $"{Data.Rules.Links.BridgesOut * 100:0}% of the usual, and they are down in a battle there too. They are never mended by themselves.", 600);
        var supply = Line("route", SupplyStatus(Place), null, 560);
        supply.Name = "BridgesSupply";
        into.AddChild(supply);

        var order = Rebuild(Place);
        var joins = V.JoinsWithBridges(Place);
        var brings = Line("rail", joins.Count > 0 ? $"Rebuilding them brings back onto the rail grid: {Names(joins)}"
            : "Rebuilding them doesn't bring the region onto the rail grid: it has no rail that leads home", joins.Count > 0 ? null : Ui.Dim, 560);
        brings.Name = "BridgesJoin";
        into.AddChild(brings);

        var row = Ui.Spaced(new HBoxContainer(), 10);
        if (V.Projects.FirstOrDefault(p => p.Place == Place && p.Kind == ProjectKind.Bridges) is { } project)
        {
            bool given = V.GivenUp(project.Id);
            var outlook = V.WorkOutlooks(Place).FirstOrDefault(o => o.Id == project.Id);
            State(given ? "Given up at the end of the turn" : $"Being rebuilt: {Ready(outlook)}", given ? "" : HeldUp(outlook, Place));
            row.AddChild(given ? Act("BridgesKeep", "Go on with it", "", () => Withdraw<CancelProject>(o => o.Project == project.Id), "Take the cancelling back")
                : Act("BridgesCancel", "Cancel", "close", () => Give(new CancelProject { Project = project.Id }), "Give it up; what has gone into it is lost"));
        }
        else
        {
            var planned = V.AsProject(order);
            var cost = V.Instalment(planned).Select(a => a * planned.TurnsLeft).ToArray();
            var have = V.TotalFree();
            var price = Ui.Spaced(new HBoxContainer(), 8);
            price.AddChild(Ui.Text($"{Turns(planned.TurnsLeft)}, for", 15));
            price.AddChild(Goods(cost, g => have[g] < cost[g]));
            into.AddChild(price);
            var outlook = V.OutlookIf(order);
            if (V.WaitingFor<Build>().Any(o => o.Kind == ProjectKind.Bridges && o.Region == Place))
            {
                outlook = V.WorkOutlooks(Place).FirstOrDefault(o => o.Kind == ProjectKind.Bridges);
                State($"Ordered: starts at the end of the turn, {Ready(outlook)}", HeldUp(outlook, Place));
                row.AddChild(Act("BridgesTakeBack", "Take back", "close", () => Withdraw<Build>(o => o.Kind == ProjectKind.Bridges && o.Region == Place), "Take this order back"));
            }
            else
            {
                State(outlook == null ? "" : $"If ordered now: {Ready(outlook)}", HeldUp(outlook, Place));
                row.AddChild(Act("BridgesRebuild", "Rebuild bridges", "bridge", () => Give(order), "Starts at the end of the turn", V.Refusal(order)));
            }
        }
        into.AddChild(row);

        void State(string text, string held)
        {
            if (text == "") return;
            var label = Ui.Text(text, 15);
            label.Name = "BridgesState";
            into.AddChild(label);
            if (held != "") into.AddChild(Line("alert", held, Ui.Warn, 560, 14));
        }
    }

    /// <summary>What a rail or bridge work does for the rail grid, for its row in the build window; "" for other works.</summary>
    string GridEffect(ProjectKind kind, int place)
    {
        if (place == CampaignSim.Home || kind is not (ProjectKind.Rail or ProjectKind.Bridges)) return "";
        if (V.OnGrid(place)) return "On the rail grid already";
        var joins = kind == ProjectKind.Rail ? V.JoinsWithRail(place) : V.JoinsWithBridges(place);
        return joins.Count > 0 ? $"Brings onto the rail grid: {Names(joins)}"
            : V.BridgesOut(place) ? "Its bridges have to be rebuilt first" : "Doesn't reach the rail grid: no neighbor is on it";
    }

    /// <summary>What the map shows of the grid: the regions on it in economy mode, and those that works would bring onto it.</summary>
    void ShowGrid()
    {
        View.GridMarks = _mode == Mode.Economy;
        var works = V.WaitingFor<Build>().Select(o => (o.Kind, Place: o.Region)).Concat(V.Projects.Select(p => (p.Kind, p.Place)));
        if (_build.Open) works = works.Append((ProjectKind.Rail, Place));
        View.Joining = _mode != Mode.Economy ? Array.Empty<int>() : works.Where(w => w.Place != CampaignSim.Home && w.Kind is ProjectKind.Rail or ProjectKind.Bridges)
            .SelectMany(w => w.Kind == ProjectKind.Rail ? V.JoinsWithRail(w.Place) : V.JoinsWithBridges(w.Place)).ToHashSet();
    }
}
