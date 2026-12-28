namespace LogRts.Campaign;

public sealed partial class StrategicAi
{
    /// <summary>By good: how badly it was missed last turn. Zero for what nobody missed.</summary>
    float[] _missed = Array.Empty<float>();
    float[] _makes = Array.Empty<float>(), _takes = Array.Empty<float>();
    float _money;

    void RunEconomy()
    {
        (_makes, _takes) = _view.Industry();
        foreach (var force in _view.Forces)
        {
            var upkeep = _view.Upkeep(force.Units, force.Region);
            // An army that eats all there is has nothing left to attack with, so that is counted from the start.
            var attack = force.Region == Memory.From ? _view.OperationNeeds(force.Units, force.Region) : null;
            for (int g = 0; g < Goods; g++) _takes[g] += upkeep[g] + (attack == null ? 0 : attack[g] * _rules.Army.Attack);
        }
        _missed = Missed();
        ChooseDrives();
        // What the crews will need beyond what comes in is not there to be spent.
        var outlook = _view.MoneyOutlook();
        float held = _rules.Economy.PayTurns * Math.Max(0, outlook.Pay - outlook.Income - outlook.Recurring);
        _money = Math.Max(0, _view.Own.Money - _rules.Economy.Reserve - held) * _rules.Economy.Spend;

        Rails();
        SetUses();
        FixWorst();
        Solar();
        Laboratory();
        BuyMissing();
        SetLines();
        Research();
        BuyArms();
        SellToNations();
        SellSurplus();
        Diplomacy();
    }

    /// <summary>
    /// Whether the money lasts for so many turns of pay with something more to find: a sum now, or so much each turn.
    /// </summary>
    bool CanPay(float turns, float now = 0, float each = 0)
    {
        var outlook = _view.MoneyOutlook();
        // What it has already ordered this turn is spent.
        return outlook.Money + outlook.Trade - outlook.Recurring - now + turns * (outlook.Income + outlook.Recurring - outlook.Pay - each) >= 0;
    }

    /// <summary>Counts last turn's reports of things that ran short: forces first, then factories, then projects.</summary>
    float[] Missed()
    {
        var missed = new float[Goods];
        foreach (var r in _view.Reports.Where(r => r.Nation == _view.Nation && r.Good >= 0))
            missed[r.Good] += r.Kind switch
            {
                ReportKind.Unsupplied => 3 * (1 - r.Amount),
                ReportKind.Short => 1 - r.Amount,
                ReportKind.ProjectWaits => 0.5f,
                _ => 0,
            };
        // What will run out at home before long counts a little, so that something is done in time.
        for (int g = 0; g < Goods; g++)
        {
            float gap = _takes[g] * _rules.Economy.CoverTurns - _view.Own.Goods[g] - _makes[g];
            if (gap > 0 && _takes[g] > 0) missed[g] += 0.5f * Math.Min(1, gap / _takes[g]);
        }
        return missed;
    }

    /// <summary>
    /// Finds the good that holds up the most, follows it back to what its own makers are short of, and does what it can:
    /// lets its makers go first, buys it, and builds more of them.
    /// </summary>
    void FixWorst()
    {
        int worst = Enumerable.Range(0, Goods).MaxBy(g => _missed[g]);
        if (_missed[worst] <= 0.05f)
        {
            Grow();
            return;
        }
        int root = RootOf(worst);
        string short_ = root == worst ? GoodName(worst) : $"{GoodName(worst)}, for want of {GoodName(root)}";
        _why(Text($"Short of {short_} ({_missed[worst]:0.0})"));

        foreach (var (place, building) in MakersOf(root))
            if (PriorityOf(place, building) != Priority.High)
                Order(new SetPriority { Region = place, Building = building, Priority = Priority.High },
                    $"{Data.Game.Buildings[building].Name} at {Name(place)} goes first, for {GoodName(root)}");

        if (Widen(worst)) return;
        foreach (int good in new[] { root, worst }.Distinct())
        {
            StopSelling(good);
            Acquire(good);
        }
        if (!Expand(root) && root != worst) Expand(worst);
    }

    /// <summary>
    /// Buys what else is short, the worst first. The worst of all may be stuck on a full road, and must not keep the
    /// plants waiting for steel that money could buy.
    /// </summary>
    void BuyMissing()
    {
        foreach (int good in Enumerable.Range(0, Goods).Where(g => _missed[g] > 0.05f && _view.Own.Goods[g] < _takes[g]).OrderByDescending(g => _missed[g]).ToList())
        {
            StopSelling(good);
            Acquire(good);
        }
    }

