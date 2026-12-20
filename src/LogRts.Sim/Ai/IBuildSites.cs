using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>Where to build. The quartermaster decides what; this, the place.</summary>
public interface IBuildSites
{
    /// <summary>The lowest corner of a place for it, or null if there is none. Whether it can be paid for doesn't
    /// matter: the quartermaster also asks to find out whether something could be built at all.</summary>
    (int X, int Z)? Site(int type, Vector2? near);
}
