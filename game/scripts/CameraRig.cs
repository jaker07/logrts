using Godot;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>
/// RTS camera: pan with WASD, arrows, or Shift and middle drag; rotate and tilt with middle drag (or rotate with
/// Q/E); zoom with the wheel.
/// </summary>
public partial class CameraRig : Node3D
{
    const float MinDistance = 45, MaxDistance = 1500, Fov = 38;
    const float MinPitch = 25, MaxPitch = 88, TurnPerPixel = 0.3f, TiltPerPixel = 0.2f; // degrees

    MapState _map = null!;
    Vector3 _focus;
    float _distance = 330, _targetDistance = 330, _yaw;
    float _tilt; // degrees the player has added to the usual pitch

    public Camera3D Camera { get; } = new() { Fov = Fov, Near = 1, Far = 5000 };

    /// <summary>Whether something else is using the wheel just now.</summary>
    public System.Func<bool> WheelTaken { get; set; } = () => false;

    public CameraRig() { }

    public CameraRig(MapState map, Vector2 focus)
    {
        _map = map;
        AddChild(Camera);
        LookAtPoint(focus);
        Place();
    }

    public Vector3 Focus => _focus;
    public float Distance => _distance;
    public float Yaw => _yaw;
    /// <summary>How steeply the camera looks down, in degrees.</summary>
    public float Pitch => Mathf.Clamp(UsualPitch + _tilt, MinPitch, MaxPitch);

    // 55 degrees at working heights, steeper toward the strategic view.
    float UsualPitch => Mathf.Lerp(55, 72, Mathf.SmoothStep(500, MaxDistance, _distance));

    public void LookAtPoint(Vector2 p) => _focus = new Vector3(p.X, 0, p.Y);

    public void Set(float distance, float yawDegrees)
    {
        _distance = _targetDistance = Mathf.Clamp(distance, MinDistance, MaxDistance);
        _yaw = Mathf.DegToRad(yawDegrees);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true } b && !WheelTaken())
        {
            if (b.ButtonIndex == MouseButton.WheelUp) _targetDistance = Mathf.Max(MinDistance, _targetDistance / 1.15f);
            if (b.ButtonIndex == MouseButton.WheelDown) _targetDistance = Mathf.Min(MaxDistance, _targetDistance * 1.15f);
        }
        if (e is InputEventMouseMotion m && (m.ButtonMask & MouseButtonMask.Middle) != 0)
        {
            if (m.ShiftPressed)
            {
                float perPixel = 2 * _distance * Mathf.Tan(Mathf.DegToRad(Fov / 2)) / GetViewport().GetVisibleRect().Size.Y;
                Pan(new Vector2(-m.Relative.X, -m.Relative.Y / 0.8f) * perPixel);
                return;
            }
            // Drag sideways to turn, down to look from higher up. Kept within limits, so it never has to be unwound.
            _yaw -= Mathf.DegToRad(m.Relative.X * TurnPerPixel);
            _tilt = Mathf.Clamp(Pitch + m.Relative.Y * TiltPerPixel, MinPitch, MaxPitch) - UsualPitch;
        }
    }

    void Pan(Vector2 d) => _focus += new Basis(Vector3.Up, _yaw) * new Vector3(d.X, 0, d.Y);

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (GetViewport().GuiGetFocusOwner() == null && !Input.IsKeyPressed(Key.Ctrl))
        {
            float Axis(Key minus, Key plus, Key minus2, Key plus2) =>
                (Input.IsKeyPressed(plus) || Input.IsKeyPressed(plus2) ? 1 : 0) - (Input.IsKeyPressed(minus) || Input.IsKeyPressed(minus2) ? 1 : 0);
            Pan(new Vector2(Axis(Key.A, Key.D, Key.Left, Key.Right), Axis(Key.W, Key.S, Key.Up, Key.Down)).LimitLength() * _distance * 0.9f * dt);
            _yaw += Axis(Key.E, Key.Q, Key.None, Key.None) * 1.6f * dt;
        }
        _distance = Mathf.Lerp(_distance, _targetDistance, 1 - Mathf.Exp(-12 * dt));
        Place();
    }

    void Place()
    {
        _focus = new Vector3(Mathf.Clamp(_focus.X, 0, _map.WorldSize), 0, Mathf.Clamp(_focus.Z, 0, _map.WorldSize));
        float ground = Mathf.Max(0, _map.HeightAt(new System.Numerics.Vector2(_focus.X, _focus.Z)));
        var basis = new Basis(Vector3.Up, _yaw) * new Basis(Vector3.Right, -Mathf.DegToRad(Pitch));
        var at = _focus + Vector3.Up * ground + basis.Z * _distance;
        // A low view from close in could otherwise end up inside a hill behind the focus.
        at.Y = Mathf.Max(at.Y, _map.HeightAt(new System.Numerics.Vector2(at.X, at.Z)) + 8);
        Camera.Transform = new Transform3D(basis, at);
    }

    /// <summary>The map point under a screen position, or null when it's off the map.</summary>
    public System.Numerics.Vector2? MapPoint(Vector2 screen)
    {
        Vector3 from = Camera.ProjectRayOrigin(screen), dir = Camera.ProjectRayNormal(screen);
        if (dir.Y >= -0.01f) return null;
        float Above(float t) { var p = from + dir * t; return p.Y - _map.SurfaceAt(new System.Numerics.Vector2(p.X, p.Z)); }
        // Step down from above the highest hills, then narrow in on the crossing.
        float lo = Mathf.Max(0, (from.Y - 80) / -dir.Y), hi = lo, end = (from.Y + 10) / -dir.Y;
        while (hi < end && Above(hi) > 0) { lo = hi; hi += 4; }
        for (int i = 0; i < 12; i++)
        {
            float mid = (lo + hi) / 2;
            if (Above(mid) > 0) lo = mid; else hi = mid;
        }
        var hit = from + dir * hi;
        return hit.X < 0 || hit.Z < 0 || hit.X >= _map.WorldSize || hit.Z >= _map.WorldSize ? null : new System.Numerics.Vector2(hit.X, hit.Z);
    }
}