    /// <summary>With nothing short, the good with the least to spare gets another facility.</summary>
    void Grow()
    {
        var tight = Enumerable.Range(0, Goods).Where(g => _takes[g] > 0).OrderBy(g => _makes[g] / _takes[g]).ToList();
        foreach (int good in tight.Take(3))
            if (_makes[good] < _takes[good] * 1.3f && Expand(good)) return;
    }

    int RootOf(int good)
    {
        var seen = new HashSet<int> { good };
        while (true)
        {
            string id = Data.Game.Goods[good].Id;
            var starved = _view.Reports.Where(r => r.Kind == ReportKind.Short && r.Nation == _view.Nation && r.Item >= 0 && r.Good >= 0
                && Data.Game.Buildings[r.Item].Recipe is { } recipe && Data.Game.Recipe(recipe).Outputs.ContainsKey(id)).MinBy(r => r.Amount);
            if (starved == null || !seen.Add(starved.Good)) return good;
            good = starved.Good;
        }
    }

    IEnumerable<int> MakerTypes(int good) => Enumerable.Range(0, Data.Game.Buildings.Count).Where(b => Data.Game.Buildings[b] is { Buildable: true, Recipe: { } recipe }
        && Data.Game.Recipe(recipe).Outputs.ContainsKey(Data.Game.Goods[good].Id));

    IEnumerable<(int Place, int Building)> MakersOf(int good) =>
        from place in _view.Regions.Prepend(CampaignSim.Home) from building in MakerTypes(good) where LevelOf(place, building) > 0 select (place, building);

    int LevelOf(int place, int building) => place == CampaignSim.Home ? _view.Own.Facilities[building] : _view.Region(place)!.Facilities[building];
    Priority PriorityOf(int place, int building) => place == CampaignSim.Home ? _view.Own.Priorities[building] : _view.Region(place)!.Priorities[building];

    /// <summary>When home has a good that the theater is short of, the way in is what needs work.</summary>
    bool Widen(int good)
    {
        if (_view.Own.Goods[good] < _takes[good] + 500) return false;
        foreach (int r in _view.Regions.Where(r => _view.Map(r).Entry == _view.Nation))
        {
            float capacity = _view.Capacity(r, CampaignSim.Home);
            if (capacity <= 0 || _view.Carried(CampaignSim.Home, r) < capacity * _rules.Economy.FullLink) continue;
            var kind = _view.Map(r).Coastal && _view.Region(r)!.Port >= _view.Region(r)!.Rail ? ProjectKind.Port : ProjectKind.Rail;
            if (Start(new Build { Region = r, Kind = kind }, $"The way in at {Name(r)} is full")) return true;
        }
        // Not the way in, then: the roads to whoever goes short.
        foreach (var r in _view.Reports.Where(r => r.Kind == ReportKind.Unsupplied && r.Nation == _view.Nation && r.Good == good && r.Region >= 0 && _view.Controller(r.Region) == _view.Nation))
            // On the rail grid nothing is held up on the way.
            if (!_view.OnGrid(r.Region) && Start(new Build { Region = r.Region, Kind = ProjectKind.Road }, $"Forces at {Name(r.Region)} can't be reached with enough {GoodName(good)}")) return true;
        return false;
    }

    /// <summary>Takes up an offer of a good, or buys what a turn needs of it on the market.</summary>
    void Acquire(int good)
    {
        float need = Math.Max(_takes[good] * _rules.Economy.CoverTurns - _makes[good], 200);
        // With what it has already ordered this turn.
        float coming = _view.Agreements.Where(a => a.Buyer == _view.Nation && a.Good == good).Sum(a => a.Amount)
            + _view.WaitingFor<BuyGoods>().Where(b => b.Good == good).Sum(b => b.Amount)
            + _view.WaitingFor<AcceptOffer>().Sum(w => _view.Offers.Where(o => o.Id == w.Offer && o.Buyer == _view.Nation && o.Unit < 0 && o.Good == good).Sum(o => o.Amount));
        var offer = _view.Offers.Where(o => o.Buyer == _view.Nation && o.Good == good && o.Amount * o.Price <= _money && !_view.WaitingFor<AcceptOffer>().Any(w => w.Offer == o.Id)).MinBy(o => o.Price);
        if (offer != null && coming < need && CanPay(_rules.Economy.PayTurns, each: offer.Amount * offer.Price) && Order(new AcceptOffer { Offer = offer.Id }, Text($"Takes up {offer.Amount:0} {GoodName(good)} a turn from {Data.Nations[offer.Seller].Def.Name}")))
        {
            _money -= offer.Amount * offer.Price;
            coming += offer.Amount;
        }
        float amount = Math.Min(need - coming - _view.Own.Goods[good], _money / _view.PriceOf(good) * 0.8f);
        if (amount < 20) return;
        while (amount >= 20 && _view.Cost(good, amount) > _money) amount *= 0.8f;
        if (amount >= 20 && Order(new BuyGoods { Good = good, Amount = MathF.Floor(amount) }, Text($"Buys {amount:0} {GoodName(good)}"))) _money -= _view.Cost(good, amount);
    }

