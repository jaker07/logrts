using System;
using System.Diagnostics;
using System.Linq;
using Godot;
using LogRts.Campaign;
using LogRts.Sim;
using FileAccess = Godot.FileAccess;

namespace LogRts.Game;

/// <summary>Owns the running battle: starts, saves and loads it, advances the simulation, and refreshes the views.</summary>
public partial class Main : Node3D
{
    public static readonly float[] Speeds = { 0.5f, 1, 2, 3 };
    public string SavePath { get; set; } = "user://quicksave.battle";
    public string CampaignPath { get; set; } = "user://quicksave.campaign";
    /// <summary>Written after each turn of a campaign.</summary>
    public string AutosavePath { get; set; } = "user://autosave.campaign";

    GameData _data = null!;
    CampaignData? _campaignData;
    /// <summary>The campaign's screen while it is up; null in a battle.</summary>
    public CampaignScreen? Campaign { get; private set; }
    Node3D? _battle;
    UnitsView _units = null!;
    BuildingsView _buildings = null!;
    EffectsView _effects = null!;
    FogView _fog = null!;
    DronesView _drones = null!;
    StressDriver? _stress;
    public Alerts Alerts { get; private set; } = null!;
    /// <summary>How urgent the music should be, from how often the player is attacked.</summary>
    public MusicMood Mood { get; private set; } = new();
    public LogisticsOverlay Overlay { get; private set; } = null!;
    public NetworkOverlay Network { get; private set; } = null!;
    public SignalsView Signals { get; private set; } = null!;
    public RouteLines Lines { get; private set; } = null!;
    public RallyView Rally { get; private set; } = null!;
    public CommanderView CommanderView { get; private set; } = null!;
    Automation? _automation;
    double _accumulator;
    bool _resultShown;
    /// <summary>Where the last finished battle's result was written.</summary>
    public string ResultPath { get; private set; } = "";
    public string ResultFolder { get; set; } = "user://results";

    public PlayerInput Input { get; private set; } = null!;
    public BattleSim Sim { get; private set; } = null!;
    public TerrainView Terrain { get; private set; } = null!;
    public CameraRig Rig { get; private set; } = null!;
    public Hud Hud { get; private set; } = null!;
    public float Speed { get; set; } = 1;
    public bool Paused { get; set; }
    /// <summary>How far the picture is between the last two ticks.</summary>
    public float Blend => (float)(_accumulator / BattleSim.TickSeconds);

    // Recent tick times, for the F3 display and the benchmark.
    public readonly double[] TickMs = new double[256];
    public int TickCount { get; private set; }

    public override void _Ready()
    {
        _data = GameData.Load(f => ReadText("res://data/" + f));
        AddLighting();
        _automation = Automation.FromArguments(this);
        if (_automation?.Showroom == true)
        {
            var showroom = new Showroom(_data);
            AddChild(showroom);
            _automation.Begin(showroom);
            return;
        }
        if (_automation == null) OpenFirst();
        else if (_automation.InCampaign) StartCampaign((ulong)(_automation.Seed ?? 1));
        else StartSetup(_automation.Setup ?? "sandbox", _automation.Seed);
        _automation?.Begin();
    }

    /// <summary>What the game opens with when nothing else is asked for: the campaign saved last, or the choice of a new one.</summary>
    public void OpenFirst()
    {
        string problem = "";
        static string Real(string path) => ProjectSettings.GlobalizePath(path);
        foreach (string path in new[] { CampaignPath, AutosavePath }.Where(p => FileAccess.FileExists(p)).OrderByDescending(p => System.IO.File.GetLastWriteTimeUtc(Real(p))))
        {
            // Whatever is wrong with a save, the game has to start.
            try
            {
                var sim = ReadCampaign(path);
                if (sim.State.Over)
                {
                    // It was the last one played: an older save of it isn't what the player wants back.
                    problem = "Your last campaign is over. Choose the next one.";
                    break;
                }
                ShowSaved(sim, path);
                if (Campaign == null) Paused = true;
                Say(problem != "" ? "Your last save couldn't be opened: this is the one before it" : Campaign == null ? "Your saved battle, paused. Space goes on with it" : $"Your campaign, turn {sim.State.Turn + 1}. A new one can be started from the menu (Esc)");
                return;
            }
            catch (Exception e)
            {
                GD.PushWarning($"{path} can't be opened: {e.Message}");
                problem = "Your last campaign couldn't be opened. It may be from another version of the game.";
            }
        }
        Clear();
        Start = new StartScreen(this, problem);
        Start.AddChild(new AudioDirector());
        Start.AddChild(new MusicDirector(this));
        AddChild(Start);
    }

    /// <summary>The menu of the battles outside a campaign, over the practice map.</summary>
    public void OpenBattles()
    {
        StartSetup("sandbox");
        Hud.ToggleMenu();
    }

