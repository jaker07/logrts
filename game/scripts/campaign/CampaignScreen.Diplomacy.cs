using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// Diplomacy: the other countries at the left, and at the right what is between the player and the chosen one (UI_GUIDE.md, section 11).
public partial class CampaignScreen
{
    Sheet _diplomacy = null!;
    int _nation = -1, _giftGood = -1;
    float _giftAmount = 500;

    static readonly string[] TreatyNames = { "", "Trade treaty", "Right of passage", "Alliance" };

    /// <summary>Opens diplomacy at a nation, or at the one last looked at.</summary>
    void ShowDiplomacy(int nation = -1)
    {
        if (nation >= 0 && nation != Me) _nation = nation;
        _diplomacy.Show();
    }

    /// <summary>The nation that holds a place, if it has relations with the player to show; -1 otherwise.</summary>
    int HolderOf(int place) => place != CampaignSim.Home && V.Controller(place) != Me ? V.Controller(place) : -1;

    Color CampColor(int nation) => V.Friendly(nation) ? Palette.Player.Lightened(0.4f) : nation == V.Enemy || Sim.SideOf(nation) >= 0 ? Palette.Enemy.Lightened(0.35f) : Colors.White;

    string Standing(int n) => n == V.Enemy ? "at war" : V.Friendly(n) ? "on your side" : Sim.SideOf(n) >= 0 ? "with the enemy"
        : V.TreatyWith(n) != TreatyLevel.None ? TreatyNames[(int)V.TreatyWith(n)].ToLowerInvariant()
        : V.AllyOf(n) >= 0 ? "the enemy's ally" : V.CanTrade(n) ? "trades" : "no trade";

    void DiplomacyContent(VBoxContainer into)
    {
        Title(into, "flag", $"Diplomacy  ·  {MoneyLeft}", _diplomacy);
        Intro(into, "Relations decide who trades and signs treaties with you. Gifts cost money or goods and treaties need relations; both count when the turn ends. "
            + "An embargo stops all trade with that nation.", 1100);
        // Local nations first: there is most to be done with them.
        var others = Enumerable.Range(0, Data.Nations.Count).Where(n => n != Me).OrderBy(n => Data.Nations[n].Def.Major).ToList();
        if (!others.Contains(_nation)) _nation = others[0];
        var columns = Ui.Spaced(new HBoxContainer(), 16);
        into.AddChild(columns);
        var list = Ui.Spaced(new VBoxContainer(), 4);
        list.CustomMinimumSize = new Vector2(280, 0);
        columns.AddChild(list);
        foreach (int n in others)
        {
            int nation = n;
            var b = Ui.Button($"{NationName(n)}\n{V.Own.Relations[n]:+0;-0;0}  ·  {Standing(n)}{(V.Embargoes(n) ? "  ·  embargo" : "")}", () => { _nation = nation; _giftGood = -1; Changed(); }, "", toggle: true);
            b.Name = $"Diplomacy_{Data.Nations[n].Def.Id}";
            b.ButtonPressed = n == _nation;
            b.Alignment = HorizontalAlignment.Left;
            b.AddThemeFontSizeOverride("font_size", 14);
            list.AddChild(b);
        }
        columns.AddChild(Ui.Rule());
        var detail = Ui.Spaced(new VBoxContainer(), 10);
        detail.CustomMinimumSize = new Vector2(800, 0);
        NationDetail(detail, _nation);
        columns.AddChild(Scroll(detail, 620));
    }

