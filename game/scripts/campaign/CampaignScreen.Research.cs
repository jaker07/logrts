using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.Game;

// Research mode: what is being worked on in the bar, and the tree of technologies.
public partial class CampaignScreen
{
    Sheet _tree = null!;

    static readonly Vector2 Card = new(236, 58);

    void BuildResearchWindow() => _tree = new Sheet(this, "TreeWindow", 1120, TreeContent);

    float Points => V.ResearchPoints;

    void ResearchBar(Container into)
    {
        var buttons = Ui.Spaced(new VBoxContainer(), 4);
        buttons.Alignment = BoxContainer.AlignmentMode.Center;
        into.AddChild(buttons);
        buttons.AddChild(Act("CampaignTree", "Technology tree", "mode_research", () => _tree.Show(), "Every technology, what it needs and what it changes"));
        buttons.AddChild(Ui.Text($"{Points:0} points a turn", 14, Ui.Dim));

        var active = V.Researching;
        for (int i = 0; i < CampaignSim.ResearchSlots; i++)
        {
            var group = Group(into, $"Project {i + 1}");
            if (i >= active.Count)
            {
                var (empty, column) = Ui.Slot($"Research{i}", new Vector2(280, 92), () => _tree.Show(), "Choose something to research");
                var text = Ui.Text("Nothing: choose from the tree", 14, Ui.Warn);
                text.HorizontalAlignment = HorizontalAlignment.Center;
                column.AddChild(text);
                group.AddChild(empty);
                continue;
            }
            int tech = active[i];
            var def = Data.Game.Techs[tech];
            bool fresh = !V.Own.Researching.Contains(tech);
            float done = V.Own.Progress[tech];
            int turns = (int)Math.Ceiling(Math.Max(0, def.Cost - done) / (Points / active.Count));
            var (slot, inside) = Ui.Slot($"Research{i}", new Vector2(280, 92), () => SetResearch(tech), $"{Describe(tech)}\nPress to set it aside; what has been spent is kept.");
            foreach (var (label, size, color) in new[] { (def.Name, 16, Colors.White), (($"{(fresh ? "new  ·  " : "")}{done:0} / {def.Cost:0}  ·  {turns} turns"), 13, fresh ? Ui.Accent : Ui.Dim) })
            {
                var text = Ui.Text(label, size, color);
                text.HorizontalAlignment = HorizontalAlignment.Center;
                inside.AddChild(text);
            }
            var meter = new Meter(Ui.Accent, 240, 6);
            meter.Set(done / def.Cost);
            meter.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
            inside.AddChild(meter);
            group.AddChild(slot);
        }
    }

    /// <summary>Starts a technology, or sets it aside if it is being researched.</summary>
    void SetResearch(int tech)
    {
        if (V.WaitingFor<StartResearch>().Any(o => o.Tech == tech)) Withdraw<StartResearch>(o => o.Tech == tech);
        else if (V.WaitingFor<StopResearch>().Any(o => o.Tech == tech)) Withdraw<StopResearch>(o => o.Tech == tech);
        else if (V.Own.Researching.Contains(tech)) Give(new StopResearch { Tech = tech });
        else Give(new StartResearch { Tech = tech });
    }

    static string Words(string camel) => string.Concat(camel.Select(c => char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : c.ToString()));

    /// <summary>What a technology changes, from its figures.</summary>
    IEnumerable<string> Effects(TechDef tech)
    {
        foreach (var m in tech.Modifiers)
        {
            var target = m.Target.Split(':', 2);
            string id = target.Length > 1 ? target[1] : "*";
            string subject = target[0] switch
            {
                "unit" => id == "*" ? "All vehicles" : Data.Game.Units.FirstOrDefault(u => u.Id == id)?.Name ?? id,
                "building" => id == "*" ? "All buildings" : Data.Game.Buildings.FirstOrDefault(b => b.Id == id)?.Name ?? id,
                _ => id switch { "power_fuel" => "Power", "research" => "Research", "port" => "Ports", "road" => "Roads", "rail" => "Rail", _ => id },
            };
            float change = (m.Multiply - 1) * 100;
            yield return $"{subject}: {Words(m.Stat)} {change:+0;-0}%";
        }
        foreach (var id in tech.Unlocks.Units) yield return $"Unlocks the {Data.Game.Units.First(u => u.Id == id).Name.ToLowerInvariant()}";
        foreach (var id in tech.Unlocks.Buildings) yield return $"Unlocks the {Data.Game.Buildings.First(b => b.Id == id).Name.ToLowerInvariant()}";
    }

    string Describe(int tech)
    {
        var def = Data.Game.Techs[tech];
        return string.Join('\n', new[] { def.Name, def.Text }.Concat(Effects(def)).Where(l => l != ""));
    }

    enum TechState { Done, Going, Possible, Closed }

    (TechState State, string Why) StateOf(int tech)
    {
        if (V.Own.Techs.Contains(tech)) return (TechState.Done, "Known");
        if (V.Researching.Contains(tech)) return (TechState.Going, "Being researched. Press to set it aside.");
        var refusal = V.Refusal(new StartResearch { Tech = tech });
        return refusal == null ? (TechState.Possible, "Press to research it") : (TechState.Closed, refusal);
    }

