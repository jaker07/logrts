using System.Linq;
using Godot;
using LogRts.Sim;
using Vec2 = System.Numerics.Vector2;

namespace LogRts.Game;

// Placing a formation: the mouse goes down on its middle, is dragged the way it faces, and the farther the wider it stands.
public partial class PlayerInput
{
    /// <summary>A plain click: a company that is drawn up already keeps its places when it only moves a little.</summary>
    static readonly Placement Click = new(Nudge: true);
    /// <summary>Meters dragged up to which vehicles stand at their normal distance, and at which they stand farthest apart.</summary>
    const float DragNormal = 40, DragWidest = 160;

    /// <summary>The mouse is held to place a formation: the wheel changes it meanwhile.</summary>
    public bool Placing => _placing && Units.Count > 0;

    /// <summary>The places shown while dragging, for the in-game test.</summary>
    public int PlacesShown => _places.Count;

    /// <summary>What the selection draws up in, or will once the drag ends.</summary>
    public Formation Shape => Placing && _placeShape is { } chosen ? chosen : _sim.ShapeOf(Units.ToList());

    public static string FormationName(Formation shape) => shape switch
    {
        Formation.Column => "Road column", Formation.Line => "Defensive line", Formation.Wedge => "Attack wedge", _ => "Block",
    };

    /// <summary>False if the mouse isn't on open ground: on an enemy, or on a bridge while attacking, a press means that.</summary>
    bool StartPlacing(Vector2 at)
    {
        if (Units.Count == 0 || _rig.MapPoint(at) is not { } p || EnemyAt(at, _sim.Map.CellAt(p)) != 0 || Tool == Tool.AttackMove && BridgeUnder(p) != null) return false;
        _placing = true;
        _placeAt = p;
        _placeShape = null;
        _pressedAt = at;
        return true;
    }

    void StopPlacing()
    {
        if (!_placing) return;
        _placing = false;
        _placeShape = null;
        _places.Clear();
        Hint = "";
    }

    void ReleasePlacing(Vector2 at)
    {
        bool drag = IsDrag(at);
        var how = Dragged(at);
        var middle = _placeAt;
        var shape = _placeShape;
        StopPlacing();
        if (Units.Count == 0) return;
        if (!drag)
        {
            // The wheel was turned without dragging: they go there in the new formation.
            if (shape is { } chosen) _sim.SetFormation(Units.ToList(), chosen, Owners.Player);
            RightClick(_pressedAt);
            return;
        }
        bool attack = Tool == Tool.AttackMove, cut = _sim.NoWayTo(Units.ToList(), middle);
        if (!ReportOrder(attack ? _sim.AttackMove(Units.ToList(), middle, Owners.Player, how) : _sim.MoveUnits(Units.ToList(), middle, Owners.Player, how))) return;
        if (cut) _main.Hud.Message("No way there: they go as near as they can");
        Ordered(attack ? "attack" : "move");
    }

    /// <summary>What a drag to a point on the screen asks for.</summary>
    Placement Dragged(Vector2 to)
    {
        var by = (_rig.MapPoint(to) ?? _placeAt) - _placeAt;
        float length = by.Length();
        return new(length < 0.5f ? default : by / length, 1 + Mathf.Clamp((length - DragNormal) / (DragWidest - DragNormal), 0, 1) * (BattleSim.MostSpread - 1), _placeShape);
    }

    /// <summary>The next formation: for the drag under way, or else for the selection at once.</summary>
    public void CycleFormation(int by)
    {
        int count = System.Enum.GetValues<Formation>().Length;
        var next = (Formation)(((int)Shape + by + count) % count);
        if (Placing) { _placeShape = next; Sound("ui_click"); }
        else SetFormation(next);
    }

    public void SetFormation(Formation shape)
    {
        if (Report(_sim.SetFormation(Units.ToList(), shape, Owners.Player))) Sound("ui_confirm");
    }

    /// <summary>Shows where everybody would stand. False if no formation is being drawn.</summary>
    bool UpdatePlacing(Vector2 mouse)
    {
        if (!Placing) { if (_placing) StopPlacing(); return false; }
        if (!IsDrag(mouse)) { _places.Clear(); return false; }
        var how = Dragged(mouse);
        var places = _sim.PlanMove(Units.ToList(), _placeAt, Owners.Player, how);
        _places.Show(_sim, places);
        int hidden = places.Count(p => p.Hidden);
        string spacing = how.Spread < 1.05f ? "normal spacing" : how.Spread > BattleSim.MostSpread - 0.05f ? "widest spacing" : $"{how.Spread:0.0} times the spacing";
        Hint = $"{(Tool == Tool.AttackMove ? "Attack in: " : "")}{FormationName(Shape)}, {spacing}{(hidden > 0 ? $", {hidden} among trees" : "")} (V or wheel: other formation; Esc: cancel)";
        return true;
    }
}
