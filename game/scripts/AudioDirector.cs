using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>
/// Plays the battle's sounds. It listens from above the point the camera looks at, watches the simulation for
/// things worth hearing, and lends a few looping voices to the engines and buildings nearest the listener.
/// </summary>
public partial class AudioDirector : Node3D
{
    const int UiVoices = 6, WorldVoices = 16, EngineVoices = 3, BuildingVoices = 2, DroneVoices = 4;

    public static AudioDirector? Current { get; private set; }

    sealed class Loop
    {
        public string Id = "";
        public AudioStreamPlayer3D Player = null!;
        public int Owner; // unit or building id, 0 when free
    }

    Main _main = null!;
    BattleSim _sim = null!;
    readonly AudioListener3D _listener = new();
    readonly List<AudioStreamPlayer> _ui = new();
    readonly List<AudioStreamPlayer3D> _world = new();
    readonly List<Loop> _loops = new();
    readonly Dictionary<string, ulong> _lastPlayed = new();
    readonly Dictionary<int, UnitMode> _modes = new();
    readonly Dictionary<int, (bool Complete, BuildingStatus Status)> _buildings = new();
    AudioStreamPlayer? _wind;
    int _nextUi, _nextWorld, _units;
    double _sinceAssign = 1;

    public AudioDirector() { }

    public AudioDirector(Main main, BattleSim sim)
    {
        _main = main;
        _sim = sim;
    }

    public override void _Ready()
    {
        Current = this;
        SoundSettings.Ensure();
        AddChild(_listener);
        _listener.MakeCurrent();
        for (int i = 0; i < UiVoices; i++) { var p = new AudioStreamPlayer { Bus = SoundSettings.Effects }; AddChild(p); _ui.Add(p); }
        if (_sim == null) return; // outside a battle there is only the interface to hear
        for (int i = 0; i < WorldVoices; i++) _world.Add(WorldPlayer());
        foreach (var (id, def) in SoundBank.Defs.Where(d => d.Value.Loop && d.Value.Emitters.Count > 0))
        {
            if (SoundBank.Any(id) is not { } stream) continue;
            int voices = id == "drone_buzz" ? DroneVoices : id.StartsWith("engine_") ? EngineVoices : BuildingVoices;
            for (int i = 0; i < voices; i++)
            {
                var player = WorldPlayer();
                Configure(player, def);
                player.Stream = stream;
                _loops.Add(new Loop { Id = id, Player = player });
            }
        }
        if (SoundBank.Any("amb_wind") is { } wind)
        {
            _wind = new AudioStreamPlayer { Bus = SoundSettings.Effects, Stream = wind, VolumeDb = SoundBank.Defs["amb_wind"].Volume, Autoplay = true };
            AddChild(_wind);
        }
        // What is already there when the battle opens or loads is not news.
        Watch(announce: false);
    }

    public override void _ExitTree()
    {
        if (Current == this) Current = null;
    }

    AudioStreamPlayer3D WorldPlayer()
    {
        var player = new AudioStreamPlayer3D { MaxPolyphony = 1, Bus = SoundSettings.Effects };
        AddChild(player);
        return player;
    }

    static void Configure(AudioStreamPlayer3D player, SoundDef def)
    {
        player.VolumeDb = def.Volume;
        player.MaxDistance = def.Range;
        player.UnitSize = def.Range / 5;
    }

    bool Due(string id, SoundDef def)
    {
        ulong now = Time.GetTicksMsec();
        if (_lastPlayed.TryGetValue(id, out ulong then) && now - then < def.Every * 1000) return false;
        _lastPlayed[id] = now;
        return true;
    }

    /// <summary>A sound with no place in the world: the interface and announcements.</summary>
    public void Play(string id)
    {
        if (!SoundBank.Defs.TryGetValue(id, out var def) || SoundBank.Any(id) is not { } stream || !Due(id, def)) return;
        var player = _ui[_nextUi++ % _ui.Count];
        player.Stream = stream;
        player.VolumeDb = def.Volume;
        player.PitchScale = SoundBank.PitchFor(def);
        player.Play();
    }

    // ---- Voices: one radio channel. A unit's line cuts off the unit before it; the announcer is never cut off. ----

