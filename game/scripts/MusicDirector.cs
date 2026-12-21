using System;
using Godot;

namespace LogRts.Game;

/// <summary>
/// The background score. Three layers of music play together, calm, tense and urgent, and the battle's mood (how often the
/// player is being hit, see MusicMood) decides which can be heard. With no contact only the calm music plays, quietly;
/// as attacks come more often it crossfades to the tense and then the urgent music and the whole score gets louder.
/// </summary>
public partial class MusicDirector : Node
{
    static readonly string[] Tiers = { "music_calm", "music_tense", "music_urgent" };
    /// <summary>The whole score's level in decibels at mood 0 and at mood 1.</summary>
    const float QuietDb = -9, LoudDb = 0;
    const float Silent = -60;
    /// <summary>How long a layer must have been inaudible before it may switch to another track.</summary>
    const double RestSeconds = 20;

    public static MusicDirector? Current { get; private set; }

    Main _main = null!;
    readonly AudioStreamPlayer[] _players = new AudioStreamPlayer[Tiers.Length];
    readonly double[] _inaudible = new double[Tiers.Length];
    /// <summary>How far the music is turned down for a voice, in decibels, and how quickly (seconds) it goes down and comes back.</summary>
    public const float DuckDb = -9, DuckFall = 0.12f, DuckRise = 0.9f;
    /// <summary>The music's current ducking in decibels (0 when nobody is speaking), for tests.</summary>
    public float Ducked { get; private set; }

    /// <summary>How much of each layer is heard, 0 to 1, for tests.</summary>
    public float[] Weights { get; } = new float[Tiers.Length];

    public MusicDirector() { }
    public MusicDirector(Main main) => _main = main;

    public override void _ExitTree()
    {
        if (Current == this) Current = null;
    }

    public override void _Ready()
    {
        Current = this;
        SoundSettings.Ensure();
        for (int i = 0; i < Tiers.Length; i++)
        {
            var player = new AudioStreamPlayer { VolumeDb = Silent, Bus = SoundSettings.Music };
            AddChild(player);
            _players[i] = player;
            Choose(i);
        }
        Mix(0);
    }

    void Choose(int tier)
    {
        if (!SoundBank.Defs.ContainsKey(Tiers[tier]) || SoundBank.Any(Tiers[tier]) is not { } stream) return;
        var player = _players[tier];
        // Another track than the one that just played, when there is one.
        var files = SoundBank.Files(Tiers[tier]);
        if (files.Length > 1) for (int tries = 0; tries < 4 && stream == player.Stream; tries++) stream = SoundBank.Any(Tiers[tier])!;
        player.Stream = stream;
        player.Play(GD.Randf() * (float)stream.GetLength());
    }

    /// <summary>How much each layer is heard at a mood: calm fades out by 0.45, tense peaks at the middle, urgent comes in from 0.4.</summary>
    public static float[] LayerShares(double mood)
    {
        float calm = (float)Math.Clamp(1 - mood / 0.45, 0, 1);
        float tense = (float)Math.Clamp(1 - Math.Abs(mood - 0.5) / 0.35, 0, 1);
        float urgent = (float)Math.Clamp((mood - 0.4) / 0.4, 0, 1);
        float sum = calm + tense + urgent;
        return sum <= 0 ? new[] { 1f, 0, 0 } : new[] { calm / sum, tense / sum, urgent / sum };
    }

    void Mix(double delta)
    {
        double mood = _main?.Mood.Level ?? 0;
        var share = LayerShares(mood);
        float master = Mathf.Lerp(QuietDb, LoudDb, (float)mood);
        // Make room for a voice: down quickly when one starts, back up slowly after it ends.
        float want = AudioDirector.Current?.Speaking == true ? DuckDb : 0;
        float seconds = want < Ducked ? DuckFall : DuckRise;
        Ducked = delta <= 0 ? want : Mathf.Lerp(Ducked, want, 1 - Mathf.Exp(-(float)delta / seconds));
        master += Ducked;
        for (int i = 0; i < Tiers.Length; i++)
        {
            Weights[i] = share[i];
            // Equal power, so the crossfade doesn't dip in the middle.
            float db = share[i] < 0.001f ? Silent : Mathf.LinearToDb(Mathf.Sqrt(share[i])) + master + (SoundBank.Defs.TryGetValue(Tiers[i], out var def) ? def.Volume : -12);
            _players[i].VolumeDb = db;
            _inaudible[i] = share[i] < 0.01f ? _inaudible[i] + delta : 0;
            if (_inaudible[i] > RestSeconds) { _inaudible[i] = -1e9; Choose(i); }
        }
    }

    public override void _Process(double delta) => Mix(delta);
}
