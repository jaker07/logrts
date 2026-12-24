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

    /// <summary>Whether a side knows of a deposit in a cell. Deposits are found by exploring the ground they are in; a side
    /// without fog knows them all. Everything a side is shown or told about deposits goes by this.</summary>
    public bool DepositKnown(int cell, int owner = Owners.Player) => Map.DepositGood[cell] != 0 && (!FullSide(owner) || CellExplored(cell, owner));

    /// <summary>How many deposit cells a side knows: it only goes up, and says when to look at them again.</summary>
    public int KnownDepositCells(int owner = Owners.Player)
    {
        int known = 0;
        foreach (int cell in DepositCells)
            if (DepositKnown(cell, owner)) known++;
        return known;
    }

    int[]? _plainGround;

    /// <summary>The ground as a side sees it. A deposit lies on bare earth, which would give away one that isn't known yet:
    /// such a cell looks like the nearest ground that has no deposit in it.</summary>
    public Ground SeenGround(int cell, int owner = Owners.Player)
    {
        if (Map.DepositGood[cell] == 0 || DepositKnown(cell, owner)) return Map.GroundAt(cell);
        if (_plainGround == null) { _plainGround = new int[Map.DepositGood.Length]; Array.Fill(_plainGround, -1); }
        if (_plainGround[cell] < 0) _plainGround[cell] = Math.Max(0, Map.Nearest(cell, 20, c => Map.DepositGood[c] == 0));
        return Map.GroundAt(_plainGround[cell]);
    }

    /// <summary>The deposit a cell belongs to, as far as the player knows it, or null.</summary>
    public DepositInfo? DepositAt(int cell)
    {
        if (!DepositKnown(cell)) return null;
        byte good = Map.DepositGood[cell];
        var cells = new List<int> { cell };
        var found = new HashSet<int> { cell };
        for (int k = 0; k < cells.Count; k++)
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = cells[k] % Map.Size + dx, z = cells[k] / Map.Size + dz;
                    if (Map.InBounds(x, z) && Map.DepositGood[Map.Index(x, z)] == good && DepositKnown(Map.Index(x, z)) && found.Add(Map.Index(x, z))) cells.Add(Map.Index(x, z));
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
