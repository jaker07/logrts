namespace LogRts.Campaign;

public sealed partial class StrategicAi
{
    /// <summary>Signs what it can with local nations, and courts the friendliest with what money it has to spare.</summary>
    void Diplomacy()
    {
        var locals = Enumerable.Range(0, Data.Nations.Count).Where(n => !Data.Nations[n].Def.Major).ToList();
        foreach (int local in locals)
            // An ally's vehicles have crews to be paid, so there must be money for them.
            if (_view.TreatyWith(local) != TreatyLevel.Passage || CanPay(_rules.Economy.PayTurns))
                Order(new SignTreaty { Nation = local }, $"Signs a treaty with {Data.Nations[local].Def.Name}");

        float gift = _rules.Economy.Gift;
        if (_money < _rules.Economy.GiftSpare || !CanPay(_rules.Economy.PayTurns + 2, now: gift)) return;
        var courted = locals.Where(l => _view.TreatyWith(l) < TreatyLevel.Alliance && _view.Own.Relations[l] >= _rules.Economy.GiftFrom
                && !_view.GiftsTo(l).Any(g => _view.Turn - g.Turn < _rules.Economy.GiftEvery))
            .OrderByDescending(l => _view.Own.Relations[l]).ThenBy(l => l);
        foreach (int local in courted)
            if (Order(new GiveGift { To = local, Money = gift }, Text($"Gives {Data.Nations[local].Def.Name} {gift:0} money")))
            {
                _money -= gift;
                return;
            }
    }
}
