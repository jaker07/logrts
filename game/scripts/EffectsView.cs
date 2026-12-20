using System.Collections.Generic;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>Tracers, explosions and wrecks, and the sounds that go with them. Only for show: nothing here is saved.</summary>
public partial class EffectsView : Node3D
{
    enum Look : byte { Tracer, Flash, Fire, Smoke, Wreck }

    struct Effect
    {
        public Look Look;
        public Vector3 At;
        public Basis Basis;
        public float Size, Age, Life;
    }

    BattleSim _sim = null!;
    readonly List<Effect> _effects = new();
    InstanceBatch _streaks = null!, _balls = null!, _wrecks = null!;

    public EffectsView() { }

    public EffectsView(BattleSim sim)
    {
        _sim = sim;
        var glow = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/fx.gdshader") };
        _streaks = Batch(new BoxMesh { Size = Vector3.One, Material = glow });
        _balls = Batch(new SphereMesh { Radius = 1, Height = 2, RadialSegments = 10, Rings = 5, Material = glow });
        _wrecks = Batch(new MeshBuilder().Box(0, 0, 0, 1, 0.55f, 1, "#24211E").Box(0.1f, 0.5f, 0.1f, 0.55f, 0.3f, 0.4f, "#1A1816").Build(Models.Instanced));
    }

    InstanceBatch Batch(Mesh mesh)
    {
        var b = new InstanceBatch(mesh, _sim.Map.WorldSize, shadows: false);
        AddChild(b);
        return b;
    }

    /// <summary>Called after every simulation tick.</summary>
    public void Take(IReadOnlyList<BattleEvent> events)
    {
        foreach (var e in events)
        {
            // What happens out of sight isn't drawn; gunfire can still be heard.
            bool seen = _sim.InSight(e.Pos) || (e.Kind == BattleEventKind.Shot && _sim.InSight(e.To));
            if (!seen && e.Kind != BattleEventKind.Shot) continue;
            var at = UnitsView.Ground(_sim.Map, e.Pos);
            switch (e.Kind)
            {
                case BattleEventKind.Shot:
                {
                    var def = _sim.Data.Units[e.Type];
                    var weapon = def.Weapon!;
                    var muzzle = at + Vector3.Up * def.Size[1] * 0.8f * _sim.Data.Rules.VehicleScale;
                    var hit = UnitsView.Ground(_sim.Map, e.To) + Vector3.Up * 2;
                    float heavy = weapon.Damage >= 40 ? 1 : 0.45f, length = muzzle.DistanceTo(hit);
                    if (seen && length > 0.5f)
                    {
                        var along = Basis.LookingAt((hit - muzzle) / length, Vector3.Up);
                        Add(Look.Tracer, (muzzle + hit) / 2, along.ScaledLocal(new Vector3(0.7f * heavy, 0.7f * heavy, length)), 1, 0.14f);
                    }
                    if (_sim.InSight(e.Pos)) Add(Look.Flash, muzzle, Basis.Identity, 3 * heavy, 0.14f);
                    if (_sim.InSight(e.To)) Add(Look.Flash, hit, Basis.Identity, 2.5f * heavy, 0.22f);
                    if (weapon.Sound != "") AudioDirector.Current?.PlayAt(weapon.Sound, muzzle, weapon.SoundPitch);
                    break;
                }
                case BattleEventKind.DroneStrike:
                {
                    // Small and sharp, higher pitched than a vehicle blowing up.
                    Add(Look.Fire, at + Vector3.Up * 2, Basis.Identity, 5, 0.4f);
                    Add(Look.Smoke, at + Vector3.Up * 3, Basis.Identity, 3, 2);
                    AudioDirector.Current?.PlayAt("explosion", at, 1.7f);
                    break;
                }
                case BattleEventKind.UnitDestroyed:
                {
                    var size = _sim.Data.Units[e.Type].Size;
                    Explode(at, size[2]);
                    Add(Look.Wreck, at, new Basis(Vector3.Up, e.Heading).ScaledLocal(new Vector3(size[0], size[1], size[2] * 0.8f) * _sim.Data.Rules.VehicleScale), 1, 40);
                    break;
                }
                case BattleEventKind.BridgeDestroyed:
                    Explode(at, 26);
                    break;
                case BattleEventKind.BuildingDestroyed:
                {
                    var def = _sim.Data.Buildings[e.Type];
                    float w = def.Size[0] * MapState.CellSize, d = def.Size[1] * MapState.CellSize;
                    Explode(at, Mathf.Max(w, d));
                    Add(Look.Wreck, at, Basis.Identity.ScaledLocal(new Vector3(w, def.Height * 0.5f, d)), 1, 60);
                    break;
                }
            }
        }
    }

    void Explode(Vector3 at, float size)
    {
        Add(Look.Fire, at + Vector3.Up * 2, Basis.Identity, size * 0.8f, 0.7f);
        Add(Look.Smoke, at + Vector3.Up * 4, Basis.Identity, size * 0.6f, 4);
        AudioDirector.Current?.PlayAt("explosion", at);
    }

    void Add(Look look, Vector3 at, Basis basis, float size, float life) =>
        _effects.Add(new Effect { Look = look, At = at, Basis = basis, Size = size, Life = life });

    /// <param name="delta">Battle seconds since the last frame: zero while paused.</param>
    public void Draw(float delta)
    {
        _streaks.Begin();
        _balls.Begin();
        _wrecks.Begin();
        for (int i = _effects.Count - 1; i >= 0; i--)
        {
            var f = _effects[i];
            f.Age += delta;
            if (f.Age >= f.Life)
            {
                _effects[i] = _effects[^1];
                _effects.RemoveAt(_effects.Count - 1);
                continue;
            }
            _effects[i] = f;
            float t = f.Age / f.Life;
            switch (f.Look)
            {
                case Look.Tracer:
                    _streaks.Add(f.Basis, f.At, new Color(1, 0.93f, 0.72f, 1 - t * 0.6f));
                    break;
                case Look.Flash:
                    _balls.Add(Basis.Identity.Scaled(Vector3.One * f.Size * (0.6f + t * 0.4f)), f.At, new Color(1, 0.85f, 0.45f, 1 - t));
                    break;
                case Look.Fire:
                    _balls.Add(Basis.Identity.Scaled(Vector3.One * f.Size * (0.35f + t * 0.65f)), f.At, new Color(1, 0.55f - t * 0.3f, 0.12f, 1 - t * t));
                    break;
                case Look.Smoke:
                    _balls.Add(Basis.Identity.Scaled(Vector3.One * f.Size * (0.5f + t)), f.At + Vector3.Up * t * 14, new Color(0.04f, 0.04f, 0.045f, 0.6f * (1 - t)));
                    break;
                case Look.Wreck:
                    // Sinks away at the end of its life.
                    float sink = Mathf.Max(0, f.Age - (f.Life - 8)) / 8;
                    _wrecks.Add(f.Basis, f.At - Vector3.Up * sink * f.Basis.Y.Length(), default);
                    break;
            }
        }
        _streaks.End();
        _balls.End();
        _wrecks.End();
    }
}
