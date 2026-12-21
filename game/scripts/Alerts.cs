using System.Collections.Generic;
using LogRts.Sim;
using Vec2 = System.Numerics.Vector2;

namespace LogRts.Game;

/// <summary>Notices when something of the player's is hit. One alert per place, until it has been quiet a while.</summary>
public sealed class Alerts
{
    const float SameFight = 250;
    const int QuietTicks = 200;

    readonly BattleSim _sim;
    readonly List<(Vec2 At, long Tick)> _fights = new();

    public Alerts(BattleSim sim) => _sim = sim;

    /// <summary>Where the latest alert was, for jumping there.</summary>
    public Vec2? Last { get; private set; }
    public string Text { get; private set; } = "";
    /// <summary>What the announcer says for the latest alert: a key of the announcer lines in data/voices.json.</summary>
    public string Voice { get; private set; } = "";
    public long Tick { get; private set; }
    /// <summary>Goes up with each new alert.</summary>
    public int Count { get; private set; }

    public void Take(IReadOnlyList<BattleEvent> events)
    {
        foreach (var e in events)
        {
            if (e.Kind == BattleEventKind.ConvoyShort)
            {
                if (e.Owner != Owners.Player) continue;
                Last = e.Pos;
                string whose = e.Type < 0 ? $"Company {-e.Type % 10}'s" : $"The {_sim.Data.Goods[e.Type].Name.ToLowerInvariant()}";
                Text = $"{whose} supply line is short of vehicles: not all its convoys are operating";
                Voice = "supply_short";
                Tick = _sim.State.Tick;
                Count++;
                continue;
            }
            if (e.Kind == BattleEventKind.BridgeDestroyed)
            {
                if (!_sim.InSight(e.Pos)) continue;
                Last = e.Pos;
                Text = "Bridge destroyed";
                Voice = "bridge_destroyed";
                Tick = _sim.State.Tick;
                Count++;
                continue;
            }
            if (e.Kind is not (BattleEventKind.UnitHit or BattleEventKind.BuildingHit)) continue;
            long now = _sim.State.Tick;
            _fights.RemoveAll(f => now - f.Tick > QuietTicks);
            int known = _fights.FindIndex(f => Vec2.Distance(f.At, e.Pos) < SameFight);
            if (known >= 0)
            {
                // Follow the fight that was last announced, so jumping there finds it.
                if (Last is { } last && Vec2.Distance(_fights[known].At, last) < 1) Last = e.Pos;
                _fights[known] = (e.Pos, now);
                continue;
            }
            _fights.Add((e.Pos, now));
            string what = e.Kind == BattleEventKind.BuildingHit ? _sim.Data.Buildings[e.Type].Name
                : _sim.Stats.Units[e.Type].IsTruck || e.Kind == BattleEventKind.UnitHit && _sim.InConvoyAt(e.Pos) ? "Convoy" : _sim.Data.Units[e.Type].Name;
            Last = e.Pos;
            Text = $"{what} under attack";
            Voice = e.Kind == BattleEventKind.BuildingHit ? "base_attack" : what == "Convoy" ? "convoy_attack" : "unit_attack";
            Tick = now;
            Count++;
        }
    }
}
