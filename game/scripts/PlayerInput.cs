using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;
using Vec2 = System.Numerics.Vector2;

namespace LogRts.Game;

public enum Tool { None, Build, Road, RouteFrom, RouteTo, Demolish, AttackMove, Strike, LineTo, Rally, Gather, Pontoon, Bridge }

/// <summary>Turns mouse and keyboard input into selection and orders, and draws the placement previews.</summary>
public partial class PlayerInput : Node3D
{
    Main _main = null!;
    BattleSim _sim = null!;
    CameraRig _rig = null!;

    public readonly HashSet<int> Units = new();
    public int BuildingId { get; private set; }
    public Tool Tool { get; private set; }
    public int BuildType { get; private set; }
    /// <summary>Why the current tool can't act here, or what it will do.</summary>
    public string Hint { get; private set; } = "";
    /// <summary>The selection box on screen while dragging.</summary>
    public Rect2? DragBox { get; private set; }

    Vector2 _pressedAt;
    bool _pressed;
    int _roadFrom = -1, _hoverCell = -1, _routeFrom;
    /// <summary>The line whose destination is being picked.</summary>
    int _retarget;
    /// <summary>The company waiting for its gathering place to be picked: how many of each type.</summary>
    Dictionary<int, int>? _gathering;
    const string GatherHint = "Click where the company gathers (Esc or right-click: beside your closest base)";

    // A formation being placed by dragging: the mouse went down at a point of the ground, its middle, and is held.
    bool _placing;
    Vec2 _placeAt;
    /// <summary>The formation chosen during the drag, or null for the one they have.</summary>
    Formation? _placeShape;
    readonly FormationView _places = new();