    void NationDetail(VBoxContainer into, int n)
    {
        bool local = !Data.Nations[n].Def.Major;
        var head = Ui.Spaced(new HBoxContainer(), 16);
        into.AddChild(head);
        var name = Ui.Text(NationName(n), 20, CampColor(n));
        name.Name = "DiplomacyName";
        head.AddChild(name);
        head.AddChild(Ui.Text($"relations {V.Own.Relations[n]:+0;-0;0}  ·  {Standing(n)}", 15, Ui.Dim));
        into.AddChild(RelationsMeter(n, local));

        var columns = Ui.Spaced(new HBoxContainer(), 24);
        into.AddChild(columns);
        var causes = Group(columns, "What has moved relations lately");
        causes.Name = "DiplomacyCauses";
        causes.CustomMinimumSize = new Vector2(320, 0);
        Causes(causes, n);
        var treaties = Group(columns, "Treaties");
        treaties.CustomMinimumSize = new Vector2(440, 0);
        if (local) Treaties(treaties, n);
        else treaties.AddChild(Ui.Text("Only the local nations sign treaties.", 14, Ui.Faint));

        if (local) Gifts(into, n);
        DealsWith(into, n);

        bool embargo = V.Embargoes(n), changing = V.WaitingFor<Embargo>().Any(o => o.Nation == n);
        var row = Ui.Spaced(new HBoxContainer(), 10);
        into.AddChild(row);
        row.AddChild(Act("DiplomacyEmbargo", changing ? "Take back" : embargo ? "Lift embargo" : "Embargo", changing ? "close" : "stop", () =>
        {
            if (changing) Withdraw<Embargo>(o => o.Nation == n);
            else Give(new Embargo { Nation = n, Lift = embargo });
        }, Data.Descriptions.Orders.GetValueOrDefault("embargo", "")));
        row.AddChild(changing ? Ui.Text(embargo ? "The embargo starts when the turn ends." : "The embargo is lifted when the turn ends.", 14, Ui.Accent)
            : Ui.Text(embargo ? "There is an embargo." : local ? "An embargo ends every agreement and treaty." : "An embargo ends every agreement.", 14, Ui.Faint));
    }

    /// <summary>From -100 to 100, with where each treaty begins.</summary>
    Control RelationsMeter(int n, bool local)
    {
        int now = V.Own.Relations[n];
        var rules = Data.Rules.Treaties;
        var meter = new Control { Name = "RelationsMeter", CustomMinimumSize = new Vector2(780, 40), MouseFilter = Control.MouseFilterEnum.Stop };
        meter.TooltipText = $"Relations {now:+0;-0;0}, from -100 to 100"
            + (local ? $"\nTrade treaty at {rules.Trade}, right of passage at {rules.Passage}, alliance at {rules.Alliance}. Each lapses {rules.Slack} below." : "");
        meter.Draw += () =>
        {
            float width = meter.Size.X, mid = width / 2;
            float X(float value) => (value + 100) / 200 * width;
            meter.DrawRect(new Rect2(0, 18, width, 10), new Color(0, 0, 0, 0.45f));
            var color = now >= 0 ? Ui.Health : Ui.Alarm;
            meter.DrawRect(new Rect2(Math.Min(mid, X(now)), 18, Math.Abs(X(now) - mid), 10), color);
            meter.DrawLine(new Vector2(mid, 14), new Vector2(mid, 32), Ui.Dim, 1);
            meter.DrawRect(new Rect2(X(now) - 2, 14, 4, 18), Colors.White);
            if (!local) return;
            var font = meter.GetThemeDefaultFont();
            foreach (var (at, text) in new[] { (rules.Trade, "trade"), (rules.Passage, "passage"), (rules.Alliance, "alliance") })
            {
                meter.DrawLine(new Vector2(X(at), 14), new Vector2(X(at), 32), Ui.Accent, 2);
                meter.DrawString(font, new Vector2(X(at) - 20, 11), $"{text} {at}", HorizontalAlignment.Left, -1, 11, Ui.Dim);
            }
        };
        return meter;
    }

    static string CauseName(RelationCause cause) => cause switch
    {
        RelationCause.Delivery => "Deliveries",
        RelationCause.Gift => "Gifts",
        RelationCause.BrokenAgreement => "Broken agreements",
        RelationCause.Embargo => "Embargoes",
        RelationCause.Attack => "Attacks on them",
        RelationCause.Aggression => "Attacks on their neighbors",
        RelationCause.Event => "Events",
        _ => "Taking sides in the war",
    };

    void Causes(VBoxContainer into, int n)
    {
        var changes = V.ChangesWith(n).ToList();
        if (changes.Count == 0) { into.AddChild(Ui.Text("Nothing has moved them yet.", 14, Ui.Faint)); return; }
        foreach (var cause in changes.GroupBy(c => c.Cause).OrderByDescending(g => Math.Abs(g.Sum(c => c.Amount))))
        {
            var row = Ui.Spaced(new HBoxContainer(), 8);
            into.AddChild(row);
            Cell(row, CauseName(cause.Key), 220, null, 14);
            int sum = cause.Sum(c => c.Amount);
            Cell(row, $"{sum:+0;-0;0}", 60, sum < 0 ? Ui.Alarm : Ui.Health, 14, true);
        }
        into.AddChild(Ui.Text("By turn", 13, Ui.Dim));
        var turns = Ui.Spaced(new VBoxContainer(), 0);
        foreach (var turn in changes.GroupBy(c => c.Turn).OrderByDescending(g => g.Key))
            turns.AddChild(Ui.Text($"Turn {turn.Key + 1}: " + string.Join(", ", turn.Select(c => $"{CauseName(c.Cause).ToLowerInvariant()} {c.Amount:+0;-0;0}")), 13));
        into.AddChild(Scroll(turns, Math.Min(5, turns.GetChildCount()) * 19));
    }

