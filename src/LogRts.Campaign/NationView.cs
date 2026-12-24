using LogRts.Sim;

namespace LogRts.Campaign;

/// <summary>An offensive a nation could order now.</summary>
public sealed record AttackOption(int From, int Target, Forecast Forecast);

/// <summary>
/// What one nation knows, and the only thing the interface and the strategic AI read: its own side exactly, the map and
/// who holds what (that is no secret), and of other forces what it has seen. Read-only: what it hands out must not be
/// changed. Adding a member is fine as long as the nation could know the answer.
/// </summary>
public sealed partial class NationView
{
    readonly CampaignSim _sim;

    internal NationView(CampaignSim sim, int nation, IReadOnlyList<TurnReport>? reports = null)
    {
        _sim = sim;
        Nation = nation;
        // Its own, and what everyone hears of. Why the other side did something is not for it to know.
        Reports = (reports ?? sim.State.Reports).Where(r => r.Nation == nation || r.Nation < 0
            || r.Kind is ReportKind.Taken or ReportKind.Joined or ReportKind.WarOver).ToList();
    }

    public int Nation { get; }
    public int Turn => _sim.State.Turn;
    public CampaignData Data => _sim.Data;
    /// <summary>What happened last turn, as far as it was told.</summary>
    public IReadOnlyList<TurnReport> Reports { get; }

    // ---- Its own side ----

    /// <summary>Its home, money, pool, research and so on.</summary>
    public NationState Own => _sim.State.Nations[Nation];
    public ResolvedStats Stats => _sim.Stats(Nation);
    /// <summary>The regions it holds itself, in order.</summary>
    public IEnumerable<int> Regions => Enumerable.Range(0, Count).Where(r => Controller(r) == Nation);
    public IEnumerable<Force> Forces => _sim.State.Forces.Where(f => f.Nation == Nation);
    public IEnumerable<Force> ForcesIn(int region) => Forces.Where(f => f.Region == region);
    public IEnumerable<Project> Projects => _sim.State.Projects.Where(p => p.Nation == Nation);
    public IEnumerable<ProductionLine> Lines => _sim.State.Lines.Where(l => l.Nation == Nation);
    public IEnumerable<Agreement> Agreements => _sim.State.Agreements.Where(a => a.Buyer == Nation || a.Seller == Nation);
    /// <summary>What it may take up: what it is offered, and what local nations would buy of it (<see cref="CampaignSim.IsSale"/>).</summary>
    public IEnumerable<Offer> Offers => _sim.State.Offers.Where(o => o.Buyer == Nation || CampaignSim.IsSale(o, Nation));
    public IEnumerable<PendingEvent> Events => _sim.State.Events.Where(e => e.Nation == Nation);
    /// <summary>The state of a region its side holds; null for any other.</summary>
    public RegionState? Region(int region) => IsFriendly(region) ? _sim.State.Regions[region] : null;
    /// <summary>What went along the links it can use, in the last turn.</summary>
    public float Carried(int from, int to) =>
        (from == CampaignSim.Home || IsFriendly(from)) && (to == CampaignSim.Home || IsFriendly(to))
            ? _sim.State.Flows.Where(f => f.From == from && f.To == to).Sum(f => f.Amount) : 0;
    public float Capacity(int a, int b) => _sim.Capacity(Nation, a, b);

    /// <summary>What its working facilities make in a turn with all they ask for, less what they take and burn, by good.</summary>
    public (float[] Makes, float[] Takes) Industry()
    {
        float[] makes = new float[Data.Game.Goods.Count], takes = new float[makes.Length];
        foreach (int place in Regions.Prepend(CampaignSim.Home))
            foreach (var plan in _sim.Plans(Nation, place))
            {
                takes[Data.FuelGood] += plan.Fuel;
                for (int g = 0; g < makes.Length; g++)
                {
                    makes[g] += plan.Outputs[g];
                    takes[g] += plan.Inputs[g];
                }
            }
        return (makes, takes);
    }

    /// <summary>The fuel, ammunition and drones some vehicles use in a turn.</summary>
    public float[] Upkeep(int[] units, int region = CampaignSim.Home) => _sim.Uses(Nation, units, Data.Rules.Upkeep.Tanks, Data.Rules.Upkeep.Loads, region);

    /// <summary>What an operation with some vehicles uses on top of that.</summary>
    public float[] OperationNeeds(int[] units, int from = CampaignSim.Home) => _sim.OperationNeeds(Nation, units, from);

    /// <summary>The electric vehicles that would go on an operation, and the part of its fuel that generators burn to charge them.</summary>
    public (int Vehicles, float Fuel) Charging(OperationKind kind, int from, IReadOnlyList<Force> forces, float leave)
    {
        var units = _sim.Committed(kind, forces, leave).Select((n, u) => Data.Game.Units[u].Drive.Supply == BattleSim.ChargeId ? n : 0).ToArray();
        return (units.Sum(), _sim.OperationNeeds(Nation, units, from)[Data.FuelGood]);
    }

