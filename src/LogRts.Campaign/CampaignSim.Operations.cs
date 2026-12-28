using LogRts.Sim;

namespace LogRts.Campaign;

public sealed partial class CampaignSim
{
    /// <summary>Whether an operation is planned by an order still waiting, among those given before this one.</summary>
    internal bool PlannedBefore(int nation, CampaignOrder order)
    {
        bool planned = false;
        foreach (var pending in State.Orders)
        {
            if (ReferenceEquals(pending.Order, order)) break;
            if (pending.Nation != nation) continue;
            if (pending.Order is PlanOperation) planned = true;
            else if (pending.Order is CancelOperation) planned = false;
        }
        return planned;
    }

    /// <summary>The vehicles of some forces that would go on an operation, by type.</summary>
    internal int[] Committed(OperationKind kind, IEnumerable<Force> forces, float leave)
    {
        var all = forces.ToList();
        var units = new int[Data.Game.Units.Count];
        foreach (var force in all)
        {
            var part = kind == OperationKind.Raid ? Raiders(force, all) : Staying(force, leave);
            for (int u = 0; u < units.Length; u++) units[u] += kind == OperationKind.Raid ? part[u] : force.Units[u] - part[u];
        }
        return units;
    }

    static int[] Staying(Force force, float leave) => force.Units.Select(u => (int)MathF.Round(u * leave)).ToArray();

    /// <summary>A raid is a small force: armed vehicles only, and no more than the rules allow from all that take part.</summary>
    int[] Raiders(Force force, List<Force> all)
    {
        int armed = all.Sum(f => f.Units.Where((c, u) => StrengthOf(f.Nation, u) > 0).Sum());
        float share = armed == 0 ? 0 : Math.Min(1, (float)Data.Rules.Operations.Raid.Vehicles / armed);
        return force.Units.Select((c, u) => StrengthOf(force.Nation, u) <= 0 || c == 0 ? 0 : (int)MathF.Ceiling(c * share - 0.001f)).ToArray();
    }

    /// <summary>Turns until an offensive can start from a region that was taken; 0 for any other. Raids need no wait.</summary>
    internal int TurnsToLaunch(int region)
    {
        // The turn it was taken in counts as the first of those it is unsettled.
        var capture = Data.Rules.Operations.Capture;
        return Math.Max(0, State.Regions[region].Unsettled - (capture.Turns - 1 - capture.Hold));
    }

    /// <summary>The fuel, ammunition and drones an operation uses besides upkeep, by good.</summary>
    /// <param name="from">The region it starts from, whose solar fields charge electric vehicles.</param>
    public float[] OperationNeeds(int nation, int[] units, int from = Home)
    {
        var rules = Data.Rules.Operations;
        return Uses(nation, units, rules.Tanks, rules.Loads, from);
    }

    /// <summary>
    /// Step 8: each nation's operation, in an order that is drawn, then the turn's smaller fights. What a fight changes is
    /// applied at once, because the next one may be over the same ground; step 9 counts up what it all meant.
    /// </summary>
    void StartOperations()
    {
        var majors = Enumerable.Range(0, State.Nations.Count).Where(n => Data.Nations[n].Def.Major).ToList();
        if (State.Rng.Chance(0.5f)) majors.Reverse();
        Operate(majors, new HashSet<int>());
    }

    /// <summary>Goes on until every operation is done, or one comes to a battle for the player.</summary>
    void Operate(List<int> majors, HashSet<int> busy)
    {
        for (int k = 0; k < majors.Count; k++)
        {
            int n = majors[k];
            if (State.Nations[n].Operation is { } op)
            {
                // Said before anyone fights: the attacked nation's ally is in the war from this turn.
                if (op.Kind != OperationKind.Buildup && CanAttack(n, op)) Provoke(n, State.Regions[op.Target].Controller);
                var help = op.Kind != OperationKind.Buildup && CanAttack(n, op) ? ComputersAnswer(op) : null;
                if (IsPlayed(n, op, help))
                {
                    State.Battle = new BattlePause { Nation = n, Left = majors.Skip(k + 1).ToList(), Busy = busy.ToList(), Attacker = SetAside(n, op.Kind, op.Supplies), Help = help };
                    return;
                }
                if (op.Kind == OperationKind.Buildup)
                {
                    if (Holds(n, op.Region)) Report(ReportKind.Buildup, n, op.Region);
                }
                else if (Attack(n, op, answer: help) is { } result)
                {
                    busy.Add(result.From);
                    busy.Add(result.Target);
                }
                State.Nations[n].Operation = null;
            }
        }
        OtherFights(busy);
        foreach (var force in State.Forces) force.Moved = force.Fought = false;
    }

