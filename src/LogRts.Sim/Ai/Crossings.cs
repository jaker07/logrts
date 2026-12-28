using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>A way for a force, and where it needs a pontoon bridge first, if it does.</summary>
/// <param name="Points">The way, over the pontoon where there is to be one.</param>
/// <param name="Bank">Which of the points is the near bank, or -1 without a pontoon.</param>
/// <param name="From">The near bank's cell, and <paramref name="To"/> the far one's.</param>
/// <param name="Reached">Whether a place can be driven to as things are, without the pontoon.</param>
public sealed record Way(List<Vector2> Points, int Bank, int From, int To, Func<Vector2, bool> Reached);

/// <summary>A pontoon bridge an assault needs on its way: from the plan until it stands.</summary>
public sealed class PontoonPlan
{
    /// <summary>The cells of the near bank and the far one.</summary>
    public int From { get; set; }
    public int To { get; set; }
    /// <summary>The waypoint where the force stops to hold the bank.</summary>
    public int Waypoint { get; set; }
    /// <summary>The bridge on order, or 0.</summary>
    public int Work { get; set; }
    /// <summary>When it got to the bank, or 0; and since when it has been waiting for engineers to come along, or 0.</summary>
    public long Since { get; set; }
    public long AskedAt { get; set; }
    /// <summary>The most engineers that were at the bank: when one is lost, the others don't go on.</summary>
    public int Engineers { get; set; }
}

/// <summary>
/// Getting over water when bridges are down (AI_OPPONENT.md, section 9, Crossings): which way a force takes by the
/// bridges as its side knows them, the ford included; the engineers an assault takes along when it needs a pontoon
/// bridge; and the laying of it, once the fighting vehicles hold the bank. A place where engineers were lost is left
/// alone for a while. It never goes after a bridge to destroy it.
/// </summary>
public sealed class Crossings
{
    readonly CommanderState _state;
    readonly SideView _view;
    readonly Orders _orders;
    readonly CommanderLog _log;
    readonly Squads _squads;
    readonly Strength _strength;
    readonly DangerMap _danger;
    readonly Quartermaster _quartermaster;
    readonly Func<MapAnalysis> _map;

    public Crossings(CommanderState state, SideView view, Orders orders, CommanderLog log, Squads squads, Strength strength, DangerMap danger, Quartermaster quartermaster, Func<MapAnalysis> map)
    {
        _state = state;
        _view = view;
        _orders = orders;
        _log = log;
        _squads = squads;
        _strength = strength;
        _danger = danger;
        _quartermaster = quartermaster;
        _map = map;
    }

    AiRules.CrossingRules Rules => _view.Rules.Crossings;

    public bool Engineer(in Unit u) => _view.Data.Units[u.Type].Role == "engineer";
    bool Free(in Unit u) => Engineer(u) && u.Company == 0 && u.BuildJob == 0 && u.RepairAt == 0;

    // ---- The way ----

    /// <summary>The enemies known near a place, those that guard the target itself apart: they are met whichever way it comes.</summary>
    float Watch(Vector2 at, Vector2 target) => _strength.Of(_view.Reacted.Where(c => _squads.Armed(c.Type) && Vector2.Distance(c.Pos, at) <= Rules.WatchMeters
        && Vector2.Distance(c.Pos, target) > _view.Rules.Assaults.DefenseReach));

