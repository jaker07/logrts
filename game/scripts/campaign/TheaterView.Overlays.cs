using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

/// <summary>What the map shows besides the land itself; one at a time (UI_GUIDE.md, section 11).</summary>
public enum Overlay { None, Supply, Industry, Intelligence }

// The overlays, the forces and what has been ordered of them.
public partial class TheaterView
{
    Overlay _shown;

    public Overlay Shown
    {
        get => _shown;
        set { _shown = value; Redraw(); }
    }

    bool _fronts = true;
    /// <summary>Whether the front lines are drawn; they are a switch of their own.</summary>
    public bool Fronts
    {
        get => _fronts;
        set { _fronts = value; Redraw(); }
    }

    bool _deposits = true;
    /// <summary>Whether deposits are marked under the regions' names; a switch of their own, on from the start.</summary>
    public bool Deposits
    {
        get => _deposits;
        set { _deposits = value; Redraw(); }
    }

    /// <summary>Where the deposits' chips are on screen, as last drawn.</summary>
    public Dictionary<int, Rect2> DepositBoxes { get; } = new();

    /// <summary>While set, a left click hands the region to this and doesn't select; a right click hands it -1.</summary>
    public Action<int>? Pick { get; set; }
    /// <summary>The regions that can be picked, outlined while <see cref="Pick"/> is set.</summary>
    public HashSet<int> Targets { get; } = new();

    public void Select(int region)
    {
        Selected = region;
        Redraw();
        SelectionChanged?.Invoke();
    }

    /// <summary>Brings a region to the middle of the view, as far as the map allows, and selects it.</summary>
    public void GoTo(int region)
    {
        var c = _theater.Regions[region].Center;
        _focus = new Vector2(c.X, c.Y);
        Hold();
        Select(region);
    }

    void DrawTargets(Control on)
    {
        if (Pick == null) return;
        foreach (int r in Targets) Ring(on, r, Ui.Accent, r == Hovered ? 4 : 2);
    }

    NationView View => _sim.View(_sim.State.PlayerNation);

    void DrawOverlays(Control on)
    {
        var view = View;
        DepositBoxes.Clear();
        BridgeBoxes.Clear();
        foreach (var region in _theater.Regions)
        {
            int r = region.Index;
            var center = OnScreen(r);
            var below = center + new Vector2(0, Mathf.Clamp(PerCell * 0.68f, 12, 22) + 18);
            var game = _sim.Data.Game;
            if (_deposits && view.Deposits(r) is { Count: > 0 } sites)
            {
                DepositBoxes[r] = Chips(on, below, sites.SelectMany(d => DepositChips(d)));
                below.Y += 25; // an overlay's own chips go under them
            }
            if (DrawBridges(on, view, r, below)) below.Y += 25;
            if (_shown == Overlay.Industry && view.Region(r) is { } state)
                Chips(on, below, Enumerable.Range(0, game.Buildings.Count).Where(b => state.Facilities[b] > 0)
                    .Select(b => (Ui.BuildingIcon(game.Buildings[b], game), Colors.White, $"{state.Facilities[b]}")));
            else if (_shown == Overlay.Intelligence && !view.IsFriendly(r))
            {
                var seen = view.Seen(r);
                int age = view.Age(r);
                if (age != 0) on.DrawColoredPolygon(ToScreen(_outlines[r]), new Color(0, 0, 0, age < 0 ? 0.45f : Mathf.Min(0.4f, age * 0.1f)));
                string text = age < 0 ? "?" : $"{seen.Strength:0} ±{seen.Error:P0}".Replace(" %", "%") + (age > 0 ? $"  {age} old" : "");
                Chips(on, below, new[] { (age < 0 ? "alert" : "clock", age < 0 ? Ui.Dim : Colors.White, text) });
            }
        }
        DrawForces(on, view);
        DrawOrders(on, view);
    }

    /// <summary>A good with the size of its deposit; on the side's own land what is dug of it, and a green plus where a mine can be built or raised.</summary>
    IEnumerable<(string Icon, Color Color, string Text)> DepositChips(DepositSite site)
    {
        var good = _sim.Data.Game.Goods[site.Good];
        yield return ("good_" + good.Id, Ui.GoodColor(good), site.Level < 0 ? $"{site.Size}" : $"{site.Level}/{site.Size}");
        if (site.Room) yield return ("plus", Ui.Health, "");
    }

