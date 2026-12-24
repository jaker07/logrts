namespace LogRts.Campaign;

// Relations and what moves them, gifts, and the treaties of a major nation with a local one (CAMPAIGN.md, section 3).
public sealed partial class CampaignSim
{
    /// <summary>The changes kept for each pair of nations, and the gifts and ended agreements kept in all.</summary>
    const int ChangesKept = 30, DealsKept = 60;

    internal void ChangeRelations(int a, int b, int by, RelationCause cause)
    {
        int before = State.Nations[a].Relations[b];
        int value = Math.Clamp(before + by, -100, 100);
        State.Nations[a].Relations[b] = State.Nations[b].Relations[a] = value;
        if (value == before) return;
        int low = Math.Min(a, b), high = Math.Max(a, b);
        var same = State.RelationLog.Find(c => c.A == low && c.B == high && c.Turn == State.Turn && c.Cause == cause);
        if (same != null)
        {
            same.Amount += value - before;
            return;
        }
        State.RelationLog.Add(new RelationChange { A = low, B = high, Turn = State.Turn, Cause = cause, Amount = value - before });
        if (State.RelationLog.Count(c => c.A == low && c.B == high) > ChangesKept) State.RelationLog.Remove(State.RelationLog.First(c => c.A == low && c.B == high));
    }

    /// <summary>What has moved the relations of two nations lately, the oldest first.</summary>
    public IEnumerable<RelationChange> ChangesBetween(int a, int b) =>
        State.RelationLog.Where(c => c.A == Math.Min(a, b) && c.B == Math.Max(a, b));

    /// <summary>Ends agreements and keeps them for the record.</summary>
    void EndAgreements(Func<Agreement, bool> which, string why)
    {
        foreach (var a in State.Agreements.Where(which).ToList())
        {
            State.Agreements.Remove(a);
            (a.Ended, a.Why) = (State.Turn, why);
            State.PastAgreements.Add(a);
        }
        if (State.PastAgreements.Count > DealsKept) State.PastAgreements.RemoveRange(0, State.PastAgreements.Count - DealsKept);
    }

    bool Between(Agreement a, int x, int y) => a.Buyer == x && a.Seller == y || a.Buyer == y && a.Seller == x;

    internal void CallOff(int nation, Agreement agreement)
    {
        EndAgreements(a => a == agreement, "broken off");
        ChangeRelations(nation, agreement.Seller == nation ? agreement.Buyer : agreement.Seller, Data.Rules.Relations.ForCancel, RelationCause.BrokenAgreement);
    }

    /// <summary>What an embargo ends, and what it does to relations.</summary>
    internal void ShutOut(int nation, int other)
    {
        EndAgreements(a => Between(a, nation, other), "an embargo");
        ChangeRelations(nation, other, Data.Rules.Relations.ForEmbargo, RelationCause.Embargo);
        if (Data.Nations[nation].Def.Major) EndTreaties(nation, other, "an embargo");
    }

    // ---- Gifts ----

    /// <summary>What a gift would do to relations now: less for each earlier one lately, and only so much in a turn.</summary>
    public int GiftGain(int from, int to, float value)
    {
        var rules = Data.Rules.Gifts;
        var lately = State.Gifts.Where(g => g.From == from && g.To == to && State.Turn - g.Turn < rules.Turns).ToList();
        int points = (int)MathF.Round(value / rules.PerPoint * MathF.Pow(rules.Falloff, lately.Count));
        return Math.Clamp(points, 0, Math.Max(0, rules.Cap - lately.Where(g => g.Turn == State.Turn).Sum(g => g.Points)));
    }

    internal string? GiftRefusal(int nation, GiveGift gift)
    {
        if (DiplomacyRefusal(nation, gift.To) is { } no) return no;
        if (!float.IsFinite(gift.Money) || !float.IsFinite(gift.Amount)) return "Say how much to give";
        if (gift.Good < 0)
        {
            if (gift.Money <= 0) return "Say how much to give";
            return gift.Money <= State.Nations[nation].Money ? null : "There isn't money enough";
        }
        if (gift.Good >= Data.Game.Goods.Count) return "There is no such good";
        if (gift.Amount <= 0) return "Say how much to give";
        if (SpareToSell(new Network(this), nation, gift.Good) < gift.Amount - 0.5f) return "You haven't that much to spare";
        return SaleRouteExists(nation, gift.To) ? null : "There is no way to get goods to them";
    }