    /// <summary>Another level of something that makes a good: at home if it can be, or in a region away from the enemy.</summary>
    bool Expand(int good)
    {
        var safe = _view.Regions.Where(r => _view.Region(r)!.Unsettled == 0 && !_view.Map(r).Neighbors.Any(_view.IsEnemy)).Prepend(CampaignSim.Home).ToList();
        foreach (int building in MakerTypes(good))
        {
            if (_view.Projects.Any(p => p.Kind == ProjectKind.Facility && p.Building == building)) return true; // on its way
            foreach (int place in safe)
                if (Start(new Build { Region = place, Kind = ProjectKind.Facility, Building = building }, $"More {GoodName(good)}")) return true;
        }
        return false;
    }

    /// <summary>Begins a project if there aren't too many and home has the goods for its first turns.</summary>
    /// <param name="atOnce">For rail onto the grid and bridges, which are counted by themselves: how many of them at once.</param>
    bool Start(Build order, string why, int atOnce = -1)
    {
        static bool OfGrid(ProjectKind kind) => kind is ProjectKind.Rail or ProjectKind.Bridges;
        if (atOnce >= 0 ? _view.Projects.Count(p => OfGrid(p.Kind)) + _view.WaitingFor<Build>().Count(o => OfGrid(o.Kind)) >= atOnce
            : _view.Projects.Count(p => !OfGrid(p.Kind)) >= _rules.Economy.Projects) return false;
        if (_view.Projects.Any(p => p.Kind == order.Kind && p.Place == order.Region && (order.Kind != ProjectKind.Facility || p.Building == order.Building))) return false;
        var cost = _view.Instalment(_view.AsProject(order));
        for (int g = 0; g < Goods; g++)
            if (cost[g] > _view.Own.Goods[g]) return false;
        string what = order.Kind == ProjectKind.Facility ? Data.Game.Buildings[order.Building].Name
            : order.Kind == ProjectKind.Lab ? "research lab" : order.Kind.ToString();
        return Order(order, $"{why}: builds {what.ToLowerInvariant()} at {Name(order.Region)}");
    }