    /// <summary>
    /// The way from a place to another by the bridges as they are known to be. The one it would take with all of them up, if
    /// that is open and not strongly watched; else another crossing, the ford included; and where that is a long way round, or
    /// there is none, over a pontoon bridge, if it may lay one. Null if there is no way.
    /// </summary>
    public Way? Plan(Vector2 from, Vector2 to, Func<Vector2, float> danger, bool pontoon)
    {
        static bool Everywhere(Vector2 _) => true;
        var usual = _map().QuietWay(from, to, danger)?.ToList();
        var watched = _view.Decks.Where(d => !d.Down && Watch(d.Center, to) >= Rules.WatchStrength).SelectMany(d => d.Cells).ToHashSet();
        bool Bad(Vector2 p) => _view.CellAt(p) is var c && (!_view.Passable(c) || watched.Contains(c));
        // Nearly always: everything stands. The rest costs far more to work out.
        if (usual != null && !usual.Exists(Bad)) return new Way(usual, -1, 0, 0, Everywhere);

        int start = Open(from), goal = Open(to), n = _view.MapSize;
        if (start < 0 || goal < 0) return null;
        var costs = new float[n * n];
        float Cost(int c)
        {
            if (costs[c] == 0)
                costs[c] = !_view.Passable(c) ? -1 : (_view.Laid(c) ? Rules.PontoonCell : _view.GroundCost(c)) * (1 + danger(_view.Center(c)) + (watched.Contains(c) ? Rules.WatchCost : 0));
            return costs[c];
        }
        var search = new GridSearch();
        List<Vector2>? Path(int a, int b) => search.Find(n, new[] { a }, new[] { b }, Cost, diagonals: true, corner: _view.Passable)?.Select(_view.Center).ToList();
        var there = Spread(start, Cost);
        bool Reached(Vector2 p) => Open(p) is >= 0 and var c && there[c] < float.MaxValue;
        var round = there[goal] < float.MaxValue ? Path(start, goal) : null;
        float Price(List<Vector2> way) => way.Sum(p => _view.CellAt(p) is var c && _view.Passable(c) ? Cost(c) : _view.GroundCost(c));
        bool sensible = round != null && usual != null && !round.Exists(p => watched.Contains(_view.CellAt(p))) && Price(round) <= Price(usual) * Rules.Detour;
        if (!sensible && pontoon && Site(there, Spread(goal, Cost), to, there[goal]) is { } site && Path(start, site.From) is { } near && Path(site.To, goal) is { } far)
            return new Way(near.Concat(far).ToList(), near.Count - 1, site.From, site.To, Reached);
        return round == null ? null : new Way(round, -1, 0, 0, Reached);
    }

    int Open(Vector2 at) => _view.Nearest(_view.CellAt(at), 12, _view.Passable);

    static readonly int[] Dx = { 1, -1, 0, 0, 1, 1, -1, -1 };
    static readonly int[] Dz = { 0, 0, 1, -1, 1, -1, 1, -1 };

    /// <summary>What it costs to drive from a cell to every other.</summary>
    float[] Spread(int from, Func<int, float> enter)
    {
        int n = _view.MapSize;
        var cost = new float[n * n];
        Array.Fill(cost, float.MaxValue);
        var open = new PriorityQueue<int, float>();
        cost[from] = 0;
        open.Enqueue(from, 0);
        while (open.TryDequeue(out int c, out float so))
        {
            if (so > cost[c]) continue;
            int x = c % n, z = c / n;
            for (int k = 0; k < 8; k++)
            {
                int nx = x + Dx[k], nz = z + Dz[k];
                if ((uint)nx >= (uint)n || (uint)nz >= (uint)n) continue;
                int next = nz * n + nx;
                float step = enter(next);
                if (step < 0 || k >= 4 && !(_view.Passable(z * n + nx) && _view.Passable(nz * n + x))) continue;
                float sum = so + (k < 4 ? step : step * 1.4142f);
                if (sum >= cost[next]) continue;
                cost[next] = sum;
                open.Enqueue(next, sum);
            }
        }
        return cost;
    }

    /// <summary>Where a pontoon bridge makes the shortest way, if that is shorter than <paramref name="most"/>: from bank to bank
    /// where one can be laid, not where engineers were lost lately, one failed, or the enemy is strong.</summary>
    (int From, int To)? Site(float[] here, float[] beyond, Vector2 target, float most)
    {
        int n = _view.MapSize, reach = (int)(_view.Data.Rules.Bridge.Pontoon.MaxMeters / _view.CellSize) + 1;
        Forget();
        var sites = new List<(float Cost, int From, int To)>();
        for (int a = 0; a < here.Length; a++)
        {
            if (here[a] >= most || !_view.Passable(a) || _view.GroundAt(a) is Ground.Water or Ground.Ford) continue;
            for (int k = 0; k < 8; k++)
            {
                int x = a % n + Dx[k], z = a / n + Dz[k], wet = 0;
                while ((uint)x < (uint)n && (uint)z < (uint)n && wet <= reach && _view.GroundAt(z * n + x) == Ground.Water) { x += Dx[k]; z += Dz[k]; wet++; }
                if (wet == 0 || wet > reach || (uint)x >= (uint)n || (uint)z >= (uint)n) continue;
                int b = z * n + x;
                if (beyond[b] == float.MaxValue) continue;
                float cost = here[a] + beyond[b] + wet * Rules.PontoonCell + Rules.PontoonWork;
                if (cost < most) sites.Add((cost, a, b));
            }
        }
        int tries = 0;
        foreach (var (_, a, b) in sites.OrderBy(s => s.Cost).ThenBy(s => s.From).ThenBy(s => s.To))
        {
            Vector2 near = _view.Center(a), far = _view.Center(b);
            if (!Safe(near) || !Safe(far) || Watch((near + far) / 2, target) >= Rules.WatchStrength) continue;
            if (_state.FailedCrossings.Exists(f => Vector2.Distance(f.At, near) < Rules.FailedMeters)) continue;
            if (++tries > Rules.Tries) break;
            if (_view.PlanPontoon(a, b) is { Refusal: null } plan) return (plan.From, plan.To);
        }
        return null;
    }