    bool CanAttack(int nation, OperationStore op) =>
        StrengthOf(GoingOn(nation, op)) > 0 && !Friendly(State.Regions[op.Target].Controller, nation) && MayStartFrom(nation, op.Region);

    /// <summary>Carries out an offensive or a raid.</summary>
    /// <returns>Null when there was nothing left to do it with, or against.</returns>
    /// <param name="played">What came of it in a battle; null to work it out.</param>
    /// <param name="answer">The help sent to whoever is attacked.</param>
    /// <param name="givenUp">Whoever is attacked doesn't fight.</param>
    OperationResult? Attack(int nation, OperationStore op, BattleResult? played = null, HelpStore? answer = null, bool givenUp = false)
    {
        var forces = op.Forces.Select(FindForce).OfType<Force>().Where(f => f.Nation == nation && f.Region == op.Region).ToList();
        int holder = State.Regions[op.Target].Controller;
        if (StrengthOf(forces) <= 0 || Friendly(holder, nation) || !MayStartFrom(nation, op.Region))
        {
            Report(ReportKind.OrderDropped, nation, op.Target, note: "The operation could no longer be carried out");
            Tell(NewsKind.CalledOff, nation, holder, op.Target, op.Region, raid: op.Kind == OperationKind.Raid);
            return null;
        }
        Provoke(nation, holder);

        // Those who go are a force of their own while it lasts.
        bool raid = op.Kind == OperationKind.Raid;
        var parts = forces.Select(f => (Whole: f, Part: raid ? Raiders(f, forces) : Staying(f, op.Leave))).ToList();
        var others = new List<(Force Whole, Force Part)>();
        foreach (var (whole, part) in parts)
            if (part.Sum() > 0 && part.Sum() < whole.Units.Sum()) others.Add((whole, Split(whole, part)));
        var going = raid ? forces.Select(f => others.Find(o => o.Whole == f).Part ?? f).ToList() : forces;

        var there = givenUp ? new List<Force>() : DefendersOf(op);
        // Help that comes when it is over turns round on the way, whole: in a battle by the clock, in a fight that is worked out when it is worth nothing.
        bool came = !givenUp && (played == null ? Data.Rules.Operations.Help.WorthFor(op.Kind) > 0 : played.Late.Any(l => l.Arrived && l.Owner == (nation == State.PlayerNation ? Owners.Enemy : Owners.Player)));
        var help = came ? Muster(op, answer) : new List<Force>();
        foreach (var force in going.Concat(forces).Concat(there)) force.Fought = true;

        var result = played == null ? Resolve(op, nation, going, there, help) : FromBattle(op, nation, going, there, help, played);
        result.Holder = holder;
        result.GivenUp = givenUp;
        result.Undefended = !givenUp && StrengthOf(there) <= 0 && help.Count == 0;
        Apply(result);
        KeepStructures(result, played);
        Station(help, op.Target, !result.Captured);
        bool won = result.Outcome <= FightOutcome.Win;
        Tell(raid ? won ? NewsKind.RaidThrough : NewsKind.RaidBeaten : !won ? NewsKind.Held : givenUp ? NewsKind.GivenUp : NewsKind.Taken,
            nation, holder, op.Target, op.Region, result.Undefended, raid, played: played != null, helped: help.Count > 0);
        if (result.Captured)
            foreach (var force in going.Where(f => State.Forces.Contains(f)))
            {
                force.Region = op.Target;
                force.Moved = true;
            }
        if (result.Captured) TakeAlong(nation, op.Region, op.Target);
        else
            foreach (var (whole, part) in others) Rejoin(whole, part);
        State.Forces.RemoveAll(f => f.Units.All(u => u == 0));
        return result;
    }

