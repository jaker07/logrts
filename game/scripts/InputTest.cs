using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>
/// Plays through the controls with real input events and checks what they did. Run with --inputtest.
/// Each section starts its own battle, so any of them can run alone: --only=combat+companies.
/// With --inputtest=FOLDER it also saves screenshots there, and plays the extra steps that only exist to be looked at.
/// Rules that don't involve input or the interface belong in the headless simulation tests, not here.
///
/// Adding a check:
/// - Put it in the section that already has the battle it needs. Add a section only for a new area of the
///   interface: its own file and method that begins with Start(...), listed in Run() and in CLAUDE.md.
/// - A section must not depend on another having run.
/// - Wait with Until, which runs the battle fast; never loop on frames until something happens in the battle.
/// - Set state up through the simulation and use real input only for what is being tested.
/// - Steps that exist to be photographed go behind "if (Looking)", with no checks of their own.
/// - Remove a check once another test covers it.
/// </summary>
public sealed partial class InputTest
{
    /// <summary>How fast the battle runs while a step waits for something to happen in it.</summary>
    const float WaitSpeed = 8;

    readonly Main _main;
    readonly string _shots, _only;
    int _failed;

    public InputTest(Main main, string shots, string only) { _main = main; _shots = shots; _only = only; }

    /// <summary>Marks the events the test makes, so that they can be told from the real mouse and keyboard.</summary>
    public const int Device = 99;

    BattleSim Sim => _main.Sim;
    bool Looking => _shots != "";