    /// <summary>
    /// The vehicle plant makes what gives the most strength for what it takes to build and to keep, at what goods are worth
    /// while some are short. It stops while more are waiting than can be sent, and before their pay can't be found.
    /// </summary>
    void SetLines()
    {
        var units = Data.Game.Units;
        int waiting = Enumerable.Range(0, units.Count).Where(u => _view.StrengthOf(u) > 0).Sum(u => _view.Own.Pool[u]);
        foreach (int plant in Enumerable.Range(0, Data.Game.Buildings.Count).Where(b => _view.Own.Facilities[b] > 0 && Data.Game.Buildings[b].Produces.Count > 0))
        {
            var now = _view.Own.Priorities[plant];
            bool full = waiting >= _rules.Army.PoolFull, poor = !CanPay(_rules.Economy.PayTurns);
            if ((full || poor) && now != Priority.Off)
                Order(new SetPriority { Building = plant, Priority = Priority.Off },
                    full ? $"{waiting} vehicles wait to be sent: the plants stop" : "The money won't pay more crews: the plants stop");
            // A little more in hand before they start, so that they don't stop again at once.
            else if (now == Priority.Off && waiting <= _rules.Army.PoolLow && CanPay(_rules.Economy.PayTurns + 2))
                Order(new SetPriority { Building = plant, Priority = Priority.Normal }, "The plants start again");
        }

        var can = Enumerable.Range(0, units.Count).Where(u => _view.StrengthOf(u) > 0
            && CanMake(u)).ToList();
        if (can.Count == 0) return;
        float Value(int unit)
        {
            var one = new int[units.Count];
            one[unit] = 1;
            var keep = _view.Upkeep(one);
            var cost = _view.Stats.UnitCosts[unit];
            float price = units[unit].Crew * (_view.Own.Manpower < 100 ? 20 : 2);
            for (int g = 0; g < Goods; g++) price += (cost[g] + keep[g] * _rules.Army.Horizon) * Data.BasePrice[g] * (1 + Math.Min(2, _missed[g]));
            return _view.StrengthOf(unit) / price;
        }
        // Of each vehicle the drive that is worth the most now: electronics short, diesel; fuel short, something that burns less.
        can = can.GroupBy(Data.Game.BaseOf).Select(drives => drives.MaxBy(Value)).ToList();
        int recon = can.FindIndex(Data.IsRecon) is >= 0 and var at ? can[at] : -1;
        var best = can.Where(u => u != recon).OrderByDescending(Value).ToList();
        var share = new float[units.Count];
        if (best.Count > 0) share[best[0]] = 3;
        if (best.Count > 1 && Value(best[1]) > Value(best[0]) * 0.6f) share[best[1]] = 2;
        int all = _view.Forces.Sum(f => f.Units.Sum()), scouts = Enumerable.Range(0, units.Count).Where(Data.IsRecon).Sum(u => _view.Forces.Sum(f => f.Units[u]) + _view.Own.Pool[u]);
        if (recon >= 0 && scouts < all * _rules.Army.Recon / 100) share[recon] = 0.5f;
        // A few that don't fight go along, once there is an army for them.
        foreach (var (unit, wanted) in Support())
            if (CanMake(unit) && _view.Own.Pool[unit] + _view.Forces.Sum(f => f.Units[unit]) < wanted) share[unit] = _rules.Army.SupportShare;
        for (int u = 0; u < units.Count; u++)
        {
            float now = _view.Lines.Where(l => l.Place == CampaignSim.Home && l.Unit == u).Sum(l => l.Share);
            if (now != share[u]) Order(new SetLine { Unit = u, Share = share[u] }, share[u] > now ? $"More {units[u].Name.ToLowerInvariant()}s from the plants" : null);
        }
    }

    bool CanMake(int unit) => _view.PlantFor(CampaignSim.Home, unit) >= 0 && _view.Unlocked(Data.Game.Units[unit].Id, false);

    /// <summary>How many it wants of the vehicles that go along without fighting.</summary>
    IEnumerable<(int Unit, int Wanted)> Support() => Support(_view.Forces);

    IEnumerable<(int Unit, int Wanted)> Support(IEnumerable<Force> forces)
    {
        var units = Data.Game.Units;
        int fighting = 0, electric = 0;
        foreach (var force in forces)
            for (int u = 0; u < units.Count; u++)
                if (force.Units[u] > 0 && _view.StrengthOf(u) > 0)
                {
                    fighting += force.Units[u];
                    if (IsElectric(u)) electric += force.Units[u];
                }
        foreach (var (id, each) in _rules.Army.Support) yield return (Data.Game.Unit(id), (int)MathF.Round(fighting * each / 100));
        foreach (var (id, each) in _rules.Army.Chargers) yield return (Data.Game.Unit(id), (int)MathF.Ceiling(electric * each / 100));
    }

    bool IsElectric(int unit) => Data.Game.Units[unit].Drive.Supply == LogRts.Sim.BattleSim.ChargeId;

    /// <summary>Whether vehicles that save fuel are what it needs: more fuel is missed than the electronics they take.</summary>
    void ChooseDrives()
    {
        float fuel = _missed[Data.FuelGood], electronics = _missed[Data.Game.Good("electronics")];
        if (!Memory.Electrifies && fuel >= _rules.Economy.DriveShort && fuel > electronics)
        {
            Memory.Electrifies = true;
            _why("Fuel holds it up: it works toward vehicles that burn less");
        }
        else if (Memory.Electrifies && electronics >= _rules.Economy.DriveShort && electronics > fuel)
        {
            Memory.Electrifies = false;
            _why("Electronics are shorter than fuel: it stays with diesel");
        }
    }

