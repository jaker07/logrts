using LogRts.Sim;

namespace LogRts.SimTests;

// Stocks and prices: a stock is shown rounded down, and a price is payable the moment the stock reaches it.
public static partial class Tests
{
    public static void GoodsShownRoundedDownAndPayableAtTheSamePoint()
    {
        Check(StockMath.Shown(7.6f) == 7, "7.6 should read 7");
        Check(StockMath.Shown(7.9999f) == 8, "7.9999 should read 8");
        Check(StockMath.Shown(8f) == 8 && StockMath.Shown(0f) == 0, "whole amounts read as they are");
        Check(StockMath.Shown(-0.5f) == 0, "a negative stock reads 0");
        Check(StockMath.Covers(7.9999f, 8), "7.9999 should pay for 8");
        Check(!StockMath.Covers(7.9f, 8), "7.9 should not pay for 8");
        Check(StockMath.Left(8f, 8f) == 0, "paying the whole stock leaves 0");
        Check(StockMath.Left(7.9995f, 8f) == 0, "a stock within the tolerance never goes below zero");
        Check(StockMath.Left(10f, 3.5f) == 6.5f, "paying leaves what is left");
    }
}
