using System;

namespace LogRts.Sim;

/// <summary>
/// Stocks against prices, with a tiny tolerance for float error: a stock of 7.9999 reads 8 and pays for 8,
/// and a price is payable the moment the stock reaches it. A stock never goes below zero.
/// </summary>
public static class StockMath
{
    /// <summary>The error allowed in a comparison, in goods.</summary>
    public const float Tolerance = 0.001f;

    /// <summary>The whole amount a stock shows: rounded down, so that the figure "8" means that 8 can be paid.</summary>
    public static float Shown(float amount) => MathF.Max(0, MathF.Floor(amount + Tolerance));

    /// <summary>Whether a stock reaches a price.</summary>
    public static bool Covers(float stock, float price) => stock + Tolerance >= price;

    /// <summary>What a stock is left with after paying a price; never below zero.</summary>
    public static float Left(float stock, float price) => MathF.Max(0, stock - price);
}