    void Rejoin(Force whole, Force part)
    {
        if (!State.Forces.Contains(part)) return;
        if (State.Forces.Contains(whole)) Merge(whole, part);
    }

    /// <summary>Works out an operation without changing anything but the dice.</summary>
    OperationResult Resolve(OperationStore op, int nation, List<Force> going, List<Force> defenders, List<Force> help)
    {
        bool raid = op.Kind == OperationKind.Raid;
        var rules = Data.Rules;

        var units = Sum(going);
        var needs = OperationNeeds(nation, units, op.Region);
        var brought = BroughtTo(op);
        float Got(int good) => needs[good] <= 0 ? 1 : Math.Min(1, brought[good] / needs[good]);
        float supply = Math.Min(SupplyOf(going), Math.Min(Got(Data.FuelGood), AmmunitionShare(nation, units, Got(Data.Ammunition), Got(Data.Drones))));

        float met = raid ? rules.Operations.Raid.Met : 1;
        var fight = AutoResolve.Fight(rules.Combat, new FightSide(StrengthOf(going), Fed(nation, units, op.Region, supply)),
            Defending(op, defenders, help), State.Rng);
        bool won = fight.Outcome <= FightOutcome.Win;

        // Half of what was brought is used on the way; the rest as the fight goes on.
        float spent = Math.Min(1, 0.5f + (float)fight.Rounds / rules.Combat.Rounds);
        var used = needs.Select((v, g) => Math.Min(brought[g], v * spent)).ToArray();
        var result = new OperationResult
        {
            Kind = op.Kind, From = op.Region, Target = op.Target, Outcome = fight.Outcome, Captured = won && !raid,
            Attacker = Losses(nation, going, fight.LossA),
            Defenders = defenders.GroupBy(f => f.Nation).OrderBy(g => g.Key).Select(g => Losses(g.Key, g.ToList(), fight.LossB * met)).ToList(),
        };
        if (help.Count > 0) AddHelp(result.Defenders, Losses(help[0].Nation, help, fight.LossB * rules.Operations.Help.WorthFor(op.Kind)));
        result.Attacker.GoodsUsed = used;
        result.LeftoverGoods = brought.Select((v, g) => v - used[g]).ToArray();
        Aftermath(result, won);
        return result;
    }

    /// <summary>What a won operation does to the region besides the losses.</summary>
    /// <param name="played">What came of it in a battle; null when it was worked out.</param>
    void Aftermath(OperationResult result, bool won, BattleResult? played = null)
    {
        var rules = Data.Rules;
        var region = State.Regions[result.Target];
        bool raid = result.Kind == OperationKind.Raid;
        result.Damage = new float[Data.Game.Buildings.Count];
        result.VehiclesCaptured = new int[Data.Game.Units.Count];
        if (raid && won)
        {
            // The largest facilities are what a raid is for.
            // The laboratory counts as a facility of one level, after the others.
            int lab = region.Facilities.Length;
            foreach (int b in Enumerable.Range(0, lab + 1).Where(b => b == lab ? region.Lab > 0 && region.LabDamage < 0.95f : region.Facilities[b] > 0 && region.Damage[b] < 0.95f)
                .OrderByDescending(b => b == lab ? 1 - region.LabDamage : region.Facilities[b] * (1 - region.Damage[b])).ThenBy(b => b).Take(rules.Operations.Raid.Facilities))
                if (b == lab) result.LabDamage = rules.Operations.Raid.Damage;
                else result.Damage[b] = rules.Operations.Raid.Damage;
            result.TransportDamage = rules.Operations.Raid.Transport;
            result.StockLost = rules.Operations.Raid.Stock;
        }
        if (result.Captured)
        {
            var capture = rules.Operations.Capture;
            for (int b = 0; b < region.Facilities.Length; b++)
                if (region.Facilities[b] > 0) result.Damage[b] = State.Rng.Range(capture.Damage[0], capture.Damage[1]);
            if (region.Lab > 0) result.LabDamage = State.Rng.Range(capture.Damage[0], capture.Damage[1]);
            result.TransportDamage = capture.Transport;
            result.StockLost = 1 - capture.Stock;
            foreach (var side in result.Defenders)
                for (int u = 0; u < side.UnitsLost.Length; u++) result.VehiclesCaptured[u] += Dice(side.UnitsLost[u] * capture.Vehicles);
        }
        BattleDamage(result, won, played);
    }

