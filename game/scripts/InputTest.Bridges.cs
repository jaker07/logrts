using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Sim;
using Vec2 = System.Numerics.Vector2;

namespace LogRts.Game;

/// <summary>Part of the engineers section: the two bridge tools, a bridge on order and a standing one.</summary>
public sealed partial class InputTest
{
    async Task Bridges(int engineer)
    {
        var map = Sim.Map;
        var hq = Sim.Hubs[0];
        string Said(string name) => _main.Hud.FindChildren(name, "Label", true, false).OfType<Label>().FirstOrDefault(l => l.IsVisibleInTree())?.Text ?? "";
        string Hint() => _main.Input.Hint;
        _main.Paused = true;
        _main.Input.Select(0);
        _main.Hud.Mode = HudMode.Build;
        foreach (string id in new[] { "steel", "fuel", "parts" }) hq.Stock[Sim.Data.Good(id)] = hq.Capacity;

        // Two places on the river, well apart, where both kinds fit; and water too wide for a pontoon.
        var water = Enumerable.Range(0, map.Size * map.Size).Where(c => map.GroundAt(c) == Ground.Water)
            .OrderBy(c => Vec2.Distance(map.Center(c), hq.Center)).ToList();
        BridgePlan Over(BridgeKind kind, int c) => Sim.PlanBridge(kind, map.Center(c));
        bool Fits(int c) => Over(BridgeKind.Pontoon, c).Refusal == null && Over(BridgeKind.Built, c).Refusal == null;
        int first = water.FirstOrDefault(Fits, -1);
        // A broad one, so that the pontoon's picture shows a real crossing.
        int second = water.FirstOrDefault(c => Vec2.Distance(map.Center(c), map.Center(first)) > 150 && Fits(c) && Over(BridgeKind.Pontoon, c).Meters >= 30, -1);
        int wide = water.FirstOrDefault(c => Over(BridgeKind.Pontoon, c).Refusal?.Contains("too wide") == true, -1);
        Check(first >= 0 && second >= 0 && wide >= 0, $"the map has two places for a bridge and water too wide for a pontoon ({first}, {second}, {wide})");

        async Task Look(Vec2 at, float height = 300)
        {
            _main.Rig.LookAtPoint(new Vector2(at.X, at.Y));
            _main.Rig.Set(height, 0);
            await Frames(10);
        }
        async Task Aim(Vec2 at)
        {
            _main.Input.TestMouse = OnScreen(at);
            await Frames(10);
        }
        var plan = Over(BridgeKind.Built, first);
        var (near, far) = (map.Center(plan.From), map.Center(plan.To));

        // The road tool says why it stops at the water.
        await Look((near + far) / 2);
        await ClickNamed("ToolRoad");
        await Click(OnScreen(near));
        await Aim(map.Center(first));
        Check(Hint() == "A road stops at the water: build a bridge there", $"a road to the water says why it stops there ('{Hint()}')");
        _main.Input.TestMouse = null;
        await Press(Key.Escape);
        await RoadNeedingBridge(water);

        await ClickNamed("ToolPontoon");
        Check(_main.Input.Tool == Tool.Pontoon, "the pontoon tool can be picked");
        await Look(map.Center(wide), 420);
        await Aim(map.Center(wide));
        Check(Hint().Contains("too wide"), $"over wide water it says why not ('{Hint()}')");
        await Snap("aim_too_wide");
        await Click(OnScreen(map.Center(wide)));
        Check(Sim.State.BridgeWorks.Count == 0 && _main.Hud.MessageText.Contains("too wide"), $"and a click orders nothing ('{_main.Hud.MessageText}')");

        await Look(map.Center(first));
        await Aim(map.Center(first));
        Check(_main.Input.Aimed is { Refusal: null } && Hint().Contains("m of water") && Hint().Contains("steel") && Hint().Contains(" s for"), $"over the river it gives length, cost and time ('{Hint()}')");
        await Snap("aim_pontoon");
        float steel = hq.Stock[Sim.Data.Good("steel")];
        await Click(OnScreen(map.Center(first)));
        _main.Input.TestMouse = null;
        var work = Sim.State.BridgeWorks.SingleOrDefault();
        Check(work is { Kind: BridgeKind.Pontoon } && _main.Input.Tool == Tool.None, "a click orders the pontoon there, and puts the tool away");
        if (work == null) return;

        var mid = (map.Center(work.Line[0]) + map.Center(work.Line[^1])) / 2;
        await Click(OnScreen(mid));
        await Frames(20);
        Check(_main.Input.BridgeWorkId == work.Id && Said("BridgeName") == "Pontoon bridge, on order" && Said("BridgeProgress").Contains("% built") && Said("BridgePaid").Contains("steel"),
            $"a click on it selects it, with progress and what was paid ({Said("BridgeName")}; {Said("BridgeProgress")}; {Said("BridgePaid")})");
        Check(Said("BridgeCrew") != "", $"and who works on it ({Said("BridgeCrew")})");
        BarFits("a bridge on order");
        await Snap("bridge_on_order");
        await ClickNamed("CancelBridge");
        await Frames(10);
        Check(Sim.State.BridgeWorks.Count == 0 && MathF.Abs(hq.Stock[Sim.Data.Good("steel")] - steel) < 0.5f, "calling it off brings all the goods back");

        // The permanent one, between two banks, called off with Delete and ordered again.
        await ClickNamed("ToolBridge");
        await Click(OnScreen(near));
        Check(Hint().Length > 0 && Sim.State.BridgeWorks.Count == 0, $"a click on a bank picks it ('{Hint()}')");
        await Click(OnScreen(far));
        work = Sim.State.BridgeWorks.SingleOrDefault();
        Check(work is { Kind: BridgeKind.Built }, $"a click on the other bank orders a permanent bridge ('{_main.Hud.MessageText}')");
        if (work == null) return;
        mid = (map.Center(work.Line[0]) + map.Center(work.Line[^1])) / 2;
        await Click(OnScreen(mid));
        await Press(Key.Delete);
        await Frames(10);
        Check(Sim.State.BridgeWorks.Count == 0, "and Delete calls one off too");
        Check(Sim.BuildBridge(BridgeKind.Built, plan.From, plan.To, Owners.Player) == null, "it can be ordered again");
        work = Sim.State.BridgeWorks.Single();
        _main.Input.Select(0);
        _main.Input.Units.Add(engineer);
        await Click(OnScreen(mid), MouseButton.Right);
        Check(Sim.State.Units[Sim.UnitIndex(engineer)].BuildJob == work.Id, "right-clicking a bridge on order sends an engineer to it");

        _main.Input.Select(0);
        _main.Paused = false;
        work.Progress = 0.5f;
        await Frames(10);
        await Snap("bridge_building");
        work.Progress = 0.999f;
        await Until(() => Sim.State.BridgeWorks.Count == 0);
        _main.Paused = true;
        var built = Sim.State.Bridges.First(b => b.Kind == BridgeKind.Built);
        await Click(OnScreen(Sim.BridgeCenter(built)));
        await Frames(20);
        Check(_main.Input.BridgeId == built.Id && Said("BridgeName") == "Permanent bridge" && Said("BridgeTraffic").StartsWith("Any number") && Said("BridgeMending").StartsWith("Undamaged"),
            $"a standing bridge shows its kind and how many may be on it ({Said("BridgeName")}; {Said("BridgeTraffic")}; {Said("BridgeMending")})");

        built.Health = 0.5f;
        _main.Paused = false;
        await Until(() => built.SeenHealth < 0.9f);
        _main.Paused = true;
        await Frames(20);
        Check(Said("BridgeMending").Contains($"{Sim.RepairCost(built):0} steel"), $"a damaged one shows what mending costs ({Said("BridgeMending")})");
        BarFits("a damaged bridge");
        await Snap("bridge_damaged");
        _main.Input.Select(0);
        _main.Input.Units.Add(engineer);
        await Click(OnScreen(Sim.BridgeCenter(built)), MouseButton.Right);
        Check(Sim.State.Units[Sim.UnitIndex(engineer)].BuildJob == built.Id, "right-clicking it sends an engineer to mend it");
        _main.Paused = false;
        await Until(() => built.Health >= 1);

        // A finished pontoon, then shot to pieces.
        _main.Paused = true;
        var spot = Over(BridgeKind.Pontoon, second);
        Check(Sim.BuildBridge(BridgeKind.Pontoon, spot.From, spot.To, Owners.Player) == null, "a pontoon can be ordered farther along");
        var float_ = Sim.State.BridgeWorks.Single();
        Sim.AssignBuild(new[] { engineer }, float_.Id, Owners.Player);
        float_.Progress = 0.999f;
        var centre = (map.Center(float_.Line[0]) + map.Center(float_.Line[^1])) / 2;
        // Only an engineer already there finishes it at once.
        int i = Sim.UnitIndex(engineer);
        Sim.State.Units[i].Pos = map.Center(float_.Line[0]);
        _main.Paused = false;
        await Until(() => Sim.State.BridgeWorks.Count == 0);
        _main.Paused = true;
        var pontoon = Sim.State.Bridges.FirstOrDefault(b => b.Kind == BridgeKind.Pontoon);
        Check(pontoon != null, "the pontoon stands");
        if (pontoon == null) return;
        await Look(Sim.BridgeCenter(pontoon), 200);
        _main.Input.Select(0);
        await Click(OnScreen(Sim.BridgeCenter(pontoon)));
        await Frames(20);
        Check(_main.Input.BridgeId == pontoon.Id && Said("BridgeName") == "Pontoon bridge" && Said("BridgeTraffic").StartsWith("2 vehicles"), $"a pontoon shows that two may be on it ({Said("BridgeTraffic")})");
        await Snap("pontoon");
        if (Looking)
        {
            _main.Input.Select(0);
            await Look((Sim.BridgeCenter(pontoon) + Sim.BridgeCenter(built)) / 2, 420);
            await Snap("pontoon_and_bridge");
        }
        pontoon.Health = 0.02f;
        var gun = Sim.State.Units[Sim.AddUnit(Sim.Data.Unit("main_battle_tank"), Owners.Player,
            map.Center(map.Nearest(map.CellAt(Sim.BridgeCenter(pontoon) + System.Numerics.Vector2.Normalize(hq.Center - Sim.BridgeCenter(pontoon)) * 90), 30, c => map.Passable(c) && map.Deck[c] == 0)), 0)].Id;
        Sim.Attack(new[] { gun }, pontoon.Id, Owners.Player);
        _main.Paused = false;
        await Until(() => Sim.FindBridge(pontoon.Id) == null);
        await Frames(30);
        Check(_main.Hud.AlertText.StartsWith("Pontoon bridge destroyed, "), $"the notice names which bridge ('{_main.Hud.AlertText}')");
        _main.Paused = true;
        _main.Input.Select(0);
    }

