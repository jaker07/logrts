using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FileAccess = Godot.FileAccess;

namespace LogRts.Game;

/// <summary>
/// The voices in data/voices.json: which role speaks for which unit, and a sound entry for each line kind
/// ("vo_combat_select", "vo_announcer_low_fuel"). The recordings themselves come from tools/assets/make_voices.py.
/// </summary>
public static class Voices
{
    sealed class RoleSpec
    {
        public float Volume { get; set; } = float.NaN;
        public List<string> Units { get; set; } = new();
        public Dictionary<string, List<string>> Lines { get; set; } = new();
    }

    sealed class Spec
    {
        public float Volume { get; set; } = -7;
        public Dictionary<string, RoleSpec> Roles { get; set; } = new();
        public RoleSpec Announcer { get; set; } = new();
    }

    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip };
    static Spec? _spec;
    static Spec Data => _spec ??= JsonSerializer.Deserialize<Spec>(FileAccess.GetFileAsString("res://data/voices.json"), Json)!;

    /// <summary>The voice that speaks for a unit type, or null if it has none.</summary>
    public static string? RoleOf(string unitId) => Data.Roles.FirstOrDefault(r => r.Value.Units.Contains(unitId)).Key;

    /// <summary>Sound id of a unit's line of this kind. A kind the role has no lines for falls back to "move".</summary>
    public static string? Line(string unitId, string kind)
    {
        if (RoleOf(unitId) is not { } role) return null;
        var lines = Data.Roles[role].Lines;
        return lines.ContainsKey(kind) ? $"vo_{role}_{kind}" : lines.ContainsKey("move") ? $"vo_{role}_move" : null;
    }

    public static string AnnouncerLine(string key) => $"vo_announcer_{key}";

    /// <summary>Sound entries for every line kind, so SoundBank treats them like any other sound.</summary>
    public static IEnumerable<(string Id, SoundDef Def)> Defs()
    {
        foreach (var (role, spec) in Data.Roles)
            foreach (var kind in spec.Lines.Keys)
                yield return ($"vo_{role}_{kind}", new SoundDef { Volume = float.IsNaN(spec.Volume) ? Data.Volume : spec.Volume, Pitch = 0.02f, Every = 0.4f });
        foreach (var key in Data.Announcer.Lines.Keys)
            yield return (AnnouncerLine(key), new SoundDef { Volume = float.IsNaN(Data.Announcer.Volume) ? Data.Volume : Data.Announcer.Volume, Every = 6 });
    }
}
