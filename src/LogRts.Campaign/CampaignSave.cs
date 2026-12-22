using System.IO.Compression;
using System.Text.Json;

namespace LogRts.Campaign;

/// <summary>Saves and loads a whole campaign as compressed JSON, the way <see cref="LogRts.Sim.SaveGame"/> does a battle.</summary>
public sealed class CampaignSave
{
    public const int CurrentVersion = 3;

    public int Version { get; set; } = CurrentVersion;
    /// <summary>The data ids the state's indices refer to. A save only loads with matching definitions.</summary>
    public List<string> Ids { get; set; } = new();
    public CampaignState State { get; set; } = new();

    static List<string> IdsOf(CampaignData d) =>
        d.Game.Goods.Select(g => "good:" + g.Id)
            .Concat(d.Game.Buildings.Select(b => "building:" + b.Id))
            .Concat(d.Game.Units.Select(u => "unit:" + u.Id))
            .Concat(d.Game.Techs.Select(t => "tech:" + t.Id))
            .Concat(d.Nations.Select(n => "nation:" + n.Def.Id))
            .Concat(d.Theater.Regions.Select(r => "region:" + r.Def.Id))
            .Concat(d.Events.Select(e => "event:" + e.Id))
            .ToList();

    public static byte[] Write(CampaignSim sim)
    {
        using var buffer = new MemoryStream();
        using (var zip = new GZipStream(buffer, CompressionLevel.Fastest))
            JsonSerializer.Serialize(zip, new CampaignSave { Ids = IdsOf(sim.Data), State = sim.State });
        return buffer.ToArray();
    }

    public static CampaignSim Read(byte[] bytes, CampaignData data)
    {
        using var zip = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
        var save = JsonSerializer.Deserialize<CampaignSave>(zip) ?? throw new InvalidDataException("Save file is empty");
        if (save.Version != CurrentVersion) throw new InvalidDataException($"Campaign save version {save.Version} is not supported (expected {CurrentVersion})");
        if (!save.Ids.SequenceEqual(IdsOf(data))) throw new InvalidDataException("This campaign was saved with different goods, units, nations or regions");
        return new CampaignSim(data, save.State);
    }
}
