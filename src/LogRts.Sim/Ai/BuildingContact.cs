using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>An enemy building as the side last saw it, which may be gone by now.</summary>
public readonly record struct BuildingContact(int Id, int Type, Vector2 Center, float Health, bool Complete, bool Live);
