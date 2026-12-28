using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>One model and label per building. Construction shows as the model rising out of its pad.</summary>
public partial class BuildingsView : Node3D
{
    BattleSim _sim = null!;
    readonly Dictionary<int, (Node3D Model, Label3D Label)> _nodes = new();
    readonly Dictionary<int, int> _levels = new();
    readonly List<Building> _shown = new();

    public BuildingsView() { }
    public BuildingsView(BattleSim sim) => _sim = sim;

    public static string StatusText(BuildingStatus s) => s switch
    {
        BuildingStatus.WaitingForMaterials => "waiting for materials",
        BuildingStatus.Constructing => "under construction",
        BuildingStatus.MissingInputs => "missing inputs",
        BuildingStatus.OutputFull => "storage full",
        BuildingStatus.NoPower => "no power",
        BuildingStatus.DepositEmpty => "deposit empty",
        BuildingStatus.NoHub => "not connected to a base",
        BuildingStatus.NoFuel => "out of fuel",
        BuildingStatus.Working => "working",
        BuildingStatus.Paused => "paused",
        BuildingStatus.WaitingForEngineer => "waiting for an engineer",
        _ => "idle",
    };

    /// <summary>What stops a building, in a few words that name the good it lacks, or null when nothing does.</summary>
    public static string? Trouble(BattleSim sim, Building b)
    {
        if (!b.Complete || b.Paused) return null;
        var lacks = sim.LacksOf(b);
        if (lacks.Count > 0) return "no " + string.Join(" or ", lacks.Select(g => sim.Data.Goods[g].Name.ToLowerInvariant()));
        return IsProblem(b.Status) && b.Status != BuildingStatus.MissingInputs ? StatusText(b.Status) : null;
    }

    static bool IsProblem(BuildingStatus s) => s is not (BuildingStatus.Working or BuildingStatus.Idle or BuildingStatus.Constructing or BuildingStatus.Paused);

    public void Refresh(int selected)
    {
        // The player's own as they are; the enemy's as they were last seen.
        _shown.Clear();
        foreach (var b in _sim.State.Buildings)
            if (b.Owner == Owners.Player) _shown.Add(b);
        foreach (var memory in _sim.State.Memories)
            if (!_sim.InSight(memory)) _shown.Add(memory);
            else if (_sim.FindBuilding(memory.Id) is { } live) _shown.Add(live);
        foreach (var b in _shown)
        {
            var def = _sim.Def(b);
            if (!_nodes.TryGetValue(b.Id, out var node))
            {
                var at = UnitsView.Ground(_sim.Map, b.Center);
                node.Model = Models.BuildingNode(def, _sim.Data, b.Owner, b.Level, b.Turn);
                node.Model.Position = at;
                _levels[b.Id] = b.Level;
                node.Label = new Label3D
                {
                    Position = at + Vector3.Up * (def.Height + 8), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true,
                    FixedSize = true, Font = Ui.Font, FontSize = 32, OutlineSize = 10, PixelSize = 0.00042f,
                };
                AddChild(node.Model);
                AddChild(node.Label);
                _nodes[b.Id] = node;
            }
            else if (_levels.GetValueOrDefault(b.Id) != b.Level)
            {
                // An upgrade is done: the building is a bigger box now, on a footprint that reaches further toward its front.
                node.Model.QueueFree();
                node.Model = Models.BuildingNode(def, _sim.Data, b.Owner, b.Level, b.Turn);
                node.Model.Position = UnitsView.Ground(_sim.Map, b.Center);
                node.Label.Position = node.Model.Position + Vector3.Up * (def.Height + 8);
                AddChild(node.Model);
                _levels[b.Id] = b.Level;
                _nodes[b.Id] = node;
            }
            node.Model.Scale = new Vector3(1, b.Complete ? 1 : Mathf.Max(0.06f, b.Progress), 1);
            string name = b.EntryPoint == null ? def.Name : $"{def.Name} ({b.EntryPoint.Replace('_', ' ')})";
            if (b.Owner == Owners.Enemy) name = "Enemy " + name.ToLowerInvariant();
            if (_sim.RaidTarget(b) is { } counts) name += counts ? "\n(raid target)" : "\n(not a raid target)";
            string text = !b.Complete ? (b.Status == BuildingStatus.Constructing ? $"{name}\n{b.Progress * 100:0}%" : $"{name}\n{StatusText(b.Status)}") : IsProblem(b.Status) && b.Owner == Owners.Player
                ? $"{name}\n{Trouble(_sim, b) ?? StatusText(b.Status)}" : name;
            if (!_sim.InSight(b)) text += "\n(last seen)";
            if (node.Label.Text != text) node.Label.Text = text;
            node.Label.Modulate = b.Id == selected ? new Color(0.65f, 0.85f, 1) : b.Owner == Owners.Enemy ? new Color(1, 0.55f, 0.55f) : IsProblem(b.Status) ? new Color(1, 0.83f, 0.4f) : new Color(0.92f, 0.92f, 0.9f);
        }
        if (_nodes.Count == _shown.Count) return;
        foreach (int id in _nodes.Keys.Where(id => !_shown.Exists(b => b.Id == id)).ToList())
        {
            _nodes[id].Model.QueueFree();
            _nodes[id].Label.QueueFree();
            _nodes.Remove(id);
            _levels.Remove(id);
        }
    }
}
