using System.Collections.Generic;
using System.Linq;
using LogRts.Sim;
using Vec2 = System.Numerics.Vector2;

namespace LogRts.Game;

/// <summary>A place where something of the player's is being hit or is firing.</summary>
public sealed class Fight
{
    /// <summary>Where the latest shot or hit was.</summary>
    public Vec2 At;
    /// <summary>The tick of the latest shot or hit.</summary>
    public long Tick;
    /// <summary>Something of the player's has been hit, not only fired.</summary>
    public bool Hit;
    public bool Building;
    public string What = "";
    /// <summary>An interface icon.</summary>
    public string Icon = "";
    /// <summary>Its row on screen, which it keeps until it ends; -1 while all are taken.</summary>
    public int Row = -1;
}

/// <summary>
/// The fights the player has a part in, and the other news of the battle. Contact is being hit or firing, not seeing. A fight
/// ends when nothing has been fired or hit there for a while.
/// </summary>
public sealed class Alerts
{
    /// <summary>How close to a fight contact has to be to count as part of it.</summary>
    const float SameFight = 250;
    /// <summary>A fight is over this long after its last shot.</summary>
    const int QuietTicks = 200;
    public const int Rows = 4;

    readonly BattleSim _sim;
    readonly List<Fight> _fights = new();

    public Alerts(BattleSim sim) => _sim = sim;

    public IReadOnlyList<Fight> Fights => _fights;
    /// <summary>Where the latest news other than a fight was, for jumping there.</summary>
    public Vec2? Last { get; private set; }
    public string Text { get; private set; } = "";
    /// <summary>The latest news is to be told with where it happened.</summary>
    public bool Placed { get; private set; }
    public long Tick { get; private set; }
    /// <summary>What the announcer has still to say: keys of the announcer lines in data/voices.json, or "" for the tone alone.</summary>
    public Queue<string> Sounds { get; } = new();

    /// <summary>The companies that have been told of being jammed, and when they last were.</summary>
    readonly Dictionary<int, long> _jammed = new();

    /// <summary>Says once that a company is jammed. It is news again only after it has been free of it for a while.</summary>
    void Jamming()
    {
        for (int i = 0; i < _sim.State.UnitCount; i++)
        {
            ref var u = ref _sim.State.Units[i];
            if (u.Owner != Owners.Player || u.Company == 0 || !_sim.IsOutOfNetwork(u) || !_sim.IsJammed(u)) continue;
            // The warning for robots without network speaks; this is only the notice.
            if (!_jammed.ContainsKey(u.Company)) News(u.Pos, $"Company {u.Company % 10} is jammed: its robots take no orders", "");
            _jammed[u.Company] = _sim.State.Tick;
        }
        foreach (int company in _jammed.Where(j => _sim.State.Tick - j.Value > QuietTicks).Select(j => j.Key).ToList()) _jammed.Remove(company);
    }

    public void Take(IReadOnlyList<BattleEvent> events)
    {
        End();
        if (_sim.State.Tick % 5 == 0) Jamming(); // as often as the network changes
        foreach (var e in events)
        {
            switch (e.Kind)
            {
                case BattleEventKind.ConvoyShort when e.Owner == Owners.Player:
                    string whose = e.Type < 0 ? $"Company {-e.Type % 10}'s" : $"The {_sim.Data.Goods[e.Type].Name.ToLowerInvariant()}";
                    News(e.Pos, $"{whose} supply line is short of vehicles: not all its convoys are operating", "supply_short");
                    break;
                case BattleEventKind.LineAutomatic when e.Owner == Owners.Player:
                    News(e.Pos, $"The base picked for the {_sim.Data.Goods[e.Type].Name.ToLowerInvariant()} line is gone: it goes to the nearest one again", "");
                    break;
                case BattleEventKind.RallyLost when e.Owner == Owners.Player:
                    News(e.Pos, $"{_sim.Data.Buildings[e.Type].Name}: the vehicles at its rally point are lost, so it has none now", "");
                    break;
                case BattleEventKind.HelpArrived when e.Owner == Owners.Player:
                    News(e.Pos, $"Your help has arrived: {e.Type} vehicles", "");
                    break;
                case BattleEventKind.BridgeDestroyed when _sim.InSight(e.Pos):
                    // A pontoon that is sunk is gone by now; the others lie where they fell.
                    var fallen = _sim.BridgeAt(_sim.Map.CellAt(e.Pos));
                    News(e.Pos, $"{Hud.BridgeName(fallen?.Kind ?? BridgeKind.Pontoon)} destroyed", "bridge_destroyed", placed: true);
                    break;
                // Only the player's vehicles and buildings are reported as hit.
                case BattleEventKind.UnitHit or BattleEventKind.BuildingHit:
                    Contact(e, hit: true);
                    break;
                case BattleEventKind.Shot or BattleEventKind.DroneStrike when e.Owner == Owners.Player:
                    Contact(e, hit: false);
                    break;
            }
        }
        Seat();
    }