    void Treaties(VBoxContainer into, int n)
    {
        var rules = Data.Rules.Treaties;
        var signed = V.TreatyWith(n);
        var order = new SignTreaty { Nation = n };
        bool waiting = V.WaitingFor<SignTreaty>().Any(o => o.Nation == n);
        for (var level = TreatyLevel.Trade; level <= TreatyLevel.Alliance; level++)
        {
            var (icon, gives) = level switch
            {
                TreatyLevel.Trade => ("money", $"Prices {rules.Better * 100:0}% better both ways, longer deals"),
                TreatyLevel.Passage => ("route", "Your goods and forces may cross their land"),
                _ => ("manpower", $"Vehicles every {rules.AidTurns} turns, attacks from their land"),
            };
            var box = Ui.Spaced(new VBoxContainer(), 0);
            var row = Ui.Spaced(new HBoxContainer(), 8);
            into.AddChild(row);
            row.AddChild(Ui.Picture(icon, 18, level <= signed ? Ui.Health : Ui.Faint));
            row.AddChild(box);
            box.CustomMinimumSize = new Vector2(300, 0);
            box.AddChild(Ui.Text(TreatyNames[(int)level], 15, level <= signed ? Ui.Health : Colors.White));
            bool signing = waiting && level == signed + 1;
            box.AddChild(Ui.Text(signing ? "Signed when the turn ends" : gives, 12, signing ? Ui.Accent : Ui.Dim));
            if (level <= signed)
                row.AddChild(Ui.Text(level == signed && V.Treaty(n)!.Warned ? "lapses next turn" : "signed", 14, level == signed && V.Treaty(n)!.Warned ? Ui.Warn : Ui.Health));
            else if (level == signed + 1)
            {
                string? refusal = V.Refusal(order);
                if (waiting) row.AddChild(Act("WaitingTreaty", "Take back", "close", () => Withdraw<SignTreaty>(o => o.Nation == n), "It is signed when the turn ends"));
                else row.AddChild(Act("SignTreaty", "Sign", "flag", () => Give(order), Data.Descriptions.Orders.GetValueOrDefault("treaty", ""), refusal));
            }
            else row.AddChild(Ui.Text($"needs relations {rules.Needed(level)}", 14, Ui.Faint));
        }
        // Said in so many words, where it can be read without pointing at the button.
        if (signed < TreatyLevel.Alliance && !waiting && V.Refusal(order) is { } why)
        {
            var reason = Ui.Text(why + ".", 14, Ui.Warn);
            reason.Name = "TreatyRefusal";
            reason.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            reason.CustomMinimumSize = new Vector2(430, 0);
            into.AddChild(reason);
        }
        if (V.AllyOf(n) is >= 0 and var ally && ally == Me && Data.Nations[n].Def.Aid.Count > 0)
            into.AddChild(Ui.Text("They send " + string.Join(", ", Data.Nations[n].Def.Aid.Select(a => $"{a.Value} × {Data.Game.Units[Data.Game.Unit(a.Key)].Name.ToLowerInvariant()}"))
                + $"; next in {Math.Max(1, V.Treaty(n)!.NextAid - V.Turn + 1)} turns.", 13, Ui.Dim));
    }

