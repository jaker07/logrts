using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

public sealed partial class InputTest
{
    /// <summary>The company card with nothing selected: the window, its steppers, and the pick of where the company gathers.</summary>
    async Task Suggestion()
    {
        for (int n = 1; n <= BattleSim.MaxCompanies; n++) Sim.Disband(n, Owners.Player);
        _main.Paused = true;
        var hq = Sim.Hubs[0];
        var spot = Sim.Map.Center(Sim.Map.Nearest(Sim.Map.CellAt(hq.Center + new System.Numerics.Vector2(160, 120)), 20, Sim.Map.Passable));
        _main.Rig.LookAtPoint(new Vector2(spot.X, spot.Y));
        _main.Rig.Set(320, 0);
        _main.Input.Select(0);
        _main.Hud.Mode = HudMode.Fight;
        int Wanted(string id) => int.Parse(_main.Hud.FindChildren($"SuggestCount_{id}", "Label", true, false).OfType<Label>().First().Text);
        var members = () => Sim.CompanyMembers(1, Owners.Player).Select(id => Sim.State.Units[Sim.UnitIndex(id)]).ToList();
        async Task Open()
        {
            _main.Input.Select(0);
            _main.Hud.Mode = HudMode.Fight;
            await Frames(20);
            await ClickNamed("NewCompany");
            await Frames(10);
        }

        await Open();
        Check(_main.Hud.SuggestOpen, "the company card with nothing selected suggests a company");
        if (!_main.Hud.SuggestOpen) return;
        int tanks = Wanted("main_battle_tank");
        Check(tanks > 0 && Named("SuggestForm")?.Disabled == false, "tanks are suggested");
        await Snap("suggest");
        await ClickNamed("SuggestDown_main_battle_tank");
        Check(Wanted("main_battle_tank") == tanks - 1, "minus takes one out");
        await ClickNamed("SuggestUp_main_battle_tank");
        Check(Wanted("main_battle_tank") == tanks, "plus puts it back");
        await Press(Key.Key1);
        Check(_main.Hud.SuggestOpen && _main.Input.Units.Count == 0, "the window takes the battlefield's keys");
        await Press(Key.Escape);
        Check(!_main.Hud.SuggestOpen && members().Count == 0, "Esc closes it without a company");

        await Open();
        var listed = _main.Hud.FindChildren("SuggestCount_*", "Label", true, false).OfType<Label>().Where(l => l.IsVisibleInTree()).Sum(l => int.Parse(l.Text));
        await ClickNamed("SuggestForm");
        await Frames(5);
        Check(_main.Input.Tool == Tool.Gather && _main.Input.Hint.Contains("gathers") && members().Count == 0, "Form company waits for the gathering place");
        await Snap("gather");
        await Click(OnScreen(spot));
        var formed = members();
        Check(formed.Count == listed && formed.All(u => System.Numerics.Vector2.Distance(u.Slot, spot) < 120), $"a click forms it and sends it there ({formed.Count} of {listed})");
        Check(_main.Input.Tool == Tool.None && _main.Input.Units.SetEquals(formed.Select(u => u.Id)), "and selects it");

        foreach (string way in new[] { "a right click", "Esc", "the minimap" })
        {
            Sim.Disband(1, Owners.Player);
            await Open();
            await ClickNamed("SuggestForm");
            if (way == "Esc") await Press(Key.Escape);
            else await Click(way == "the minimap" ? _main.Hud.Minimap.GetGlobalRect().GetCenter() : OnScreen(spot), way == "a right click" ? MouseButton.Right : MouseButton.Left);
            Check(members().Count > 0 && _main.Input.Tool == Tool.None, $"{way} forms the company");
            if (way != "the minimap") Check(members().All(u => System.Numerics.Vector2.Distance(u.Slot, hq.Center) < 200), $"{way} gathers it beside the base");
        }
        Sim.Disband(1, Owners.Player);
        _main.Input.Select(0);
    }
}