    /// <summary>The supply a side counts with in an operation. A battle that is played has goods in it that cost nothing, always as many: enough
    /// for a raid, little for an army. So they count here too, for as long as such a battle takes.</summary>
    float Fed(int nation, int[] units, int from, float supply)
    {
        var battle = Data.Rules.Operations.Battle;
        var needs = OperationNeeds(nation, units, from);
        float Free(int good)
        {
            string id = Data.Game.Goods[good].Id;
            float free = battle.LeastSupply * (battle.Goods.GetValueOrDefault(id) + battle.Supply.GetValueOrDefault(id) * Data.Rules.Combat.FreeMinutes);
            return needs[good] <= 0 ? 1 : Math.Min(1, free / needs[good]);
        }
        return Math.Min(1, supply + Math.Min(Free(Data.FuelGood), AmmunitionShare(nation, units, Free(Data.Ammunition), Free(Data.Drones))));
    }

    /// <summary>What ground and fortification do for whoever defends a region.</summary>
    internal float CoverOf(int region, int fortification) => Data.Cover[region] * (1 + fortification * Data.Rules.Combat.Fortification);

    int[] Sum(IEnumerable<Force> forces)
    {
        var units = new int[Data.Game.Units.Count];
        foreach (var force in forces)
            for (int u = 0; u < units.Length; u++) units[u] += force.Units[u];
        return units;
    }

    /// <summary>A whole number whose average is the amount. Nothing is rolled where nothing is open, so a new vehicle type doesn't shift every roll after it.</summary>
    int Dice(float amount) => (int)amount + (amount > (int)amount && State.Rng.Chance(amount - (int)amount) ? 1 : 0);

    /// <summary>Turns a share of strength into wrecks and damage, by type.</summary>
    SideResult Losses(int nation, List<Force> forces, float loss)
    {
        var rules = Data.Rules.Combat;
        var units = Sum(forces);
        var side = new SideResult
        {
            Nation = nation, Forces = forces.Select(f => f.Id).ToList(), UnitsLost = new int[units.Length], Wounds = new float[units.Length],
            GoodsUsed = new float[Data.Game.Goods.Count],
        };
        for (int u = 0; u < units.Length; u++)
        {
            if (units[u] == 0) continue;
            float part = StrengthOf(nation, u) > 0 ? loss : loss * rules.SupportLoss;
            side.UnitsLost[u] = Math.Min(units[u], Dice(units[u] * part * rules.Destroyed));
            // What is left after the wrecks has the rest of the loss as damage.
            float health = forces.Sum(f => f.Units[u] * f.HealthOf(u));
            float gone = health / units[u] * side.UnitsLost[u];
            int left = units[u] - side.UnitsLost[u];
            side.Wounds[u] = Math.Clamp(health * part - gone, 0, Math.Max(0, health - gone - left * 0.05f));
            side.Casualties += side.UnitsLost[u] * Data.Game.Units[u].Crew * Data.Rules.Operations.Casualties;
        }
        return side;
    }

