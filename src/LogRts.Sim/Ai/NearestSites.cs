using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>
/// A stand-in until task 3.4's BasePlanner: the nearest legal place to the headquarters, or to the wanted point,
/// that leaves a cell free round the other buildings. Mines go only inside a base's network, because nothing builds
/// a road to a remote one before task 3.6; from then on the planner may offer those too.
/// </summary>
public sealed class NearestSites : IBuildSites
{
    readonly SideView _view;

    public NearestSites(SideView view) => _view = view;

    public (int X, int Z)? Site(int type, Vector2? near)
    {
        var def = _view.Data.Buildings[type];
        var from = near ?? _view.Home;
        if (_view.BaseNear(from) is not { } home) return null;
        int w = def.Size[0], h = def.Size[1], n = _view.MapSize;
        string? deposit = def.Recipe == null ? null : _view.Data.Recipe(def.Recipe).Deposit;
        int good = deposit == null ? -1 : _view.Data.Good(deposit);
        // Another base has to keep its distance, so it is looked for farther out.
        int reach = (int)(_view.Stats.Buildings[home.Type].HubRadius * (def.Hub != null ? 2 : 1) / _view.CellSize);
        int cell = _view.Nearest(_view.CellAt(from), reach, i =>
        {
            int x = i % n, z = i / n, middleX = x + w / 2, middleZ = z + h / 2;
            // Its middle on the deposit, not just a corner.
            if (good >= 0 && (middleX >= n || middleZ >= n || _view.Deposit(middleZ * n + middleX) != good)) return false;
            if (def.Hub == null && _view.BaseCovering(new Vector2(x + w * 0.5f, z + h * 0.5f) * _view.CellSize) == null) return false;
            foreach (var b in _view.OwnBuildings)
                if (x <= b.X + b.W && b.X <= x + w && z <= b.Z + b.H && b.Z <= z + h) return false;
            return _view.Fits(type, x, z);
        });
        return cell < 0 ? null : (cell % n, cell / n);
    }
}
