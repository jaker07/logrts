using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>An enemy vehicle as the side last saw it. Live: it was in sight at the latest look.</summary>
public readonly record struct Contact(int Id, int Type, Vector2 Pos, float Health, long SeenAt, bool Live);