    /// <summary>
    /// Brings what a fight left behind into the campaign: losses, goods, damage, and who holds the region, whether
    /// it was worked out or played as a battle.
    /// </summary>
    internal void Apply(OperationResult result)
    {
        State.Results.Add(result);
        int attacker = result.Attacker.Nation;
        string kind = result.Minor ? "" : result.Kind.ToString() + ", ";
        Report(result.Minor ? ReportKind.Clash : ReportKind.Operation, attacker, result.Target, note: kind + result.Outcome);
        Suffer(result.Attacker, StockAt(attacker, result.From));
        foreach (var side in result.Defenders)
        {
            if (!result.Minor) Report(ReportKind.Attacked, side.Nation, result.Target, note: result.Outcome.ToString());
            Suffer(side, StockAt(side.Nation, result.Target));
        }
        // Whoever holds it hears of it even with nobody there.
        if (!result.Minor && result.Holder >= 0 && !result.Defenders.Exists(d => d.Nation == result.Holder))
            Report(ReportKind.Attacked, result.Holder, result.Target, note: result.Outcome.ToString());

        var region = State.Regions[result.Target];
        // A building repaired in a battle takes damage off.
        for (int b = 0; b < result.Damage.Length; b++) region.Damage[b] = Math.Clamp(region.Damage[b] + result.Damage[b], 0, 1);
        region.TransportDamage = Math.Min(1, region.TransportDamage + result.TransportDamage);
        if (region.Lab > 0) region.LabDamage = Math.Clamp(region.LabDamage + result.LabDamage, 0, 1);
        // On the rail grid only the region's share of the stock is there to burn, or to be taken.
        if (result.Captured) LeaveGrid(result.Target);
        if (OnGrid(result.Target))
        {
            var pool = StockAt(result.Holder, result.Target);
            int regions = GridOf(region.Grid).Count();
            for (int g = 0; g < pool.Length; g++) pool[g] -= ShareOf(pool[g], regions) * result.StockLost;
        }
        else for (int g = 0; g < region.Stock.Length; g++) region.Stock[g] *= 1 - result.StockLost;

        // A region that is taken loses a level anyway (Take), so wrecked bunkers only count beyond that one.
        region.Fortification = Math.Max(0, region.Fortification - Math.Max(0, result.FortificationLost - (result.Captured ? 1 : 0)));

        if (!result.Minor) ChangeSupport(result);
        if (!result.Captured) return;
        for (int u = 0; u < result.VehiclesCaptured.Length; u++)
        {
            int crew = Data.Game.Units[u].Crew;
            int take = crew == 0 ? result.VehiclesCaptured[u] : Math.Min(result.VehiclesCaptured[u], (int)(State.Nations[attacker].Manpower / crew));
            State.Nations[attacker].Pool[u] += take;
            ChangeManpower(attacker, -take * crew, LedgerCause.CapturedVehicles);
        }
        Take(result.Target, attacker);
    }

    /// <summary>One nation's losses in a fight, shared out over the forces it had there.</summary>
    void Suffer(SideResult side, float[] stock)
    {
        for (int g = 0; g < side.GoodsUsed.Length; g++) stock[g] = Math.Max(0, stock[g] - side.GoodsUsed[g]);
        for (int u = 0; u < side.UnitsLost.Length; u++)
            if (side.UnitsLost[u] > 0) Report(ReportKind.Destroyed, side.Nation, amount: side.UnitsLost[u], item: u);
        bool helped = side.Help.Count > 0;
        ShareOut(side.Forces, helped ? side.UnitsLost.Zip(side.HelpLost, (all, late) => all - late).ToArray() : side.UnitsLost,
            helped ? side.Wounds.Zip(side.HelpWounds, (all, late) => all - late).ToArray() : side.Wounds);
        if (helped) ShareOut(side.Help, side.HelpLost, side.HelpWounds);
        Bury(side.Nation, side.UnitsLost, side.Casualties);
    }

