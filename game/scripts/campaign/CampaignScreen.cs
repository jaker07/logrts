using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

/// <summary>
/// The campaign on screen (UI_GUIDE.md, section 11): the theater map, the national figures at the top, the bar at the
/// bottom and the windows over them. It reads the campaign through its <see cref="NationView"/> and changes it only by
/// giving orders; after any change it builds what it shows again.
/// </summary>
public partial class CampaignScreen : CanvasLayer
{
    /// <summary>Height kept clear of the map for the panels at the top and bottom.</summary>
    public const float Top = 92, Bottom = 200;

    readonly Main _main;
    public CampaignSim Sim { get; }
    public TheaterView View { get; private set; } = null!;
    int Me => Sim.State.PlayerNation;
    NationView V { get; set; } = null!;
    CampaignData Data => Sim.Data;
    /// <summary>The place the bar is about: a region, or home.</summary>
    public int Place { get; private set; } = CampaignSim.Home;

    Control _root = null!;
    bool _stale = true;
    readonly List<Sheet> _sheets = new();
    Question _question = null!;
    Dropdown _list = null!;
    Label _message = null!;
    double _messageUntil, _now;
    SoundWindow _sound = null!;

    public CampaignScreen(Main main, CampaignSim sim)
    {
        _main = main;
        Sim = sim;
    }

    public override void _Ready()
    {
        _root = new Control { Theme = Ui.MakeTheme(), MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_root);
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        V = Sim.View(Me);

        View = new TheaterView(Sim);
        _root.AddChild(View);
        View.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        View.SelectionChanged += SelectionChanged;
        View.Commanded += Command;
        View.BridgesPressed += ShowBridges;

        BuildTop();
        BuildTurn();
        BuildBattleWindow();
        BuildNews();
        BuildGuide();
        BuildTour();
        BuildBar();
        _list = new Dropdown(_root, "FigureDrop", FigureWidth);
        _list.SetShade(0.94f);
        BuildReports();
        BuildEconomyWindows();
        BuildResearchWindow();
        BuildMilitaryWindows();
        BuildSystemWindows();
        _message = Ui.Text("", 17, Ui.Warn);
        _message.HorizontalAlignment = HorizontalAlignment.Center;
        Widgets.Pin(_message, _root, 0.5f, 1, 0, Bottom + 8);
        _question = new Question(_root, "Campaign");
        _sound = new SoundWindow(_root, () => _menu.Show());
        Refresh();
        if (Sim.State.Over) _end.Show();
        else if (Sim.State.Battle != null) _battle.Show();
    }

    public override void _Process(double delta)
    {
        _now += delta;
        if (_message.Text != "" && _now > _messageUntil) _message.Text = "";
        if (_stale) Refresh();
        PlaceTour();
        TendDrop();
        // A battle can't be passed over: its window comes back when the menu or another is closed.
        if (Sim.State.Battle != null && !_sheets.Any(s => s.Open) && !_sound.IsOpen) _battle.Show();
    }

    /// <summary>Something changed: build the figures again before the next frame is drawn.</summary>
    void Changed() => _stale = true;

    void Refresh()
    {
        _stale = false;
        V = Sim.View(Me);
        if (_force != 0 && V.Forces.All(f => f.Id != _force)) _force = 0;
        View.Attacks = Sim.State.Over ? new Dictionary<int, float>() : V.Attacks().GroupBy(a => a.Target).ToDictionary(g => g.Key, g => g.Max(a => a.Forecast.Chance));
        RefreshTop();
        RefreshTurn();
        RefreshBar();
        foreach (var sheet in _sheets)
            if (sheet.Open) sheet.Rebuild();
        if (_list.Open) FillDrop();
        ShowGrid();
        View.Redraw();
    }

    public void Message(string text)
    {
        _message.Text = text;
        _messageUntil = _now + 4;
    }

    // ---- Orders ----

    bool Give(CampaignOrder order)
    {
        string? refusal = No(order) ?? Sim.Give(Me, order);
        if (refusal != null) Message(refusal);
        Changed();
        return refusal == null;
    }

    /// <summary>Splits or merges forces, which happens at once.</summary>
    bool Regroup(CampaignOrder order)
    {
        string? refusal = Sim.Regroup(Me, order);
        if (refusal != null) Message(refusal);
        Changed();
        return refusal == null;
    }

