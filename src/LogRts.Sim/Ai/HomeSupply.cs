namespace LogRts.Sim.Ai;

/// <summary>What home sends to one of the side's own entry points.</summary>
public readonly record struct HomeSupply(Building Entry, int Good, float PerMinute);