    public async Task Run()
    {
        // Before anything else: whatever is played here must never reach the player's own saves.
        _main.SavePath = "user://inputtest.battle";
        _main.CampaignPath = "user://inputtest.campaign";
        _main.AutosavePath = "user://inputtest-auto.campaign";
        _main.ResultFolder = "user://test_results";
        _main.GuidePath = "user://inputtest-guide.cfg";
        (string Name, Func<Task> Play)[] sections =
        {
            ("controls", Controls), ("base", Base), ("combat", Combat), ("operation", Operation), ("engineers", Engineers), ("companies", Companies), ("campaign", CampaignMap),
        };
        var wanted = _only.Split(new[] { '+', ',' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (string name in wanted)
            Check(sections.Any(s => s.Name == name), $"'{name}' is a section ({string.Join(", ", sections.Select(s => s.Name))})");
        // Without a window (Godot's --headless) the view is tiny, and nothing can be clicked.
        if (DisplayServer.GetName() == "headless") _main.GetTree().Root.Size = new Vector2I(1920, 1080);
        // Whoever is at the PC may move the mouse meanwhile; a stray movement between a press and its release loses the click.
        _main.GetTree().Root.CallDeferred(Node.MethodName.AddChild, new OwnInputOnly());
        await Frames(30);
        foreach (var (name, play) in sections)
        {
            if (wanted.Length > 0 && !wanted.Contains(name)) continue;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try { await play(); }
            catch (Exception e) { _failed++; GD.Print($"FAIL  exception in {name}: {e}"); }
            GD.Print($"----  {name} took {clock.Elapsed.TotalSeconds:0} s");
        }
        GD.Print(_failed == 0 ? "Input test passed." : $"{_failed} input check(s) failed.");
        _main.GetTree().Quit(_failed == 0 ? 0 : 1);
    }

    /// <summary>A fresh battle, running at normal speed with the camera on the base.</summary>
    async Task Start(string setup)
    {
        _main.StartSetup(setup);
        _main.Paused = false;
        _main.Speed = 1;
        _main.Rig.Set(420, 0);
        await Frames(20);
    }

    void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "ok  " : "FAIL")}  {what}");
        if (!ok) _failed++;
    }

    void BarFits(string showing)
    {
        var bar = ((Control)_main.Hud.FindChild("Bar", true, false)).GetGlobalRect();
        Check(bar.Size.X <= Hud.BarWidth + 1 && bar.Size.Y <= Hud.BarHeight + 1, $"the bar keeps its size with {showing} in it ({bar.Size})");
    }

    Button? Named(string name) => ((Node?)_main.Start ?? (Node?)_main.Campaign ?? _main.Hud).FindChildren(name, "Button", true, false).OfType<Button>().FirstOrDefault(b => b.IsVisibleInTree());

    async Task ClickNamed(string name)
    {
        await Frames(15);
        if (Named(name) is not { } button) { Check(false, $"there is a visible button {name}"); return; }
        await Click(button.GetGlobalRect().GetCenter());
    }

    int Units(UnitMode mode) => Enumerable.Range(0, Sim.State.UnitCount).Count(i => Sim.State.Units[i].Mode == mode);

    Vector2 OnScreen(System.Numerics.Vector2 p) => _main.Rig.Camera.UnprojectPosition(UnitsView.Ground(Sim.Map, p));

    async Task Snap(string name)
    {
        if (_shots == "") return;
        await Frames(15); // let the panels catch up
        await _main.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        _main.GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_shots, name + ".png"));
    }

    /// <summary>Waits for something to happen in the battle, giving up after two minutes of real time.</summary>
    async Task Until(Func<bool> done)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        float speed = _main.Speed;
        _main.Speed = WaitSpeed;
        // A finished battle stands still, so nothing more will happen in it: say so instead of waiting.
        while (!done() && Sim.State.Outcome == BattleOutcome.None && clock.Elapsed.TotalSeconds < 60) await Frames(1);
        if (!done()) Check(false, Sim.State.Outcome != BattleOutcome.None ? $"the battle ended ({Sim.State.Outcome}) while a step was waiting"
            : "a step gave up waiting after a minute");
        _main.Speed = speed;
    }

    async Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await _main.ToSignal(_main.GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    async Task Move(Vector2 to, MouseButtonMask held = 0)
    {
        Godot.Input.ParseInputEvent(new InputEventMouseMotion { Device = Device, Position = to, GlobalPosition = to, ButtonMask = held });
        await Frames(2);
    }

    async Task Button(Vector2 at, MouseButton button, bool pressed)
    {
        Godot.Input.ParseInputEvent(new InputEventMouseButton { Device = Device, Position = at, GlobalPosition = at, ButtonIndex = button, Pressed = pressed });
        await Frames(2);
    }

    async Task Click(Vector2 at, MouseButton button = MouseButton.Left)
    {
        await Move(at);
        await Button(at, button, true);
        await Button(at, button, false);
    }

    async Task Drag(Vector2 from, Vector2 to)
    {
        await Move(from);
        await Button(from, MouseButton.Left, true);
        await Move((from + to) / 2, MouseButtonMask.Left);
        await Move(to, MouseButtonMask.Left);
        await Button(to, MouseButton.Left, false);
    }

    async Task MiddleDrag(Vector2 from, Vector2 to, bool shift = false)
    {
        await Button(from, MouseButton.Middle, true);
        Godot.Input.ParseInputEvent(new InputEventMouseMotion
        { Device = Device,
            Position = to, GlobalPosition = to, Relative = to - from, ButtonMask = MouseButtonMask.Middle, ShiftPressed = shift,
        });
        await Frames(2);
        await Button(to, MouseButton.Middle, false);
    }

    async Task Press(Key key, bool ctrl = false, bool shift = false)
    {
        foreach (bool pressed in new[] { true, false })
        {
            Godot.Input.ParseInputEvent(new InputEventKey { Device = Device, Keycode = key, PhysicalKeycode = key, Pressed = pressed, CtrlPressed = ctrl, ShiftPressed = shift });
            await Frames(2);
        }
    }

    /// <summary>The visible button whose first line is the text.</summary>
    Button? HudButton(string text) =>
        _main.Hud.FindChildren("*", "Button", true, false).OfType<Button>().FirstOrDefault(b => b.Text.Split('\n')[0] == text && b.IsVisibleInTree());

    async Task ClickButton(string text)
    {
        var button = HudButton(text);
        if (button == null) { Check(false, $"there is a visible '{text}' button"); return; }
        await Click(button.GetGlobalRect().GetCenter());
    }
}

/// <summary>Swallows input the test didn't make, before the interface or the game sees it.</summary>
public partial class OwnInputOnly : Node
{
    public override void _Input(InputEvent e)
    {
        if (e is InputEventMouse or InputEventKey && e.Device != InputTest.Device) GetViewport().SetInputAsHandled();
    }
}