    /// <summary>What a region's tooltip says of a deposit.</summary>
    string DepositLine(DepositSite site)
    {
        string text = $"Deposit of {_sim.Data.Game.Goods[site.Good].Name.ToLowerInvariant()}, size {site.Size}";
        if (site.Level < 0 || site.Building < 0) return text;
        string mine = _sim.Data.Game.Buildings[site.Building].Name.ToLowerInvariant();
        text += site.Level == 0 ? $": no {mine} yet" : $": {mine} of level {site.Level}";
        if (site.Coming > 0) text += $", {site.Coming} more on the way";
        return text + (site.Room ? $". You can {(site.Level + site.Coming == 0 ? "build one" : "raise it")}: Economy, Build" : "");
    }

    /// <summary>Every link between places its side holds, thicker the more it can carry and warmer the fuller it was.</summary>
    void DrawSupply(Control on, NationView view)
    {
        foreach (var region in _theater.Regions)
        {
            int a = region.Index;
            if (!view.IsFriendly(a)) continue;
            foreach (int b in region.Neighbors.Append(CampaignSim.Home))
            {
                if (b != CampaignSim.Home && (b < a || !view.IsFriendly(b))) continue;
                float capacity = Mathf.Max(view.Capacity(a, b), view.Capacity(b, a));
                if (capacity <= 0) continue;
                float carried = Mathf.Max(view.Carried(a, b), view.Carried(b, a)), load = carried / capacity;
                var color = load >= 0.95f ? Ui.Alarm : load >= 0.6f ? Ui.Warn : Ui.Health;
                var from = OnScreen(a);
                // Home is off the map: a stub toward the nearest edge stands for the way in.
                var to = b == CampaignSim.Home ? ToScreen(EdgeOf(a)) : OnScreen(b);
                float width = Mathf.Clamp(2 + capacity / 700, 2, 12) * Mathf.Sqrt(_zoom);
                on.DrawLine(from, to, Outline, width + 3, true);
                on.DrawLine(from, to, color with { A = carried > 0 ? 0.95f : 0.35f }, width, true);
                if (carried > 0) Chips(on, from.Lerp(to, 0.5f), new[] { ("route", color, $"{load:P0}".Replace(" %", "%")) });
            }
        }
    }

    Vector2 EdgeOf(int region)
    {
        var c = _theater.Regions[region].Center;
        float left = c.X, right = _theater.Width - c.X;
        return left < right ? new Vector2(Mathf.Max(0, c.X - 4), c.Y) : new Vector2(Mathf.Min(_theater.Width, c.X + 4), c.Y);
    }

    /// <summary>A row of small icons with a figure each, centered on a point. Returns the box round them.</summary>
    Rect2 Chips(Control on, Vector2 center, IEnumerable<(string Icon, Color Color, string Text)> chips)
    {
        var font = GetThemeDefaultFont();
        const int Size = 14, Icon = 16;
        var list = chips.ToList();
        if (list.Count == 0) return default;
        // Vehicles are wider than other icons.
        float Wide(string icon) => Ui.Icon(icon, Icon).GetWidth() + 4;
        var widths = list.Select(c => Wide(c.Icon) + font.GetStringSize(c.Text, HorizontalAlignment.Left, -1, Size).X + 6).ToList();
        var at = center - new Vector2(widths.Sum() / 2, 9);
        var box = new Rect2(at - new Vector2(4, 2), new Vector2(widths.Sum() + 4, 22));
        on.DrawRect(box, Ui.Back with { A = 0.85f });
        for (int i = 0; i < list.Count; i++)
        {
            on.DrawTexture(Ui.Icon(list[i].Icon, Icon), at + new Vector2(0, 1), list[i].Color);
            on.DrawString(font, at + new Vector2(Wide(list[i].Icon), 14), list[i].Text, HorizontalAlignment.Left, -1, Size, Colors.White);
            at.X += widths[i];
        }
        return box;
    }

    /// <summary>Where the chips of its threatened regions are on screen, as last drawn.</summary>
    readonly Dictionary<int, Rect2> _threatBoxes = new();

    /// <summary>What a region's tooltip adds about the enemy beside it.</summary>
    IEnumerable<string> ThreatLines(NationView view, int region)
    {
        if (view.Threats().FirstOrDefault(t => t.Region == region) is not { } threat) yield break;
        if (threat.Level == ThreatLevel.Empty) yield return "Empty: nobody of yours is here";
        else if (threat.Level == ThreatLevel.Outnumbered) yield return "Outnumbered, with the ground and fortifications counted";
        int age = view.Age(threat.From);
        string when = age <= 0 ? "this turn" : age == 1 ? "a turn ago" : $"{age} turns ago";
        yield return $"Enemy next door: about {threat.Enemy:0} strength in {_theater.Regions[threat.From].Def.Name}, ±{threat.Error * 100:0}%, seen {when}";
        yield return "The enemy can bring more in the turn it attacks";
    }