    AudioStreamPlayer? _voice;
    bool _announcing;
    /// <summary>True while a voice line is playing, so that the music can make room for it.</summary>
    public bool Speaking => _voice is { Playing: true, StreamPaused: false };
    /// <summary>The sound id of the line spoken last, for tests.</summary>
    public string LastLine { get; private set; } = "";
    readonly Queue<string> _announcements = new();

    /// <summary>A unit answers an order or a selection. False when it has no voice or the channel is busy with the announcer.</summary>
    public bool Say(string unitId, string kind)
    {
        if (_announcing || Voices.Line(unitId, kind) is not { } id) return false;
        return Speak(id, false);
    }

    /// <summary>The base announcer says an alert. False if there is no recording of it, so the caller can fall back to a tone.</summary>
    public bool Announce(string key)
    {
        string id = Voices.AnnouncerLine(key);
        if (!SoundBank.Defs.TryGetValue(id, out var def) || SoundBank.Any(id) == null) return false;
        if (_announcements.Count >= 2 || !Due(id, def)) return true; // heard recently, or enough are waiting
        if (_voice is { Playing: true } && _announcing) _announcements.Enqueue(id);
        else Speak(id, true);
        return true;
    }

    /// <summary>An alert: spoken if the announcer has a line for it, otherwise the alert tone.</summary>
    public void Alert(string key)
    {
        if (key == "" || !Announce(key)) Play("ui_alert");
    }

    bool Speak(string id, bool announcer)
    {
        if (SoundBank.Any(id) is not { } stream) return false;
        _voice ??= AddVoice();
        _voice.Stream = stream;
        _voice.VolumeDb = SoundBank.Defs[id].Volume;
        _voice.PitchScale = SoundBank.PitchFor(SoundBank.Defs[id]);
        _announcing = announcer;
        LastLine = id;
        _voice.Play();
        return true;
    }

    AudioStreamPlayer AddVoice()
    {
        var player = new AudioStreamPlayer { Bus = SoundSettings.Voices };
        AddChild(player);
        player.Finished += () =>
        {
            _announcing = false;
            if (_announcements.Count > 0) Speak(_announcements.Dequeue(), true);
        };
        return player;
    }

    /// <summary>A sample of what a volume controls, for the sound window. Music is already playing.</summary>
    public void Preview(string bus)
    {
        if (bus == SoundSettings.Voices) Say("main_battle_tank", "select");
        else if (bus != SoundSettings.Music) Play("ui_confirm");
    }

    public void PlayAt(string id, Vector3 at, float pitch = 1)
    {
        if (!SoundBank.Defs.TryGetValue(id, out var def) || at.DistanceTo(_listener.GlobalPosition) > def.Range) return;
        if (SoundBank.Any(id) is not { } stream || !Due(id, def)) return;
        var player = _world[_nextWorld++ % _world.Count];
        Configure(player, def);
        player.Stream = stream;
        player.PitchScale = SoundBank.PitchFor(def) * pitch;
        // Lighter weapons reuse the cannon, pitched up and turned down.
        if (pitch > 1) player.VolumeDb -= 9;
        player.Position = at;
        player.Play();
    }

    public override void _Process(double delta)
    {
        if (_sim == null) return;
        var rig = _main.Rig;
        // Part of the way up to the camera: zooming out makes the ground quieter without silencing it.
        _listener.GlobalTransform = new Transform3D(new Basis(Vector3.Up, rig.Yaw), rig.Focus + Vector3.Up * (20 + rig.Distance * 0.25f));
        Watch(announce: true);
        if (_voice != null) _voice.StreamPaused = _main.Paused;
        _sinceAssign += delta;
        if (_sinceAssign > 0.25)
        {
            _sinceAssign = 0;
            foreach (var group in _loops.GroupBy(l => l.Id)) Assign(group.ToList(), Candidates(group.Key));
        }
        foreach (var loop in _loops)
        {
            if (loop.Owner == 0) continue;
            if (loop.Id.StartsWith("engine_") && FindUnit(loop.Owner) is { } at) loop.Player.Position = at;
            else if (loop.Id == "drone_buzz" && _sim.State.Drones.FirstOrDefault(d => d.Id == loop.Owner) is { } drone)
                loop.Player.Position = UnitsView.Ground(_sim.Map, drone.Pos) + Vector3.Up * 12;
            loop.Player.StreamPaused = _main.Paused;
        }
    }