    void Forget() => _state.FailedCrossings.RemoveAll(f => _view.SecondsSince(f.Tick) > Rules.FailedMinutes * 60);

    /// <summary>Whether engineers may be sent to work at a crossing: not where some were lost lately, nor where an enemy is near.</summary>
    public bool Safe(Vector2 at) => _danger.At(at) < Rules.EngineersAvoid && !EnemyNear(at);

    bool EnemyNear(Vector2 at) => _view.Contacts.Any(c => _squads.Armed(c.Type) && _view.SecondsSince(c.SeenAt) < Rules.ClearSeconds && Vector2.Distance(c.Pos, at) < Rules.ClearMeters);

    /// <summary>A cell of each bridge on a way, to tell later whether the way is still open.</summary>
    public List<int> Over(IReadOnlyList<Vector2> way)
    {
        var over = new List<int>();
        bool on = false;
        foreach (var p in way)
        {
            int c = _view.CellAt(p);
            bool deck = _view.GroundAt(c) == Ground.Water;
            if (deck && !on) over.Add(c);
            on = deck;
        }
        return over;
    }

    /// <summary>Whether it has learned that a bridge on an operation's way has fallen.</summary>
    public bool Cut(Operation op) => op.Over.Exists(c => !_view.Passable(c));

    // ---- Engineers along ----

    IEnumerable<Unit> With(Operation op) => _view.Own.Where(u => Engineer(u) && op.Companies.Contains(u.Company) && (op.Phase == OperationPhase.Gather || op.Units.Contains(u.Id)));

    /// <summary>Whether an assault could have engineers with it: some are, or there are any at home, and it hasn't lost too many bridges.</summary>
    public bool Could(Operation op) => op.Sunk < Rules.MostSunk
        && (With(op).Any() || op.Phase == OperationPhase.Gather && !op.FollowUp && !op.NoEngineers && _view.Own.Any(u => Engineer(u) && u.Company == 0));

    /// <summary>While a force gathers: puts engineers in it if its way needs a pontoon bridge. One stays at home for the building
    /// there, if there are two. Null when it has them; otherwise what it waits for.</summary>
    public string? Engineers(Operation op)
    {
        if (op.Pontoon is not { } plan) return null;
        int along = With(op).Count();
        if (along >= Rules.Engineers) return null;
        if (plan.AskedAt == 0) plan.AskedAt = _view.Tick;
        float waited = _view.SecondsSince(plan.AskedAt);
        var free = _view.Own.Where(u => Free(u)).OrderBy(u => Vector2.DistanceSquared(u.Pos, op.Staging)).ThenBy(u => u.Id).ToList();
        int all = _view.Own.Count(u => Engineer(u) && u.Company == 0);
        foreach (var u in free)
        {
            // The last one goes only if no other comes in time.
            if (along >= Rules.Engineers || all < 2 && (along > 0 || waited < Rules.EngineerSeconds / 2)) break;
            if (_orders.JoinCompany(u.Id, op.Company) != null) continue;
            _view.Joined(u.Id, op.Company);
            along++;
            all--;
            _log.Write($"An engineer goes with assault {op.Id}, to lay a pontoon bridge", _view.Center(plan.From));
        }
        if (along > 0) return null;
        int type = _view.Data.Unit("engineering_vehicle");
        if (all < 2) _quartermaster.Ask(new Want { Kind = WantKind.Unit, Type = type, Count = _view.Own.Count(u => u.Type == type) + _view.OwnBuildings.Sum(b => b.Queue.Count(t => t == type)) + 1, Reason = "to lay a pontoon bridge for an assault" });
        op.NoEngineers = waited > Rules.EngineerSeconds;
        return "an engineer to lay a pontoon bridge";
    }

