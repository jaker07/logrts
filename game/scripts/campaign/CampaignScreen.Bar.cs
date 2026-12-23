using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// The bar at the bottom: the three modes, the place it is about, and what that mode has there. The overlay switches.
public partial class CampaignScreen
{
    enum Mode { Military, Economy, Research }

    Mode _mode = Mode.Military;
    VBoxContainer _info = null!;
    HBoxContainer _content = null!;
    VBoxContainer _switches = null!;

    void BuildBar()
    {
        var panel = new PanelContainer { Name = "CampaignBar" };
        Widgets.Pin(panel, _root, 0.5f, 1, 0, 0);
        var row = Ui.Spaced(new HBoxContainer(), 12);
        row.CustomMinimumSize = new Vector2(1740, 168);
        panel.AddChild(row);
        var modes = Ui.Spaced(new VBoxContainer(), 4);
        modes.Alignment = BoxContainer.AlignmentMode.Center;
        row.AddChild(modes);
        foreach (var (mode, icon, tip) in new[]
        {
            (Mode.Military, "mode_fight", "Military: forces and attacks"),
            (Mode.Economy, "mode_economy", "Economy: stocks, industry, production and building (Tab goes through the modes)"),
            (Mode.Research, "mode_research", "Research: what is being worked on, and the tree of technologies"),
        })
        {
            var m = mode;
            var button = Ui.Glyph($"Mode{mode}", icon, 26, () => SetMode(m), tip, toggle: true);
            button.Text = mode.ToString();
            button.IconAlignment = HorizontalAlignment.Left;
            button.Alignment = HorizontalAlignment.Left;
            button.AddThemeFontSizeOverride("font_size", 15);
            button.AddThemeConstantOverride("h_separation", 10);
            button.CustomMinimumSize = new Vector2(118, 46);
            button.ButtonPressed = mode == _mode;
            modes.AddChild(button);
        }
        row.AddChild(Ui.Rule());
        _info = Ui.Spaced(new VBoxContainer(), 3);
        _info.CustomMinimumSize = new Vector2(220, 0);
        row.AddChild(_info);
        row.AddChild(Ui.Rule());
        var scroll = new ScrollContainer { VerticalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        row.AddChild(scroll);
        _content = Ui.Spaced(new HBoxContainer(), 14);
        scroll.AddChild(_content);

        var switches = new PanelContainer { Name = "CampaignOverlays" };
        Widgets.Pin(switches, _root, 1, 1, 0, 0);
        _switches = Ui.Spaced(new VBoxContainer(), 2);
        switches.AddChild(_switches);
        foreach (var (overlay, icon, tip) in new[]
        {
            (Overlay.Supply, "route", "Supply: what your links can carry and how full they were"),
            (Overlay.Resources, "overlay_deposits", "Resources: deposits by region, larger figures give more"),
            (Overlay.Industry, "bld_factory", "Industry: the facilities of your side's regions"),
            (Overlay.Intelligence, "intel", "Intelligence: what is thought to be on the other side, how sure, and how old"),
        })
        {
            var shown = overlay;
            var button = Ui.Glyph($"Overlay{overlay}", icon, 24, () => { }, tip, toggle: true);
            button.Pressed += () =>
            {
                View.Shown = button.ButtonPressed ? shown : Overlay.None;
                foreach (var other in _switches.GetChildren().OfType<Button>())
                    if (other != button && other.Name != "OverlayFronts") other.SetPressedNoSignal(false);
            };
            _switches.AddChild(button);
        }
        var fronts = Ui.Glyph("OverlayFronts", "front", 24, () => { }, "Front lines: where the two sides touch", toggle: true);
        fronts.ButtonPressed = true;
        fronts.Pressed += () => View.Fronts = fronts.ButtonPressed;
        _switches.AddChild(fronts);
    }

    void SetMode(Mode mode)
    {
        _mode = mode;
        CancelPick();
        Changed();
    }

    void RefreshBar()
    {
        foreach (Mode mode in System.Enum.GetValues<Mode>())
            ((Button)_root.FindChild($"Mode{mode}", true, false)).SetPressedNoSignal(mode == _mode);
        RefreshInfo();
        Ui.Clear(_content);
        if (_mode == Mode.Economy) EconomyBar(_content);
        else if (_mode == Mode.Research) ResearchBar(_content);
        else MilitaryBar(_content);
    }

    /// <summary>What and whose the place is.</summary>
    void RefreshInfo()
    {
        Ui.Clear(_info);
        bool home = Place == CampaignSim.Home;
        var head = Ui.Spaced(new HBoxContainer(), 8);
        _info.AddChild(head);
        var name = Ui.Text(NameOf(Place), 19);
        name.Name = "CampaignPlace";
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(name);
        if (!home) head.AddChild(Ui.Glyph("PlaceHome", "bld_headquarters", 18, () => GoTo(CampaignSim.Home), "Your home economy, off the map"));
        if (home)
        {
            _info.AddChild(Line("flag", $"{NationName(Me)}, off the map", Ui.Dim, 0, 14));
            _info.AddChild(Line("", $"Stores {Data.Rules.Storage.Home:N0} of each good", Ui.Dim, 0, 14));
            _info.AddChild(Line("", $"Vehicles in the pool: {V.Own.Pool.Sum()}", Ui.Dim, 0, 14));
            return;
        }
        var region = V.Map(Place);
        name.MouseFilter = Control.MouseFilterEnum.Stop;
        name.TooltipText = Data.Descriptions.Regions.GetValueOrDefault(region.Def.Id, "");
        _info.AddChild(Line("flag", $"{NationName(V.Controller(Place))}  ·  {region.Def.Terrain.Replace("industrial_mixed", "industrial")}"
            + (region.Def.Key ? "  ·  key" : ""), V.IsEnemy(Place) ? Palette.Enemy.Lightened(0.35f) : Ui.Dim, 0, 14));
        var state = Sim.State.Regions[Place];
        var levels = Ui.Spaced(new HBoxContainer(), 12);
        _info.AddChild(levels);
        Figure(levels, "road", $"{state.Road}", "Road level: what trucks can carry through it");
        Figure(levels, "rail", $"{state.Rail}", "Rail level: carries far more than road, and forces move along it");
        if (region.Coastal) Figure(levels, "map_port", $"{state.Port}", "Port level: goods by sea");
        var deposits = Ui.Spaced(new HBoxContainer(), 4);
        _info.AddChild(deposits);
        for (int g = 0; g < region.Deposits.Length; g++)
        {
            if (region.Deposits[g] <= 0) continue;
            var picture = Widgets.GoodPicture(Data.Game.Goods[g], 16);
            picture.MouseFilter = Control.MouseFilterEnum.Stop;
            picture.TooltipText = $"Deposit of {GoodName(g).ToLowerInvariant()}, size {region.Deposits[g]}";
            deposits.AddChild(picture);
            deposits.AddChild(Ui.Text($"{region.Deposits[g]}  ", 14));
        }
        SeenToBurn(_info);
        if (V.Region(Place) is { } friendly)
        {
            var more = Ui.Spaced(new HBoxContainer(), 12);
            _info.AddChild(more);
            Figure(more, "fort", $"{friendly.Fortification}", "Fortification: cover for whoever defends it");
            if (friendly.TransportDamage > 0.01f) Figure(more, "alert", $"{friendly.TransportDamage:P0}", "Damage to its roads, rail and port", Ui.Warn);
            if (friendly.Unsettled > 0) Figure(more, "clock", $"{friendly.Unsettled}", "Turns until it gives you all it can" + (V.TurnsToLaunch(Place) is > 0 and var wait ? $". An offensive can start from it in {wait}." : ""), Ui.Warn);
        }
        else
        {
            var seen = V.Seen(Place);
            _info.AddChild(Line("intel", seen.Turn < 0 ? "Never seen" : $"≈{seen.Strength:0} strength ±{seen.Error * 100:0}%, {(V.Age(Place) == 0 ? "now" : $"{V.Age(Place)} turns old")}", null, 0, 14));
        }
    }
}
