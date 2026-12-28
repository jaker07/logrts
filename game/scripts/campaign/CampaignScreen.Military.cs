using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// Military mode: forces as cards in the bar, the windows that make and change them, the operation window with its
// forecast, and what came of the last turn's fights.
public partial class CampaignScreen
{
    Sheet _units = null!, _operation = null!, _results = null!;
    /// <summary>The force chosen in the bar; 0 for none.</summary>
    int _force;

    enum UnitsFor { Form, Reinforce, Split }
    UnitsFor _unitsFor;
    int[] _chosen = Array.Empty<int>();

    OperationKind _kind = OperationKind.Offensive;
    int _from, _target = -1;
    readonly HashSet<int> _committed = new();
    float _leave;
    /// <summary>Goods the player has set for the operation, by good; the others go by what it is worked out to need.</summary>
    readonly Dictionary<int, float> _supplies = new();
    /// <summary>What is to be bought for the battle, by good.</summary>
    float[] _bought = Array.Empty<float>();

    Force? Chosen => V.Forces.FirstOrDefault(f => f.Id == _force);
    string Forces(int count) => count == 1 ? "1 vehicle" : $"{count} vehicles";

    void BuildMilitaryWindows()
    {
        _units = new Sheet(this, "UnitsWindow", 480, UnitsContent);
        _operation = new Sheet(this, "OperationWindow", 820, OperationContent);
        _results = new Sheet(this, "ResultWindow", 720, ResultContent);
    }

    // ---- The bar ----

    void MilitaryBar(Container into)
    {
        bool home = Place == CampaignSim.Home;
        int reserves = V.Reserves;
        var operation = Group(into, "Operation", "One a turn: an attack, a raid or speeding up construction");
        operation.AddThemeConstantOverride("separation", 3);
        operation.AddChild(BarAct("CampaignOperation", "Attack", "attack_move", () => AskAttack(Place),
            "Attack or raid a region next to one of your forces. One operation a turn.", CanAttack(Place)));
        operation.AddChild(BarAct("CampaignBuildup", "Speed up\nconstruction", "wrench",
            () => { OpenOperation(Place); _kind = OperationKind.Buildup; Changed(); },
            $"{SpeedUpText()}. Takes this turn's operation.", CantSpeedUp(Place)));
        var others = Ui.Spaced(new VBoxContainer(), 8);
        into.AddChild(others);
        var raise = Group(others, "Forces and reserves", $"Vehicles in reserve: {reserves}");
        raise.AddChild(BarAct("CampaignForm", "New force", "plus", () => OpenUnits(UnitsFor.Form),
            Data.Descriptions.Orders.GetValueOrDefault("form", "") + $"\nVehicles in reserve: {reserves}",
            home ? "Choose one of your regions" : V.Controller(Place) != Me ? $"{NameOf(Place)} isn't yours" : null));
        raise.AddChild(BarAct("CampaignSend", "Send vehicles", "arrow", () =>
        {
            if (!home && V.Controller(Place) == Me) _to = Place;
            _send.Show();
        }, Data.Descriptions.Orders.GetValueOrDefault("sendVehicles", "") + $"\nVehicles in reserve: {reserves}", V.Regions.Any() ? null : "You hold no region"));
        var reports = Group(others, "Reports");
        reports.AddChild(BarAct("CampaignResults", "Last fights", "flag", () => _results.Show(), "What came of the fights of the last turn",
            V.Results.Any() ? null : "There was no fighting last turn"));

        var forces = (home ? V.Forces : V.ForcesIn(Place)).ToList();
        var chosen = Chosen;
        if (chosen != null)
        {
            var actions = Ui.Spaced(new GridContainer { Columns = 2 }, 3);
            Group(into, "Orders").AddChild(actions);
            var beside = V.ForcesIn(chosen.Region).Where(f => f.Id != chosen.Id).ToList();
            actions.AddChild(Act("ForceMove", "Move", "arrow", () => BeginMove(chosen), Data.Descriptions.Orders.GetValueOrDefault("move", ""),
                V.Moving(chosen.Id) != null ? null : chosen.Moved ? "It has moved already" : null));
            actions.AddChild(Act("ForceReinforce", "Reinforce", "plus", () => OpenUnits(UnitsFor.Reinforce), Data.Descriptions.Orders.GetValueOrDefault("reinforce", ""),
                V.Controller(chosen.Region) != Me ? "Vehicles only reach your own regions" : null));
            actions.AddChild(Act("ForceSplit", "Split", "minus", () => OpenUnits(UnitsFor.Split), Data.Descriptions.Orders.GetValueOrDefault("split", ""),
                chosen.Units.Sum() < 2 ? "It is a single vehicle" : null));
            actions.AddChild(Act("ForceMerge", "Merge", "route", () =>
            {
                foreach (var other in beside) Regroup(new MergeForces { Into = chosen.Id, From = other.Id });
            }, "Join the other forces here into this one, at once", beside.Count == 0 ? "There is no other force here" : null));
        }

        bool coming = V.WaitingFor<FormForce>().Any(o => home || o.Region == Place) || V.WaitingFor<SendVehicles>().Any(o => home || o.Region == Place);
        // Guests with passage show their forces here as anywhere.
        if (!home && !V.IsFriendly(Place) && forces.Count == 0)
        {
            into.AddChild(AgainstPlace());
            int holder = V.Controller(Place);
            into.AddChild(Act("RegionDiplomacy", "Diplomacy", "flag", () => ShowDiplomacy(holder), $"Relations with {NationName(holder)}: gifts and treaties"));
        }
        else if (forces.Count == 0 && !coming) into.AddChild(Line("", home ? $"No forces yet. Vehicles in reserve: {reserves}." : "None of your forces is here.", Ui.Dim));
        else
        {
            var row = Ui.Spaced(new HBoxContainer(), 6);
            Group(into, home ? "All forces" : "Forces here", "Press a force to give it orders").AddChild(row);
            // Narrower cards where there are many, so that they stay on the screen.
            foreach (var force in forces) row.AddChild(ForceCard(force, home, forces.Count > 5 ? 92 : 130));
            ComingCards(row, home, forces.Count > 5 ? 92 : 130);
        }
    }

