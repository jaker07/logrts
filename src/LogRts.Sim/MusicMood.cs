using System;
using System.Collections.Generic;

namespace LogRts.Sim;

/// <summary>
/// How urgent the music should be, from 0 (calm, nothing has come near) to 1 (under heavy attack). It follows how often
/// the player's vehicles and buildings are hit: every hit adds to a tally that fades over <see cref="Window"/> seconds,
/// the mood rises quickly with that rate and falls back slowly, so the score does not flap with every volley.
/// Presentation only: the simulation never reads it.
/// </summary>
public sealed class MusicMood
{
    /// <summary>Seconds over which hits are remembered.</summary>
    public const double Window = 20;
    /// <summary>Hits per second at which the target mood is half way up.</summary>
    public const double HalfRate = 1.5;
    const double RiseSeconds = 3, FallSeconds = 25;
    /// <summary>A loss counts as this many hits.</summary>
    const double LossWeight = 4;

    double _tally;

    /// <summary>Hits per second, smoothed over the window.</summary>
    public double Rate => _tally / Window;
    /// <summary>What the rate asks for, before the smoothing.</summary>
    public double Target => Rate / (Rate + HalfRate);
    public double Level { get; private set; }

    public void Take(IReadOnlyList<BattleEvent> events)
    {
        foreach (var e in events)
        {
            if (e.Owner != Owners.Player) continue;
            if (e.Kind is BattleEventKind.UnitHit or BattleEventKind.BuildingHit) _tally += 1;
            else if (e.Kind is BattleEventKind.UnitDestroyed or BattleEventKind.BuildingDestroyed) _tally += LossWeight;
        }
    }

    /// <summary>Moves the mood on by this many seconds of battle.</summary>
    public void Advance(double seconds)
    {
        _tally *= Math.Exp(-seconds / Window);
        double target = Target;
        Level += (target - Level) * (1 - Math.Exp(-seconds / (target > Level ? RiseSeconds : FallSeconds)));
    }
}