    /// <summary>With fuel short, a solar field where it saves the most: it charges the electric vehicles there and runs the industry.</summary>
    void Solar()
    {
        if (_missed[Data.FuelGood] <= 0) return;
        int solar = Enumerable.Range(0, Data.Game.Buildings.Count).Where(Data.IsSolar).DefaultIfEmpty(-1).First();
        if (solar < 0 || !_view.Unlocked(Data.Game.Buildings[solar].Id, true) || _view.Projects.Any(p => p.Kind == ProjectKind.Facility && p.Building == solar)) return;
        float Saves(int place)
        {
            float use = _view.FacilitiesOf(place).Select((level, b) => b == solar ? 0 : level * _view.Stats.Buildings[b].PowerUse).Sum();
            float power = use <= 0 ? 0 : _view.PowerFuel(place) * Math.Min(1, _view.Stats.Buildings[solar].PowerOutput / use);
            // The first field charges all that stand there.
            var electric = _view.ForcesIn(place).Select(f => f.Units.Select((n, u) => IsElectric(u) ? n : 0).ToArray());
            return power + electric.Sum(units => _view.Upkeep(units, place)[Data.FuelGood]);
        }
        var places = _view.Regions.Where(r => _view.Region(r)!.Unsettled == 0 && _view.LevelOf(r, ProjectKind.Facility, solar) == 0).Select(r => (Place: r, Saves: Saves(r)))
            .Where(p => p.Saves >= _rules.Economy.SolarSaves).OrderByDescending(p => p.Saves).ThenBy(p => p.Place).ToList();
        if (places.Count > 0) Start(new Build { Region = places[0].Place, Kind = ProjectKind.Facility, Building = solar }, Text($"Saves {places[0].Saves:0} fuel a turn"));
    }

    /// <summary>
    /// A laboratory in a region away from the enemy, when home has all it costs and the war is likely to last long enough
    /// for it to pay.
    /// </summary>
    void Laboratory()
    {
        if (_view.Projects.Any(p => p.Kind == ProjectKind.Lab) || _view.Turn + _rules.Economy.LabTurns > _view.LastTurn) return;
        var techs = Data.Game.Techs;
        if (Enumerable.Range(0, techs.Count).All(t => techs[t].Tier == 0 || _view.Own.Techs.Contains(t))) return;
        var cost = Data.Game.Amounts(Data.Rules.Construction.Lab.Cost);
        for (int g = 0; g < Goods; g++)
            if (cost[g] > _view.Own.Goods[g]) return;
        foreach (int place in _view.Regions.Where(r => _view.Region(r)!.Lab == 0 && _view.Region(r)!.Unsettled == 0 && !_view.Map(r).Neighbors.Any(_view.IsEnemy)))
            if (Start(new Build { Region = place, Kind = ProjectKind.Lab }, "More research")) return;
    }

    /// <summary>What it has to know before it can make vehicles that burn less: the technologies that unlock them, and all before those.</summary>
    HashSet<string> TowardDrives() => Toward(id => Data.Game.Units[Data.Game.Unit(id)].VariantOf != null);

    HashSet<string> Toward(Func<string, bool> unit)
    {
        var techs = Data.Game.Techs;
        var open = new Queue<string>(techs.Where(t => t.Unlocks.Units.Any(unit)).Select(t => t.Id));
        var all = new HashSet<string>();
        while (open.TryDequeue(out var id))
            if (all.Add(id))
                foreach (string before in techs.Find(t => t.Id == id)!.Needs) open.Enqueue(before);
        return all;
    }

    /// <summary>Two technologies at a time: what helps with something short comes first, then what vehicles for its support need, then what costs least.</summary>
    void Research()
    {
        if (Memory.Electrifies && Finish(TowardDrives())) return;
        var support = Toward(_rules.Army.Support.ContainsKey);
        var techs = Data.Game.Techs;
        bool Helps(LogRts.Sim.TechDef tech) => tech.Modifiers.Any(m => m.Target.StartsWith("building:")
                && MakerTypes(Enumerable.Range(0, Goods).MaxBy(g => _missed[g])).Any(b => m.Target == "building:" + Data.Game.Buildings[b].Id)
            || m.Target == "campaign:power_fuel" && _missed[Data.FuelGood] > 0);
        int free = CampaignSim.ResearchSlots - _view.Own.Researching.Count;
        foreach (int t in Enumerable.Range(0, techs.Count).Where(t => techs[t].Tier > 0 && !_view.Own.Techs.Contains(t))
            .OrderByDescending(t => Helps(techs[t])).ThenByDescending(t => support.Contains(techs[t].Id)).ThenBy(t => techs[t].Cost).ThenBy(t => t))
        {
            if (free <= 0) return;
            if (Order(new StartResearch { Tech = t }, $"Researches {techs[t].Name.ToLowerInvariant()}")) free--;
        }
    }