    /// <summary>What can be done against a region that isn't on the player's side.</summary>
    Control AgainstPlace()
    {
        var column = Ui.Spaced(new VBoxContainer(), 6);
        column.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        int from = StartFor(Place);
        if (from < 0)
        {
            column.AddChild(Line("attack_move", "You can't attack it: none of your forces stands next to it.", Ui.Warn));
            var near = V.Map(Place).Neighbors.Where(V.IsFriendly).Select(NameOf).ToList();
            column.AddChild(Line("arrow", near.Count > 0 ? $"First move a force to {string.Join(" or ", near)}." : "None of your regions borders it. Take one that does first.", Ui.Dim));
            return column;
        }
        var plan = new PlanOperation { Kind = OperationKind.Offensive, From = from, Target = Place, Forces = V.ForcesIn(from).Select(f => f.Id).ToArray() };
        float chance = ChanceOf(plan);
        column.AddChild(Line("attack_move", $"An attack from {NameOf(from)} has a {chance * 100:0}% chance to win.", OddsColor(chance)));
        column.AddChild(Line("", V.TurnsToLaunch(from) > 0 ? V.Refusal(plan) ?? "" : chance >= 0.6f ? "Press Attack, or right-click the region." : $"Send more vehicles to {NameOf(from)} first for better odds.", Ui.Dim));
        if (!V.IsEnemy(Place)) column.AddChild(Line("alert", NeutralWarning(Place), Ui.Warn, 520, 14));
        return column;
    }

    float ChanceOf(PlanOperation plan)
    {
        var forces = V.Forces.Where(f => plan.Forces.Contains(f.Id)).ToList();
        return forces.Count == 0 ? 0 : V.Forecast(plan.Kind, plan.Target, forces, plan.Leave, V.SupplyExpected(plan.Kind, plan.From, forces, plan.Leave)).Chance;
    }

    public static Color OddsColor(float chance) => chance >= 0.6f ? Ui.Health : chance >= 0.35f ? Ui.Warn : Ui.Alarm;

    string NeutralWarning(int region) => $"{NationName(V.Controller(region))} is not in the war. Attacking it costs you war support and turns the other neutral nations against you.";

