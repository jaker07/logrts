using System.Linq;
using Godot;
using LogRts.Sim;
using Vec2 = System.Numerics.Vector2;

namespace LogRts.Game;

// The two bridge tools (aiming, ordering, the span drawn while aiming) and selecting a bridge, standing or on order.
public partial class PlayerInput
{
    /// <summary>The bank picked first, or -1 while a bridge is to go where the water is pointed at.</summary>
    int _bridgeFrom = -1;

    /// <summary>The standing bridge selected, or 0.</summary>
    public int BridgeId { get; private set; }
    /// <summary>The bridge on order selected, or 0.</summary>
    public int BridgeWorkId { get; private set; }

    readonly MeshInstance3D _span = new() { Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    readonly StandardMaterial3D _spanMaterial = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, NoDepthTest = true,
    };
    /// <summary>The plan drawn while aiming, or null where there is none.</summary>
    public BridgePlan? Aimed { get; private set; }

    static bool IsBridgeTool(Tool tool) => tool is Tool.Pontoon or Tool.Bridge;
    static BridgeKind KindOf(Tool tool) => tool == Tool.Pontoon ? BridgeKind.Pontoon : BridgeKind.Built;
    static string ToolName(Tool tool) => tool == Tool.Pontoon ? "Pontoon bridge" : "Permanent bridge";
    bool Wet(int cell) => _sim.Map.GroundAt(cell) is Ground.Water or Ground.Ford;

    void StopAimingBridge()
    {
        _bridgeFrom = -1;
        Aimed = null;
        _span.Visible = false;
    }

    /// <summary>The bridge a click at a point would be about: from the bank picked first, or the shortest over the water pointed at.
    /// Null on firm ground with no bank picked, where a click picks one.</summary>
    BridgePlan? PlanAt(Vec2 p)
    {
        int cell = _sim.Map.CellAt(p);
        if (_bridgeFrom >= 0) return cell == _bridgeFrom ? null : _sim.PlanBridge(KindOf(Tool), _bridgeFrom, cell);
        return Wet(cell) ? _sim.PlanBridge(KindOf(Tool), p) : null;
    }

    void ClickBridge(Vec2 p, bool shift)
    {
        int cell = _sim.Map.CellAt(p);
        if (_bridgeFrom < 0 && !Wet(cell)) { _bridgeFrom = cell; Sound("ui_click"); return; }
        if (PlanAt(p) is not { } plan) return;
        if (!Report(plan.Refusal ?? _sim.BuildBridge(plan.Kind, plan.From, plan.To, Owners.Player))) return;
        Sound("place_road");
        if (shift) _bridgeFrom = -1;
        else SetTool(Tool.None);
    }

    void PreviewBridge(Vec2 p)
    {
        var plan = Aimed = PlanAt(p);
        DrawSpan(plan);
        string name = ToolName(Tool);
        if (plan == null)
            Hint = _bridgeFrom < 0 ? $"{name}: click the water for the shortest one there, or a bank to choose both ends" : $"{name}: click the other bank (right-click: start again)";
        else if (plan.Refusal != null) Hint = plan.Refusal;
        else
            Hint = $"{name}: {plan.Meters:0} m of water, costs {_main.Hud.CostText(plan.Cost)}, {plan.Seconds:0} s for one engineering vehicle (hold Shift to place several)";
    }

    /// <summary>The span from bank to bank, green where it can be built and red where it can't.</summary>
    void DrawSpan(BridgePlan? plan)
    {
        _span.Visible = plan is { Line.Length: > 1 };
        if (plan is not { Line.Length: > 1 }) return;
        var (a, b) = (_sim.Map.Center(plan.From), _sim.Map.Center(plan.To));
        _spanMaterial.AlbedoColor = plan.Refusal == null ? new Color(0.45f, 0.95f, 0.55f, 0.6f) : new Color(0.95f, 0.4f, 0.3f, 0.6f);
        _span.MaterialOverride = _spanMaterial;
        _span.Mesh = new BoxMesh { Size = new Vector3(Vec2.Distance(a, b) + MapState.CellSize, 0.6f, plan.Kind == BridgeKind.Pontoon ? 7 : 20) };
        var mid = (a + b) / 2;
        _span.Position = new Vector3(mid.X, MapState.DeckHeight + 0.8f, mid.Y);
        _span.Rotation = new Vector3(0, -Mathf.Atan2(b.Y - a.Y, b.X - a.X), 0);
    }

    // ---- Selecting ----

    /// <summary>A bridge on order at a point, taken as selected.</summary>
    bool PickBridgeWork(Vec2 at)
    {
        if (_sim.BridgeWorkAt(at, Owners.Player) is not { } work) return false;
        BridgeWorkId = work.Id;
        Picked();
        return true;
    }

    /// <summary>A standing or fallen bridge the player knows of at a point, taken as selected. Clicking the selected one again passes
    /// on to what else is there.</summary>
    bool PickBridge(int cell, int chosen)
    {
        if (_sim.BridgeAt(cell) is not { Known: true } bridge || bridge.Id == chosen) return false;
        BridgeId = bridge.Id;
        Picked();
        return true;
    }

    void Picked()
    {
        FollowSelection();
        Sound("ui_click");
    }

    /// <summary>Forgets a selection that is gone: a bridge built or called off, a pontoon sunk.</summary>
    void DropLostBridges()
    {
        if (BridgeWorkId != 0 && _sim.FindBridgeWork(BridgeWorkId) == null) BridgeWorkId = 0;
        if (BridgeId != 0 && _sim.FindBridge(BridgeId) == null) BridgeId = 0;
    }

    public void CancelBridgeWork(int id)
    {
        _sim.CancelBridge(id, Owners.Player);
        Sound("ui_confirm");
    }

    /// <summary>The cells the selected bridge or bridge on order runs over, or null.</summary>
    System.Collections.Generic.List<int>? ChosenBridgeCells() =>
        _sim.FindBridgeWork(BridgeWorkId)?.Line ?? _sim.FindBridge(BridgeId)?.Cells;

    MeshInstance3D? ChosenBridgeRing()
    {
        if (ChosenBridgeCells() is not { Count: > 0 } cells) return null;
        var middle = cells.Aggregate(Vec2.Zero, (sum, c) => sum + _sim.Map.Center(c)) / cells.Count;
        float radius = cells.Max(c => Vec2.Distance(_sim.Map.Center(c), middle)) + MapState.CellSize;
        return new MeshInstance3D { Mesh = LogisticsOverlay.Ring(_sim.Map, middle, radius), MaterialOverride = _rangeMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    bool SentToBridgeWork(System.Collections.Generic.List<int> engineers, Vec2 p, out string? refusal)
    {
        refusal = null;
        if (_sim.BridgeWorkAt(p, Owners.Player) is not { } work) return false;
        refusal = _sim.AssignBuild(engineers, work.Id, Owners.Player);
        return true;
    }
}