    /// <summary>The one place money leaves a nation as a gift.</summary>
    void PayGift(int nation, float money) => ChangeMoney(nation, -money, LedgerCause.Gifts);

    internal void Deliver(int nation, GiveGift order)
    {
        var gift = new Gift { From = nation, To = order.To, Turn = State.Turn, Good = order.Good };
        float value;
        if (order.Good < 0)
        {
            gift.Money = value = order.Money;
            PayGift(nation, order.Money);
        }
        else
        {
            gift.Amount = Export(_giftNetwork ??= new Network(this), nation, order.To, order.Good, order.Amount);
            if (gift.Amount <= Trifle)
            {
                Report(ReportKind.OrderDropped, nation, note: "The gift found no way through");
                return;
            }
            value = gift.Amount * PriceOf(order.Good);
        }
        gift.Points = GiftGain(nation, order.To, value);
        ChangeRelations(nation, order.To, gift.Points, RelationCause.Gift);
        State.Gifts.Add(gift);
        if (State.Gifts.Count > DealsKept) State.Gifts.RemoveAt(0);
        Report(ReportKind.GiftSent, nation, good: order.Good, amount: value, note: Data.Nations[order.To].Def.Name, item: order.To);
    }

    // ---- Treaties ----

    public Treaty? TreatyWith(int major, int local) => State.Treaties.Find(t => t.Major == major && t.Local == local);
    public TreatyLevel TreatyLevelWith(int major, int local) => TreatyWith(major, local)?.Level ?? TreatyLevel.None;
    /// <summary>The major nation a local one is allied to by treaty, or -1.</summary>
    public int AllyOf(int local) => State.Treaties.Find(t => t.Local == local && t.Level == TreatyLevel.Alliance)?.Major ?? -1;

    /// <summary>A region a nation's forces may go to: its side holds it, or a treaty gives passage.</summary>
    public bool MayEnter(int nation, int region) =>
        Friendly(State.Regions[region].Controller, nation) || TreatyLevelWith(nation, State.Regions[region].Controller) >= TreatyLevel.Passage;
    /// <summary>A region an attack may start from: its side holds it, or an ally.</summary>
    public bool MayStartFrom(int nation, int region) =>
        Friendly(State.Regions[region].Controller, nation) || TreatyLevelWith(nation, State.Regions[region].Controller) == TreatyLevel.Alliance;

    /// <summary>Why a major nation can have no dealings with another as a gift or a treaty would.</summary>
    string? DiplomacyRefusal(int nation, int other)
    {
        if (!Data.Nations[nation].Def.Major) return "Only the major nations do this";
        if (other < 0 || other >= Data.Nations.Count || Data.Nations[other].Def.Major) return "Only the local nations take gifts and sign treaties";
        string name = Data.Nations[other].Def.Name;
        if (SideOf(other) >= 0 && SideOf(other) != SideOf(nation)) return $"{name} has joined the enemy";
        if (!Held(other).Any()) return $"{name} holds no land";
        if (State.Nations[other].AttackedBy[nation]) return $"You have attacked {name}";
        if (State.Nations[nation].Embargoes[other] || State.Nations[other].Embargoes[nation]) return "There is an embargo between you";
        if (AllyOf(other) is >= 0 and var ally && ally != nation) return $"{name} is allied to {Data.Nations[ally].Def.Name}";
        return null;
    }

    internal string? TreatyRefusal(int nation, int local)
    {
        if (DiplomacyRefusal(nation, local) is { } no) return no;
        var next = TreatyLevelWith(nation, local) + 1;
        if (next > TreatyLevel.Alliance) return "You are allied to them already";
        int needed = Data.Rules.Treaties.Needed(next), now = State.Nations[nation].Relations[local];
        return now >= needed ? null : $"Relations must be {needed}; they are {now}";
    }

    internal void Sign(int nation, int local)
    {
        var treaty = TreatyWith(nation, local);
        if (treaty == null) State.Treaties.Add(treaty = new Treaty { Major = nation, Local = local });
        treaty.Level++;
        treaty.Warned = false;
        if (treaty.Level == TreatyLevel.Alliance)
        {
            treaty.NextAid = State.Turn + Data.Rules.Treaties.AidTurns;
            // An ally of one signs nothing with the other.
            EndTreaties(EnemyOf(nation), local, $"they are allied to {Data.Nations[nation].Def.Name}");
        }
        Report(ReportKind.TreatySigned, nation, note: Data.Nations[local].Def.Name, item: (int)treaty.Level);
    }

