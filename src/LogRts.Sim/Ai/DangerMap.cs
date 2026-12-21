using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>
/// Where it has been hurt (AI_OPPONENT.md, section 9): a coarse grid over the map. Every vehicle lost adds to the
/// square it was in and, half as much, to those round it; the figure halves every few minutes. Ways planned through
/// high squares cost more, so it stops walking into the same ambush, and scouts and convoys take care there. A raid
/// that went well leaves nothing behind, so it comes back.
/// Drawn from the losses the strategist keeps in the state, so it is saved with them and not on its own.
/// </summary>
public sealed class DangerMap
{
    readonly CommanderState _state;
    readonly SideView _view;
    float[] _grid = Array.Empty<float>();
    int _size;
    long _drawnAt = -1;
    int _losses = -1;

    public DangerMap(CommanderState state, SideView view)
    {
        _state = state;
        _view = view;
    }

    AiRules.DangerRules Rules => _view.Rules.Danger;

    /// <summary>The figure where a place is.</summary>
    public float At(Vector2 p)
    {
        Draw();
        int x = Math.Clamp((int)(p.X / Rules.Square), 0, _size - 1), z = Math.Clamp((int)(p.Y / Rules.Square), 0, _size - 1);
        return _grid[z * _size + x];
    }

    /// <summary>How much dearer than safe ground a place is to cross, for a way planned round danger.</summary>
    public float Cost(Vector2 p) => At(p) * Rules.WayCost;

    /// <summary>The most danger anywhere along a way.</summary>
    public float Along(IEnumerable<Vector2> way) => way.Select(At).DefaultIfEmpty().Max();

    void Draw()
    {
        if (_drawnAt == _view.Tick && _losses == _state.Losses.Count) return;
        _drawnAt = _view.Tick;
        _losses = _state.Losses.Count;
        _size = Math.Max(1, (int)MathF.Ceiling(_view.MapSize * _view.CellSize / Rules.Square));
        if (_grid.Length != _size * _size) _grid = new float[_size * _size];
        else Array.Clear(_grid);
        foreach (var loss in _state.Losses)
        {
            float figure = MathF.Max(loss.Strength, Rules.LeastLoss) * MathF.Pow(0.5f, _view.SecondsSince(loss.Tick) / Rules.HalfLifeSeconds);
            int cx = (int)(loss.At.X / Rules.Square), cz = (int)(loss.At.Y / Rules.Square);
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = cx + dx, z = cz + dz;
                    if ((uint)x >= (uint)_size || (uint)z >= (uint)_size) continue;
                    _grid[z * _size + x] += dx == 0 && dz == 0 ? figure : figure * Rules.Around;
                }
        }
    }
}
