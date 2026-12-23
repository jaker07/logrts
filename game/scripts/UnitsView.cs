using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>Draws all units, blending between the last two simulation ticks.</summary>
public partial class UnitsView : Node3D
{
    BattleSim _sim = null!;
    TypeView[] _types = null!;
    InstanceBatch _cargo = null!, _rings = null!, _status = null!;
    Color[] _goodColors = null!;
    readonly Color _player = Palette.Player.SrgbToLinear(), _enemy = Palette.Enemy.SrgbToLinear();

    /// <summary>One unit type: a batch for every part at every level of detail. A gray box is one of each.</summary>
    sealed class TypeView
    {
        public (Transform3D Place, InstanceBatch[] Lods)[] Parts = null!;
        public Vector3 CargoOffset;
    }

    /// <summary>Camera distances in meters at which the middle and lowest detail take over.</summary>
    const float NearDetail = 230, FarDetail = 620;

    public UnitsView() { }

    public UnitsView(BattleSim sim)
    {
        _sim = sim;
        _types = sim.Data.Units.Select(View).ToArray();
        _goodColors = sim.Data.Goods.Select(g => Palette.Linear(g.Color)).ToArray();
        // The crate takes its color from the instance, through the same channel as team colors.
        _cargo = Batch(new MeshBuilder().Box(0, 1.65f, 1.5f, 2.9f, 1.9f, 3.2f, "#808080", 1).Box(0, 1.65f, 4.0f, 2.9f, 1.4f, 1.5f, "#808080", 1).Build(Models.Instanced), true);
        _rings = Batch(RingMesh(), false);
        _status = Batch(StatusMesh(), false);
    }

    /// <summary>Where the gray-box cargo crate is modeled: the middle of its underside.</summary>
    static readonly Vector3 CratePosition = new(0, 1.65f, 2.75f);

    TypeView View(UnitDef def)
    {
        if (ModelLibrary.Unit(def.VariantOf ?? def.Id) is not { } asset)
            return new TypeView { Parts = new[] { (Transform3D.Identity, new[] { Batch(Models.Unit(def), true) }) } };
        return new TypeView
        {
            Parts = asset.Parts.Select(p => (p.Place, p.Lods.Select((m, lod) => Batch(m, lod < 2)).ToArray())).ToArray(),
            CargoOffset = asset.Sockets.TryGetValue("cargo_0", out var socket) ? socket - CratePosition : Vector3.Zero,
        };
    }

    InstanceBatch Batch(Mesh mesh, bool shadows)
    {
        var b = new InstanceBatch(mesh, _sim.Map.WorldSize, shadows);
        AddChild(b);
        return b;
    }