    /// <summary>The choice of a new campaign that the game can open with, while it is up.</summary>
    public StartScreen? Start { get; private set; }

    /// <summary>Takes away what is on screen: a battle, the campaign, or the choice at the start.</summary>
    void Clear()
    {
        War = null;
        _battle?.QueueFree();
        _battle = null;
        Sim = null!;
        // Freed at the end of the frame; until then they must not take the new one's keys or names.
        if (Campaign != null)
        {
            RemoveChild(Campaign);
            Campaign.QueueFree();
            Campaign = null;
        }
        if (Start != null)
        {
            RemoveChild(Start);
            Start.QueueFree();
            Start = null;
        }
    }

    static string ReadText(string path)
    {
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read) ?? throw new System.IO.FileNotFoundException($"{path}: {FileAccess.GetOpenError()}");
        return file.GetAsText();
    }

    void AddLighting()
    {
        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-36, 35, 0), LightColor = new Color(1, 0.95f, 0.86f), LightEnergy = 1.2f, ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits, DirectionalShadowMaxDistance = 1400,
        });
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                // A photographed sky lights the shade and shows in the water; haze softens the distance.
                BackgroundMode = Godot.Environment.BGMode.Sky,
                Sky = new Sky { SkyMaterial = new PanoramaSkyMaterial { Panorama = GD.Load<Texture2D>("res://assets/textures/sky.hdr") } },
                AmbientLightSource = Godot.Environment.AmbientSource.Sky, AmbientLightEnergy = 0.4f,
                ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
                FogEnabled = true, FogMode = Godot.Environment.FogModeEnum.Depth, FogDepthBegin = 800, FogDepthEnd = 4500,
                FogLightColor = new Color(0.62f, 0.68f, 0.74f), FogDensity = 0.4f, FogSkyAffect = 0,
                TonemapMode = Godot.Environment.ToneMapper.Agx, TonemapExposure = 0.85f, SsaoEnabled = true, SsaoRadius = 3, SsaoIntensity = 1.5f,
            },
        });
    }

    public void StartSetup(string id, int? seed = null, string? difficulty = null)
    {
        var setup = BattleSetup.Parse(ReadText($"res://data/setups/{id}.json"));
        if (seed != null) setup.Region.Seed = seed.Value;
        // The level the player chose for the computer's side.
        if (difficulty != null)
            foreach (var c in setup.Commanders) c.Difficulty = difficulty;
        try { Show(BattleSim.New(_data, setup)); }
        catch (System.IO.InvalidDataException e) when (Sim != null)
        {
            // A battle is already running: keep it and say what went wrong.
            GD.PushError(e.Message);
            Hud.Message(e.Message);
        }
    }

    public CampaignData CampaignData => _campaignData ??= CampaignData.Load(f => ReadText("res://data/" + f), _data);

    /// <summary>Puts a new campaign on screen in place of a battle.</summary>
    public void StartCampaign(ulong seed, string nation = "west", string level = "normal", bool shortWar = false) => Show(CampaignSim.New(CampaignData, seed, nation, level, shortWar));

    /// <summary>A campaign chosen from a menu: every one goes its own way.</summary>
    public void NewCampaign(string nation, string level, bool shortWar)
    {
        StartCampaign((ulong)Time.GetUnixTimeFromSystem(), nation, level, shortWar);
        // The way around the screen is shown with the first war, and from the menu after that.
        var seen = new ConfigFile();
        if (seen.Load(GuidePath) == Error.Ok && (bool)seen.GetValue("guide", "tour", false)) return;
        seen.SetValue("guide", "tour", true);
        seen.Save(GuidePath);
        Campaign!.StartTour();
    }

    /// <summary>What has been explained to the player already.</summary>
    public string GuidePath { get; set; } = "user://guide.cfg";

    /// <summary>What was chosen for the last custom battle, so that the window opens on it again.</summary>
    public CustomBattle CustomChoice { get; set; } = new();

    /// <summary>A custom battle: a battle on its own, made by the campaign's code.</summary>
    public void StartCustom(CustomBattle choice)
    {
        CustomChoice = choice;
        Speed = 1;
        Paused = false;
        Show(BattleSim.New(_data, CampaignSim.CustomSetup(CampaignData, choice)));
    }

    /// <summary>The same custom battle again, from the setup the one on screen began with.</summary>
    public void ReplayCustom() => Show(BattleSim.New(_data, BattleSetup.Parse(System.Text.Json.JsonSerializer.Serialize(Sim.State.Setup, GameData.Json))));

    /// <summary>The campaign that the battle on screen belongs to; null for a battle on its own.</summary>
    public CampaignSim? War { get; private set; }

    /// <summary>Opens the battle a campaign's turn has stopped for.</summary>
    public void StartBattle(CampaignSim war)
    {
        Speed = 1;
        Paused = false;
        try { Show(BattleSim.New(_data, war.BattleSetup()), war); }
        catch (System.IO.InvalidDataException e)
        {
            GD.PushError(e.Message);
            Campaign?.Message($"This battle can't be fought: {e.Message}");
        }
    }

    /// <summary>Takes a finished battle back to its campaign, where the turn goes on.</summary>
    public void ReturnToCampaign()
    {
        if (War is not { } war || Sim.State.Outcome == BattleOutcome.None) return;
        war.EndBattle(Sim.Result());
        Show(war);
        Campaign!.ShowTurn();
    }

    /// <summary>Where the battle of a saved campaign is.</summary>
    static string BattleOf(string campaign) => campaign + ".battle";

    void Say(string text)
    {
        if (Campaign != null) Campaign.Message(text);
        else Hud.Message(text);
    }

    void Show(CampaignSim sim)
    {
        Clear();
        sim.PlayBattles = true;
        Campaign = new CampaignScreen(this, sim);
        Campaign.AddChild(new AudioDirector());
        Campaign.AddChild(new MusicDirector(this));
        AddChild(Campaign);
    }

    bool WriteCampaign(string path)
    {
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        if (file == null) { Say($"Couldn't save: {FileAccess.GetOpenError()}"); return false; }
        var sim = Campaign?.Sim ?? War!;
        // In the middle of a battle, that is saved beside it.
        if (sim.State.Battle != null) sim.State.Battle.Begun = Campaign == null;
        if (Campaign == null)
        {
            using var battle = FileAccess.Open(BattleOf(path), FileAccess.ModeFlags.Write);
            if (battle == null) { Say($"Couldn't save: {FileAccess.GetOpenError()}"); return false; }
            battle.StoreBuffer(SaveGame.Write(Sim));
        }
        file.StoreBuffer(CampaignSave.Write(sim));
        return true;
    }

    public void SaveCampaign()
    {
        if (!WriteCampaign(CampaignPath)) return;
        Say("Campaign saved");
        AudioDirector.Current?.Play("ui_confirm");
    }

    public void Autosave() => WriteCampaign(AutosavePath);

    CampaignSim ReadCampaign(string path)
    {
        var sim = CampaignSave.Read(FileAccess.GetFileAsBytes(path), CampaignData);
        sim.PlayBattles = true;
        return sim;
    }

    /// <summary>Puts a campaign that was read on screen, in the middle of its battle if it was saved there.</summary>
    void ShowSaved(CampaignSim sim, string path)
    {
        if (sim.State.Battle is { Begun: true } && FileAccess.FileExists(BattleOf(path))) Show(SaveGame.Read(FileAccess.GetFileAsBytes(BattleOf(path)), _data), sim);
        else Show(sim);
    }

    /// <summary>Loads the saved campaign, or the autosave; from a battle too.</summary>
    public void LoadCampaign(bool autosave = false)
    {
        string path = autosave ? AutosavePath : CampaignPath;
        if (!FileAccess.FileExists(path)) { Say("There is no saved campaign yet"); return; }
        try
        {
            ShowSaved(ReadCampaign(path), path);
            Say("Campaign loaded");
        }
        catch (Exception e) when (e is System.IO.InvalidDataException or System.Text.Json.JsonException) { Say($"Couldn't load: {e.Message}"); }
    }

    void Show(BattleSim sim, CampaignSim? war = null)
    {
        Clear();
        War = war;
        Sim = sim;
        _stress = sim.State.Setup.Operation == "stress_test" ? new StressDriver(sim) : null;
        _accumulator = 0;
        _resultShown = false;
        _battle = new Node3D();
        AddChild(_battle);
        Terrain = new TerrainView(sim);
        _units = new UnitsView(sim);
        _buildings = new BuildingsView(sim);
        _effects = new EffectsView(sim);
        _drones = new DronesView(sim);
        _battle.AddChild(_drones);
        var start = sim.Hubs[0].Center;
        Rig = new CameraRig(sim.Map, new Vector2(start.X, start.Y));
        Input = new PlayerInput(this, sim, Rig);
        Hud = new Hud(this, sim, Input);
        foreach (var n in new Node[] { Terrain, _units, _buildings, _effects, Rig, Input, Hud, new AudioDirector(this, sim), new MusicDirector(this) }) _battle.AddChild(n);
        Alerts = new Alerts(sim);
        Mood = new MusicMood();
        Lines = new RouteLines(sim, Input);
        _battle.AddChild(Lines);
        Rally = new RallyView(sim, Input);
        _battle.AddChild(Rally);
        Overlay = new LogisticsOverlay(sim);
        _battle.AddChild(Overlay);
        Network = new NetworkOverlay(sim, Input);
        _battle.AddChild(Network);
        Signals = new SignalsView(sim);
        _battle.AddChild(Signals);
        _fog = new FogView(sim);
        _battle.AddChild(_fog);
        CommanderView = new CommanderView(sim);
        _battle.AddChild(CommanderView);
        Rig.Camera.MakeCurrent();
        if (_stress != null) Hud.ShowPerformance = true;
    }

    public void Save()
    {
        if (War != null) { SaveCampaign(); return; }
        using var file = FileAccess.Open(SavePath, FileAccess.ModeFlags.Write);
        if (file == null) { Hud.Message($"Couldn't save: {FileAccess.GetOpenError()}"); return; }
        file.StoreBuffer(SaveGame.Write(Sim));
        Hud.Message("Battle saved");
        AudioDirector.Current?.Play("ui_confirm");
    }

    public void Load()
    {
        if (War != null) { LoadCampaign(); return; }
        if (!FileAccess.FileExists(SavePath)) { Hud.Message("There is no saved battle yet"); return; }
        try
        {
            Show(SaveGame.Read(FileAccess.GetFileAsBytes(SavePath), _data));
            Hud.Message("Battle loaded");
        }
        catch (Exception e) when (e is System.IO.InvalidDataException or System.Text.Json.JsonException) { Hud.Message($"Couldn't load: {e.Message}"); }
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Sim == null || Campaign != null || e is not InputEventKey { Pressed: true, Echo: false } key) return;
        switch (key.Keycode)
        {
            case Key.Space: Paused = !Paused; break;
            case Key.Bracketleft: Speed = Speeds.LastOrDefault(s => s < Speed, Speeds[0]); break;
            case Key.Bracketright: Speed = Speeds.FirstOrDefault(s => s > Speed, Speeds[^1]); break;
            case Key.F3: Hud.ShowPerformance = !Hud.ShowPerformance; break;
            case Key.F4: if (!CommanderView.Toggle()) Hud.Message("This battle has no computer opponent to look into"); break;
            case Key.F5: Save(); break;
            case Key.F9: Load(); break;
            case Key.L: Overlay.Toggle(); break;
            case Key.N: Network.Toggle(); break;
            case Key.J: Hud.NextAlert(); break;
        }
    }

    public override void _Process(double delta)
    {
        if (Sim == null || Campaign != null) { _automation?.Update(); return; } // the showroom or the campaign
        if (!Paused) Advance(delta * Speed);
        Terrain.Refresh();
        _fog.Refresh();
        _buildings.Refresh(Input.BuildingId);
        _units.Draw((float)(_accumulator / BattleSim.TickSeconds), Input.Units, Rig.Camera.GlobalPosition);
        _drones.Draw((float)(_accumulator / BattleSim.TickSeconds));
        _effects.Draw(Paused ? 0 : (float)(delta * Speed));
        if (!_resultShown && Sim.State.Outcome != BattleOutcome.None) FinishBattle();
        _automation?.Update();
    }

    /// <summary>Writes the battle result file and puts up the result screen.</summary>
    void FinishBattle()
    {
        _resultShown = true;
        var result = Sim.Result();
        ResultPath = ProjectSettings.GlobalizePath($"{ResultFolder}/{result.Setup}-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath(ResultFolder));
        using (var file = FileAccess.Open(ResultPath, FileAccess.ModeFlags.Write))
        {
            if (file == null) ResultPath = $"nowhere: {FileAccess.GetOpenError()}";
            else file.StoreString(result.ToJson());
        }
        Hud.ShowResult(result, ResultPath);
        AudioDirector.Current?.Play("ui_confirm");
    }

    void Advance(double seconds)
    {
        _accumulator += seconds;
        for (int ticks = 0; _accumulator >= BattleSim.TickSeconds; ticks++)
        {
            // If the machine can't keep up, slow the battle down rather than freezing the picture.
            if (ticks == 4) { _accumulator = 0; return; }
            _accumulator -= BattleSim.TickSeconds;
            long started = Stopwatch.GetTimestamp();
            _stress?.Update();
            Sim.Tick();
            _effects.Take(Sim.Events);
            Alerts.Take(Sim.Events);
            Mood.Take(Sim.Events);
            Mood.Advance(BattleSim.TickSeconds);
            TickMs[TickCount++ % TickMs.Length] = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        }
    }

    public string PerformanceText()
    {
        var ticks = TickMs.Take(Math.Min(TickCount, TickMs.Length)).DefaultIfEmpty().ToList();
        return $"{Engine.GetFramesPerSecond():0} fps\n{Sim.State.UnitCount} units\nsimulation {ticks.Average():0.0} ms per tick (worst {ticks.Max():0.0})\n"
            + $"{Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame):0} draw calls, {Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame) / 1e6:0.0} M triangles";
    }
}