    Control ForceCard(Force force, bool named, float width)
    {
        int id = force.Id;
        var moving = V.Moving(id);
        int more = V.ComingToForce(id);
        var attack = Attacking is { } plan && plan.Forces.Contains(id) ? plan : null;
        string? ordered = moving != null ? $"→ {NameOf(moving.To)}" : attack != null ? $"{(attack.Kind == OperationKind.Raid ? "raids" : "attacks")} {NameOf(attack.Target)}" : null;
        var (slot, column) = Ui.Slot($"Force{id}", new Vector2(width, 100), () =>
        {
            _force = _force == id ? 0 : id;
            Changed();
        }, $"{Forces(force.Units.Sum())} in {NameOf(force.Region)}\n"
            + string.Join(", ", Enumerable.Range(0, force.Units.Length).Where(u => force.Units[u] > 0)
                .Select(u => $"{force.Units[u]} {Data.Game.Units[u].Name.ToLowerInvariant()} ({force.HealthOf(u):P0})"))
            + $"\nStrength {V.StrengthOf(force):0}, fuel {force.Fuel:P0}, ammunition {force.Ammunition:P0}"
            + (moving != null ? $"\nMoving to {NameOf(moving.To)}" : attack != null ? $"\nTakes part in {OrderText(attack).ToLowerInvariant()[..1]}{OrderText(attack)[1..]}" : "")
            + (more > 0 ? $"\n{Forces(more)} more are ordered to it" : ""), toggle: true);
        slot.SetPressedNoSignal(_force == id);
        if (more > 0) Widgets.Corner(slot, $"+{more}", 13).Modulate = Ui.Accent;
        var main = Enumerable.Range(0, force.Units.Length).Where(u => force.Units[u] > 0).OrderByDescending(u => force.Units[u]).Take(2).ToList();
        foreach (int u in main)
        {
            var line = Ui.Spaced(new HBoxContainer(), 4);
            line.Alignment = BoxContainer.AlignmentMode.Center;
            line.AddChild(Ui.Picture(UnitIcon(u), 20));
            line.AddChild(Ui.Text($"{force.Units[u]}", 14));
            column.AddChild(line);
        }
        var total = Ui.Text(ordered ?? (named ? NameOf(force.Region) : $"{V.StrengthOf(force):0}"), 13, ordered != null ? Ui.Accent : Ui.Dim);
        total.HorizontalAlignment = HorizontalAlignment.Center;
        total.ClipText = true;
        column.AddChild(total);
        foreach (var (share, color) in new[] { (force.Fuel, GoodColor(Data.FuelGood)), (force.Ammunition, GoodColor(Data.Ammunition)) })
        {
            var meter = new Meter(color, Math.Min(90, width - 22), 4);
            meter.Set(share);
            meter.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
            column.AddChild(meter);
        }
        return slot;
    }

    // ---- Moving ----

    void BeginMove(Force force)
    {
        int id = force.Id;
        if (V.Moving(id) != null)
        {
            Withdraw<MoveForce>(o => o.Force == id);
            V = Sim.View(Me);
        }
        View.Targets.Clear();
        for (int r = 0; r < V.Count; r++)
            if (V.Refusal(new MoveForce { Force = id, To = r }) == null) View.Targets.Add(r);
        if (View.Targets.Count == 0) { Message("It has nowhere to go this turn"); return; }
        View.Pick = region =>
        {
            if (region >= 0 && !View.Targets.Contains(region)) { Message(V.Refusal(new MoveForce { Force = id, To = region }) ?? ""); return; }
            CancelPick();
            if (region >= 0) Give(new MoveForce { Force = id, To = region });
        };
        Message("Press a lit region to move there; right click or Esc to leave it");
        View.Redraw();
    }

    void CancelPick()
    {
        if (View.Pick != null) Message("");
        View.Pick = null;
        View.Targets.Clear();
        View.Redraw();
    }

    // ---- Forming, reinforcing and splitting ----

    void OpenUnits(UnitsFor what)
    {
        _unitsFor = what;
        _chosen = new int[Data.Game.Units.Count];
        _units.Show();
    }

    int Available(int unit) => _unitsFor == UnitsFor.Split ? Chosen?.Units[unit] ?? 0 : V.PoolFree(unit);