    void ShareOut(List<int> ids, int[] unitsLost, float[] unitWounds)
    {
        var forces = ids.Select(FindForce).OfType<Force>().ToList();
        var woundsLeft = (float[])unitWounds.Clone();
        for (int u = 0; u < unitsLost.Length; u++)
        {
            int lost = unitsLost[u], all = forces.Sum(f => f.Units[u]);
            foreach (var force in forces)
            {
                if (all == 0) break;
                int count = force.Units[u];
                int gone = Math.Min(count, (int)MathF.Ceiling((float)lost * count / all - 0.001f));
                float wounds = woundsLeft[u] * count / all;
                all -= count;
                lost -= gone;
                woundsLeft[u] -= wounds;
                force.Units[u] -= gone;
                if (force.Units[u] > 0 && wounds > 0) force.SetHealth(u, force.HealthOf(u) - wounds / force.Units[u]);
            }
        }
    }

    /// <summary>Those of the lost vehicles' crews who live go back to the nation's manpower.</summary>
    void Bury(int nation, int[] lost, float casualties)
    {
        var state = State.Nations[nation];
        state.TurnCasualties += casualties;
        state.Casualties += casualties;
        if (Data.Nations[nation].Def.Major)
            ChangeManpower(nation, Math.Max(0, lost.Select((c, u) => c * Data.Game.Units[u].Crew).Sum() - casualties), LedgerCause.CrewsBack);
    }

    /// <summary>A region changes hands. The forces that lost it fall back; those with nowhere to go are lost.</summary>
    internal void Take(int target, int by)
    {
        LeaveGrid(target);
        var region = State.Regions[target];
        int before = region.Controller;
        // Land taken back for an ally is his again.
        int now = Friendly(region.Owner, by) ? region.Owner : by;
        region.Controller = now;
        if (now != before) region.Since = State.Turn;
        region.Unsettled = now == region.Owner ? 0 : Data.Rules.Operations.Capture.Turns;
        region.Fortification = Math.Max(0, region.Fortification - 1);
        Array.Clear(region.Keep);
        Array.Clear(region.Priorities);
        StructuresChangeHands(target, before, now);
        State.Projects.RemoveAll(p => p.Place == target);
        State.Shipments.RemoveAll(s => s.From == target || s.To == target);
        Settle(); // others may be cut off by it, or joined
        Report(ReportKind.Taken, now, target, item: before);
        CountRegion(target, before, now);

        foreach (var force in State.Forces.Where(f => f.Region == target && !Friendly(f.Nation, by)).ToList())
        {
            // One that was only passing through goes home.
            if (Data.Nations[force.Nation].Def.Major && !Friendly(force.Nation, before))
            {
                SendHome(force);
                continue;
            }
            int refuge = RefugeOf(force.Nation, target);
            if (refuge >= 0)
            {
                force.Region = refuge;
                force.Moved = true;
                continue;
            }
            var lost = (int[])force.Units.Clone();
            Report(ReportKind.ForceLost, force.Nation, target, amount: lost.Sum());
            Bury(force.Nation, lost, lost.Select((c, u) => c * Data.Game.Units[u].Crew).Sum() * Data.Rules.Operations.Casualties);
            State.Forces.Remove(force);
        }
    }

    /// <summary>What a nation that attacks a local one brings on itself.</summary>
    void Offend(int nation, int local)
    {
        if (State.Nations[local].AttackedBy[nation]) return;
        State.Nations[local].AttackedBy[nation] = true;
        ChangeRelations(nation, local, -200, RelationCause.Attack);
        State.Nations[local].Transit[nation] = 0;
        EndAgreements(a => a.Buyer == nation && a.Seller == local, "you attacked them");
        EndTreaties(nation, local, "you attacked them");
        PendWarSupport(nation, Data.Rules.Operations.Aggression.WarSupport, LedgerCause.Aggression);
        for (int n = 0; n < State.Nations.Count; n++)
            if (n != local && !Data.Nations[n].Def.Major) ChangeRelations(nation, n, Data.Rules.Operations.Aggression.Relations, RelationCause.Aggression);
    }

