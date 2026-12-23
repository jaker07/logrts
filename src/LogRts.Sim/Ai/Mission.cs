using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>
/// What the battle's goal asks of this side, and the time there is for it (AI_OPPONENT.md, section 11, Goals). It works
/// out the side's role from the goal, which both sides know, and hands the other parts that role's figures from ai.json.
/// Without a goal the role is an empty one, which changes nothing: every question here then gets the answer that
/// leaves the asker playing as in an even battle. It remembers nothing.
/// </summary>
public sealed class Mission
{
    static readonly AiRules.RoleDef Even = new();
    readonly SideView _view;

    public Mission(SideView view)
    {
        _view = view;
        if (view.Goal is not { } goal) return;
        bool attacks = goal.Attacker == view.Owner;
        Name = goal.Raid > 0 ? attacks ? "raider" : "raided" : attacks ? "attacker" : "defender";
        if (view.Rules.Roles.TryGetValue(Name, out var role)) Role = role;
        Attacks = attacks && goal.Raid == 0;
        Raids = attacks && goal.Raid > 0;
    }

    /// <summary>"attacker", "defender", "raider" or "raided"; empty without a goal.</summary>
    public string Name { get; } = "";
    public AiRules.RoleDef Role { get; } = Even;
    /// <summary>It is there for the enemy's headquarters.</summary>
    public bool Attacks { get; }
    /// <summary>It is there for the enemy's forward operating bases.</summary>
    public bool Raids { get; }

    public IReadOnlyList<AiRules.GroupDef> Groups => Role.Groups is { Count: > 0 } own ? own : _view.Rules.Forces.Groups;

    /// <summary>
    /// How long until the last assault must begin, or null if it has no such hour. Counted back from the limit: the
    /// time the fight takes, the drive between the two headquarters at the pace of a force, and the time to get ready.
    /// </summary>
    public float? SecondsToLast => Role.StrikeMinutes > 0 && _view.SecondsLeft is { } left
        ? left - Role.StrikeMinutes * 60 - Role.PrepareMinutes * 60 - Vector2.Distance(_view.Home, _view.EnemyHome) * _view.Rules.Assaults.Detour / Role.Pace
        : null;

    /// <summary>The hour has come: whatever it has goes now.</summary>
    public bool AllIn => SecondsToLast <= 0;
    /// <summary>From then on nothing calls it back: what is saved is no use once the time is up.</summary>
    public bool ToTheEnd => Role.ToTheEnd && AllIn;

    /// <summary>The time is nearly up: only the headquarters itself still counts.</summary>
    public bool OnlyGoal => ToTheEnd && _view.SecondsLeft <= Role.OnlyGoalMinutes * 60;

    /// <summary>How many times the defense an assault goes with. It asks for less as its last hour comes nearer.</summary>
    public float Odds
    {
        get
        {
            float odds = Role.Odds ?? _view.Rules.Assaults.Odds;
            if (Role.LastOdds is not { } last || SecondsToLast is not { } toLast) return odds;
            float whole = _view.Seconds + toLast;
            return whole <= 0 ? last : odds + (last - odds) * Math.Clamp(_view.Seconds / whole, 0, 1);
        }
    }
    public float PullBack => Role.PullBack ?? _view.Rules.Assaults.PullBack;
    public float FewLeft => Role.FewLeft ?? _view.Rules.Assaults.FewLeft;
    public float OpenMinutes => Role.OpenMinutes ?? _view.Rules.Strategist.OpenMinutes;

    /// <summary>How much wider than usual a force of so many stands round the place it was sent to. A campaign's army has many
    /// times the vehicles that the distances of the assaults are made for, and would never be all there.</summary>
    public float Room(int vehicles) => Role.CrowdFrom > 0 ? MathF.Max(1, MathF.Sqrt(vehicles / Role.CrowdFrom)) : 1;

    /// <summary>Whether a building begun now would still be of use before the time is up.</summary>
    public bool PaysOff => Role.PaybackMinutes <= 0 || !(_view.SecondsLeft < Role.PaybackMinutes * 60);

    /// <summary>Where a raider looks for the bases it is after: across the enemy's half, some way in front of its headquarters.
    /// Places on the ground that anyone would search, not where anything stands.</summary>
    public IEnumerable<Vector2> Search
    {
        get
        {
            var line = _view.EnemyHome - _view.Home;
            foreach (var spot in Role.Search) yield return _view.Home + line * spot[0] + new Vector2(-line.Y, line.X) * spot[1];
        }
    }
}
