using System;
using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

// The bar for a selected bridge: one on order, and one that stands or has fallen.
public partial class Hud
{
    internal static string BridgeName(BridgeKind kind) => kind switch { BridgeKind.Pontoon => "Pontoon bridge", BridgeKind.Built => "Permanent bridge", _ => "Steel bridge" };
    static string BridgeIcon(BridgeKind kind) => kind == BridgeKind.Pontoon ? "pontoon" : "bridge";

    /// <summary>Icon and name, a line under them, and the column they are in.</summary>
    (VBoxContainer Main, HBoxContainer Head, VBoxContainer Words) BridgeColumn(Container into, BridgeKind kind, string title)
    {
        var main = Ui.Spaced(new VBoxContainer(), 7);
        main.CustomMinimumSize = new Vector2(420, 0);
        main.Alignment = BoxContainer.AlignmentMode.Center;
        into.AddChild(main);
        var head = Ui.Spaced(new HBoxContainer(), 14);
        main.AddChild(head);
        head.AddChild(Ui.Picture(BridgeIcon(kind), 44));
        var words = Ui.Spaced(new VBoxContainer(), 1);
        words.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(words);
        var name = Ui.Text(title, 19);
        name.Name = "BridgeName";
        words.AddChild(name);
        return (main, head, words);
    }

    static Label BridgeLine(Container into, string name, Color? color = null)
    {
        var line = Ui.Text("", 14, color);
        line.Name = name;
        into.AddChild(line);
        return line;
    }

    /// <summary>How far it has come, what was paid, who is on it, and a way to call it off.</summary>
    Action ShowBridgeWork(Container into, int id)
    {
        if (_sim.FindBridgeWork(id) is not { } work) return () => { };
        var (main, head, words) = BridgeColumn(into, work.Kind, $"{BridgeName(work.Kind)}, on order");
        var progress = Ui.Text("", 17);
        progress.Name = "BridgeProgress";
        words.AddChild(progress);
        var cancel = Ui.Glyph("CancelBridge", "close", 24, () => { _input.CancelBridgeWork(id); _nextUpdate = 0; }, "Call it off (Delete). All its goods come back");
        cancel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        head.AddChild(cancel);
        var meter = new Meter(Ui.Accent, 0, 4);
        main.AddChild(meter);
        var paid = BridgeLine(main, "BridgePaid", Ui.Dim);
        var cost = _sim.PlanBridge(work.Kind, work.Line[0], work.Line[^1]).Cost;
        paid.Text = $"Paid: {CostText(cost)}";
        var crew = BridgeLine(main, "BridgeCrew");
        return () =>
        {
            if (_sim.FindBridgeWork(id) is not { } now) return;
            progress.Text = $"{now.Progress * 100:0}% built, {_sim.SecondsLeftOn(now):0} s of work left for one vehicle";
            meter.Set(now.Progress);
            int on = EngineersOn(id), at = _sim.Builders(id, Owners.Player);
            crew.Text = on == 0 ? "No engineering vehicle on it. Right-click it with one selected"
                : $"{on} engineering vehicle{(on == 1 ? "" : "s")} on it, {at} at work";
            crew.Modulate = on == 0 ? Ui.Warn : Colors.White;
        };
    }

    int EngineersOn(int job) => Enumerable.Range(0, _sim.State.UnitCount).Count(i => _sim.State.Units[i].Owner == Owners.Player && _sim.State.Units[i].BuildJob == job);

    /// <summary>Kind, health, how many may be on it at a time, and what mending takes, as the player last saw it.</summary>
    Action ShowBridge(Container into, int id)
    {
        if (_sim.FindBridge(id) is not { } bridge) return () => { };
        var (main, _, words) = BridgeColumn(into, bridge.Kind, BridgeName(bridge.Kind));
        words.AddChild(Ui.Text(bridge.Kind switch { BridgeKind.Pontoon => "Gone after this battle", BridgeKind.Built => "Stays for later battles", _ => "Part of the map" }, 13, Ui.Dim));
        var health = Ui.Spaced(new HBoxContainer(), 8);
        main.AddChild(health);
        var bar = StatRow(health, "health", Ui.Health, () => bridge.SeenDown ? (0, "Down", 2) : (bridge.SeenHealth, $"{bridge.SeenHealth * 100:0}%", bridge.SeenHealth < 0.5f ? 1 : 0), 200);
        var traffic = BridgeLine(main, "BridgeTraffic");
        int most = _sim.VehiclesAtOnce(bridge);
        traffic.Text = most == 0 ? "Any number of vehicles may be on it at a time" : $"{most} vehicles may be on it at a time";
        var mending = BridgeLine(main, "BridgeMending", Ui.Dim);
        return () =>
        {
            bar();
            bool whole = bridge.SeenHealth >= 1 && !bridge.SeenDown;
            int on = EngineersOn(id);
            mending.Text = whole ? "Undamaged. To destroy it, select vehicles, press F and click it"
                : (bridge.Funded ? "Mending: the steel is paid" : $"Mending costs {_sim.RepairCost(bridge):0} steel")
                    + (on == 0 ? ". Right-click it with an engineering vehicle" : $". {on} engineering vehicle{(on == 1 ? "" : "s")} on it");
            mending.Modulate = whole ? Ui.Dim : bridge.Stalled ? Ui.Warn : Colors.White;
        };
    }
}