    /// <summary>Two or three smaller clashes where the two sides face each other. They wear both down and rarely move a border.</summary>
    void OtherFights(HashSet<int> busy)
    {
        var rules = Data.Rules.Operations.Clashes;
        var places = new List<(int A, int B, float Weight)>();
        for (int a = 0; a < State.Regions.Count; a++)
            foreach (int b in Data.Theater.Regions[a].Neighbors)
            {
                if (b < a || !AtWar(State.Regions[a].Controller, State.Regions[b].Controller)) continue;
                float weight = Math.Min(StrengthOf(Garrison(a)), StrengthOf(Garrison(b)));
                // Where there has just been an operation, everyone is busy enough.
                if (weight > 0 && !busy.Contains(a) && !busy.Contains(b)) places.Add((a, b, weight));
            }
        int wanted = State.Rng.Int(rules.Least, rules.Most + 1);
        for (int k = 0; k < wanted && places.Count > 0; k++)
        {
            float at = State.Rng.Float() * places.Sum(p => p.Weight);
            int pick = 0;
            while (pick < places.Count - 1 && (at -= places[pick].Weight) > 0) pick++;
            var (a, b, _) = places[pick];
            places.RemoveAt(pick);
            if (State.Rng.Chance(0.5f)) (a, b) = (b, a);
            Skirmish(a, b);
        }
    }

    /// <summary>The forces that defend a region: its controller's side, major nations only when it is a clash.</summary>
    List<Force> Garrison(int region) => ForcesOf(State.Regions[region].Controller, region)
        .Where(f => Data.Nations[f.Nation].Def.Major && !f.Fought).ToList(); // local nations hold their own land and go no further

    void Skirmish(int from, int target)
    {
        var rules = Data.Rules.Operations.Clashes;
        List<Force> a = Garrison(from), b = Garrison(target);
        if (a.Count == 0 || b.Count == 0) return;
        float strengthA = StrengthOf(a) * rules.Share, strengthB = StrengthOf(b) * rules.Share;
        var fight = AutoResolve.Fight(Data.Rules.Combat, new FightSide(strengthA, SupplyOf(a)),
            new FightSide(strengthB, SupplyOf(b), CoverOf(target, State.Regions[target].Fortification)), State.Rng, rules.Rounds);
        // Nobody breaks in so short a fight, so whoever lost less came out better.
        bool better = fight.LossA < fight.LossB;
        var outcome = fight.Outcome != FightOutcome.Draw ? fight.Outcome : better ? FightOutcome.Win : FightOutcome.Loss;
        var result = new OperationResult
        {
            Kind = OperationKind.Offensive, Minor = true, From = from, Target = target, Outcome = outcome,
            Attacker = Losses(a[0].Nation, a, fight.LossA * rules.Share),
            Defenders = b.GroupBy(f => f.Nation).OrderBy(g => g.Key).Select(g => Losses(g.Key, g.ToList(), fight.LossB * rules.Share)).ToList(),
            Damage = new float[Data.Game.Buildings.Count], VehiclesCaptured = new int[Data.Game.Units.Count], Holder = State.Regions[target].Controller,
        };
        float[] Spent(int nation, List<Force> forces, int region)
        {
            var needs = OperationNeeds(nation, Sum(forces), region);
            return needs.Select((v, g) => Math.Min(StockAt(nation, region)[g], v * rules.Share * rules.Goods)).ToArray();
        }
        result.Attacker.GoodsUsed = Spent(a[0].Nation, a, from);
        foreach (var side in result.Defenders) side.GoodsUsed = Spent(side.Nation, b.Where(f => f.Nation == side.Nation).ToList(), target);
        // Now and then a weak place gives way altogether.
        result.Captured = outcome == FightOutcome.DecisiveWin && strengthA > 2 * strengthB && State.Rng.Chance(rules.Breakthrough);
        Apply(result);
        if (result.Captured)
        {
            Tell(NewsKind.Taken, a[0].Nation, result.Holder, target, from, minor: true);
            var lead = a.OrderByDescending(StrengthOf).First();
            var part = lead.Units.Select(u => (int)MathF.Round(u * rules.Share)).ToArray();
            if (part.Sum() > 0 && part.Sum() < lead.Units.Sum()) Split(lead, part).Region = target;
            TakeAlong(a[0].Nation, from, target);
        }
        State.Forces.RemoveAll(f => f.Units.All(u => u == 0));
    }
}
