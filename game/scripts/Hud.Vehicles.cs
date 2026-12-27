using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>The report of all the player's vehicles, one row for each type: how many, and what they are busy with. Opened from the top bar or with U.</summary>
public partial class Hud
{
    const string VehiclesId = "all vehicles";
    static readonly (string Head, string Tooltip)[] VehicleColumns =
    {
        ("All", "All you have on this map"), ("On lines", "At work on a supply line"), ("Companies", "In a company"),
        ("Free", "On no line and in no company. Free cargo trucks wait inside a base until a line needs them"), ("Being built", "Ordered at your bases and factories"),
    };

    Button _vehiclesButton = null!;

    public bool VehiclesOpen => _list.Open && _listId == VehiclesId;

    /// <summary>All, on supply lines, in companies, free, and being built; by type.</summary>
    SortedDictionary<int, int[]> VehicleCounts()
    {
        var counts = new SortedDictionary<int, int[]>();
        int[] Of(int type) => counts.TryGetValue(type, out var row) ? row : counts[type] = new int[VehicleColumns.Length];
        for (int i = 0; i < _sim.State.UnitCount; i++)
        {
            ref var u = ref _sim.State.Units[i];
            if (u.Owner != Owners.Player || u.Health <= 0) continue;
            var row = Of(u.Type);
            row[0]++;
            row[u.Route != 0 ? 1 : u.Company != 0 ? 2 : 3]++;
        }
        foreach (var b in _sim.State.Buildings)
            if (b.Owner == Owners.Player) foreach (int type in b.Queue) Of(type)[4]++;
        return counts;
    }

    public void ToggleVehicles() =>
        OpenList(VehiclesId, _vehiclesButton.GetGlobalRect(), () => true, () => string.Join(",", VehicleCounts().Keys), into =>
        {
            ListHeader("report", Colors.White, "Your vehicles");
            var heads = Ui.Spaced(new HBoxContainer(), 8);
            heads.CustomMinimumSize = new Vector2(0, ListRowHeight);
            into.AddChild(heads);
            heads.AddChild(Wide(""));
            foreach (var (head, tooltip) in VehicleColumns)
            {
                var label = Figure(74);
                label.Text = head;
                label.TooltipText = tooltip;
                label.MouseFilter = Control.MouseFilterEnum.Stop;
                label.Modulate = Ui.Dim;
                label.AddThemeFontSizeOverride("font_size", 13);
                heads.AddChild(label);
            }
            var figures = new Dictionary<int, Label[]>();
            foreach (int t in VehicleCounts().Keys)
            {
                int type = t;
                var def = _sim.Data.Units[type];
                var row = ListRow(into, $"Vehicles_{def.Id}", () => { CloseList(); GoToVehicles(type); }, "Select those on the map and go there");
                var icon = Ui.Picture(Ui.UnitIcon(def), 20);
                icon.CustomMinimumSize = new Vector2(44, 0);
                row.AddChild(icon);
                row.AddChild(Wide(def.Name));
                figures[type] = VehicleColumns.Select((_, k) =>
                {
                    var figure = Figure(74);
                    figure.Name = $"Count{k}";
                    row.AddChild(figure);
                    return figure;
                }).ToArray();
            }
            return () =>
            {
                var counts = VehicleCounts();
                _list.Head.Text = $"{counts.Values.Sum(c => c[0])} in all";
                foreach (var (type, labels) in figures)
                    if (counts.TryGetValue(type, out var row))
                        for (int k = 0; k < labels.Length; k++)
                        {
                            labels[k].Text = $"{row[k]}";
                            labels[k].Modulate = row[k] == 0 ? Ui.Faint : Colors.White;
                        }
            };
        }, 660);

    /// <summary>Selects every vehicle of a type that is out on the map, and looks at the first.</summary>
    void GoToVehicles(int type)
    {
        var out_ = Enumerable.Range(0, _sim.State.UnitCount).Where(i => _sim.State.Units[i] is var u && u.Owner == Owners.Player && u.Type == type && u.Mode != UnitMode.Docked).ToList();
        if (out_.Count == 0) { Message("They are all inside your bases"); return; }
        _input.Select(0);
        _input.Units.UnionWith(out_.Select(i => _sim.State.Units[i].Id));
        var at = _sim.State.Units[out_[0]].Pos;
        _main.Rig.LookAtPoint(new Vector2(at.X, at.Y));
    }

    /// <summary>"needs 2 more fuel tankers", for a line with empty places and nothing free to fill them; otherwise empty.</summary>
    public static string NeedsText(BattleSim sim, ConvoyRoute r)
    {
        var lacking = sim.Lacking(r);
        return lacking.Count == 0 ? "" : "needs " + string.Join(", ", lacking.Select(l => $"{l.Count} more {sim.Data.Units[l.Type].Name.ToLowerInvariant()}{(l.Count == 1 ? "" : "s")}"));
    }
}
