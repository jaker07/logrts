using Godot;

namespace LogRts.Game;

/// <summary>
/// The player's volumes: master, music, voices and effects. Each is a share from 0 to 1 on its own audio bus, kept in
/// user://sound.cfg. Every player in the game sends to one of the three kinds of bus; Master carries them all.
/// </summary>
public static class SoundSettings
{
    public const string Master = "Master", Music = "Music", Voices = "Voices", Effects = "Effects";
    public static readonly string[] Names = { Master, Music, Voices, Effects };
    const string File = "user://sound.cfg";
    /// <summary>Where each starts: music sits well under the effects (STYLE_GUIDE.md section 15).</summary>
    const float DefaultShare = 0.8f;

    static bool _ready;

    /// <summary>Makes the buses and applies the saved volumes. Safe to call again.</summary>
    public static void Ensure()
    {
        if (_ready) return;
        _ready = true;
        foreach (string name in Names)
        {
            if (AudioServer.GetBusIndex(name) >= 0) continue;
            AudioServer.AddBus();
            int index = AudioServer.BusCount - 1;
            AudioServer.SetBusName(index, name);
            AudioServer.SetBusSend(index, Master);
        }
        var config = new ConfigFile();
        config.Load(File);
        foreach (string name in Names) Apply(name, (float)config.GetValue("volume", name, DefaultShare));
    }

    public static float Get(string bus)
    {
        Ensure();
        int index = AudioServer.GetBusIndex(bus);
        return AudioServer.IsBusMute(index) ? 0 : Mathf.DbToLinear(AudioServer.GetBusVolumeDb(index));
    }

    /// <summary>Sets a volume and keeps it for next time.</summary>
    public static void Set(string bus, float share)
    {
        Ensure();
        Apply(bus, share);
        Save();
    }

    static void Apply(string bus, float share)
    {
        share = Mathf.Clamp(share, 0, 1);
        int index = AudioServer.GetBusIndex(bus);
        AudioServer.SetBusMute(index, share <= 0.001f);
        AudioServer.SetBusVolumeDb(index, share <= 0.001f ? -80 : Mathf.LinearToDb(share));
    }

    static void Save()
    {
        var config = new ConfigFile();
        foreach (string name in Names) config.SetValue("volume", name, Get(name));
        config.Save(File);
    }
}
