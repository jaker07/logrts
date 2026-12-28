namespace LogRts.Campaign;

/// <summary>What one use asks for of a good in the turn to come, and what it gets.</summary>
public sealed record UseShare(SupplyUse Use, float Asks, float Gets)
{
    /// <summary>There isn't enough of this good for it. A use can also get less because another good it needs is short.</summary>
    public bool Lacks { get; init; }
}

/// <summary>One good in the turn to come, over all of a nation's places.</summary>
/// <param name="Made">Comes out of its facilities.</param>
/// <param name="Bought">Comes in from abroad: the market and agreements.</param>
/// <param name="Used">What the uses get of it, all together.</param>
/// <param name="Stock">What there is now, before the turn.</param>
/// <param name="Uses">All six, in the order they are served for this good, with the waiting orders.</param>
/// <param name="Short">There isn't enough of it for some use.</param>
public sealed record GoodAccount(int Good, float Made, float Bought, float Used, float Stock, IReadOnlyList<UseShare> Uses, bool Short);

// The account of what runs short and who gets it, for the screens.
public sealed partial class NationView
{
    /// <summary>
    /// The turn to come, good by good, with the waiting orders: a copy played up to the vehicle plants, and what the operation
    /// would then find. What the others do, and battles, are not in it.
    /// </summary>
    public IReadOnlyList<GoodAccount> Account()
    {
        var after = Ahead();
        var account = after.Account!;
        var total = Total();
        var operation = after.State.Nations[Nation].Operation is { Kind: not OperationKind.Buildup, Region: >= 0 } op ? op : null;
        var there = operation == null ? null : after.StockAt(after.State.Regions[operation.Region].Controller, operation.Region);
        return Enumerable.Range(0, Data.Game.Goods.Count).Select(g =>
        {
            var uses = UseOrderOf(g).Select(use =>
            {
                float asks = account.Asked[(int)use][g], gets = account.Got[(int)use][g];
                if (use == SupplyUse.Operation && operation != null && operation.Goods.Length > g)
                    (asks, gets) = (operation.Goods[g], Math.Min(operation.Goods[g], there![g]));
                bool lacks = use == SupplyUse.Operation && operation != null ? gets < asks - 0.5f : account.Lacked[(int)use][g];
                return new UseShare(use, asks, gets) { Lacks = lacks };
            }).ToList();
            return new GoodAccount(g, account.Made[g], account.Bought[g], uses.Sum(u => u.Gets), total[g], uses, uses.Any(u => u.Lacks));
        }).ToList();
    }
}