    /// <summary>Ends everything a major nation has signed with a local one.</summary>
    void EndTreaties(int major, int local, string why)
    {
        if (TreatyWith(major, local) is not { } treaty) return;
        State.Treaties.Remove(treaty);
        Report(ReportKind.TreatyEnded, major, note: $"{Data.Nations[local].Def.Name}: {why}", item: (int)treaty.Level);
        SendGuestsHome(major, local);
    }

    /// <summary>A major nation's forces in a land that no longer lets them through march home.</summary>
    void SendGuestsHome(int major, int local)
    {
        if (Friendly(local, major)) return;
        foreach (var force in State.Forces.Where(f => f.Nation == major && State.Regions[f.Region].Controller == local).ToList()) SendHome(force);
    }

    /// <summary>To the nearest region its side holds; with none left anywhere, its vehicles go back to the pool.</summary>
    void SendHome(Force force)
    {
        var seen = new HashSet<int> { force.Region };
        var layer = new List<int> { force.Region };
        while (layer.Count > 0)
        {
            var further = new List<int>();
            foreach (int r in layer)
                foreach (int next in Data.Theater.Regions[r].Neighbors)
                    if (seen.Add(next)) further.Add(next);
            int home = further.Where(r => Friendly(State.Regions[r].Controller, force.Nation))
                .OrderByDescending(r => StrengthOf(ForcesOf(force.Nation, r))).ThenBy(r => r).DefaultIfEmpty(-1).First();
            if (home >= 0)
            {
                force.Region = home;
                force.Moved = true;
                Report(ReportKind.SentHome, force.Nation, home, amount: force.Units.Sum());
                return;
            }
            layer = further;
        }
        for (int u = 0; u < force.Units.Length; u++) State.Nations[force.Nation].Pool[u] += force.Units[u];
        Report(ReportKind.SentHome, force.Nation, amount: force.Units.Sum());
        State.Forces.Remove(force);
    }

    /// <summary>An attack on a local nation: what it brings on the attacker, and an ally of the other side comes into the war.</summary>
    void Provoke(int nation, int local)
    {
        if (Data.Nations[local].Def.Major || AtWar(nation, local)) return;
        Offend(nation, local);
        if (AllyOf(local) is >= 0 and var ally && ally != nation) Join(local, ally);
    }

    /// <summary>At the end of a turn: treaties that relations no longer carry lapse, after a warning, and allies send vehicles.</summary>
    internal void Treaties()
    {
        var rules = Data.Rules.Treaties;
        foreach (var treaty in State.Treaties.ToList())
        {
            int major = treaty.Major, local = treaty.Local;
            string name = Data.Nations[local].Def.Name;
            if (!Held(local).Any())
            {
                EndTreaties(major, local, "they hold no land");
                continue;
            }
            if (State.Nations[major].Relations[local] < rules.Needed(treaty.Level) - rules.Slack)
            {
                if (!treaty.Warned)
                {
                    treaty.Warned = true;
                    Report(ReportKind.TreatyWarned, major, note: name, item: (int)treaty.Level);
                    continue;
                }
                treaty.Warned = false;
                Report(ReportKind.TreatyEnded, major, note: $"{name}: relations fell too far", item: (int)treaty.Level);
                if (--treaty.Level == TreatyLevel.None) State.Treaties.Remove(treaty);
                if (treaty.Level < TreatyLevel.Passage) SendGuestsHome(major, local);
                continue;
            }
            treaty.Warned = false;
            if (treaty.Level == TreatyLevel.Alliance && State.Turn >= treaty.NextAid)
            {
                treaty.NextAid = State.Turn + rules.AidTurns;
                SendAid(major, local);
            }
        }
    }

    /// <summary>An ally's vehicles for the pool. They need crews as any do, and only those that can be crewed come.</summary>
    void SendAid(int major, int local)
    {
        var nation = State.Nations[major];
        foreach (var (id, count) in Data.Nations[local].Def.Aid)
        {
            int unit = Data.Game.Unit(id), crew = Data.Game.Units[unit].Crew;
            int take = crew == 0 ? count : Math.Min(count, (int)(nation.Manpower / crew));
            if (take <= 0) continue;
            nation.Pool[unit] += take;
            ChangeManpower(major, -take * crew, LedgerCause.AllyCrews);
            Report(ReportKind.AllyVehicles, major, amount: take, item: unit, note: Data.Nations[local].Def.Name);
        }
    }
}