    void UnitsContent(VBoxContainer into)
    {
        Title(into, "unit_main_battle_tank", _unitsFor switch
        {
            UnitsFor.Form => $"Form a force in {NameOf(Place)}",
            UnitsFor.Reinforce => "Reinforce from the reserves",
            _ => "Split off a new force",
        }, _units);
        if (_unitsFor != UnitsFor.Form && Chosen == null) return;
        Intro(into, UnitsIntro(_unitsFor), 440);
        if (Enumerable.Range(0, Data.Game.Units.Count).All(u => Available(u) == 0))
        {
            NoReserves(into);
            return;
        }
        var edits = new List<(int Unit, LineEdit Edit)>();
        for (int u = 0; u < Data.Game.Units.Count; u++)
        {
            int unit = u, free = Available(u);
            if (free == 0) continue;
            var def = Data.Game.Units[u];
            var row = Ui.Spaced(new HBoxContainer(), 10);
            into.AddChild(row);
            row.AddChild(Ui.Picture(UnitIcon(u), 22));
            Cell(row, def.Name, 220);
            Cell(row, $"of {free}", 70, Ui.Dim, 14);
            var edit = Widgets.AmountControls(row, "Units{0}_" + def.Id, "How many", () => _chosen[unit], n =>
            {
                _chosen[unit] = (int)Math.Clamp(n, 0, Available(unit));
                Changed();
            }, 1, 3);
            Typed(edit, n => _chosen[unit] = (int)Math.Min(Available(unit), n));
        }
        var all = Ui.Spaced(new HBoxContainer(), 10);
        all.Alignment = BoxContainer.AlignmentMode.End;
        into.AddChild(all);
        all.AddChild(Act("UnitsAll", "All", "", () =>
        {
            for (int u = 0; u < _chosen.Length; u++) _chosen[u] = Available(u);
            Changed();
        }, "Every vehicle there is"));
        all.AddChild(Act("UnitsConfirm", _unitsFor switch { UnitsFor.Form => "Form", UnitsFor.Reinforce => "Reinforce", _ => "Split" }, "plus", ConfirmUnits, "Give the order"));
    }

    void ConfirmUnits()
    {
        var units = _chosen.ToArray();
        bool done = true;
        if (units.Sum() == 0) { Message("Say which vehicles"); return; }
        if (_unitsFor == UnitsFor.Form) done = Give(new FormForce { Region = Place, Units = units });
        else if (_unitsFor == UnitsFor.Split) 
        {
            done = Regroup(new SplitForce { Force = _force, Units = units });
            if (done) Message($"{Forces(units.Sum())} split off into a new force beside this one"
                + (V.Planned?.Forces.Contains(_force) == true ? ", which isn't part of the planned attack" : V.Moving(_force) != null ? ", which stays here" : ""));
        }
        else
            for (int u = 0; u < units.Length; u++)
                if (units[u] > 0) done &= Give(new ReinforceForce { Force = _force, Unit = u, Count = units[u] });
        if (done) _units.Close();
    }

    // ---- The operation ----

    /// <summary>The region to attack another from: the neighbor with the most of its strength; -1 for none.</summary>
    int StartFor(int target) => V.Map(target).Neighbors.Where(n => V.MayStartFrom(n) && V.StrengthIn(n) > 0)
        .OrderByDescending(V.StrengthIn).DefaultIfEmpty(-1).First();

    /// <summary>The regions that aren't on the player's side and have one of its forces next to them.</summary>
    IEnumerable<int> InReach() => Enumerable.Range(0, V.Count).Where(r => !V.IsFriendly(r) && StartFor(r) >= 0);

    /// <summary>An ally's land with a force of the player's in it, which an attack starts from.</summary>
    bool AttacksFrom(int place) => !V.IsFriendly(place) && V.MayStartFrom(place) && V.StrengthIn(place) > 0;

    /// <summary>Why nothing can be attacked with a place chosen, or null.</summary>
    string? CanAttack(int place) => place != CampaignSim.Home && !V.IsFriendly(place) && !AttacksFrom(place)
        ? StartFor(place) < 0 ? "None of your forces stands next to it" : null
        : InReach().Any() ? null : "None of your forces stands next to land that isn't yours";

    /// <summary>Opens the attack on a region, or has one chosen on the map if this isn't one to attack.</summary>
    void AskAttack(int region)
    {
        CancelPick();
        if (region != CampaignSim.Home && !V.IsFriendly(region) && !AttacksFrom(region))
        {
            if (CanAttack(region) is { } no) { Message($"You can't attack {NameOf(region)}: {char.ToLowerInvariant(no[0])}{no[1..]}"); return; }
            OpenOperation(region);
            return;
        }
        // From a region with a force of its own beside the enemy, only what is next to it; otherwise all there is.
        var near = region == CampaignSim.Home || V.StrengthIn(region) <= 0 ? new List<int>() : V.Map(region).Neighbors.Where(n => !V.IsFriendly(n)).ToList();
        View.Targets.UnionWith(near.Count > 0 ? near : InReach());
        View.Pick = target =>
        {
            if (target >= 0 && !View.Targets.Contains(target)) { Message("Press one of the lit regions, or Esc to leave it"); return; }
            CancelPick();
            if (target >= 0) OpenOperation(target, from: near.Count > 0 ? region : -1);
        };
        Message("Press a lit region to attack it; right click or Esc to leave it");
        View.Redraw();
    }

