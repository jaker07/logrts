using System.Numerics;

namespace LogRts.Sim;

/// <summary>One deposit as the player knows it.</summary>
/// <param name="Left">What is left in it, as last seen: digging out of sight doesn't show.</param>
/// <param name="InSight">All of it is in sight, so the figure is current.</param>
/// <param name="Base">The player's base that reaches it, if any.</param>
public sealed record DepositInfo(int Good, IReadOnlyList<int> Cells, Vector2 Center, float Left, bool InSight, Building? Base);

public sealed partial class BattleSim
{
    int[]? _depositCells;
    int[] DepositCells => _depositCells ??= Enumerable.Range(0, Map.DepositGood.Length).Where(i => Map.DepositGood[i] != 0).ToArray();

    /// <summary>The deposit a cell belongs to, or null.</summary>
    public DepositInfo? DepositAt(int cell)
    {
        byte good = Map.DepositGood[cell];
        if (good == 0) return null;
        var cells = new List<int> { cell };
        var found = new HashSet<int> { cell };
        for (int k = 0; k < cells.Count; k++)
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = cells[k] % Map.Size + dx, z = cells[k] / Map.Size + dz;
                    if (Map.InBounds(x, z) && Map.DepositGood[Map.Index(x, z)] == good && found.Add(Map.Index(x, z))) cells.Add(Map.Index(x, z));
                }
        cells.Sort(); // the same however it was come upon
        var known = State.Memory(Owners.Player).Deposits;
        var center = cells.Aggregate(Vector2.Zero, (sum, c) => sum + Map.Center(c)) / cells.Count;
        return new DepositInfo(good - 1, cells, center, cells.Sum(c => known.GetValueOrDefault(c, Map.DepositAmount[c])),
            cells.TrueForAll(c => CellInSight(c)), HubCovering(center, Owners.Player));
    }

    /// <summary>What a mine can still dig from under itself.</summary>
    public float ReservesUnder(Building mine)
    {
        int good = Data.Good(Data.Recipe(Def(mine).Recipe!).Deposit!) + 1;
        float left = 0;
        for (int z = mine.Z; z < mine.Z + mine.H; z++)
            for (int x = mine.X; x < mine.X + mine.W; x++)
                if (Map.DepositGood[Map.Index(x, z)] == good) left += Map.DepositAmount[Map.Index(x, z)];
        return left;
    }
}