    void Gifts(VBoxContainer into, int n)
    {
        var group = Group(into, "Gifts", Data.Descriptions.Orders.GetValueOrDefault("gift", ""));
        var money = Ui.Spaced(new HBoxContainer(), 8);
        group.AddChild(money);
        Cell(money, "Money", 60, null, 14);
        foreach (float sum in new[] { 500f, 1000, 2000 })
        {
            var order = new GiveGift { To = n, Money = sum };
            string? refusal = No(order);
            money.AddChild(Act($"Gift{sum:0}", $"{sum:N0}", "money", () => Give(order), $"Gives {sum:N0} money: relations {V.GiftGain(n, sum):+0;-0;0}", refusal));
        }
        money.AddChild(Ui.Text("Each further gift counts for less.", 13, Ui.Faint));

        var goods = Ui.Spaced(new HBoxContainer(), 4);
        group.AddChild(goods);
        Cell(goods, "Goods", 64, null, 14);
        var home = V.StockFree(CampaignSim.Home);
        if (_giftGood < 0) _giftGood = Data.Game.Good("steel");
        for (int g = 0; g < Data.Game.Goods.Count; g++)
        {
            int good = g;
            var b = Ui.Button("", () => { _giftGood = good; Changed(); }, $"{GoodName(g)}: {home[g]:N0} at home", toggle: true);
            b.Name = $"GiftGood_{Data.Game.Goods[g].Id}";
            b.ButtonPressed = g == _giftGood;
            b.Icon = Ui.Icon(GoodIcon(g), 16);
            foreach (string state in new[] { "normal", "hover", "pressed", "focus", "hover_pressed" }) b.AddThemeColorOverride($"icon_{state}_color", GoodColor(g));
            goods.AddChild(b);
        }
        var give = Ui.Spaced(new HBoxContainer(), 8);
        group.AddChild(give);
        Cell(give, "", 60);
        var edit = Widgets.AmountControls(give, "GiftGoods{0}", "How much to give", () => _giftAmount, a => { _giftAmount = Math.Max(0, a); Changed(); }, 100);
        Typed(edit, a => _giftAmount = a);
        var gift = new GiveGift { To = n, Good = _giftGood, Amount = _giftAmount };
        string? no = No(gift);
        float worth = _giftAmount * V.PriceOf(_giftGood);
        give.AddChild(Act("GiftGoodsGive", $"Give {GoodName(_giftGood).ToLowerInvariant()}", "plus", () => Give(gift),
            $"From what you have to spare: worth about {worth:N0} money, relations {V.GiftGain(n, worth):+0;-0;0}", no));
        if (no != null)
        {
            var reason = Ui.Text(no + ".", 13, Ui.Warn);
            reason.Name = "GiftRefusal";
            give.AddChild(reason);
        }

        foreach (var (waiting, i) in V.WaitingFor<GiveGift>().Where(g => g.To == n).Select((g, i) => (g, i)).ToList())
            group.AddChild(Row($"WaitingGift{i}", "close", Ui.Accent, (waiting.Good < 0 ? $"Giving {waiting.Money:N0} money" : $"Giving {waiting.Amount:N0} {GoodName(waiting.Good).ToLowerInvariant()}")
                + " at the end of the turn (press to take back)", () => { Sim.Withdraw(Me, waiting); Changed(); }));
    }

    void DealsWith(VBoxContainer into, int n)
    {
        var group = Group(into, "Deals and gifts");
        group.Name = "DiplomacyDeals";
        var list = Ui.Spaced(new VBoxContainer(), 0);
        void Deal(string icon, Color color, string text)
        {
            var row = Ui.Spaced(new HBoxContainer(), 8);
            row.AddChild(Ui.Picture(icon, 16, color));
            row.AddChild(Ui.Text(text, 13));
            list.AddChild(row);
        }
        string What(Agreement a) => $"{a.Amount:N0} {GoodName(a.Good).ToLowerInvariant()} a turn {(a.Seller == Me ? "to them" : "from them")}";
        foreach (var a in V.Agreements.Where(a => a.Buyer == n || a.Seller == n))
            Deal(GoodIcon(a.Good), GoodColor(a.Good), $"Now: {What(a)}, {a.TurnsLeft} turns left, {a.Delivered:N0} delivered so far");
        foreach (var a in V.PastAgreements(n).Reverse())
            Deal(GoodIcon(a.Good), Ui.Dim, $"Turn {a.Ended + 1}: {What(a)} ended ({a.Why}), {a.Delivered:N0} delivered in all");
        foreach (var g in V.GiftsTo(n).Reverse())
            Deal("plus", Ui.Accent, $"Turn {g.Turn + 1}: gave {(g.Good < 0 ? $"{g.Money:N0} money" : $"{g.Amount:N0} {GoodName(g.Good).ToLowerInvariant()}")}, relations {g.Points:+0;-0;0}");
        if (list.GetChildCount() == 0) group.AddChild(Ui.Text("None yet. Deals are offered in the market.", 14, Ui.Faint));
        else group.AddChild(Scroll(list, Math.Min(5, list.GetChildCount()) * 20));
    }
}