    /// <summary>
    /// A region beside the enemy: its own strength against what was seen next door (≈). Empty has a cross and a red edge,
    /// outnumbered a warning sign and a yellow one.
    /// </summary>
    void ThreatChip(Control on, Vector2 center, Threat threat)
    {
        var font = GetThemeDefaultFont();
        const int Size = 14, Icon = 16;
        var color = threat.Level == ThreatLevel.Empty ? Ui.Alarm : Ui.Warn;
        var mark = threat.Level == ThreatLevel.None ? null : Ui.Icon(threat.Level == ThreatLevel.Empty ? "close" : "alert", 14);
        var tank = Ui.Icon("unit_main_battle_tank", Icon);
        string own = $"{threat.Own:0}", enemy = $"≈{threat.Enemy:0}";
        float Wide(string text) => font.GetStringSize(text, HorizontalAlignment.Left, -1, Size).X;
        float markWidth = mark == null ? 0 : mark.GetWidth() + 5, width = markWidth + tank.GetWidth() + 4 + Wide(own) + 8 + Wide(enemy);
        var at = center - new Vector2(width / 2, 9);
        var box = new Rect2(at - new Vector2(5, 2), new Vector2(width + 10, 22));
        _threatBoxes[threat.Region] = box;
        on.DrawRect(box, Ui.Back with { A = 0.9f });
        if (mark != null)
        {
            on.DrawRect(box, color, false, 2);
            on.DrawTexture(mark, at + new Vector2(0, 2), color);
            at.X += markWidth;
        }
        on.DrawTexture(tank, at + new Vector2(0, 1), Palette.Player.Lightened(0.3f));
        at.X += tank.GetWidth() + 4;
        on.DrawString(font, at + new Vector2(0, 14), own, HorizontalAlignment.Left, -1, Size, mark == null ? Colors.White : color);
        on.DrawString(font, at + new Vector2(Wide(own) + 8, 14), enemy, HorizontalAlignment.Left, -1, Size, Palette.Enemy.Lightened(0.45f));
    }

    /// <summary>The strength of its own forces, and of the enemy's what was last seen: one measure, so that they compare.</summary>
    void DrawForces(Control on, NationView view)
    {
        var threats = view.Threats().ToDictionary(t => t.Region);
        _threatBoxes.Clear();
        foreach (var region in _theater.Regions)
        {
            int r = region.Index;
            var at = OnScreen(r) + new Vector2(0, -Mathf.Clamp(PerCell * 0.8f, 14, 30) - 34);
            float own = view.StrengthIn(r);
            if (threats.TryGetValue(r, out var threat)) ThreatChip(on, at, threat);
            else if (view.ForcesIn(r).Any()) Chips(on, at, new[] { ("unit_main_battle_tank", Palette.Player.Lightened(0.3f), $"{own:0}") });
            else if (view.IsEnemy(r) && view.Seen(r) is { Turn: >= 0, Strength: > 0 } seen)
                Chips(on, at, new[] { ("unit_main_battle_tank", Palette.Enemy.Lightened(0.2f), $"≈{seen.Strength:0}") });
            // Where a battle can be had this turn.
            if (view.Planned == null && Attacks.TryGetValue(r, out float odds))
                Chips(on, at - new Vector2(0, 25), new[] { ("attack_move", CampaignScreen.OddsColor(odds), $"Attack {odds * 100:0}%") });
        }
    }

    /// <summary>Arrows for moves and the operation that wait for the end of the turn.</summary>
    void DrawOrders(Control on, NationView view)
    {
        foreach (var move in view.WaitingFor<MoveForce>())
            if (view.Forces.FirstOrDefault(f => f.Id == move.Force) is { } force) Arrow(on, OnScreen(force.Region), OnScreen(move.To), Palette.Player.Lightened(0.3f), 3);
        if (view.Planned is { Kind: not OperationKind.Buildup } plan) Arrow(on, OnScreen(plan.From), OnScreen(plan.Target), Ui.Accent, 6);
        else if (view.Planned is { } build) Ring(on, build.From, Ui.Accent, 4);
    }

    static void Arrow(Control on, Vector2 from, Vector2 to, Color color, float width)
    {
        var along = (to - from).Normalized();
        var tip = to - along * 14;
        on.DrawLine(from, tip - along * width * 2, Outline, width + 3, true);
        on.DrawLine(from, tip - along * width * 2, color, width, true);
        var side = along.Orthogonal() * width * 2;
        on.DrawColoredPolygon(new[] { tip, tip - along * width * 3 + side, tip - along * width * 3 - side }, color);
    }
}