    void News(Vec2 at, string text, string voice, bool placed = false)
    {
        Placed = placed;
        Last = at;
        Text = text;
        Tick = _sim.State.Tick;
        Sounds.Enqueue(voice);
    }

    void Contact(in BattleEvent e, bool hit)
    {
        var at = e.Pos;
        var fight = _fights.Where(f => Vec2.Distance(f.At, at) < SameFight).MinBy(f => Vec2.Distance(f.At, at));
        bool building = e.Kind == BattleEventKind.BuildingHit;
        if (fight == null)
        {
            fight = new Fight();
            _fights.Add(fight);
            Name(fight, e);
            // One sound for a new fight, not one for each shot. One the player started has no news to tell yet.
            Sounds.Enqueue(!hit ? "" : building ? "base_attack" : fight.What == "Convoy" ? "convoy_attack" : "unit_attack");
        }
        else if (building && !fight.Building)
        {
            // It has reached a base: that is worth saying, once.
            Name(fight, e);
            Sounds.Enqueue("base_attack");
        }
        else if (hit && !fight.Hit) Name(fight, e);
        fight.Hit |= hit;
        fight.At = at;
        fight.Tick = _sim.State.Tick;
    }

    /// <summary>Says what is fighting, from the vehicle or building the first contact was at.</summary>
    void Name(Fight fight, in BattleEvent e)
    {
        if (e.Kind == BattleEventKind.BuildingHit)
        {
            var def = _sim.Data.Buildings[e.Type];
            (fight.What, fight.Icon, fight.Building) = (def.Name, Ui.BuildingIcon(def, _sim.Data), true);
            return;
        }
        if (e.Kind == BattleEventKind.DroneStrike)
        {
            (fight.What, fight.Icon) = ("Drone strike", "strike");
            return;
        }
        int company = 0;
        for (int i = 0; i < _sim.State.UnitCount; i++)
        {
            ref var u = ref _sim.State.Units[i];
            if (u.Owner != Owners.Player || Vec2.DistanceSquared(u.Pos, e.Pos) > 1) continue;
            company = u.Company;
            break;
        }
        var type = _sim.Data.Units[e.Type];
        bool convoy = _sim.IsTruck(e.Type) || _sim.InConvoyAt(e.Pos);
        (fight.What, fight.Icon) = (convoy ? "Convoy" : company > 0 ? $"Company {company % 10}" : type.Name, Ui.UnitIcon(type));
    }

    void End() => _fights.RemoveAll(f => _sim.State.Tick - f.Tick > QuietTicks);

    /// <summary>Gives each fight without a row a free one. Rows aren't moved: none may jump from under the mouse.</summary>
    void Seat()
    {
        foreach (var fight in _fights)
            if (fight.Row < 0)
                fight.Row = Enumerable.Range(0, Rows).FirstOrDefault(row => _fights.All(f => f.Row != row), -1);
    }
}