    /// <summary>Takes back the waiting orders that a new one replaces.</summary>
    void Withdraw<T>(Func<T, bool> same) where T : CampaignOrder
    {
        foreach (var order in Sim.View(Me).WaitingFor<T>().Where(same).ToList()) Sim.Withdraw(Me, order);
        Changed();
    }

    // ---- Places ----

    string NameOf(int place) => place == CampaignSim.Home ? "Home" : Data.Theater.Regions[place].Def.Name;

    void SelectionChanged()
    {
        Place = View.Selected < 0 ? CampaignSim.Home : View.Selected;
        _force = 0;
        // A single force needs no choosing. Others' land has nothing to show but what can be done against it.
        if (Place != CampaignSim.Home)
        {
            var here = V.ForcesIn(Place).ToList();
            if (here.Count == 1) _force = here[0].Id;
            if (!V.IsFriendly(Place)) _mode = Mode.Military;
        }
        _list.Close();
        AudioDirector.Current?.Play("ui_click");
        Changed();
    }

    /// <summary>A right click on the map, as in a battle: the chosen force goes to a friendly region, and any other is attacked.</summary>
    void Command(int region)
    {
        if (Sim.State.Over || region < 0) return;
        // Where a treaty lets it pass, a right click moves; attacking there is asked for with the Attack button.
        if (!V.IsFriendly(region) && !(V.MayEnter(region) && Chosen != null)) AskAttack(region);
        else if (Chosen is { } force && force.Region != region)
        {
            Withdraw<MoveForce>(o => o.Force == force.Id);
            Give(new MoveForce { Force = force.Id, To = region });
        }
        else Message("Choose one of your forces first, then right-click where it should go");
    }

    /// <summary>Shows a place in the bar and on the map.</summary>
    void GoTo(int place)
    {
        CloseWindows();
        if (place == CampaignSim.Home) View.Select(-1);
        else View.GoTo(place);
    }

    // ---- Windows ----

    /// <summary>A window over the map; at most one is open. It is built again from the campaign whenever that changes.</summary>
    sealed class Sheet
    {
        readonly ColorRect _shade;
        readonly VBoxContainer _column;
        readonly Action<VBoxContainer> _build;
        readonly List<Sheet> _all;
        public string Name { get; }
        public bool Open => _shade.Visible;
        public event Action? Closed;

        public Sheet(CampaignScreen screen, string name, float width, Action<VBoxContainer> build)
        {
            Name = name;
            _build = build;
            _all = screen._sheets;
            (_shade, _column) = Widgets.Window(screen._root, name, width);
            _all.Add(this);
        }

        public void Show()
        {
            foreach (var other in _all) other.Close();
            _shade.Visible = true;
            _shade.MoveToFront();
            Rebuild();
        }

        public void Rebuild()
        {
            Ui.Clear(_column);
            _build(_column);
        }

        public void Close()
        {
            if (!Open) return;
            _shade.Visible = false;
            Closed?.Invoke();
        }
    }

    void CloseWindows()
    {
        foreach (var sheet in _sheets) sheet.Close();
        _list.Close();
    }

    /// <summary>A window's heading with its close button.</summary>
    void Title(VBoxContainer into, string icon, string title, Sheet sheet)
    {
        var head = Ui.Spaced(new HBoxContainer(), 10);
        into.AddChild(head);
        head.AddChild(Ui.Picture(icon, 22));
        var label = Ui.Text(title, 20);
        label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(label);
        Explain(head, into, sheet);
        head.AddChild(Ui.Glyph(sheet.Name + "Close", "close", 18, sheet.Close, "Close (Esc)"));
    }

    // ---- Small parts ----

    /// <summary>A button that gives an order, or does something: unavailable with the reason when the order would be refused.</summary>
    static Button Act(string name, string text, string icon, Action pressed, string tooltip, string? refusal = null)
    {
        var b = Ui.Button(text, pressed, refusal == null ? tooltip : $"{tooltip}\n{refusal}");
        b.Name = name;
        if (icon != "") b.Icon = Ui.Icon(icon, 18);
        b.Disabled = refusal != null;
        b.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        return b;
    }

    static HBoxContainer Line(string icon, string text, Color? color = null, float width = 0, int size = 15)
    {
        var row = Ui.Spaced(new HBoxContainer(), 8);
        if (icon != "") row.AddChild(Ui.Picture(icon, 18, color));
        var label = Ui.Text(text, size, color);
        if (width > 0)
        {
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.CustomMinimumSize = new Vector2(width, 0);
        }
        row.AddChild(label);
        return row;
    }

