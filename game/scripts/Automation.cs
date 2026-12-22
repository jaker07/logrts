using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>
/// Command-line control for testing without a player. Arguments go after "--":
///   --setup=ID  --seed=N  --speed=X
///   --camera=X,Z,DISTANCE,YAW   in meters and degrees; "base" instead of X,Z keeps the headquarters in view
///   --demo                      builds a small working economy
///   --campaign                  the campaign's theater map instead of a battle (--seed=N)
///   --showroom                  the art and sound review screen instead of a battle (camera=X,Z,DISTANCE,YAW)
///   --icons                     with --showroom: renders the build icons into assets/icons, then quits
///   --inputtest[=FOLDER] [--only=A+B]  plays through the controls with real input events, then quits
///   --size=WxH                          a window of that size, for screenshots (the whole screen if it is that large)
///   --shot=FILE.png --at=SECONDS        takes a screenshot, then quits
///   --bench=SECONDS --report=FILE.json  measures frame and tick times with vsync off, then quits
/// </summary>
public sealed class Automation
{
    const double WarmupSeconds = 5;

    readonly Main _main;
    readonly Dictionary<string, string> _args;
    readonly List<double> _frames = new(), _ticks = new();
    // Real time, because Godot smooths the delta it passes to _Process and that hides slow frames.
    readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    double _time;
    int _ticksSeen;
    bool _done;

    public bool Showroom => _args.ContainsKey("showroom");
    public bool InCampaign => _args.ContainsKey("campaign");
    public string? Setup => _args.GetValueOrDefault("setup");
    public int? Seed => _args.TryGetValue("seed", out var s) ? int.Parse(s) : null;

    Automation(Main main, Dictionary<string, string> args) { _main = main; _args = args; }

    public static Automation? FromArguments(Main main)
    {
        var args = OS.GetCmdlineUserArgs().Select(a => a.TrimStart('-').Split('=', 2)).ToDictionary(p => p[0], p => p.Length > 1 ? p[1] : "");
        return args.Count == 0 ? null : new Automation(main, args);
    }

