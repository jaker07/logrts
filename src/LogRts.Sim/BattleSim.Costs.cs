using System.Numerics;

namespace LogRts.Sim;

// What things cost and where the goods come from. An order takes its goods there and then; calling it off before
// the thing is finished puts them back. Goods waiting at an entry point pay for nothing until trucked to a base.
public sealed partial class BattleSim
{
    /// <summary>A headquarters or depot of the owner's: somewhere goods can be spent from.</summary>
    bool IsBase(Building hub, int owner) => hub.Owner == owner && hub.Complete && StatsOf(hub).HubRadius > 0;

    public bool IsExtractor(int buildingType) => Data.Buildings[buildingType].Recipe is { } recipe && Data.Recipe(recipe).Deposit != null;

    /// <summary>A mine or well beyond every base: it works on its own, and trucks have to collect what it makes.</summary>
    public bool IsRemote(Building b) => b.Hub == null && IsExtractor(b.Type);

    Building? NearestBase(Vector2 pos, int owner, Func<Building, bool>? test = null) =>
        _hubs.Where(h => IsBase(h, owner) && (test == null || test(h))).MinBy(h => Vector2.DistanceSquared(h.Center, pos));

    /// <summary>What a base lacks of a cost, in words, or null if it can pay.</summary>
    string? Shortfall(Building? hub, float[] cost)
    {
        var short_ = cost.Select((need, g) => (need, g)).Where(x => x.need > 0 && (hub == null || !StockMath.Covers(hub.Stock[x.g], x.need)))
            .Select(x => $"{Data.Goods[x.g].Name.ToLowerInvariant()} (need {x.need:0.#}, have {(hub == null ? 0 : StockMath.Shown(hub.Stock[x.g])):0})").ToList();
        return short_.Count == 0 ? null : "Not enough " + string.Join(", ", short_);
    }

    /// <summary>What no base can pay for, described for the one that comes closest; null if one can pay.</summary>
    string? ShortEverywhere(float[] cost, int owner)
    {
        float Missing(Building h) => cost.Select((need, g) => MathF.Max(0, need - h.Stock[g])).Sum();
        var closest = _hubs.Where(h => IsBase(h, owner)).MinBy(Missing);
        return ShortAt(closest, cost, owner);
    }

    /// <summary>A price is paid from one base. Where the bases together could pay it, the refusal names the one that is short.</summary>
    string? ShortAt(Building? hub, float[] cost, int owner)
    {
        if (Shortfall(hub, cost) is not { } lack || hub == null) return Shortfall(hub, cost);
        var bases = _hubs.Where(h => IsBase(h, owner)).ToList();
        bool together = cost.Select((need, g) => need <= 0 || StockMath.Covers(bases.Sum(h => h.Stock[g]), need)).All(enough => enough);
        return together ? $"{lack} at the {Def(hub).Name.ToLowerInvariant()}" : lack;
    }

    /// <summary>The goods a building can't be paid for with anywhere just now, by name; empty if one base can pay.</summary>
    public List<string> MissingGoods(int buildingType, int owner = Owners.Player)
    {
        var cost = StatsFor(owner).Buildings[buildingType].Cost;
        var bases = _hubs.Where(h => IsBase(h, owner)).ToList();
        if (bases.Any(h => CanPay(h, cost, 1))) return new();
        var closest = bases.MinBy(h => cost.Select((need, g) => MathF.Max(0, need - h.Stock[g])).Sum());
        return cost.Select((need, g) => (need, g)).Where(x => x.need > 0 && (closest == null || !StockMath.Covers(closest.Stock[x.g], x.need)))
            .Select(x => Data.Goods[x.g].Name.ToLowerInvariant()).ToList();
    }

    /// <summary>Why a side can't afford a building anywhere just now, or null.</summary>
    public string? BuildingShortfall(int type, int owner = Owners.Player) => ShortEverywhere(StatsFor(owner).Buildings[type].Cost, owner);

    /// <summary>Why a vehicle can't be ordered here just now for want of goods, or null.</summary>
    public string? UnitShortfall(Building at, int unitType) =>
        at.Hub == null ? "Not connected to a base" : ShortAt(at.Hub, StatsFor(at.Owner).UnitCosts[unitType], at.Owner);

    /// <summary>The base that pays for a building at a spot. A base of its own, or a remote site, takes the goods
    /// from the nearest base that has them; anything else from the base it will belong to.</summary>
    Building? Payer(int type, Vector2 center, int owner, out string? error)
    {
        var cost = StatsFor(owner).Buildings[type].Cost;
        var covering = Data.Buildings[type].Hub != null ? null : HubCovering(center, owner);
        if (covering != null)
        {
            var lack = ShortAt(covering, cost, owner);
            error = lack == null || lack != Shortfall(covering, cost) ? lack : $"{lack} at this base";
            return error == null ? covering : null;
        }
        var payer = NearestBase(center, owner, h => CanPay(h, cost, 1));
        error = payer == null ? ShortEverywhere(cost, owner) ?? "No base to pay for it" : null;
        return payer;
    }

    /// <summary>Puts goods back in a base: where they came from if it still stands. Nothing is lost to a full store.</summary>
    void Refund(Building? to, Vector2 pos, int owner, float[] cost)
    {
        if (to == null || !_buildingById.ContainsKey(to.Id) || !IsBase(to, owner)) to = NearestBase(pos, owner);
        if (to == null) return;
        for (int g = 0; g < cost.Length; g++) to.Stock[g] += cost[g];
    }

    /// <summary>
    /// The one way goods come from nowhere: a commander whose economy has locked up (AI_OPPONENT.md, section 7).
    /// The limits are checked here: so much of a good at a time, once in a while, and only a few times a battle.
    /// Goods given on the same tick count as one rescue.
    /// </summary>
    public string? GrantRescue(int owner, int good, float amount)
    {
        var rules = Data.AiRules.Rescue;
        if (!State.Commanders.Exists(c => c.Owner == owner)) return "Only a commander can be rescued";
        if (amount <= 0 || amount > rules.PerGood) return "More than a rescue gives";
        var given = State.Rescued.Where(r => r.Owner == owner).ToList();
        if (given.Exists(r => r.Tick == State.Tick && r.Good == good)) return "That good was given already";
        var before = given.Where(r => r.Tick != State.Tick).Select(r => r.Tick).Distinct().ToList();
        if (before.Count >= rules.Most) return "No rescues are left";
        if (before.Any(t => (State.Tick - t) * TickSeconds < rules.GapSeconds)) return "Too soon after the last rescue";
        var home = _hubs.Where(h => IsBase(h, owner)).OrderByDescending(h => StatsOf(h).HubRadius).FirstOrDefault();
        if (home == null) return "No base to give it to";
        home.Stock[good] += amount;
        Account(owner).Granted[good] += amount;
        State.Rescued.Add(new RescueGrant { Owner = owner, Tick = State.Tick, Good = good, Amount = amount });
        return null;
    }

    /// <summary>Takes a vehicle off a building's queue and gets its goods back, even if it was half built.</summary>
    public string? CancelQueued(int buildingId, int index, int owner)
    {
        if (FindBuilding(buildingId) is not { } b || b.Owner != owner || index < 0 || index >= b.Queue.Count) return "Nothing there to cancel";
        Refund(b.Hub, b.Center, owner, StatsFor(owner).UnitCosts[b.Queue[index]]);
        b.Queue.RemoveAt(index);
        if (index == 0) b.QueueProgress = 0;
        return null;
    }
}