    /// <summary>A row of a list that leads somewhere when pressed.</summary>
    static Button Row(string name, string icon, Color color, string text, Action pressed, string tooltip = "")
    {
        var b = Ui.Button(text, pressed, tooltip);
        b.Name = name;
        b.ThemeTypeVariation = "Glyph";
        b.Icon = Ui.Icon(icon, 18);
        b.Alignment = HorizontalAlignment.Left;
        foreach (string state in new[] { "normal", "hover", "pressed", "focus" }) b.AddThemeColorOverride($"icon_{state}_color", color);
        b.AddThemeColorOverride("icon_hover_pressed_color", color);
        b.AddThemeConstantOverride("h_separation", 10);
        return b;
    }

    /// <summary>What a window is for, in a sentence or two under its heading: what it does, what it costs, when it happens, what it rules out.</summary>
    static Label Intro(VBoxContainer into, string text, float width)
    {
        var label = Ui.Text(text, 15, Ui.Dim);
        label.Name = "Intro";
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(width, 0);
        into.AddChild(label);
        return label;
    }

    static ScrollContainer Scroll(Control content, float height)
    {
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(0, height) };
        content.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll.AddChild(content);
        return scroll;
    }

    static Label Cell(Container into, string text, float width, Color? color = null, int size = 15, bool right = false)
    {
        var label = Ui.Text(text, size, color);
        label.CustomMinimumSize = new Vector2(width, 0);
        label.VerticalAlignment = VerticalAlignment.Center;
        if (right) label.HorizontalAlignment = HorizontalAlignment.Right;
        label.ClipText = true;
        into.AddChild(label);
        return label;
    }

    string UnitIcon(int unit) => Ui.UnitIcon(Data.Game.Units[unit]);
    string GoodIcon(int good) => "good_" + Data.Game.Goods[good].Id;
    Color GoodColor(int good) => Ui.GoodColor(Data.Game.Goods[good]);
    string GoodName(int good) => Data.Game.Goods[good].Name;
    string NationName(int nation) => Data.Nations[nation].Def.Name;

    /// <summary>Icons with counts, for some of each good.</summary>
    Control Goods(float[] amounts, Func<int, bool>? lacking = null, int size = 15)
    {
        var box = new HBoxContainer();
        Widgets.CostRow(box, Data.Game.Goods, amounts, lacking ?? (_ => false), size)();
        return box;
    }

    /// <summary>Icons with counts, for some vehicles.</summary>
    Control Vehicles(int[] units, int size = 16)
    {
        var box = Ui.Spaced(new HBoxContainer(), 4);
        for (int u = 0; u < units.Length; u++)
        {
            if (units[u] <= 0) continue;
            var picture = Ui.Picture(UnitIcon(u), size);
            picture.MouseFilter = Control.MouseFilterEnum.Stop;
            picture.TooltipText = Data.Game.Units[u].Name;
            box.AddChild(picture);
            box.AddChild(Ui.Text($"{units[u]}  ", size - 1));
        }
        return box;
    }

    // ---- Keys ----

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        // Taken before it is acted on: loading puts this screen out of the tree.
        if (key.Keycode is not (Key.Escape or Key.Enter or Key.KpEnter or Key.F5 or Key.F9 or Key.Tab)) return;
        GetViewport().SetInputAsHandled();
        switch (key.Keycode)
        {
            case Key.Escape: Escape(); break;
            case Key.Enter or Key.KpEnter:
                if (_question.Open) _question.Accept();
                else if (_news.Open) TellOn();
                else if (!_sheets.Any(s => s.Open)) EndTurn();
                break;
            case Key.F5: _main.SaveCampaign(); break;
            case Key.F9: _main.LoadCampaign(); break;
            case Key.Tab when !_question.Open && !_sheets.Any(s => s.Open): SetMode((Mode)(((int)_mode + 1) % 3)); break;
        }
    }

    void Escape()
    {
        if (_question.Open) _question.Close();
        else if (_sound.IsOpen) _sound.Close();
        else if (_list.Open) _list.Close();
        else if (View.Pick != null) CancelPick();
        else if (_news.Open) TellOn();
        else if (_battle.Open) _menu.Show();
        else if (_sheets.Any(s => s.Open)) CloseWindows();
        else _menu.Show();
    }
}
