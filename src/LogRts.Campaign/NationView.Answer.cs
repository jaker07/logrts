namespace LogRts.Campaign;

// An attack on its land, as the side attacked can judge it; and what the operations came to.
public sealed partial class NationView
{
    internal float HoldChance(OperationStore attack, HelpStore? help) => _sim.HoldChance(attack, help);
    internal IReadOnlyList<HelpOption> HelpOptions(OperationStore attack) => _sim.HelpOptions(attack);
    internal string? ReservesRefusal(OperationStore attack) => _sim.ReservesRefusal(attack);
    /// <summary>The strength that may come to a region's help when it attacks it, before any allowance for its coming late.</summary>
    public float HelpExpected(int target) => _sim.HelpExpected(Nation, target);

    /// <summary>What the operations of the turn came to, in order: those of and against its side, and every region that changed hands.</summary>
    public IEnumerable<TurnNews> News => _sim.State.News.Where(n => n.Kind == NewsKind.CalledOff ? Friendly(n.Attacker)
        : n.Kind is NewsKind.Taken or NewsKind.GivenUp || Friendly(n.Attacker) || Friendly(n.Defender));
}