    static float Number(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

    public void Begin()
    {
        if (_args.TryGetValue("speed", out var speed)) _main.Speed = Number(speed);
        if (_args.TryGetValue("camera", out var camera))
        {
            var p = camera.Split(',');
            if (p[0] != "base") _main.Rig.LookAtPoint(new Vector2(Number(p[0]), Number(p[1])));
            _main.Rig.Set(Number(p[^2]), Number(p[^1]));
        }
        if (_args.ContainsKey("demo")) BuildDemo(_main.Sim);
        if (_args.TryGetValue("size", out var size))
        {
            var p = size.Split('x').Select(int.Parse).ToArray();
            var wanted = new Vector2I(p[0], p[1]);
            bool whole = wanted == DisplayServer.ScreenGetSize();
            DisplayServer.WindowSetMode(whole ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
            if (!whole) DisplayServer.WindowSetSize(wanted);
        }
        _clock.Restart();
        if (_args.TryGetValue("inputtest", out var shots)) _ = new InputTest(_main, shots, _args.GetValueOrDefault("only", "")).Run();
        if (_args.ContainsKey("bench"))
        {
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            Engine.MaxFps = 0;
        }
    }

    public void Begin(Showroom showroom)
    {
        if (_args.TryGetValue("camera", out var camera))
        {
            var p = camera.Split(',').Select(Number).ToArray();
            showroom.SetView(p[0], p[1], p[2], p[3]);
        }
        if (_args.ContainsKey("icons")) _ = Icons(showroom);
        _clock.Restart();
    }

    async System.Threading.Tasks.Task Icons(Showroom showroom)
    {
        await showroom.RenderIcons("res://assets/icons");
        _main.GetTree().Quit();
    }

    public void Update()
    {
        if (_done) return;
        double now = _clock.Elapsed.TotalSeconds, delta = now - _time;
        _time = now;
        if (_args.TryGetValue("shot", out var shot) && _time >= Number(_args.GetValueOrDefault("at", "3")))
        {
            _done = true;
            _ = Capture(shot);
        }
        if (!_args.TryGetValue("bench", out var bench)) return;
        while (_ticksSeen < _main.TickCount)
        {
            double ms = _main.TickMs[_ticksSeen++ % _main.TickMs.Length];
            if (_time > WarmupSeconds) _ticks.Add(ms);
        }
        if (_time > WarmupSeconds) _frames.Add(delta * 1000);
        if (_time < WarmupSeconds + Number(bench)) return;
        _done = true;
        Report();
        _main.GetTree().Quit();
    }

    async System.Threading.Tasks.Task Capture(string path)
    {
        await _main.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GD.Print($"screenshot {path}: {_main.GetViewport().GetTexture().GetImage().SavePng(path)}");
        _main.GetTree().Quit();
    }

    static Dictionary<string, double> Summary(List<double> values)
    {
        var v = values.Order().ToList();
        return new() { ["average"] = v.Average(), ["median"] = v[v.Count / 2], ["p99"] = v[v.Count * 99 / 100], ["worst"] = v[^1] };
    }

    void Report()
    {
        var frames = Summary(_frames);
        string json = System.Text.Json.JsonSerializer.Serialize(new
        {
            setup = _main.Sim.State.Setup.Id,
            units = _main.Sim.State.UnitCount,
            speed = _main.Speed,
            window = DisplayServer.WindowGetSize().ToString(),
            gpu = RenderingServer.GetVideoAdapterName(),
            driver = RenderingServer.GetCurrentRenderingDriverName(),
            frames = _frames.Count,
            averageFps = 1000 / frames["average"],
            frameMs = frames,
            framesOver16ms = _frames.Count(f => f > 16.7),
            tickMs = Summary(_ticks),
            drawCalls = Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame),
            triangles = Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame),
        }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        GD.Print(json);
        if (_args.TryGetValue("report", out var path)) System.IO.File.WriteAllText(path, json);
    }

    /// <summary>Gives the orders a player would to set up a small economy, so screenshots show the systems working.</summary>
    static void BuildDemo(BattleSim sim)
    {
        var map = sim.Map;
        var hq = sim.Hubs[0];
        int home = map.Index(map.StartX, map.StartZ), road = home + 2 * map.Size;
        for (int g = 0; g < hq.Stock.Length; g++) hq.Stock[g] = MathF.Max(hq.Stock[g], 350);
        hq.Stock[sim.Data.Good("steel")] = hq.Stock[sim.Data.Good("parts")] = hq.Capacity;

        Building? Place(string type, int near)
        {
            int t = sim.Data.Building(type);
            int spot = map.Nearest(near, 60, i => sim.CheckPlacement(t, i % map.Size, i / map.Size, Owners.Player) == null);
            return spot >= 0 && sim.PlaceBuilding(t, spot % map.Size, spot / map.Size, Owners.Player) == null ? sim.State.Buildings[^1] : null;
        }
        foreach (string type in new[] { "oil_well", "iron_mine", "steel_mill", "refinery", "machine_shop", "diesel_generator", "warehouse" })
            Place(type, home - 6 * map.Size + 5);
        if (Place("depot", home + 28) is { } depot)
        {
            sim.BuildRoad(road, map.Index(depot.X + 1, depot.Z + depot.H), Owners.Player);
            sim.CreateRoute(hq.Id, depot.Id, sim.Data.Good("ammunition"), 3, Owners.Player);
        }
        foreach (var s in sim.State.Setup.StrategicSupply.Take(2))
        {
            var entry = sim.Hubs.First(h => h.EntryPoint == s.EntryPoint);
            entry.Stock[sim.Data.Good(s.Good)] = 200;
            sim.CreateRoute(entry.Id, hq.Id, sim.Data.Good(s.Good), 2, Owners.Player);
        }
    }
}
