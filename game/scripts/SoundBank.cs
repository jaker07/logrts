using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using FileAccess = Godot.FileAccess;

namespace LogRts.Game;

public sealed class SoundDef
{
    public bool Loop { get; set; }
    public float Volume { get; set; }
    public float Pitch { get; set; }
    public float Range { get; set; } = 400;
    public float Every { get; set; } = 0.05f;
    public List<string> Emitters { get; set; } = new();
}

/// <summary>The sound list from data/sounds.json and the audio files found for each entry.</summary>
public static class SoundBank
{
    const string Folder = "res://assets/audio";
    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip };
    static Dictionary<string, SoundDef>? _defs;
    static readonly Dictionary<string, AudioStream[]> Streams = new();
    static readonly Random Pick = new();

    public static IReadOnlyDictionary<string, SoundDef> Defs => _defs ??= Load();

    static Dictionary<string, SoundDef> Load()
    {
        var defs = JsonSerializer.Deserialize<Dictionary<string, SoundDef>>(FileAccess.GetFileAsString("res://data/sounds.json"), Json)!;
        foreach (var (id, def) in Voices.Defs()) defs[id] = def;
        return defs;
    }

    public static AudioStream[] Files(string id)
    {
        if (Streams.TryGetValue(id, out var found)) return found;
        var names = DirAccess.DirExistsAbsolute(Folder) ? ResourceLoader.ListDirectory(Folder) : Array.Empty<string>();
        bool Matches(string file)
        {
            string name = file.GetBaseName();
            return file.GetExtension() is "ogg" or "wav" or "mp3"
                && (name == id || name.StartsWith(id + "_") && int.TryParse(name.AsSpan(id.Length + 1), out _));
        }
        found = names.Where(Matches).Order().Select(f => Looped(GD.Load<AudioStream>($"{Folder}/{f}"), Defs[id].Loop)).ToArray();
        return Streams[id] = found;
    }

    public static AudioStream? Any(string id) => Files(id) is { Length: > 0 } files ? files[Pick.Next(files.Length)] : null;

    public static float PitchFor(SoundDef def) => 1 + ((float)Pick.NextDouble() * 2 - 1) * def.Pitch;

    static AudioStream Looped(AudioStream stream, bool loop)
    {
        switch (stream)
        {
            case AudioStreamOggVorbis ogg: ogg.Loop = loop; break;
            case AudioStreamMP3 mp3: mp3.Loop = loop; break;
            case AudioStreamWav wav when loop && wav.LoopMode == AudioStreamWav.LoopModeEnum.Disabled:
                wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
                wav.LoopEnd = (int)(wav.GetLength() * wav.MixRate);
                break;
        }
        return stream;
    }
}
