namespace LogRts.Campaign;

// What a nation knows of its dealings with the others. Treaties are no secret.
public sealed partial class NationView
{
    public TreatyLevel TreatyWith(int other) => _sim.TreatyLevelWith(Nation, other);
    public Treaty? Treaty(int other) => _sim.TreatyWith(Nation, other);
    public int AllyOf(int local) => _sim.AllyOf(local);
    public IEnumerable<RelationChange> ChangesWith(int other) => _sim.ChangesBetween(Nation, other);
    public IEnumerable<Gift> GiftsTo(int other) => _sim.State.Gifts.Where(g => g.From == Nation && g.To == other);
    public IEnumerable<Agreement> PastAgreements(int other) =>
        _sim.State.PastAgreements.Where(a => a.Buyer == Nation && a.Seller == other || a.Buyer == other && a.Seller == Nation);
    public int GiftGain(int other, float value) => _sim.GiftGain(Nation, other, value);
    public bool MayEnter(int region) => _sim.MayEnter(Nation, region);
    public bool MayStartFrom(int region) => _sim.MayStartFrom(Nation, region);
}