    /// <summary>Opens the operation window for a region, set as a plan says if there is one.</summary>
    void OpenOperation(int region, PlanOperation? plan = null, int from = -1)
    {
        bool attack = !V.IsFriendly(region);
        _from = plan?.From ?? (from >= 0 ? from : attack ? StartFor(region) : region);
        _target = attack ? region : -1;
        _kind = plan?.Kind ?? OperationKind.Offensive;
        _leave = plan?.Leave ?? 0;
        _bought = plan?.Supplies?.ToArray() ?? new float[Data.Game.Goods.Count];
        _supplies.Clear();
        _committed.Clear();
        foreach (var force in V.ForcesIn(_from))
            if (plan == null || plan.Forces.Contains(force.Id)) _committed.Add(force.Id);
        _operation.Show();
    }

    void OperationContent(VBoxContainer into)
    {
        var beside = V.Map(_from).Neighbors.Where(n => !V.IsFriendly(n)).ToList();
        if (_kind != OperationKind.Buildup && !beside.Contains(_target)) _target = beside.Count > 0 ? beside[0] : -1;
        Title(into, _kind == OperationKind.Buildup ? "wrench" : "attack_move", _kind == OperationKind.Buildup ? $"Speed up construction in {NameOf(_from)}"
            : _target < 0 ? $"Attack from {NameOf(_from)}" : $"{(_kind == OperationKind.Raid ? "Raid" : "Attack")} {NameOf(_target)} from {NameOf(_from)}", _operation);
        var kinds = Ui.Spaced(new HBoxContainer(), 6);
        into.AddChild(kinds);
        foreach (var (kind, tip) in new[]
        {
            (OperationKind.Offensive, "A battle for the region: destroy the enemy headquarters and it is yours"),
            (OperationKind.Raid, "A short battle: destroy some forward operating bases and get out. Fewer defenders, but no ground is taken"),
            (OperationKind.Buildup, $"{SpeedUpText()}. No ground is fought over"),
        })
        {
            var k = kind;
            var button = Ui.Button(kind == OperationKind.Offensive ? "Attack" : kind == OperationKind.Buildup ? "Speed up construction" : "Raid", () => { _kind = k; _supplies.Clear(); Changed(); }, tip, toggle: true);
            button.Name = $"Kind{kind}";
            button.ButtonPressed = kind == _kind;
            if (kind == OperationKind.Buildup && CantSpeedUp(_from) is { } why)
            {
                button.Disabled = true;
                button.TooltipText = $"{why}\n{tip}";
            }
            kinds.AddChild(button);
        }
        Intro(into, OperationIntro(_kind), 780);
        if (_kind == OperationKind.Buildup) SpeedUpContent(into);

        var targets = beside;
        if (_kind != OperationKind.Buildup)
        {
            var row = Ui.Spaced(new HFlowContainer(), 6);
            into.AddChild(row);
            row.AddChild(Ui.Text("Against", 15, Ui.Dim));
            foreach (int n in targets)
            {
                int target = n;
                var button = Ui.Button(NameOf(n), () => { _target = target; Changed(); }, $"{NationName(V.Controller(n))}'s", toggle: true);
                button.Name = $"Target_{V.Map(n).Def.Id}";
                button.ButtonPressed = n == _target;
                row.AddChild(button);
            }
            if (targets.Count == 0) row.AddChild(Ui.Text("nothing: no other side borders it", 15, Ui.Warn));
        }

        var forces = V.ForcesIn(_from).ToList();
        _committed.IntersectWith(forces.Select(f => f.Id));
        if (_kind != OperationKind.Buildup)
        {
            var row = Ui.Spaced(new HFlowContainer(), 6);
            into.AddChild(row);
            row.AddChild(Ui.Text("Forces", 15, Ui.Dim));
            foreach (var force in forces)
            {
                int id = force.Id;
                var button = Ui.Button($"{Forces(force.Units.Sum())}  ·  {V.StrengthOf(force):0}", () =>
                {
                    if (!_committed.Remove(id)) _committed.Add(id);
                    _supplies.Clear();
                    Changed();
                }, "Press to take it along or leave it", toggle: true);
                button.Name = $"Commit{id}";
                button.ButtonPressed = _committed.Contains(id);
                row.AddChild(button);
            }
            if (forces.Count == 0) row.AddChild(Ui.Text("none here", 15, Ui.Warn));
            if (_kind == OperationKind.Raid && _committed.Count > 0)
            {
                var taken = forces.Where(f => _committed.Contains(f.Id)).ToList();
                var count = Ui.Text($"{V.Going(_kind, taken)} of their {taken.Sum(f => f.Units.Sum())} vehicles go", 15, Ui.Dim);
                count.Name = "RaidGoing";
                row.AddChild(count);
            }
        }
        if (_kind == OperationKind.Offensive)
        {
            var row = Ui.Spaced(new HBoxContainer(), 6);
            into.AddChild(row);
            Cell(row, "Held back to guard", 160, Ui.Dim);
            row.AddChild(Ui.Glyph("LeaveDown", "minus", 16, () => { _leave = Math.Max(0, _leave - 0.1f); _supplies.Clear(); Changed(); }, "Send more"));
            Cell(row, $"{_leave * 100:0}%", 50, null, 16, true);
            row.AddChild(Ui.Glyph("LeaveUp", "plus", 16, () => { _leave = Math.Min(0.9f, _leave + 0.1f); _supplies.Clear(); Changed(); }, "Keep more back"));
        }

        var going = forces.Where(f => _committed.Contains(f.Id)).ToList();
        var order = new PlanOperation { Kind = _kind, From = _from, Target = _target, Forces = going.Select(f => f.Id).ToArray(), Leave = _leave };
        if (_kind == OperationKind.Buildup) { order.Target = -1; order.Forces = Array.Empty<int>(); }
        else if (_target >= 0 && going.Count > 0)
        {
            float supply = V.SupplyExpected(_kind, _from, going, _leave);
            var forecast = V.Forecast(_kind, _target, going, _leave, supply);
            var seen = Ui.Spaced(new HBoxContainer(), 28);
            into.AddChild(seen);
            var chance = Ui.Spaced(new VBoxContainer(), 0);
            seen.AddChild(chance);
            chance.AddChild(Ui.Text("Odds on paper", 13, Ui.Dim));
            var figure = Ui.Text(forecast.Seen < 0 ? "?" : $"{forecast.Chance * 100:0}%", 40, forecast.Seen < 0 ? Ui.Dim : OddsColor(forecast.Chance));
            figure.Name = "OperationChance";
            chance.AddChild(figure);
            var odds = Ui.Spaced(new VBoxContainer(), 2);
            seen.AddChild(odds);
            odds.AddChild(Line("unit_main_battle_tank", $"Strength {forecast.Strength:0} against "
                + (forecast.Seen < 0 ? "what has never been seen" : $"≈{forecast.EnemyStrength:0} ±{forecast.Error * 100:0}%")));
            if (_kind == OperationKind.Offensive && forecast.Seen >= 0 && forecast.Help > 0)
            {
                var helped = Line("alert", $"If they send help: {forecast.Reinforced * 100:0}%. About {forecast.Help:0} more could come, {Data.Rules.Operations.Help.Minutes:0} minutes into the battle", OddsColor(forecast.Reinforced));
                helped.Name = "OperationReinforced";
                odds.AddChild(helped);
            }
            odds.AddChild(Line("health", $"Expected losses: {forecast.OwnLoss * 100:0}% of yours, {forecast.EnemyLoss * 100:0}% of theirs"));
            odds.AddChild(Line("route", $"Supply expected: {supply * 100:0}%", supply < 0.9f ? Ui.Warn : null));

            into.AddChild(Verdict(forecast, supply));
            if (!V.IsEnemy(_target)) into.AddChild(Line("alert", NeutralWarning(_target), Ui.Warn, 780));

            var goods = Ui.Spaced(new HBoxContainer(), 18);
            into.AddChild(goods);
            Cell(goods, "Goods it takes", 160, Ui.Dim);
            var stock = V.StockFree(_from, false);
            for (int g = 0; g < forecast.Goods.Length; g++)
            {
                if (forecast.Goods[g] <= 0) continue;
                int good = g;
                var box = Ui.Spaced(new HBoxContainer(), 4);
                box.MouseFilter = Control.MouseFilterEnum.Stop;
                box.TooltipText = $"{GoodName(g)}: {forecast.Goods[g]:0} needed, {stock[g]:0} in {NameOf(_from)} now. Its upkeep comes first.";
                box.AddChild(Widgets.GoodPicture(Data.Game.Goods[g], 18));
                float wanted = _supplies.GetValueOrDefault(g, MathF.Ceiling(forecast.Goods[g]));
                var edit = Widgets.AmountControls(box, "Supply{0}_" + Data.Game.Goods[g].Id, "How much to gather", () => _supplies.GetValueOrDefault(good, wanted),
                    n => { _supplies[good] = Math.Max(0, n); Changed(); }, 50);
                Typed(edit, n => _supplies[good] = n);
                box.AddChild(Ui.Text($"{stock[g]:0} there now", 13, Ui.Dim));
                goods.AddChild(box);
            }
            if (V.Charging(_kind, _from, going, _leave) is { Vehicles: > 0 } charging)
            {
                var line = Line("charge", charging.Fuel <= 0 ? $"{Forces(charging.Vehicles)} electric: solar in {NameOf(_from)} charges them, without fuel"
                    : $"{Forces(charging.Vehicles)} electric: generators burn {charging.Fuel:0} of the fuel to charge them. A solar field in {NameOf(_from)} would save it", null, 780);
                line.Name = "OperationCharging";
                into.AddChild(line);
            }
            BuyRow(into, _kind, _bought, V.MoneyFreeForOperation, n => _bought = n);
            order.Supplies = Within(_bought, V.BoughtLimit(_kind));
            if (_supplies.Count > 0)
                order.Goods = forecast.Goods.Select((need, g) => _supplies.GetValueOrDefault(g, need)).ToArray();
        }

        var bottom = Ui.Spaced(new HBoxContainer(), 16);
        bottom.Alignment = BoxContainer.AlignmentMode.End;
        into.AddChild(bottom);
        bottom.AddChild(Ui.Text(_kind == OperationKind.Buildup ? "Carried out when you end the turn, in place of an attack." : "The battle opens when you end the turn. One operation a turn.", 14, Ui.Dim));
        // A new order replaces a planned one, so only what would refuse it by itself is looked for then.
        var refusal = _kind == OperationKind.Buildup && CantSpeedUp(_from) is { } nothing ? nothing : V.Planned != null ? null : V.Refusal(order);
        bool Order()
        {
            Withdraw<PlanOperation>(_ => true);
            if (_supplies.Count > 0 && order.Goods != null) order.Goods = order.Goods.Select((need, g) => _supplies.GetValueOrDefault(g, need)).ToArray();
            if (order.Supplies != null) order.Supplies = Within(_bought, V.BoughtLimit(_kind));
            if (!Give(order)) return false;
            _operation.Close();
            return true;
        }
        bool fight = _kind != OperationKind.Buildup;
        var plan = Act("OperationConfirm", fight ? "Order it and keep planning" : "Order the speed-up", fight ? "" : "wrench", () => Order(), "It waits until you end the turn, and can be called off", refusal);
        plan.CustomMinimumSize = new Vector2(0, 44);
        bottom.AddChild(plan);
        if (!fight) return;
        var now = Act("OperationFight", "End turn and fight", "attack_move", () => { if (Order()) EndTurn(); }, "Orders it, ends the turn and opens the battle", refusal);
        if (refusal == null) Main(now, 44, 18);
        bottom.AddChild(now);
    }