    /// <summary>Works on nothing but some technologies until it has them all, or all that can be begun.</summary>
    bool Finish(HashSet<string> wanted)
    {
        var techs = Data.Game.Techs;
        bool Is(int tech) => wanted.Contains(techs[tech].Id);
        var lacking = Enumerable.Range(0, techs.Count).Where(t => Is(t) && !_view.Own.Techs.Contains(t)).OrderBy(t => techs[t].Cost).ThenBy(t => t).ToList();
        if (lacking.Count == 0) return false;
        // What was begun before keeps its points, and is taken up again afterward.
        foreach (int other in _view.Own.Researching.Where(t => !Is(t)).ToList()) Order(new StopResearch { Tech = other }, $"Sets {techs[other].Name.ToLowerInvariant()} aside");
        foreach (int tech in lacking.Where(t => !_view.Own.Researching.Contains(t)))
            Order(new StartResearch { Tech = tech }, $"Researches {techs[tech].Name.ToLowerInvariant()}, to burn less fuel");
        return true;
    }

    void BuyArms()
    {
        foreach (var offer in _view.Offers.Where(o => o.Unit >= 0 && _view.StrengthOf(o.Unit) > 0).ToList())
            if (offer.Amount * offer.Price <= _money && _view.Own.Pool.Sum() < _rules.Army.PoolLow
                && CanPay(_rules.Economy.PayTurns, offer.Amount * offer.Price, offer.Amount * Data.Rules.Money.CrewPay)
                && Order(new AcceptOffer { Offer = offer.Id }, Text($"Buys {offer.Amount:0} {Data.Game.Units[offer.Unit].Name.ToLowerInvariant()}s")))
                _money -= offer.Amount * offer.Price;
    }

    /// <summary>What it has no use for: home's stock above what it keeps in hand.</summary>
    float Reserve(int good) => Math.Max(Data.Rules.Storage.Home * _rules.Economy.SellAbove, _takes[good] * 3);

    /// <summary>What it has agreed to send local nations each turn, counting what it takes up now.</summary>
    float Promised(int good) => _view.Agreements.Where(a => a.Seller == _view.Nation && a.Good == good).Sum(a => a.Amount)
        + _view.WaitingFor<AcceptOffer>().Sum(w => _view.Offers.Where(o => o.Id == w.Offer && o.Good == good && CampaignSim.IsSale(o, _view.Nation)).Sum(o => o.Amount));

    /// <summary>A local nation pays better than the market: what there is enough of for some turns is promised to it.</summary>
    void SellToNations()
    {
        foreach (var offer in _view.Offers.Where(o => CampaignSim.IsSale(o, _view.Nation)).OrderByDescending(o => o.Amount * o.Price).ToList())
        {
            int g = offer.Good;
            float promised = Promised(g) + offer.Amount;
            // Too much of it: enough in store for a while, and more coming in than all that is used and promised.
            if (_missed[g] > 0 || _view.Own.Goods[g] - Reserve(g) < promised * _rules.Economy.SellTurns || _makes[g] - _takes[g] < promised) continue;
            Order(new AcceptOffer { Offer = offer.Id }, Text($"Agrees to sell {Data.Nations[offer.Buyer].Def.Name} {offer.Amount:0} {GoodName(g)} a turn"));
        }
    }

    /// <summary>What it runs short of it no longer sends away.</summary>
    void StopSelling(int good)
    {
        foreach (var a in _view.Agreements.Where(a => a.Seller == _view.Nation && a.Good == good).ToList())
            Order(new CancelAgreement { Agreement = a.Id }, Text($"Stops selling {Data.Nations[a.Buyer].Def.Name} {GoodName(good)}"));
    }

    void SellSurplus()
    {
        for (int g = 0; g < Goods; g++)
        {
            float keep = Reserve(g) + Promised(g);
            float amount = MathF.Floor(Math.Min(_view.Own.Goods[g] - keep, Data.Rules.Storage.Home * 0.2f));
            if (amount >= 200) Order(new SellGoods { Good = g, Amount = amount }, Text($"Sells {amount:0} {GoodName(g)} it has no use for"));
        }
    }
}