    /// <summary>Each second: engineers whose assault is over go back to work at home, and a pontoon nobody is there for is called off.</summary>
    public void Tidy()
    {
        var running = _state.Operations.Where(o => o.Kind == OperationKind.Assault && o.Phase < OperationPhase.Done).ToList();
        foreach (var work in _view.PontoonWorks.ToList())
            if (!running.Exists(o => o.Phase == OperationPhase.Approach && o.Pontoon?.Work == work.Id)) _orders.CancelBridge(work.Id);
        foreach (var u in _view.Own.Where(u => Engineer(u) && u.Company != 0).ToList())
        {
            if (running.Exists(o => o.Companies.Contains(u.Company))) continue;
            _orders.LeaveCompany(u.Id);
            _view.Joined(u.Id, 0);
            if (_view.BaseCovering(u.Pos) == null && _view.BaseNear(u.Pos) is { } hub) _orders.Move(new[] { u.Id }, _squads.OffRoad(hub.Center));
        }
    }

    // ---- At the bank ----

    public enum Work { Going, Stands, Failed }

    /// <summary>
    /// The force stands at the bank. As soon as no enemy that shoots is near either end, the engineers come forward and lay the
    /// bridge; if one turns up they go back, and it is called off. Failed when the bank can't be held or nobody is left to build.
    /// </summary>
    public Work Lay(Operation op)
    {
        var plan = op.Pontoon!;
        Vector2 near = _view.Center(plan.From), far = _view.Center(plan.To);
        if (plan.Since == 0) plan.Since = _view.Tick;
        var works = _view.PontoonWorks.ToList();
        if (plan.Work != 0 && !works.Exists(w => w.Id == plan.Work))
        {
            plan.Work = 0;
            if (_view.Decks.FirstOrDefault(d => d.Built && !d.Down && d.Ends(plan.From, plan.To)) is { Cells.Count: > 0 } deck)
            {
                op.Laid = deck.Cells[deck.Cells.Count / 2];
                op.Over.Add(op.Laid);
                op.Pontoon = null;
                _log.Write($"Assault {op.Id}: the pontoon bridge stands; it crosses", near);
                return Work.Stands;
            }
        }
        var engineers = With(op).Where(u => u.RepairAt == 0).ToList();
        plan.Engineers = Math.Max(plan.Engineers, engineers.Count);
        float seconds = _view.SecondsSince(plan.Since);
        string? why = engineers.Count == 0 ? "no engineer is left" : engineers.Count < plan.Engineers ? "an engineer was lost there"
            : seconds > Rules.BankSeconds * (plan.Work == 0 ? 1 : 2) ? "the bank couldn't be held" : null;
        if (why != null)
        {
            Fail(op, near, why);
            return Work.Failed;
        }
        if (EnemyNear(near) || EnemyNear(far))
        {
            if (plan.Work == 0) return Work.Going;
            _orders.CancelBridge(plan.Work);
            plan.Work = 0;
            _orders.Move(engineers.Select(u => u.Id).ToList(), Back(near, far));
            _log.Again($"Assault {op.Id}: the enemy is near the crossing; the engineers go back behind the line", near);
            return Work.Going;
        }
        if (plan.Work == 0)
        {
            if (_orders.LayPontoon(plan.From, plan.To) != null) return Work.Going;
            plan.Work = _view.PontoonWorks.Last().Id;
            _log.Write($"Assault {op.Id} holds the bank; {engineers.Count} engineer(s) lay a pontoon bridge", near);
        }
        var idle = engineers.Where(u => u.BuildJob != plan.Work).Select(u => u.Id).ToList();
        if (idle.Count > 0) _orders.AssignBuild(idle, plan.Work);
        return Work.Going;
    }

    Vector2 Back(Vector2 near, Vector2 far) => _squads.OffRoad(near + Vector2.Normalize(near - far) * _view.Rules.Assaults.BehindMeters);

    void Fail(Operation op, Vector2 near, string why)
    {
        if (op.Pontoon is { Work: not 0 } plan) _orders.CancelBridge(plan.Work);
        op.Pontoon = null;
        _state.FailedCrossings.Add(new FailedSite { At = near, Tick = _view.Tick });
        _log.Write($"Assault {op.Id} gives up its crossing: {why}", near);
    }

    /// <summary>A bridge it had laid has been shot down: the next goes elsewhere, and after so many there is none.</summary>
    public void Sunk(Operation op)
    {
        if (op.Laid == 0 || _view.Passable(op.Laid)) return;
        _state.FailedCrossings.Add(new FailedSite { At = _view.Center(op.Laid), Tick = _view.Tick });
        op.Laid = 0;
        op.Sunk++;
    }
}
