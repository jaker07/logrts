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
        BuildingStatus.WaitingForEngineer => "waiting for an engineer",
        _ => "idle",
    };

    static bool IsProblem(BuildingStatus s) => s is not (BuildingStatus.Working or BuildingStatus.Idle or BuildingStatus.Constructing);

    public void Refresh(int selected)
    {
        foreach (var b in _sim.State.Buildings)
        {
            var def = _sim.Def(b);
            if (!_nodes.TryGetValue(b.Id, out var node))
            {
                var at = UnitsView.Ground(_sim.Map, b.Center);
                node.Model = Models.BuildingNode(def, _sim.Data, b.Owner);
                node.Model.Position = at;
                node.Label = new Label3D
                {
                    Position = at + Vector3.Up * (def.Height + 8), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true,
                    FixedSize = true, FontSize = 32, OutlineSize = 10, PixelSize = 0.00042f,
                };
                AddChild(node.Model);
                AddChild(node.Label);
                _nodes[b.Id] = node;
            }
            node.Model.Visible = node.Label.Visible = _sim.IsVisible(b);
            node.Model.Scale = new Vector3(1, b.Complete ? 1 : Mathf.Max(0.06f, b.Progress), 1);
            string name = b.EntryPoint == null ? def.Name : $"{def.Name} ({b.EntryPoint.Replace('_', ' ')})";
            if (b.Owner == Owners.Enemy) name = "Enemy " + name.ToLowerInvariant();
            string text = !b.Complete ? (b.Status == BuildingStatus.Constructing ? $"{name}\n{b.Progress * 100:0}%" : $"{name}\n{StatusText(b.Status)}") : IsProblem(b.Status) && b.Owner == Owners.Player ? $"{name}\n{StatusText(b.Status)}" : name;
            if (node.Label.Text != text) node.Label.Text = text;
            node.Label.Modulate = b.Id == selected ? new Color(0.65f, 0.85f, 1) : b.Owner == Owners.Enemy ? new Color(1, 0.55f, 0.55f) : IsProblem(b.Status) ? new Color(1, 0.83f, 0.4f) : new Color(0.92f, 0.92f, 0.9f);
        }
        if (_nodes.Count == _sim.State.Buildings.Count) return;
        foreach (int id in _nodes.Keys.Where(id => _sim.FindBuilding(id) == null).ToList())
        {
            _nodes[id].Model.QueueFree();
            _nodes[id].Label.QueueFree();
            _nodes.Remove(id);
        }
    }
}
