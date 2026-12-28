using System;
using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

// The bar at the bottom: a switch between building and fighting, and what the mode has to offer for the selection.
// Its size never changes, so that the switch is always in the same place.
public partial class Hud
{
    public const float BarWidth = 1180, BarHeight = 176;

    HudMode _mode = HudMode.Build;
    HBoxContainer _buildSide = null!, _fightSide = null!;
    readonly Pane _buildPane = new(), _sidePane = new(), _fightPane = new(), _commandPane = new();

    /// <summary>What the bar is for just now. Tab switches; selecting something switches to where it is handled.</summary>
    public HudMode Mode
    {
        get => _mode;
        set
        {
            _mode = value;
            _buildSide.Visible = value == HudMode.Build;
            _fightSide.Visible = value == HudMode.Fight;
            _nextUpdate = 0;
        }
    }

    public void SwitchMode() => Mode = Mode == HudMode.Build ? HudMode.Fight : HudMode.Build;

    void BuildBar(Control root)
    {
        var bar = new PanelContainer { Name = "Bar", CustomMinimumSize = new Vector2(BarWidth, BarHeight) };
        bar.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Back, 10, 8, new Color(1, 1, 1, 0.85f), Side.Left));
        Pin(bar, root, 0.5f, 1, 0, Margin);
        var row = Ui.Spaced(new HBoxContainer(), 12);
        bar.AddChild(row);

        var modes = Ui.Spaced(new VBoxContainer(), 4);
        row.AddChild(modes);
        foreach (var (mode, name, icon) in new[] { (HudMode.Build, "Build", "mode_build"), (HudMode.Fight, "Fight", "mode_fight") })
        {
            var b = Ui.Button(name, () => Mode = mode, $"{name} mode (Tab switches)", toggle: true);
            b.Name = $"Mode{name}";
            b.ThemeTypeVariation = "Glyph";
            b.Icon = Ui.Icon(icon, 34);
            b.IconAlignment = HorizontalAlignment.Center;
            b.VerticalIconAlignment = VerticalAlignment.Top;
            b.AddThemeFontSizeOverride("font_size", 14);
            b.CustomMinimumSize = new Vector2(68, 0);
            b.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            _toolButtons.Add((b, () => _mode == mode));
            modes.AddChild(b);
        }
        row.AddChild(Ui.Rule());

        HBoxContainer Side_()
        {
            var side = Ui.Spaced(new HBoxContainer(), 12);
            side.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(side);
            return side;
        }
        void Fill(Pane pane, Container side, bool wide)
        {
            pane.Box = Ui.Spaced(new HBoxContainer(), 14);
            if (wide) pane.Box.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            side.AddChild(pane.Box);
        }
        _buildSide = Side_();
        BuildCategories(_buildSide);
        Fill(_buildPane, _buildSide, true);
        BuildTools(_buildSide);

        _fightSide = Side_();
        Fill(_fightPane, _fightSide, true);
        Fill(_commandPane, _fightSide, false);
        _fightSide.AddChild(Ui.Rule());
        _cards = Ui.Spaced(new GridContainer { Columns = 5 }, 6);
        _cards.CustomMinimumSize = new Vector2(5 * CardSize.X + 4 * 6, 0);
        _cards.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _fightSide.AddChild(_cards);
        Mode = HudMode.Build;
    }

    void UpdateBar()
    {
        var b = _input.SelectedBuilding;
        if (_mode == HudMode.Build)
        {
            if (b == null && _sim.State.Routes.Find(r => r.Id == _input.RouteId) is { } line)
            {
                string key = $"r{line.Id} d{string.Join(",", line.Places.Select(p => $"{p.Type}:{p.Out}:{p.Back}"))} c{line.Convoys.Count} f{line.From} t{line.To}"
                    + $" m{string.Join(",", line.Rules.Select(r => $"{r.Good}:{r.Max}:{r.Full}"))}";
                _buildPane.Show(key, into => ShowRoute(into, line));
                _sidePane.Show(key, into => ShowRouteCount(into, line));
            }
            else if (b is { Owner: Owners.Player })
            {
                var routes = _sim.State.Routes.Where(r => r.Company == 0 && (r.From == b.Id || r.To == b.Id)).ToList();
                _buildPane.Show($"b{b.Id} {b.Complete} {b.Level} {b.Hub == null} {b.NoLine} {string.Join(",", routes.Select(r => $"{r.Id}:{r.To}:{r.Escorted}:{string.Join(".", r.Goods)}"))}",
                    into => ShowBuilding(into, b, routes));
                _sidePane.Show($"q{b.Id} {string.Join(",", b.Queue)}", into => ShowQueue(into, b));
            }
            else if (b == null && _sim.FindRoad(_input.RoadId) is { } road)
            {
                _buildPane.Show($"road {road.Id}", into => ShowRoad(into, road.Id));
                _sidePane.Show("none", _ => () => { });
            }
            else if (b == null && _sim.FindBridgeWork(_input.BridgeWorkId) is { } work)
            {
                _buildPane.Show($"work {work.Id}", into => ShowBridgeWork(into, work.Id));
                _sidePane.Show("none", _ => () => { });
            }
            else if (b == null && _sim.FindBridge(_input.BridgeId) is { } bridge)
            {
                _buildPane.Show($"bridge {bridge.Id}", into => ShowBridge(into, bridge.Id));
                _sidePane.Show("none", _ => () => { });
            }
            else if (_input.DepositCell >= 0)
            {
                _buildPane.Show($"deposit {_input.DepositCell}", ShowDeposit);
                _sidePane.Show("none", _ => () => { });
            }
            else
            {
                _buildPane.Show($"palette {_category}", ShowPalette);
                _sidePane.Show("about", ShowDescribed);
            }
            return;
        }
        GroupUnits();
        if (b != null && b.Owner != Owners.Player) _fightPane.Show($"b{b.Id}", into => ShowBuilding(into, b, new()));
        else _fightPane.Show($"units {_chosen} {string.Join(",", _groups.Keys)}", ShowUnits);
        _commandPane.Show($"{_chosen} {_groups.Keys.Any(t => _sim.Data.Units[t].Drones != null)} {SelectedCompany()} {InCompany()}", ShowCommands);
        UpdateCards();
    }

    static Action StatRow(Container into, string icon, Color color, Func<(float Share, string Text, int Level)?> read, float width = 140) =>
        Widgets.StatRow(into, icon, color, read, width);
}