    void TreeContent(VBoxContainer into)
    {
        var techs = Data.Game.Techs;
        Title(into, "mode_research", $"Technology  ·  {Points:0} points a turn, shared by two projects", _tree);
        Intro(into, $"Up to {CampaignSim.ResearchSlots} projects run at once and share the points when the turn ends. Points are lost in a turn when none runs; "
            + "what was spent on a project set aside is kept. A finished technology works from then on.", 1100);
        var traits = Ui.Spaced(new HBoxContainer(), 10);
        into.AddChild(traits);
        traits.AddChild(Ui.Text($"{NationName(Me)}:", 14, Ui.Dim));
        foreach (int t in V.Own.Techs.Where(t => techs[t].Tier == 0))
        {
            var label = Ui.Text(techs[t].Name, 14, Ui.Health);
            label.MouseFilter = Control.MouseFilterEnum.Stop;
            label.TooltipText = Describe(t);
            traits.AddChild(label);
        }

        // A row of the tree for each branch, as tall as its busiest tier; a column for each tier.
        const float Left = 100, Gap = 80, Between = 4;
        var at = new Dictionary<int, Vector2>();
        var names = new List<(string Name, float Y)>();
        float y = 0;
        foreach (string branch in TechDef.Branches)
        {
            var tiers = Enumerable.Range(1, 3).Select(tier => Enumerable.Range(0, techs.Count).Where(t => techs[t].Branch == branch && techs[t].Tier == tier).ToList()).ToList();
            names.Add((char.ToUpperInvariant(branch[0]) + branch[1..], y));
            for (int tier = 0; tier < 3; tier++)
                for (int i = 0; i < tiers[tier].Count; i++) at[tiers[tier][i]] = new Vector2(Left + tier * (Card.X + Gap), y + i * (Card.Y + Between));
            y += Math.Max(1, tiers.Max(t => t.Count)) * (Card.Y + Between) + 8;
        }

        var canvas = new Control { CustomMinimumSize = new Vector2(Left + 3 * Card.X + 2 * Gap, y) };
        canvas.Draw += () =>
        {
            foreach (var (tech, to) in at)
                foreach (string need in techs[tech].Needs)
                {
                    int from = techs.FindIndex(t => t.Id == need);
                    if (!at.TryGetValue(from, out var start)) continue;
                    Vector2 a = start + new Vector2(Card.X, Card.Y / 2), b = to + new Vector2(0, Card.Y / 2);
                    float middle = b.X - Gap / 2;
                    canvas.DrawPolyline(new[] { a, new Vector2(middle, a.Y), new Vector2(middle, b.Y), b }, V.Own.Techs.Contains(from) ? Ui.Health : Ui.Faint, 1.5f);
                }
        };
        foreach (var (name, top) in names)
        {
            var label = Ui.Text(name, 15, Ui.Dim);
            label.Position = new Vector2(0, top + 18);
            canvas.AddChild(label);
        }
        foreach (var (tech, position) in at)
        {
            int t = tech;
            var def = techs[t];
            var (state, why) = StateOf(t);
            var (slot, column) = Ui.Slot($"Tech_{def.Id}", Card, () => SetResearch(t), $"{Describe(t)}\n{why}");
            slot.Disabled = state is TechState.Done or TechState.Closed;
            slot.Position = position;
            slot.Size = Card;
            var color = state switch { TechState.Done => Ui.Health, TechState.Going => Ui.Accent, TechState.Possible => Colors.White, _ => Ui.Faint };
            var title = Ui.Text(def.Name, 14, color);
            title.HorizontalAlignment = HorizontalAlignment.Center;
            title.ClipText = true;
            column.AddChild(title);
            var note = Ui.Text(state switch
            {
                TechState.Done => "known",
                TechState.Going => $"{(V.Own.Researching.Contains(t) ? "researching" : "chosen now")}  {V.Own.Progress[t]:0} / {def.Cost:0}",
                TechState.Possible => V.Own.Researching.Contains(t) ? "set aside when the turn ends" : V.Own.Progress[t] > 0 ? $"{V.Own.Progress[t]:0} / {def.Cost:0}" : $"{def.Cost:0} points",
                _ => $"{def.Cost:0} points  ·  not yet",
            }, 12, state == TechState.Closed ? Ui.Faint : Ui.Dim);
            note.HorizontalAlignment = HorizontalAlignment.Center;
            column.AddChild(note);
            var meter = new Meter(color, Card.X - 40, 4);
            meter.Set(state == TechState.Done ? 1 : V.Own.Progress[t] / def.Cost);
            meter.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
            column.AddChild(meter);
            canvas.AddChild(slot);
        }
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        scroll.CustomMinimumSize = new Vector2(0, Math.Min(y, _root.Size.Y - 220));
        scroll.AddChild(canvas);
        into.AddChild(scroll);
    }
}