    static float[] Within(float[] amounts, float[] most) => amounts.Select((a, g) => Math.Clamp(a, 0, most[g])).ToArray();

    /// <summary>Goods to buy for a battle: how much of each, the most there can be, and what it costs.</summary>
    /// <param name="money">What there is to pay it with.</param>
    /// <param name="set">Takes the new amounts.</param>
    void BuyRow(VBoxContainer into, OperationKind kind, float[] amounts, float money, Action<float[]> set)
    {
        var most = V.BoughtLimit(kind);
        var now = Within(amounts, most);
        var row = Ui.Spaced(new HBoxContainer { Name = "BuyForBattle" }, 18);
        into.AddChild(row);
        var label = Cell(row, "Buy for the battle", 160, Ui.Dim);
        label.MouseFilter = Control.MouseFilterEnum.Stop;
        label.TooltipText = $"Arrives at your entry points on top of your supply, evenly over the battle, at {Data.Rules.Operations.Battle.BuyPrice:0.#} times the market price.\n"
            + "You pay for what has arrived when the battle ends. If the computer decides it, you pay nothing.";
        for (int g = 0; g < most.Length; g++)
        {
            if (most[g] <= 0) continue;
            int good = g;
            var box = Ui.Spaced(new HBoxContainer(), 4);
            box.MouseFilter = Control.MouseFilterEnum.Stop;
            box.TooltipText = $"{GoodName(g)}: at most {most[g]:N0} in this battle";
            row.AddChild(box);
            box.AddChild(Widgets.GoodPicture(Data.Game.Goods[g], 18));
            float[] With(float n) => now.Select((a, i) => i == good ? Math.Clamp(n, 0, most[good]) : a).ToArray();
            Widgets.AmountControls(box, "Buy{0}_" + Data.Game.Goods[g].Id, "How much to buy", () => now[good], n =>
            {
                if (Math.Abs(Math.Clamp(n, 0, most[good]) - now[good]) < 0.5f) return;
                now = With(n);
                set(now);
                Changed();
            }, 100);
            box.AddChild(Ui.Text($"of {most[g]:N0}", 13, Ui.Dim));
        }
        float cost = V.BoughtCost(now);
        var price = Line("money", $"{cost:N0} of {money:N0}", cost > money + 0.5f ? Ui.Alarm : cost > 0 ? null : Ui.Dim, 0, 15);
        price.Name = "BuyCost";
        price.TooltipText = cost > money + 0.5f ? "There isn't money for all of it: you get what the money reaches to" : "What it costs if all of it arrives, and the money you have";
        price.MouseFilter = Control.MouseFilterEnum.Stop;
        row.AddChild(price);
    }