    Vector3? FindUnit(int id)
    {
        for (int i = 0; i < _sim.State.UnitCount; i++)
            if (_sim.State.Units[i].Id == id) return UnitsView.Ground(_sim.Map, _sim.State.Units[i].Pos);
        return null;
    }

    /// <summary>The units or buildings that could play a loop, nearest first.</summary>
    List<(int Id, Vector3 At)> Candidates(string sound)
    {
        var emitters = SoundBank.Defs[sound].Emitters;
        var found = new List<(int Id, Vector3 At)>();
        if (sound == "drone_buzz")
        {
            foreach (var d in _sim.State.Drones)
                if (d.Owner == Owners.Player || _sim.InSight(d.Pos)) found.Add((d.Id, UnitsView.Ground(_sim.Map, d.Pos) + Vector3.Up * 12));
        }
        else if (sound.StartsWith("engine_"))
        {
            for (int i = 0; i < _sim.State.UnitCount; i++)
            {
                ref var u = ref _sim.State.Units[i];
                if (_sim.IsVisible(u) && u.Mode is UnitMode.Moving or UnitMode.Road && emitters.Contains(_sim.Data.Units[_sim.Data.BaseOf(u.Type)].Id))
                    found.Add((u.Id, UnitsView.Ground(_sim.Map, u.Pos)));
            }
        }
        else
        {
            foreach (var b in _sim.State.Buildings)
                if (_sim.InSight(b) && b.Status == BuildingStatus.Working && emitters.Contains(_sim.Def(b).Id))
                    found.Add((b.Id, UnitsView.Ground(_sim.Map, b.Center)));
        }
        float range = SoundBank.Defs[sound].Range;
        var from = _listener.GlobalPosition;
        return found.Where(f => f.At.DistanceTo(from) < range).OrderBy(f => f.At.DistanceSquaredTo(from)).ToList();
    }

    /// <summary>Gives each voice one of the nearest candidates, keeping the ones it already has.</summary>
    static void Assign(List<Loop> voices, List<(int Id, Vector3 At)> candidates)
    {
        var nearest = candidates.Take(voices.Count).ToDictionary(c => c.Id, c => c.At);
        foreach (var voice in voices)
        {
            if (voice.Owner != 0 && nearest.Remove(voice.Owner)) continue;
            voice.Owner = 0;
        }
        foreach (var voice in voices.Where(v => v.Owner == 0))
        {
            if (nearest.Count == 0) { voice.Player.Stop(); continue; }
            var (id, at) = nearest.First();
            nearest.Remove(id);
            voice.Owner = id;
            voice.Player.Position = at;
            voice.Player.PitchScale = 0.95f + id % 11 * 0.01f;
            voice.Player.Play(GD.Randf() * (float)voice.Player.Stream.GetLength());
        }
    }

    void Watch(bool announce)
    {
        foreach (var b in _sim.State.Buildings)
        {
            bool known = _buildings.TryGetValue(b.Id, out var was);
            if (b.Owner == Owners.Player && announce)
            {
                if (!known) Play("place_building");
                else if (b.Complete && !was.Complete) { Play("construction_complete"); Alert("construction_complete"); }
                else if (b.Status != was.Status && b.Status is BuildingStatus.NoPower or BuildingStatus.NoFuel or BuildingStatus.DepositEmpty)
                    Alert(b.Status switch { BuildingStatus.NoPower => "no_power", BuildingStatus.NoFuel => "no_fuel", _ => "deposit_empty" });
            }
            _buildings[b.Id] = (b.Complete, b.Status);
        }

        bool more = _sim.State.UnitCount > _units;
        _units = _sim.State.UnitCount;
        for (int i = 0; i < _sim.State.UnitCount; i++)
        {
            ref var u = ref _sim.State.Units[i];
            bool known = _modes.TryGetValue(u.Id, out var was);
            if (announce && u.Owner == Owners.Player)
            {
                if (!known && more) { Play("unit_ready"); Announce("unit_ready"); }
                else if (known && was == UnitMode.Docked && u.Mode != UnitMode.Docked) PlayAt("truck_load", UnitsView.Ground(_sim.Map, u.Pos));
            }
            _modes[u.Id] = u.Mode;
        }
    }
}
