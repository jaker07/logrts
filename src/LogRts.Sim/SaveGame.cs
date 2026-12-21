using System.IO.Compression;
using System.Text.Json;

namespace LogRts.Sim;

/// <summary>Saves and loads a whole battle as compressed JSON.</summary>
public sealed class SaveGame
{
    public const int CurrentVersion = 23;

    public int Version { get; set; } = CurrentVersion;
    /// <summary>The data ids the state's indices refer to. A save only loads with matching definitions.</summary>
    public List<string> Ids { get; set; } = new();
    public BattleState State { get; set; } = new();

    static readonly JsonSerializerOptions Options = new() { IncludeFields = true };

    static List<string> IdsOf(GameData d) =>
        d.Goods.Select(g => "good:" + g.Id).Concat(d.Buildings.Select(b => "building:" + b.Id)).Concat(d.Units.Select(u => "unit:" + u.Id)).ToList();

    public static byte[] Write(BattleSim sim)
    {
        var state = sim.State;
        if (state.Units.Length != state.UnitCount) state.Units = state.Units[..state.UnitCount];
        using var buffer = new MemoryStream();
        using (var zip = new GZipStream(buffer, CompressionLevel.Fastest))
            JsonSerializer.Serialize(zip, new SaveGame { Ids = IdsOf(sim.Data), State = state }, Options);
        return buffer.ToArray();
    }

    public static BattleSim Read(byte[] bytes, GameData data)
    {
        using var zip = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
        var save = JsonSerializer.Deserialize<SaveGame>(zip, Options) ?? throw new InvalidDataException("Save file is empty");
        if (save.Version != CurrentVersion) throw new InvalidDataException($"Save version {save.Version} is not supported (expected {CurrentVersion})");
        if (!save.Ids.SequenceEqual(IdsOf(data))) throw new InvalidDataException("This save was made with different goods, buildings, or units");
        var sim = new BattleSim(data, save.State);
        sim.FindWaysAgain();
        return sim;
    }
}
