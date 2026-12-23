using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>The combat section and its steps. How the test works is in InputTest.cs.</summary>
public sealed partial class InputTest
{
    /// <summary>A row for each fight out of sight, made by hand so that none depends on how a battle goes.</summary>
    async Task FightRows()
    {
        await Start("skirmish");
        _main.Paused = true;
        float world = Sim.Map.WorldSize;
        System.Numerics.Vector2 west = new(world * 0.12f, world * 0.15f), east = new(world * 0.88f, world * 0.85f), middle = new(world * 0.5f, world * 0.5f);
        int tank = Sim.Data.Unit("main_battle_tank");
        BattleEvent Hit(System.Numerics.Vector2 at) => new(BattleEventKind.UnitHit, tank, Owners.Player, at);
        BattleEvent Shot(System.Numerics.Vector2 at) => new(BattleEventKind.Shot, tank, Owners.Player, at, at);
        async Task Look(System.Numerics.Vector2 at)
        {
            _main.Rig.LookAtPoint(new Vector2(at.X, at.Y));
            await Frames(20);
        }
        bool At(System.Numerics.Vector2 p) => new Vector2(_main.Rig.Focus.X, _main.Rig.Focus.Z).DistanceTo(new Vector2(p.X, p.Y)) < 5;
        void Wait(int ticks)
        {
            for (int t = 0; t < ticks; t++) Sim.Tick();
            _main.Alerts.Take(Array.Empty<BattleEvent>());
        }
        await Look(middle);
        _main.Alerts.Take(new[] { Hit(west), Shot(east) });
        _main.Alerts.Take(new[] { Hit(west), Shot(west), Shot(east) });
        Check(_main.Alerts.Fights.Count == 2 && _main.Alerts.Sounds.Count == 2, $"each fight sounds once ({_main.Alerts.Fights.Count} fights, {_main.Alerts.Sounds.Count} sounds)");
        await Frames(20);
        Check(Named("Fight0")?.Text.Contains("under attack") == true && Named("Fight1")?.Text.Contains("firing") == true,
            $"two fights give two rows ('{Named("Fight0")?.Text}', '{Named("Fight1")?.Text}')");
        float second = Named("Fight1")?.GlobalPosition.Y ?? 0;
        await Snap("fights");
        await Look(west);
        Check(Named("Fight0") == null && Named("Fight1")?.GlobalPosition.Y == second, "one on screen hides, and the other keeps its place");
        await Look(middle);
        Check(Named("Fight0") != null, "it comes back when the camera leaves");
        await ClickNamed("Fight1");
        Check(At(east), "a click on a row goes to its fight");
        await Look(middle);
        await Press(Key.J);
        bool first = At(west);
        await Frames(20);
        await Press(Key.J);
        Check(first ? At(east) : At(west), "J goes from one fight to the next");
        await Look(middle);
        Wait(150);
        _main.Alerts.Take(new[] { Shot(east) });
        Wait(60);
        await Frames(20);
        Check(Named("Fight0") == null && Named("Fight1") != null, "a fight is gone 20 seconds after its last shot");
        Wait(150);
        await Frames(20);
        Check(Named("Fight1") == null && _main.Alerts.Fights.Count == 0, "and so is the other");
        _main.Paused = false;
    }

    /// <summary>Attack-move and attack orders, in the skirmish.</summary>
    async Task Combat()
    {
        await FightRows();
        await WarfareOnScreen();
        await Start("skirmish");
        // The score: calm before any contact, urgent once the player is hit again and again.
        var music = MusicDirector.Current;
        Check(music != null && music.Weights[0] > 0.99f, $"before any contact only the calm music plays ({string.Join(", ", music?.Weights ?? Array.Empty<float>())})");
        var hit = new List<BattleEvent> { new(BattleEventKind.UnitHit, 0, Owners.Player, default) };
        for (int s = 0; s < 40; s++) { for (int k = 0; k < 6; k++) _main.Mood.Take(hit); _main.Mood.Advance(1); }
        await Frames(3);
        Check(music != null && music.Weights[0] < 0.01f && music.Weights[2] > 0.5f, $"under sustained attack the urgent music takes over ({string.Join(", ", music?.Weights ?? Array.Empty<float>())})");
        // The army could flatten the enemy depot and win before the checks are done, so make it last.
        foreach (var b in Sim.State.Buildings.Where(b => b.Owner == Owners.Enemy)) b.Health = 1000;
        var screen = _main.GetViewport().GetVisibleRect().Size;
        var enemies = Enumerable.Range(0, Sim.State.UnitCount).Where(i => Sim.State.Units[i].Owner == Owners.Enemy).Select(i => Sim.State.Units[i].Pos).ToList();
        var them = enemies.Aggregate(System.Numerics.Vector2.Zero, (a, b) => a + b) / enemies.Count;
        var home = Sim.Hubs[0].Center;
        var view = (home + them) / 2;
        _main.Rig.LookAtPoint(new Vector2(view.X, view.Y));
        _main.Rig.Set(850, 0);
        await Frames(5);
        await Drag(new Vector2(screen.X * 0.05f, screen.Y * 0.08f), new Vector2(screen.X * 0.95f, screen.Y * 0.95f));
        Check(_main.Input.Units.Count > 0, $"the army is selected ({_main.Input.Units.Count})");
        await Press(Key.F);
        Check(_main.Input.Tool == Tool.AttackMove, "F starts an attack-move");
        // Open ground just beside them: clicking on an enemy would order an attack instead.
        var away = System.Numerics.Vector2.Normalize(them - home);
        await Click(OnScreen(them + new System.Numerics.Vector2(-away.Y, away.X) * 110));
        Check(Enumerable.Range(0, Sim.State.UnitCount).Any(i => Sim.State.Units[i].Order == UnitOrder.AttackMove), "clicking sends them to fight");
        bool Spotted(int i) => Sim.State.Units[i].Owner == Owners.Enemy && Sim.State.Units[i].Spotted;
        await Until(() => Enumerable.Range(0, Sim.State.UnitCount).Any(Spotted));
        int foe = Enumerable.Range(0, Sim.State.UnitCount).FirstOrDefault(Spotted, -1);
        Check(foe >= 0, "an enemy comes into sight");
        if (foe < 0) return;
        await Press(Key.Space);
        _main.Rig.LookAtPoint(new Vector2(Sim.State.Units[foe].Pos.X, Sim.State.Units[foe].Pos.Y));
        await Frames(5);
        await Click(OnScreen(Sim.State.Units[foe].Pos), MouseButton.Right);
        Check(Enumerable.Range(0, Sim.State.UnitCount).Any(i => Sim.State.Units[i].Order == UnitOrder.Attack), "right-clicking an enemy orders an attack");
        Check(AudioDirector.Current?.LastLine.EndsWith("_attack") == true, $"and one of them answers it ('{AudioDirector.Current?.LastLine}')");
        await Press(Key.Space);

        if (Looking)
        {
            // Picture the thick of it: once the enemy has taken a few losses' worth of damage.
            float EnemyHealth() => Enumerable.Range(0, Sim.State.UnitCount).Where(i => Sim.State.Units[i].Owner == Owners.Enemy).Sum(i => Sim.State.Units[i].Health);
            long limit = Sim.State.Tick + 2400; // four minutes of battle
            await Until(() => Sim.State.Tick >= limit || EnemyHealth() <= 8);
            _main.Rig.LookAtPoint(new Vector2(them.X, them.Y));
            _main.Rig.Set(420, 0);
            await Snap("battle");
            // From high up: in sight, seen before and never seen.
            _main.Rig.Set(1000, 0);
            await Snap("fog");
        }
    }
}
