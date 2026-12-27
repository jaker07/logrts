using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// Strategic screen, U1: the turn also stops for an attack on a region where nobody stands. Played in the campaign section.
public sealed partial class InputTest
{
    async Task UndefendedRegion()
    {
        var sim = _main.Campaign!.Sim;
        int target = await RaidUs();
        var away = sim.State.Forces.Where(f => f.Region == target).ToList();
        foreach (var force in away) sim.State.Forces.Remove(force);
        _main.Campaign.ShowTurn();
        await Frames(10);
        await PassNews();
        Check(Named("BattleFight") != null && sim.Answers() is { Forces: not null } answers && answers.Region == target, "the turn stops for a region without forces");
        await Snap("campaign_undefended");
        int turn = sim.State.Turn;
        await ClickNamed("BattleAuto");
        await Frames(10);
        await PassNews();
        var told = sim.State.News.First(n => !n.Minor && n.Region == target);
        Check(sim.State.Turn == turn + 1 && told is { Raid: true, Undefended: true, Kind: NewsKind.RaidThrough }, "left to the computer, the turn goes on and it is in the news");
        await Press(Key.Escape);
        // They were only out of the way: what comes after needs them.
        foreach (var force in away) sim.State.Forces.Add(force);
        _main.Campaign.ShowTurn();
        await Frames(5);
        await PassNews();
    }
}