    static ArrayMesh RingMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int sides = 28;
        for (int i = 0; i < sides; i++)
        {
            Vector3 At(int k, float r) => new(Mathf.Cos(Mathf.Tau * k / sides) * r, 0, Mathf.Sin(Mathf.Tau * k / sides) * r);
            foreach (var v in new[] { At(i, 0.86f), At(i, 1), At(i + 1, 1), At(i, 0.86f), At(i + 1, 1), At(i + 1, 0.86f) }) st.AddVertex(v);
        }
        var mesh = st.Commit();
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.85f, 0.95f, 1), CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        });
        return mesh;
    }

    static QuadMesh StatusMesh() => new()
    {
        Size = Vector2.One,
        Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/bar.gdshader"), RenderPriority = 1 },
    };

    /// <summary>Health under this share keeps its bar up, under the unit.</summary>
    const float KeptBelow = 0.5f;
    const ulong HurtMilliseconds = 1000;
    /// <summary>The health last seen for each unit and building, and when it last went down.</summary>
    readonly Dictionary<int, (float Health, ulong At)> _hurt = new();

    /// <summary>True for a second after damage. Ids are shared by units and buildings, so one table serves both.</summary>
    bool JustHurt(int id, float health, ulong now)
    {
        if (!_hurt.TryGetValue(id, out var seen)) seen = (1, 0);
        if (health < seen.Health - 1e-4f) seen = (health, now);
        else seen.Health = health;
        _hurt[id] = seen;
        return seen.At != 0 && now - seen.At < HurtMilliseconds;
    }

    /// <summary>A point on the ground at the side of something that is nearest the camera: below it on screen.</summary>
    static Vector3 UnderSide(Vector3 center, Vector3 camera, float radius)
    {
        var toward = new Vector3(camera.X - center.X, 0, camera.Z - center.Z);
        return toward.LengthSquared() < 0.01f ? center : center + toward.Normalized() * radius;
    }

    public static Vector3 Ground(MapState map, System.Numerics.Vector2 p) => new(p.X, map.SurfaceAt(p), p.Y);

    public System.Numerics.Vector2 DrawnPosition(int index, float blend) =>
        System.Numerics.Vector2.Lerp(_sim.State.Units[index].PrevPos, _sim.State.Units[index].Pos, blend);

    /// <summary>Vehicles are drawn larger than life, so that they can be told apart from the usual height.</summary>
    float Scale => _sim.Data.Rules.VehicleScale;

    public void Draw(float blend, HashSet<int> selected, Vector3 camera)
    {
        foreach (var t in _types) foreach (var (_, lods) in t.Parts) foreach (var batch in lods) batch.Begin();
        _cargo.Begin();
        _rings.Begin();
        _status.Begin();
        var map = _sim.Map;
        ulong now = Time.GetTicksMsec();
        for (int i = 0; i < _sim.State.UnitCount; i++)
        {
            ref var u = ref _sim.State.Units[i];
            if (u.Mode == UnitMode.Docked || !_sim.IsVisible(u)) continue;
            var p = System.Numerics.Vector2.Lerp(u.PrevPos, u.Pos, blend);
            float turn = u.Heading - u.PrevHeading;
            if (turn > MathF.PI) turn -= MathF.Tau; else if (turn < -MathF.PI) turn += MathF.Tau;
            float heading = u.PrevHeading + turn * blend;
            var at = Ground(map, p);
            // Tilt with the ground.
            float hx = map.HeightAt(p + new System.Numerics.Vector2(3, 0)), hz = map.HeightAt(p + new System.Numerics.Vector2(0, 3));
            // A bridge's deck is level, whatever the river bed does under it.
            var up = map.Deck[map.CellAt(p)] != MapState.NoDeck ? Vector3.Up : new Vector3(at.Y - hx, 3, at.Y - hz).Normalized();
            var forward = new Vector3(-Mathf.Sin(heading), 0, -Mathf.Cos(heading));
            var right = forward.Cross(up).Normalized();
            var basis = new Basis(right, up, right.Cross(up));
            var type = _types[u.Type];
            float away = camera.DistanceSquaredTo(at);
            int detail = away < NearDetail * NearDetail ? 0 : away < FarDetail * FarDetail ? 1 : 2;
            var big = basis.Scaled(Vector3.One * Scale);
            foreach (var (place, lods) in type.Parts)
                lods[Math.Min(detail, lods.Length - 1)].Add(big * place.Basis, at + big * place.Origin, u.Owner == Owners.Enemy ? _enemy : _player);
            if (u.Cargo > 0) _cargo.Add(big, at + big * type.CargoOffset, _goodColors[u.CargoGood]);
            if (selected.Contains(u.Id)) _rings.Add(basis.Scaled(Vector3.One * (_sim.StatsOf(u).Radius + 1.6f)), at + up * 0.5f, default);
            float top = _sim.Data.Units[u.Type].Size[1] * Scale + 2.5f;
            // Fuel and ammunition are only the player's to see.
            float fuel = u.Owner != Owners.Player ? 0 : _sim.ChargeLevel(u) is > 0 and var flat ? flat + 2 : _sim.FuelLevel(u);
            bool cut = u.Owner == Owners.Player && _sim.IsOutOfNetwork(u);
            float ammo = u.Owner == Owners.Player ? _sim.AmmoLevel(u) : 0;
            bool hurt = JustHurt(u.Id, u.Health, now);
            if (u.Health < KeptBelow)
                _status.Add(Basis.Identity, UnderSide(at, camera, _sim.StatsOf(u).Radius), new Color(u.Health, 0, 0, 2));
            if (fuel > 0 || ammo > 0 || cut || (hurt && u.Health >= KeptBelow))
                _status.Add(Basis.Identity, at + Vector3.Up * top, new Color(hurt && u.Health >= KeptBelow ? u.Health : -1, fuel, ammo, cut ? _sim.IsJammed(u) ? 5 : 1 : 0));
        }
        // Enemy vehicles out of sight stand where they were last seen.
        foreach (var ghost in _sim.State.Ghosts)
        {
            if (_sim.UnitIndex(ghost.Id) is >= 0 and var i && _sim.State.Units[i].Spotted) continue;
            var at = Ground(map, ghost.Pos);
            var basis = new Basis(Vector3.Up, ghost.Heading).Scaled(Vector3.One * Scale);
            var type = _types[ghost.Type];
            int detail = camera.DistanceSquaredTo(at) < NearDetail * NearDetail ? 0 : camera.DistanceSquaredTo(at) < FarDetail * FarDetail ? 1 : 2;
            foreach (var (place, lods) in type.Parts)
                lods[Math.Min(detail, lods.Length - 1)].Add(basis * place.Basis, at + basis * place.Origin, _enemy);
        }
        foreach (var b in _sim.State.Buildings)
        {
            if (b.Health >= 1 || !_sim.InSight(b)) continue;
            bool hurt = JustHurt(b.Id, b.Health, now);
            var at = Ground(map, b.Center);
            if (b.Health < KeptBelow) _status.Add(Basis.Identity, UnderSide(at, camera, b.W * MapState.CellSize * 0.5f), new Color(b.Health, 0, 0, 2));
            else if (hurt) _status.Add(Basis.Identity, at + Vector3.Up * (_sim.Def(b).Height + 3), new Color(b.Health, 0, 0, 0));
        }
        foreach (var bridge in _sim.State.Bridges)
        {
            if (bridge.Health >= 1 || bridge.Health <= 0 || !bridge.Cells.Exists(_sim.CellInSight)) continue;
            bool hurt = JustHurt(bridge.Id, bridge.Health, now);
            var at = Ground(map, _sim.BridgeCenter(bridge));
            // Standing: as for buildings. Going back up: always shown, so the repair's progress can be followed.
            if (bridge.Health < KeptBelow || bridge.Down) _status.Add(Basis.Identity, UnderSide(at, camera, 8), new Color(bridge.Health, 0, 0, 2));
            else if (hurt) _status.Add(Basis.Identity, at + Vector3.Up * 8, new Color(bridge.Health, 0, 0, 0));
        }
        foreach (var t in _types) foreach (var (_, lods) in t.Parts) foreach (var batch in lods) batch.End();
        _cargo.End();
        _rings.End();
        _status.End();
    }
}