    // ---- The map: who holds what is no secret ----

    public int Count => _sim.State.Regions.Count;
    public int Controller(int region) => _sim.State.Regions[region].Controller;
    public Region Map(int region) => Data.Theater.Regions[region];
    /// <summary>Held by it or by a nation on its side.</summary>
    public bool IsFriendly(int region) => _sim.Friendly(Controller(region), Nation);
    /// <summary>Held by the other side of the war, which may attack from there.</summary>
    public bool IsEnemy(int region) => _sim.AtWar(Controller(region), Nation);
    public int KeyRegions => _sim.KeyRegions(Nation);
    /// <summary>Turns before the war ends in an armistice.</summary>
    public int LastTurn => _sim.Victory.LastTurn;
    /// <summary>Its research points in a turn, and the laboratories that count toward them.</summary>
    public float ResearchPoints => _sim.ResearchPointsOf(Nation);
    public float Labs => _sim.LabsOf(Nation);

    /// <summary>What changed one of its figures in the last turn, by cause; empty before the first turn ends.</summary>
    public IReadOnlyList<LedgerEntry> Ledger(LedgerFigure figure) =>
        _sim.State.Ledger.Find(t => t.Turn == Turn - 1)?.Entries.Where(e => e.Nation == Nation && e.Figure == figure).ToList()
        ?? new List<LedgerEntry>();

    /// <summary>One of its own figures at the start of each of the last turns, and now.</summary>
    public float[] Past(Func<TurnRecord, int, float> figure) =>
        _sim.State.History.TakeLast(CampaignSim.LedgerTurns + 1).Where(h => h.Money.Length > Nation).Select(h => figure(h, Nation)).ToArray();
    public float PriceOf(int good) => _sim.PriceOf(good);
    public float Cost(int good, float amount) => _sim.Cost(good, amount);
    /// <summary>The most of each good it can buy for an operation's battle, and what an amount of each would cost.</summary>
    public float[] BoughtLimit(OperationKind kind) => _sim.BoughtLimit(kind, Nation == _sim.State.PlayerNation);
    public float BoughtCost(float[] amounts) => _sim.BoughtCost(amounts);
    public bool CanAfford(EventChoiceDef choice) => _sim.CanAfford(Nation, choice);

    /// <summary>The offensives it could order against the enemy with all it has next to each region, the best chance first.</summary>
    public IReadOnlyList<AttackOption> Attacks()
    {
        var list = new List<AttackOption>();
        for (int from = 0; from < Count; from++)
        {
            if (!_sim.MayStartFrom(Nation, from) || StrengthIn(from) <= 0 || TurnsToLaunch(from) > 0 || !Map(from).Neighbors.Any(IsEnemy)) continue;
            var forces = ForcesIn(from).ToList();
            float supply = SupplyExpected(OperationKind.Offensive, from, forces);
            foreach (int target in Map(from).Neighbors.Where(IsEnemy))
                list.Add(new AttackOption(from, target, Forecast(OperationKind.Offensive, target, forces, 0, supply)));
        }
        return list.OrderByDescending(a => a.Forecast.Chance).ThenBy(a => a.Target).ToList();
    }

    /// <summary>Turns until an offensive can start from one of its side's regions, for one that was just taken.</summary>
    public int TurnsToLaunch(int region) => IsFriendly(region) ? _sim.TurnsToLaunch(region) : 0;

    // ---- Others' forces ----

    /// <summary>What it last saw in a region that isn't its side's; an unseen one has turn -1 and no strength.</summary>
    public Sighting Seen(int region) => Own.Seen[region];
    /// <summary>Turns since it saw a region; -1 for never. 0 is as of the start of this turn.</summary>
    public int Age(int region) => Seen(region).Turn < 0 ? -1 : Math.Max(0, Turn - 1 - Seen(region).Turn);

    public float StrengthOf(int unit) => _sim.StrengthOf(Nation, unit);
    public float StrengthOf(Force force) => force.Nation == Nation ? _sim.StrengthOf(force) : throw new ArgumentException("Not a force of its own");
    /// <summary>The strength it has in a region.</summary>
    public float StrengthIn(int region) => ForcesIn(region).Sum(StrengthOf);
    public int[]? MarchRoute(int from, int to) => _sim.MarchRoute(Nation, from, to);
    public Forecast Forecast(OperationKind kind, int target, IReadOnlyList<Force> forces, float leave = 0, float supply = 1) =>
        _sim.Forecast(Nation, kind, target, forces, leave, supply);
    /// <summary>How well an operation would be supplied, 0 to 1, as its roads and goods stand now.</summary>
    public float SupplyExpected(OperationKind kind, int from, IReadOnlyList<Force> forces, float leave = 0) =>
        _sim.SupplyExpected(Nation, kind, from, forces, leave);
}