    readonly MeshInstance3D _ghost = new() { Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    readonly StandardMaterial3D _ghostMaterial = new() { Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
    // A factory that can be upgraded shows the footprint of its highest level as well; it never stops the first one being placed.
    readonly MeshInstance3D _maxOutline = new() { Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    readonly StandardMaterial3D _maxOutlineMaterial = new() { Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.55f, 0.8f, 1f, 0.22f) };
    readonly MeshInstance3D _roadPreview = new()
    {
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        MaterialOverride = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(Color.FromHtml(Palette.Hazard), 0.75f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        },
    };
    // The outline of a hub's reach: who it serves, and where vehicles refuel.
    readonly MeshInstance3D _range = new() { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    readonly StandardMaterial3D _targetMaterial = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        AlbedoColor = Ui.Alarm with { A = 0.9f }, CullMode = BaseMaterial3D.CullModeEnum.Disabled, NoDepthTest = true,
    };
    readonly StandardMaterial3D _rangeMaterial = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        AlbedoColor = new Color(0.65f, 0.85f, 1, 0.55f), CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };
    (Vec2 Center, float Radius) _rangeShown;
    readonly Node3D _strike = new();
    // The selected planned road, marked over its plan.
    readonly Node3D _chosenRoad = new();
    (int Road, int Version) _roadShown;

    public PlayerInput() { }

    public PlayerInput(Main main, BattleSim sim, CameraRig rig)
    {
        _main = main; _sim = sim; _rig = rig;
        _ghost.MaterialOverride = _ghostMaterial;
        AddChild(_ghost);
        _maxOutline.MaterialOverride = _maxOutlineMaterial;
        AddChild(_maxOutline);
        _range.MaterialOverride = _rangeMaterial;
        AddChild(_range);
        AddChild(_strike);
        AddChild(_chosenRoad);
        AddChild(_roadPreview);
        AddChild(_places);
        AddChild(_span);
        _rig.WheelTaken = () => Placing;
    }

    /// <summary>For the in-game test, whose made-up mouse events don't move the real mouse.</summary>
    public Vector2? TestMouse { get; set; }

    public Building? SelectedBuilding => _sim.FindBuilding(BuildingId);

    public void SetTool(Tool tool, int buildType = 0)
    {
        StopPlacing();
        Tool = tool;
        BuildType = buildType;
        _roadFrom = -1;
        _hoverCell = -1;
        StopAimingBridge();
        if (tool == Tool.RouteFrom && SelectedBuilding is { Owner: Owners.Player } b && _sim.CanStartLine(b)) { _routeFrom = b.Id; Tool = Tool.RouteTo; }
        _ghost.Visible = tool == Tool.Build;
        _maxOutline.Visible = false;
        if (tool == Tool.Build) _ghost.Mesh = Models.Building(_sim.Data.Buildings[buildType], _sim.Data, Owners.Player);
        _roadPreview.Mesh = null;
        Hint = tool == Tool.Gather ? GatherHint : "";
        if (tool != Tool.Gather) _gathering = null; // another tool calls it off
        _main.Terrain.ShowGrid = tool is Tool.Build or Tool.Road || IsBridgeTool(tool);
        if (tool is Tool.AttackMove or Tool.Strike or Tool.Gather) _main.Hud.Mode = HudMode.Fight;
        else if (tool != Tool.None) _main.Hud.Mode = HudMode.Build;
    }

    /// <summary>Turns the bar to where the selection is handled. With nothing selected it stays as it is.</summary>
    void FollowSelection()
    {
        if (Units.Count > 0 || SelectedBuilding is { Owner: not Owners.Player }) _main.Hud.Mode = HudMode.Fight;
        else if (BuildingId != 0 || RouteId != 0 || DepositCell >= 0 || RoadId != 0 || BridgeId != 0 || BridgeWorkId != 0) _main.Hud.Mode = HudMode.Build;
    }

    /// <summary>The supply line selected, or 0.</summary>
    public int RouteId { get; private set; }

    /// <summary>The planned road selected, or 0.</summary>
    public int RoadId { get; private set; }

    /// <summary>A cell of the selected deposit, or -1.</summary>
    public int DepositCell { get; private set; } = -1;
    /// <summary>Quarter turns the next building is placed at (Building.Turn); it stays until changed.</summary>
    public int BuildTurn { get; private set; }

    public void SelectRoute(int id)
    {
        Select(0);
        RouteId = id;
        FollowSelection();
    }

    public void ChangeDestination(int route)
    {
        _retarget = route;
        SetTool(Tool.LineTo);
    }

    public void DeleteLine(int route)
    {
        if (_sim.State.Routes.Find(r => r.Id == route) is not { Owner: Owners.Player, Company: 0 }) return;
        _sim.DeleteRoute(route, Owners.Player);
        if (Tool == Tool.LineTo) SetTool(Tool.None);
        if (RouteId == route) Select(0);
        Sound("ui_confirm");
    }

    /// <summary>Selects one vehicle, from a panel that names it.</summary>
    public void SelectUnit(int id)
    {
        Select(0);
        Units.Add(id);
        FollowSelection();
        Selected();
    }

    public void Select(int building)
    {
        RouteId = 0;
        DepositCell = -1;
        RoadId = 0;
        BridgeId = BridgeWorkId = 0;
        Units.Clear();
        BuildingId = building;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } left)
        {
            if (left.Pressed)
            {
                StopPlacing();
                _pressed = true;
                _pressedAt = left.Position;
                if (Tool == Tool.AttackMove) StartPlacing(left.Position);
            }
            else if (_pressed) { _pressed = false; Release(left.Position, left.ShiftPressed); }
        }
        else if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right } right)
        {
            // Over open ground the button's release decides: a click sends them there, a drag places their formation.
            if (!right.Pressed) { if (_placing && Tool == Tool.None) ReleasePlacing(right.Position); }
            else if (Tool != Tool.None || !StartPlacing(right.Position)) RightClick(right.Position);
        }
        else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel && Placing) CycleFormation(wheel.ButtonIndex == MouseButton.WheelUp ? -1 : 1);
        else if (e is InputEventKey { Pressed: true, Echo: false } key) HandleKey(key);
    }

    /// <summary>Selects a company's vehicles; nothing happens if the number is unused.</summary>
    public void SelectCompany(int number)
    {
        var members = _sim.CompanyMembers(number, Owners.Player);
        if (members.Count == 0) return;
        SetTool(Tool.None);
        Select(0);
        Units.UnionWith(members);
        FollowSelection();
        Selected();
    }

    public void FormCompany(int number)
    {
        if (_sim.FormCompany(number, Units.ToList(), Owners.Player)) Sound("ui_confirm");
    }

    /// <summary>Has the player pick where a company of so many of each type is to gather; it is formed then.</summary>
    public void GatherCompany(Dictionary<int, int> counts)
    {
        Select(0);
        SetTool(Tool.Gather);
        _gathering = counts;
    }

    /// <summary>Forms the waiting company at a point, or beside the closest base for none, and selects it.</summary>
    void FormGathering(Vec2? at)
    {
        if (_gathering is not { } counts) return;
        var (number, error) = _sim.FormCompanyAt(counts, at ?? _sim.GatheringBesideBase(counts, Owners.Player), Owners.Player);
        // With nowhere to stand at the click, it waits for another; anything else ends it.
        if (number == 0 && error == "Units can't go there") { Report(error); return; }
        SetTool(Tool.None);
        if (!Report(error) || number == 0) return;
        Sound("ui_confirm");
        SelectCompany(number);
        Sound("move_order");
    }

    /// <summary>Puts the selected vehicles in a company with those that are in it already.</summary>
    public void AddToCompany(int number)
    {
        if (Report(_sim.AddToCompany(number, Units.ToList(), Owners.Player))) Sound("ui_confirm");
    }

    /// <summary>Takes the selected vehicles out of whatever companies they are in.</summary>
    public void LeaveCompany()
    {
        foreach (int id in Units) _sim.RemoveFromCompany(id, Owners.Player);
        Sound("ui_confirm");
    }

    public void StopSelected()
    {
        _sim.StopUnits(Units.ToList(), Owners.Player);
        ReportCutOff();
    }

    /// <summary>Asks before demolishing, or says why it can't be done.</summary>
    public void AskDemolish(int building)
    {
        if (Report(_sim.CheckDemolish(building, Owners.Player))) _main.Hud.AskDemolish(building);
    }

    public void Demolish(int building)
    {
        if (Report(_sim.Demolish(building, Owners.Player)) && BuildingId == building) Select(0);
    }

    void HandleKey(InputEventKey key)
    {
        if (_main.Hud.DemolishAsked != 0)
        {
            if (key.Keycode == Key.Escape) _main.Hud.CloseDemolish();
            else if (key.Keycode is Key.Enter or Key.KpEnter) _main.Hud.ConfirmDemolish();
            return;
        }
        if (_main.Hud.RetreatAsked)
        {
            if (key.Keycode == Key.Escape) _main.Hud.CloseRetreat();
            else if (key.Keycode is Key.Enter or Key.KpEnter) _main.Hud.ConfirmRetreat();
            return;
        }
        // The window that asks for the enemy's level takes Esc and nothing else.
        if (_main.Hud.LevelsOpen)
        {
            if (key.Keycode == Key.Escape) _main.Hud.CancelLevels();
            return;
        }
        // So does the window a campaign is started from.
        if (_main.Hud.CampaignWindowOpen)
        {
            if (key.Keycode == Key.Escape) _main.Hud.CancelCampaignWindow();
            return;
        }
        if (_main.Hud.CustomOpen)
        {
            if (key.Keycode == Key.Escape) _main.Hud.CancelCustomWindow();
            return;
        }
        // The sound window takes Esc and nothing else.
        if (_main.Hud.SoundOpen)
        {
            if (key.Keycode == Key.Escape) _main.Hud.CloseSound();
            return;
        }
        // The company panel takes the battlefield's keys while it is open.
        if (_main.Hud.OpenCompany != 0)
        {
            if (key.Keycode == Key.Escape) _main.Hud.CloseCompany();
            return;
        }
        if (_main.Hud.SuggestOpen)
        {
            if (key.Keycode == Key.Escape) _main.Hud.CloseSuggest();
            return;
        }
        if (key.Keycode is >= Key.Key0 and <= Key.Key9)
        {
            // 1 to 9, then 0 for the tenth.
            int number = key.Keycode == Key.Key0 ? 10 : (int)(key.Keycode - Key.Key0);
            if (key.CtrlPressed) FormCompany(number);
            else if (key.ShiftPressed) AddToCompany(number);
            else SelectCompany(number);
            return;
        }
        switch (key.Keycode)
        {
            case Key.Escape:
                if (Placing) { StopPlacing(); _pressed = false; }
                else if (_main.Hud.OpenGood >= 0) _main.Hud.CloseStores();
                else if (_main.Hud.ListOpen) _main.Hud.CloseList();
                else if (Tool == Tool.Gather) FormGathering(null);
                else if (Tool != Tool.None) SetTool(Tool.None);
                else if (Units.Count > 0 || BuildingId != 0 || RouteId != 0 || DepositCell >= 0 || RoadId != 0 || BridgeId != 0 || BridgeWorkId != 0) Select(0);
                else _main.Hud.ToggleMenu();
                break;
            case Key.R when Tool == Tool.Build: BuildTurn = (BuildTurn + 1) % 4; Sound("ui_click"); break;
            case Key.R: SetTool(Tool.Road); break;
            case Key.C: SetTool(Tool.RouteFrom); break;
            case Key.X: StopSelected(); break;
            case Key.U: _main.Hud.ToggleVehicles(); break;
            case Key.V when Units.Count > 0: CycleFormation(1); break;
            case Key.Tab: _main.Hud.SwitchMode(); break;
            case Key.F when Units.Count > 0: SetTool(Tool.AttackMove); break;
            case Key.M when Quietable().Count > 0: ToggleSilent(); break;
            case Key.G when Launchers().Count > 0: SetTool(Tool.Strike); break;
            case Key.Delete:
                if (SelectedBuilding != null) AskDemolish(BuildingId);
                else if (RouteId != 0) DeleteLine(RouteId);
                else if (RoadId != 0) { _sim.CancelRoad(RoadId, Owners.Player); Sound("ui_confirm"); }
                else if (BridgeWorkId != 0) CancelBridgeWork(BridgeWorkId);
                break;
        }
    }

    static void Sound(string id) => AudioDirector.Current?.Play(id);

    /// <summary>A vehicle of the selection (or of `from`) answers over the radio, in the voice of its role.</summary>
    void Say(string kind, IEnumerable<int>? from = null)
    {
        var ids = (from ?? Units).Where(id => _sim.UnitIndex(id) >= 0).ToList();
        if (ids.Count == 0) return;
        int pick = ids[System.Random.Shared.Next(ids.Count)];
        AudioDirector.Current?.Say(_sim.Data.Units[_sim.State.Units[_sim.UnitIndex(pick)].Type].Id, kind);
    }

    void Selected()
    {
        Sound("select_unit");
        Say("select");
    }

    /// <summary>Like Report, for an order to vehicles: when it can't be done, one of them says so.</summary>
    bool ReportOrder(string? error)
    {
        bool ok = Report(error);
        if (!ok) Say("deny");
        return ok;
    }

    /// <summary>Shows an order's error, if any. True when the order went through.</summary>
    bool Report(string? error)
    {
        if (error != null)
        {
            _main.Hud.Message(error);
            Sound("ui_error");
        }
        return error == null;
    }

    bool IsDrag(Vector2 to) => to.DistanceTo(_pressedAt) > 6;
    Rect2 BoxTo(Vector2 to) => new Rect2(_pressedAt, to - _pressedAt).Abs();

    void Release(Vector2 at, bool shift)
    {
        DragBox = null;
        if (_placing && Tool == Tool.AttackMove && IsDrag(at))
        {
            ReleasePlacing(at);
            if (!shift) SetTool(Tool.None);
            return;
        }
        StopPlacing();
        // Judge by where the button went down and up; the box on screen can lag a frame behind a quick drag.
        if (Tool == Tool.None && IsDrag(at)) { SelectBox(BoxTo(at), shift); return; }
        if (_rig.MapPoint(at) is not { } p) return;
        int cell = _sim.Map.CellAt(p);
        switch (Tool)
        {
            case Tool.None:
                SelectAt(at, cell, p, shift);
                break;
            case Tool.Build:
                var (x, z) = Footprint(p);
                if (Report(_sim.PlaceBuilding(BuildType, x, z, Owners.Player, BuildTurn)) && !shift) SetTool(Tool.None);
                break;
            case Tool.Road:
                if (_roadFrom < 0) _roadFrom = cell;
                else if (Report(_sim.BuildRoad(_roadFrom, cell, Owners.Player)))
                {
                    _roadFrom = shift ? cell : -1;
                    Sound("place_road");
                }
                _hoverCell = -1;
                break;
            case Tool.Pontoon or Tool.Bridge:
                ClickBridge(p, shift);
                break;
            case Tool.RouteFrom or Tool.RouteTo:
                ClickRoute(_sim.FindBuilding(_sim.Map.Occupant[cell]));
                break;
            case Tool.AttackMove:
                if (AttackAt(at, cell)) { }
                else if (BridgeUnder(p) is { } span) AttackBridge(span);
                else if (ReportOrder(_sim.AttackMove(Units.ToList(), p, Owners.Player, Click))) Ordered("attack");
                if (!shift) SetTool(Tool.None);
                break;
            case Tool.Strike:
                if (ReportOrder(_sim.LaunchStrike(Units.ToList(), p, Owners.Player))) { Sound("move_order"); Say("attack"); }
                if (!shift) SetTool(Tool.None);
                break;
            case Tool.LineTo:
                if (Report(_sim.SetRouteTarget(_retarget, _sim.Map.Occupant[cell], Owners.Player)))
                {
                    SetTool(Tool.None);
                    Sound("ui_confirm");
                }
                break;
            case Tool.Rally:
                SetRally(at, p);
                SetTool(Tool.None);
                break;
            case Tool.Gather:
                FormGathering(p);
                break;
            case Tool.Demolish:
                if (_sim.Map.Occupant[cell] != 0) AskDemolish(_sim.Map.Occupant[cell]);
                break;
        }
    }

    void ClickRoute(Building? b)
    {
        bool start = Tool == Tool.RouteFrom;
        if (b == null || !(start ? _sim.CanStartLine(b) : _sim.Def(b).Hub != null))
        {
            Report(start ? "Click a base, an entry point or a remote mine" : "Click a headquarters or forward operating base");
            return;
        }
        if (Tool == Tool.RouteFrom) { _routeFrom = b.Id; Tool = Tool.RouteTo; return; }
        if (_sim.FindBuilding(_routeFrom) is not { } from) { SetTool(Tool.None); return; }
        if (b == from) { Report("Pick a different destination"); return; }
        // A mine or well has one good and one line: a base clicked is where it goes from now on.
        if (_sim.IsRemote(from))
        {
            if (Report(_sim.CreateRoute(from.Id, b.Id, _sim.MineGood(from), 1, Owners.Player)))
            {
                Select(from.Id);
                Sound("ui_confirm");
            }
            SetTool(Tool.None);
            return;
        }
        bool asked = _main.Hud.AskForGood(from, good =>
        {
            // Another good between places that have a line already goes on that one, along with what it carries.
            var line = _sim.LineBetween(from.Id, b.Id, Owners.Player);
            if (Report(line != null ? _sim.AddGood(line.Id, good, line.From != from.Id, 2, Owners.Player) : _sim.CreateRoute(from.Id, b.Id, good, 2, Owners.Player)))
            {
                Select(from.Id);
                Sound("ui_confirm");
            }
            SetTool(Tool.None);
        });
        if (!asked) SetTool(Tool.None);
    }

    /// <summary>Screen position of a unit, or null when it can't be picked.</summary>
    Vector2? PickPoint(in Unit u)
    {
        if (u.Mode == UnitMode.Docked || u.Owner != Owners.Player) return null;
        var world = UnitsView.Ground(_sim.Map, u.Pos) + Vector3.Up * 2;
        return _rig.Camera.IsPositionBehind(world) ? null : _rig.Camera.UnprojectPosition(world);
    }

    void SelectAt(Vector2 screen, int cell, Vec2 ground, bool add)
    {
        int line = RouteId, chosen = RoadId, bridge = BridgeId;
        RouteId = 0;
        DepositCell = -1;
        RoadId = 0;
        BridgeId = BridgeWorkId = 0;
        int best = OwnUnitAt(screen) is not 0 and var own ? own : -1;
        if (!add) Units.Clear();
        BuildingId = best < 0 && _sim.FindBuilding(_sim.Map.Occupant[cell]) is { } at && _sim.InSight(at) ? at.Id : 0;
        if (best >= 0 && !Units.Add(best)) Units.Remove(best);
        // Nothing else there: perhaps a bridge on order.
        if (best < 0 && BuildingId == 0 && Units.Count == 0 && PickBridgeWork(ground)) return;
        // Or a planned road. Where two cross, clicking again takes the other.
        if (best < 0 && BuildingId == 0 && Units.Count == 0 && _sim.RoadsAt(ground, Owners.Player) is { Count: > 0 } roads)
        {
            RoadId = roads[(roads.FindIndex(r => r.Id == chosen) + 1) % roads.Count].Id;
            FollowSelection();
            Sound("ui_click");
            return;
        }
        // Or a standing or fallen bridge; a second click goes on to the supply line over it.
        if (best < 0 && BuildingId == 0 && Units.Count == 0 && PickBridge(cell, bridge)) return;
        // Or a supply line.
        if (best < 0 && BuildingId == 0 && Units.Count == 0 && (RouteId = _main.Lines.Pick(ground, line)) != 0)
        {
            FollowSelection();
            Sound("ui_click");
            return;
        }
        if (best < 0 && BuildingId == 0 && Units.Count == 0 && _sim.DepositKnown(cell))
        {
            DepositCell = cell;
            Sound("ui_click");
        }
        FollowSelection();
        if (best >= 0) Selected();
    }

    void SelectBox(Rect2 box, bool add)
    {
        if (!add) Units.Clear();
        BuildingId = 0;
        RouteId = 0;
        DepositCell = -1;
        RoadId = 0;
        BridgeId = BridgeWorkId = 0;
        var engineers = new List<int>();
        for (int i = 0; i < _sim.State.UnitCount; i++)
        {
            ref var u = ref _sim.State.Units[i];
            if (!_sim.OnHaul(u) && PickPoint(u) is { } p && box.HasPoint(p)) (_sim.IsEngineer(u) || _sim.IsTender(u.Type) ? (ICollection<int>)engineers : Units).Add(u.Id);
        }
        // Dragging over the army leaves engineers and tenders at their work; a box with only those in it takes them.
        if (Units.Count == 0) Units.UnionWith(engineers);
        FollowSelection();
        if (Units.Count > 0) Selected();
    }

    void RightClick(Vector2 at)
    {
        if (Tool == Tool.Road && _roadFrom >= 0) { _roadFrom = -1; _hoverCell = -1; return; }
        if (IsBridgeTool(Tool) && _bridgeFrom >= 0) { _bridgeFrom = -1; return; }
        if (Tool == Tool.Gather) { FormGathering(null); return; }
        if (Tool != Tool.None) { SetTool(Tool.None); return; }
        if (_rig.MapPoint(at) is not { } p) return;
        if (Units.Count == 0) { if (MakesVehicles) SetRally(at, p); return; }
        if (AttackAt(at, _sim.Map.CellAt(p))) return;
        var movers = Units.ToList();
        var engineers = movers.Where(id => _sim.UnitIndex(id) is >= 0 and var i && _sim.IsEngineer(_sim.State.Units[i])).ToList();
        // Engineers sent onto a construction site, a damaged building or bridge, or a planned road work on it; anyone else just drives there.
        int cell = _sim.Map.CellAt(p);
        if (engineers.Count > 0 && _sim.FindBuilding(_sim.Map.Occupant[cell]) is { Owner: Owners.Player, Complete: true, Health: < 1 } hurt)
        {
            // Where it can't be done they stay put, and say why.
            if (ReportOrder(_sim.AssignBuild(engineers, hurt.Id, Owners.Player)))
            {
                Sound("move_order");
                Say("work", engineers);
            }
            movers = movers.Except(engineers).ToList();
            if (movers.Count == 0) return;
        }
        else if (engineers.Count > 0 && SentToBridgeWork(engineers, p, out string? refused))
        {
            if (ReportOrder(refused))
            {
                Sound("move_order");
                Say("work", engineers);
                movers = movers.Except(engineers).ToList();
                if (movers.Count == 0) return;
            }
        }
        else if (engineers.Count > 0)
        {
            var damaged = _sim.BridgeAt(cell) is { Health: < 1 } broken ? broken : null;
            string? assigned = damaged != null ? _sim.AssignBuild(engineers, damaged.Id, Owners.Player)
                : _sim.FindBuilding(_sim.Map.Occupant[cell]) is { Owner: Owners.Player, Complete: false } site
                ? _sim.AssignBuild(engineers, site.Id, Owners.Player)
                : _sim.RoadsAt(p, Owners.Player) is { Count: > 0 } roads ? _sim.AssignBuild(engineers, roads[0].Id, Owners.Player) : "";
            if (assigned == null)
            {
                Sound("move_order");
                Say("work", engineers);
                if (damaged != null && !damaged.Funded) _main.Hud.Message($"Repairing the bridge will take {_sim.RepairCost(damaged):0} steel");
                movers = movers.Except(engineers).ToList();
                if (movers.Count == 0) return;
            }
        }
        // Damaged vehicles sent onto a Vehicle Repair Depot are repaired there.
        if (_sim.FindBuilding(_sim.Map.Occupant[cell]) is { Owner: Owners.Player, Complete: true } depot && _sim.IsRepairDepot(depot)
            && movers.Where(id => _sim.UnitIndex(id) is >= 0 and var i && _sim.State.Units[i].Health < 1).ToList() is { Count: > 0 } damagedOnes)
        {
            if (ReportOrder(_sim.SendToRepair(damagedOnes, depot.Id, Owners.Player)))
            {
                Sound("move_order");
                Say("move", damagedOnes);
            }
            movers = movers.Except(damagedOnes).ToList();
            if (movers.Count == 0) return;
        }
        // Field maintenance vehicles sent onto a damaged vehicle repair it, instead of driving into it.
        if (OwnUnitAt(at) is not 0 and var patient && _sim.State.Units[_sim.UnitIndex(patient)].Health < 1
            && movers.Where(id => id != patient && _sim.UnitIndex(id) is >= 0 and var i && _sim.IsRepairer(_sim.State.Units[i].Type)).ToList() is { Count: > 0 } menders)
        {
            // Where it can't be done they stay put, and say why.
            if (ReportOrder(_sim.RepairInField(menders, patient, Owners.Player)))
            {
                Sound("move_order");
                Say("work", menders);
            }
            movers = movers.Except(menders).ToList();
            movers.Remove(patient);
            if (movers.Count == 0) return;
        }
        bool cut = _sim.NoWayTo(movers, p);
        if (!ReportOrder(_sim.MoveUnits(movers, p, Owners.Player, Click))) return;
        if (cut) _main.Hud.Message("No way there: they go as near as they can");
        // They may have been meant to shoot it down, so say how; a bridge is there to be crossed as well.
        if (_sim.BridgeAt(cell) is { SeenDown: false } && movers.Any(id => _sim.UnitIndex(id) is >= 0 and var i && _sim.IsArmed(_sim.State.Units[i])))
            _main.Hud.Message("Moving onto the bridge. To destroy it, press F and click it");
        Ordered(); // last, so that news of vehicles out of network isn't covered
    }

    /// <summary>The player's own building is selected, and makes vehicles: a right click sets where they go.</summary>
    bool MakesVehicles => SelectedBuilding is { Owner: Owners.Player } b && _sim.MakesVehicles(b);

    /// <summary>
    /// Sets the selected building's rally point where the mouse is: on one of the player's vehicles, and so on its company, or on the
    /// ground. The building itself takes the rally point away. Null for the screen point means a click on the minimap, which is too small to
    /// pick a vehicle on.
    /// </summary>
    void SetRally(Vector2? screen, Vec2 p)
    {
        if (!MakesVehicles) return;
        int cell = _sim.Map.CellAt(p);
        int unit = screen is { } at ? OwnUnitAt(at) : 0;
        if (unit != 0)
        {
            if (!Report(_sim.SetRallyUnit(BuildingId, unit, Owners.Player))) return;
            int company = _sim.State.Units[_sim.UnitIndex(unit)].Company;
            _main.Hud.Message(company > 0 ? $"New vehicles join company {company}" : "New vehicles go to this vehicle");
        }
        else if (screen is { } over && EnemyAt(over, cell) != 0) { Report("A rally point can't be on an enemy"); return; }
        else if (_sim.Map.Occupant[cell] == BuildingId)
        {
            if (SelectedBuilding!.Rally != null) _main.Hud.Message("Rally point removed");
            _sim.ClearRally(BuildingId, Owners.Player);
        }
        else if (!Report(_sim.SetRally(BuildingId, p, Owners.Player))) return;
        Sound("ui_confirm");
    }

    /// <summary>The player's vehicle under the mouse, or 0.</summary>
    int OwnUnitAt(Vector2 screen)
    {
        int best = 0;
        float bestD = 26;
        for (int i = 0; i < _sim.State.UnitCount; i++)
            if (PickPoint(_sim.State.Units[i]) is { } p && p.DistanceTo(screen) < bestD) { best = _sim.State.Units[i].Id; bestD = p.DistanceTo(screen); }
        return best;
    }

    string RallyHint(Vector2 mouse, Vec2 p)
    {
        if (OwnUnitAt(mouse) is not 0 and var unit)
            return _sim.State.Units[_sim.UnitIndex(unit)].Company is > 0 and var company ? $"Rally point: new vehicles join company {company}" : "Rally point: new vehicles go to this vehicle";
        return _sim.Map.Occupant[_sim.Map.CellAt(p)] == BuildingId ? "Click to remove the rally point"
            : "Rally point: click where new vehicles go, or a vehicle whose company they join";
    }

    /// <summary>
    /// The bridge that can be attacked at a point, or close by: it is drawn a little past its cells at either end, and a click just off it
    /// means the bridge and not the river bank.
    /// </summary>
    Bridge? BridgeUnder(Vec2 p, float reach = 14)
    {
        Bridge? best = null;
        float bestD = reach;
        foreach (var bridge in _sim.State.Bridges)
        {
            if (bridge.Health <= 0 || !bridge.Cells.Exists(c => _sim.KnownRoad(c))) continue;
            float d = bridge.Cells.Min(c => Vec2.Distance(_sim.Map.Center(c), p));
            if (d < bestD) { best = bridge; bestD = d; }
        }
        return best;
    }

    void AttackBridge(Bridge bridge)
    {
        _main.Hud.Message("Attacking the bridge"); // first, so that a refusal or vehicles out of network replace it
        Attack(bridge.Id, _sim.BridgeCenter(bridge));
    }

    /// <summary>A click on the minimap, if it is an order: a right click to move, or the place for an order being aimed.</summary>
    public bool MapOrder(Vec2 p, bool right)
    {
        if (Tool == Tool.Gather) { FormGathering(right ? null : p); return true; }
        if (right && Tool != Tool.None) { SetTool(Tool.None); return true; }
        if (MakesVehicles && Units.Count == 0 && (right || Tool == Tool.Rally)) { SetRally(null, p); SetTool(Tool.None); return true; }
        if (Units.Count == 0 || !right && Tool is not (Tool.AttackMove or Tool.Strike)) return false;
        // A bridge is only a few pixels long there.
        if (Tool == Tool.AttackMove && BridgeUnder(p, 24) is { } span) { AttackBridge(span); SetTool(Tool.None); return true; }
        string? error = Tool switch
        {
            Tool.AttackMove => _sim.AttackMove(Units.ToList(), p, Owners.Player, Click),
            Tool.Strike => _sim.LaunchStrike(Units.ToList(), p, Owners.Player),
            _ => _sim.MoveUnits(Units.ToList(), p, Owners.Player, Click),
        };
        if (ReportOrder(error)) Ordered(Tool == Tool.AttackMove ? "attack" : "move");
        SetTool(Tool.None);
        return true;
    }

    List<int> Launchers() => Units.Where(id => _sim.UnitIndex(id) is >= 0 and var i && _sim.IsLauncher(_sim.State.Units[i])).ToList();

    /// <summary>The selected vehicles that can go silent: jammers and command posts.</summary>
    public List<int> Quietable() => Units.Where(id => _sim.UnitIndex(id) is >= 0 and var i && _sim.CanBeSilent(_sim.State.Units[i])).ToList();

    public bool AllSilent => Quietable().All(id => _sim.State.Units[_sim.UnitIndex(id)].Silent);

    /// <summary>Silent mode for the selection: on, unless all of them are silent already.</summary>
    public void ToggleSilent()
    {
        if (Report(_sim.SetSilent(Quietable(), !AllSilent, Owners.Player))) Sound("ui_confirm");
    }

    void Ordered(string kind = "move")
    {
        Sound("move_order");
        Say(kind);
        ReportCutOff();
    }

    /// <summary>Says so when part of the selection didn't get the order.</summary>
    void ReportCutOff()
    {
        int cut = Units.Count(id => _sim.UnitIndex(id) is >= 0 and var i && _sim.IsOutOfNetwork(_sim.State.Units[i]));
        int jammed = Units.Count(id => _sim.UnitIndex(id) is >= 0 and var i && _sim.IsOutOfNetwork(_sim.State.Units[i]) && _sim.IsJammed(_sim.State.Units[i]));
        if (cut > 0) _main.Hud.Message(jammed == cut ? $"{cut} jammed kept their last orders" : $"{cut} out of network kept their last orders");
    }

    /// <summary>Orders an attack if there is an enemy unit or building under the mouse.</summary>
    bool AttackAt(Vector2 screen, int cell)
    {
        if (EnemyAt(screen, cell) is not (var id and > 0)) return false;
        Attack(id, _sim.UnitIndex(id) is >= 0 and var i ? _sim.State.Units[i].Pos : _sim.FindBuilding(id)!.Center);
        return true;
    }

    void Attack(int id, Vec2 spot)
    {
        // Launch vehicles answer an attack order with a salvo at the spot; the rest go after the target.
        var launchers = Launchers();
        if (launchers.Count > 0)
        {
            if (ReportOrder(_sim.LaunchStrike(launchers, spot, Owners.Player))) { Sound("move_order"); Say("attack", launchers); }
            if (launchers.Count == Units.Count) return;
        }
        if (ReportOrder(_sim.Attack(Units.Except(launchers).ToList(), id, Owners.Player))) Ordered("attack");
    }

    int EnemyAt(Vector2 screen, int cell)
    {
        int best = 0;
        float bestD = 26;
        for (int i = 0; i < _sim.State.UnitCount; i++)
        {
            ref var u = ref _sim.State.Units[i];
            if (u.Owner == Owners.Player || !_sim.IsVisible(u) || u.Mode == UnitMode.Docked) continue;
            var world = UnitsView.Ground(_sim.Map, u.Pos) + Vector3.Up;
            if (_rig.Camera.IsPositionBehind(world)) continue;
            float d = _rig.Camera.UnprojectPosition(world).DistanceTo(screen);
            if (d < bestD) { best = u.Id; bestD = d; }
        }
        if (best != 0) return best;
        return _sim.FindBuilding(_sim.Map.Occupant[cell]) is { Owner: not Owners.Player } b && _sim.IsVisible(b) ? b.Id : 0;
    }

    /// <summary>The footprint corner that centers the current building on a point.</summary>
    (int X, int Z) Footprint(Vec2 p)
    {
        var (w, h) = _sim.Data.Buildings[BuildType].Footprint(1, BuildTurn);
        return (Mathf.RoundToInt(p.X / MapState.CellSize - w * 0.5f), Mathf.RoundToInt(p.Y / MapState.CellSize - h * 0.5f));
    }

    /// <summary>The middle of a rectangle of cells.</summary>
    static Vec2 Middle(int x, int z, int w, int h) => new Vec2(x + w * 0.5f, z + h * 0.5f) * MapState.CellSize;

    public override void _Process(double delta)
    {
        Units.RemoveWhere(id => _sim.UnitIndex(id) < 0); // destroyed
        if (SelectedBuilding is { } chosen && !_sim.InSight(chosen)) BuildingId = 0; // slipped out of sight
        if (Tool is Tool.AttackMove or Tool.Strike && Units.Count == 0) SetTool(Tool.None);
        if (Tool == Tool.Rally && !MakesVehicles) SetTool(Tool.None);
        if (Tool == Tool.LineTo && !_sim.State.Routes.Exists(r => r.Id == _retarget)) SetTool(Tool.None);
        if (RoadId != 0 && _sim.FindRoad(RoadId) == null) RoadId = 0; // laid or called off
        DropLostBridges();
        UpdateChosenRoad();
        var mouse = TestMouse ?? GetViewport().GetMousePosition();
        UpdateStrikeRings(mouse);
        DragBox = _pressed && Tool == Tool.None && IsDrag(mouse) ? BoxTo(mouse) : null;
        UpdateRange(mouse);
        if (UpdatePlacing(mouse)) return;

        if (Tool == Tool.None || _rig.MapPoint(mouse) is not { } p) return;
        switch (Tool)
        {
            case Tool.Build:
                var (x, z) = Footprint(p);
                var def = _sim.Data.Buildings[BuildType];
                var (w, h) = def.Footprint(1, BuildTurn);
                string? error = _sim.CheckPlacement(BuildType, x, z, Owners.Player, turn: BuildTurn);
                _ghost.Position = UnitsView.Ground(_sim.Map, Middle(x, z, w, h));
                _ghost.Rotation = Models.TurnedBy(BuildTurn);
                _ghostMaterial.AlbedoColor = error == null ? new Color(0.45f, 0.95f, 0.55f, 0.6f) : new Color(0.95f, 0.5f, 0.3f, 0.5f);
                var (topX, topZ, topW, topH) = BattleSim.Grown(x, z, w, h, BuildTurn, def.SizeAt(def.MaxLevel)[1]);
                _maxOutline.Visible = def.MaxLevel > 1;
                _maxOutline.Mesh = new BoxMesh { Size = new Vector3(topW * MapState.CellSize, 0.3f, topH * MapState.CellSize) };
                _maxOutline.Position = UnitsView.Ground(_sim.Map, Middle(topX, topZ, topW, topH)) + Vector3.Up * 0.2f;
                Hint = error ?? $"Place {def.Name} (R to turn; hold Shift to place several)";
                break;
            case Tool.Road: PreviewRoad(_sim.Map.CellAt(p)); break;
            case Tool.Pontoon or Tool.Bridge: PreviewBridge(p); break;
            case Tool.RouteFrom: Hint = "Convoy route: click where the goods are loaded"; break;
            case Tool.RouteTo: Hint = "Convoy route: click where the goods go"; break;
            case Tool.Demolish: Hint = "Click a building to demolish it"; break;
            case Tool.LineTo: Hint = "Change destination: click a headquarters or forward operating base"; break;
            case Tool.Rally: Hint = RallyHint(mouse, p); break;
            case Tool.Gather: Hint = GatherHint; break;
            case Tool.Strike:
                Hint = "Drone strike: click the area to hunt (hold Shift for more salvos)";
                break;
            case Tool.AttackMove:
                Hint = BridgeUnder(p) != null && EnemyAt(mouse, _sim.Map.CellAt(p)) == 0 ? "Click to destroy this bridge" : "Attack-move: click where to fight toward, or a bridge to destroy it. Drag to place a formation";
                break;
        }
    }

    /// <summary>While aiming a strike: each launcher's reach, and the area the drones will hunt. While aiming an attack: the bridge under the mouse. And the selected deposit.</summary>
    void UpdateStrikeRings(Vector2 mouse)
    {
        foreach (var c in _strike.GetChildren()) c.QueueFree();
        if (ChosenBridgeRing() is { } ring) _strike.AddChild(ring);
        if (DepositCell >= 0 && _sim.DepositAt(DepositCell) is { } deposit)
            _strike.AddChild(new MeshInstance3D
            {
                Mesh = LogisticsOverlay.Ring(_sim.Map, deposit.Center, deposit.Cells.Max(c => Vec2.Distance(_sim.Map.Center(c), deposit.Center)) + MapState.CellSize),
                MaterialOverride = _rangeMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        // The bridge that a click would attack is ringed in red.
        if (Tool == Tool.AttackMove && _rig.MapPoint(mouse) is { } over && BridgeUnder(over) is { } target && EnemyAt(mouse, _sim.Map.CellAt(over)) == 0)
        {
            var middle = _sim.BridgeCenter(target);
            float radius = target.Cells.Max(c => Vec2.Distance(_sim.Map.Center(c), middle)) + MapState.CellSize;
            _strike.AddChild(new MeshInstance3D { Mesh = LogisticsOverlay.Ring(_sim.Map, middle, radius), MaterialOverride = _targetMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        if (Tool != Tool.Strike) return;
        var launchers = Launchers().Select(id => _sim.State.Units[_sim.UnitIndex(id)]).ToList();
        void Ring(Vec2 at, float radius) =>
            _strike.AddChild(new MeshInstance3D { Mesh = LogisticsOverlay.Ring(_sim.Map, at, radius), MaterialOverride = _rangeMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        foreach (var u in launchers) Ring(u.Pos, _sim.Data.Units[u.Type].Drones!.Range);
        if (launchers.Count > 0 && _rig.MapPoint(mouse) is { } p) Ring(p, _sim.Data.Units[launchers[0].Type].Drones!.Leash);
    }

    /// <summary>A band along what is still to be laid of the selected road.</summary>
    void UpdateChosenRoad()
    {
        var shown = (RoadId, RoadId == 0 ? 0 : _sim.RoadQueueVersion);
        if (shown == _roadShown) return;
        _roadShown = shown;
        foreach (var c in _chosenRoad.GetChildren()) c.QueueFree();
        if (_sim.FindRoad(RoadId) is not { } road) return;
        var cells = road.Queue.ToHashSet();
        foreach (var run in RoadGeometry.Runs(_sim.Map.Size, cells.Contains))
        {
            var line = RoadGeometry.Smooth(run.ConvertAll(_sim.Map.Center));
            if (line.Length == 1) line = new[] { line[0] - new Vec2(3.5f, 0), line[0] + new Vec2(3.5f, 0) };
            _chosenRoad.AddChild(new MeshInstance3D { Mesh = LogisticsOverlay.Ribbon(_sim.Map, line, 3), MaterialOverride = _rangeMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
    }

    /// <summary>Shows the reach of the hub being placed, or else of the selected one.</summary>
    void UpdateRange(Vector2 mouse)
    {
        (Vec2 Center, float Radius) wanted = default;
        if (Tool == Tool.Build && _sim.Data.Buildings[BuildType].Hub != null && _rig.MapPoint(mouse) is { } p)
        {
            var (x, z) = Footprint(p);
            var (w, h) = _sim.Data.Buildings[BuildType].Footprint(1, BuildTurn);
            wanted = (Middle(x, z, w, h), _sim.StatsFor(Owners.Player).Buildings[BuildType].HubRadius);
        }
        else if (SelectedBuilding is { Owner: Owners.Player } b && _sim.Def(b).Hub != null) wanted = (b.Center, _sim.StatsOf(b).HubRadius);

        _range.Visible = wanted.Radius > 0;
        if (!_range.Visible || wanted == _rangeShown) return;
        _rangeShown = wanted;
        _range.Mesh = LogisticsOverlay.Ring(_sim.Map, wanted.Center, wanted.Radius);
    }

    /// <summary>What a road across water would cost with the bridge it needs, or else why there is none.</summary>
    string WhyNoRoad(int from, int to)
    {
        if (_sim.PlanRoad(from, to, Owners.Player, bridges: true) is { } over)
            return $"A road stops at the water: build a bridge there first. Road and bridge together cost {_main.Hud.CostText(_sim.RoadCost(over).Select(MathF.Ceiling).ToArray())}";
        return _sim.NoRoad(from, to, Owners.Player);
    }

    /// <summary>Where a new bridge would make a road less than half as long: what both would cost. The road tool itself goes round.</summary>
    string ShorterWithBridge(int[] round)
    {
        if (_sim.PlanRoad(round[0], round[^1], Owners.Player, bridges: true) is not { } over || _sim.RoadLength(over) * 2 > _sim.RoadLength(round)) return "";
        return $". With a new bridge {_sim.RoadLength(over):0} m, together {_main.Hud.CostText(_sim.RoadCost(over).Select(MathF.Ceiling).ToArray())}";
    }

    void PreviewRoad(int cell)
    {
        if (cell == _hoverCell) return;
        _hoverCell = cell;
        var path = _roadFrom < 0 ? new[] { cell } : _sim.PlanRoad(_roadFrom, cell);
        var line = path == null ? System.Array.Empty<Vec2>() : RoadGeometry.Smooth(System.Array.ConvertAll(path, _sim.Map.Center));
        // A single cell (the start not yet chosen) shows as a short stub.
        if (line.Length == 1) line = new[] { line[0] - new Vec2(3.5f, 0), line[0] + new Vec2(3.5f, 0) };
        _roadPreview.Mesh = line.Length > 1 ? LogisticsOverlay.Ribbon(_sim.Map, line, 7) : null;
        Hint = _roadFrom < 0 ? "Road: click the start, then the end" : path == null ? WhyNoRoad(_roadFrom, cell)
            : $"Road: {_sim.RoadLength(path):0} m, costs {_main.Hud.CostText(_sim.RoadCost(path))} (hold Shift to continue){ShorterWithBridge(path)}";
    }
}