    /// <summary>A road that goes a long way round says what a new bridge would save. With no way over the map's bridges, it says that it
    /// needs one, and what both cost.</summary>
    async Task RoadNeedingBridge(System.Collections.Generic.List<int> water)
    {
        var map = Sim.Map;
        var plans = water.Select(c => Sim.PlanBridge(BridgeKind.Built, map.Center(c))).Where(p => p.Refusal == null).ToList();
        async Task<string> Aimed(BridgePlan across)
        {
            var (a, b) = (map.Center(across.From), map.Center(across.To));
            _main.Rig.LookAtPoint(new Vector2((a.X + b.X) / 2, (a.Y + b.Y) / 2));
            _main.Rig.Set(260, 0);
            await Frames(10);
            await ClickNamed("ToolRoad");
            await Click(OnScreen(a));
            _main.Input.TestMouse = OnScreen(b);
            await Frames(10);
            string hint = _main.Input.Hint;
            await Snap("road_needs_bridge");
            _main.Input.TestMouse = null;
            await Press(Key.Escape);
            return hint;
        }

        var saves = plans.FirstOrDefault(p => Sim.PlanRoad(p.From, p.To) is { } round && Sim.PlanRoad(p.From, p.To, Owners.Player, bridges: true) is { } over
            && Sim.RoadLength(over) * 2 < Sim.RoadLength(round));
        Check(saves != null, "there are two banks with a long way round between them");
        if (saves != null)
        {
            string hint = await Aimed(saves);
            Check(hint.StartsWith("Road: ") && hint.Contains("With a new bridge ") && hint.EndsWith("parts"), $"a road round says what a new bridge would save, with the cost ('{hint}')");
        }

        var decks = Enumerable.Range(0, map.Size * map.Size).Where(c => map.Deck[c] != MapState.NoDeck).Select(c => (Cell: c, Was: map.Blocked[c])).ToList();
        foreach (var (c, _) in decks) map.Blocked[c] = 1;
        var needs = plans.FirstOrDefault(p => Sim.PlanRoad(p.From, p.To) == null && Sim.PlanRoad(p.From, p.To, Owners.Player, bridges: true) != null);
        Check(needs != null, "without the map's bridges, there are two banks with no road between them but by a new one");
        if (needs != null)
        {
            string hint = await Aimed(needs);
            Check(hint.Contains("build a bridge there first") && hint.Contains("parts"), $"and the road says so, with the cost ('{hint}')");
        }
        foreach (var (c, was) in decks) map.Blocked[c] = was;
    }
}