    /// <summary>What the figures come to, in words, and what would help.</summary>
    Control Verdict(Forecast forecast, float supply)
    {
        var (text, color) = forecast.Seen < 0 ? ("Nobody has seen what is there. If it is undefended, there is no battle: it goes to whoever walks in.", Ui.Dim)
            : forecast.EnemyStrength <= 0 ? (_kind == OperationKind.Raid ? "Nobody was seen there: there may be no battle."
                : "Nobody was seen there: it may fall without a battle.", Ui.Health)
            : supply < 0.9f ? ($"Short of supplies: only {supply * 100:0}% of the fuel and ammunition it takes would get there.", Ui.Warn)
            : forecast.Chance >= 0.6f ? ("Good odds.", Ui.Health)
            : forecast.Chance >= 0.35f ? ($"A gamble. More vehicles in {NameOf(_from)} would make it safer.", Ui.Warn)
            : ($"Likely to fail. Send more vehicles to {NameOf(_from)} first.", Ui.Alarm);
        var line = Line("", text, color, 0, 17);
        line.Name = "OperationVerdict";
        return line;
    }

    // ---- Results ----

    void ResultContent(VBoxContainer into)
    {
        Title(into, "flag", "The fights of the last turn", _results);
        Intro(into, "What was fought when the last turn ended, and what it cost each side. Press a fight to see its region.", 690);
        var list = Ui.Spaced(new VBoxContainer(), 12);
        int shown = 0;
        foreach (var result in V.Results.OrderBy(r => r.Minor))
        {
            shown++;
            var box = Ui.Spaced(new VBoxContainer(), 4);
            list.AddChild(box);
            bool attackerWon = result.Outcome is FightOutcome.Win or FightOutcome.DecisiveWin;
            bool won = result.Attacker.Nation == Me ? attackerWon : !attackerWon && result.Outcome != FightOutcome.Draw;
            string head = $"{(result.Minor ? "Skirmish" : result.Kind.ToString())}: {NameOf(result.From)} → {NameOf(result.Target)}  ·  "
                + $"{Words(result.Outcome.ToString()).Trim()} for the attacker{(result.Captured ? ", region taken" : "")}";
            int target = result.Target;
            box.AddChild(Row($"Fight{shown}", won ? "flag" : "alert", won ? Ui.Health : Ui.Warn, head, () => GoTo(target), "Show the region"));
            foreach (var side in result.Defenders.Prepend(result.Attacker))
            {
                var row = Ui.Spaced(new HBoxContainer(), 12);
                box.AddChild(row);
                Cell(row, NationName(side.Nation), 210, side.Nation == Me ? Palette.Player.Lightened(0.4f) : Palette.Enemy.Lightened(0.35f), 14);
                Cell(row, "lost", 36, Ui.Dim, 13);
                if (side.UnitsLost.Sum() == 0) row.AddChild(Ui.Text("no vehicles", 14, Ui.Dim));
                else row.AddChild(Vehicles(side.UnitsLost));
                var people = Ui.Spaced(new HBoxContainer(), 4);
                people.AddChild(Ui.Picture("manpower", 15));
                people.AddChild(Ui.Text($"{side.Casualties:0}", 14));
                row.AddChild(people);
                if (side.Nation == Me) row.AddChild(Goods(side.GoodsUsed.Select(g => MathF.Round(g)).ToArray(), null, 14));
            }
        }
        if (shown == 0) into.AddChild(Ui.Text("There was no fighting.", 16, Ui.Dim));
        else into.AddChild(Scroll(list, Math.Min(_root.Size.Y - 200, shown * 96)));
    }
}
