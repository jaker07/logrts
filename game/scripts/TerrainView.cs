using System;
using System.Linq;
using Godot;
using LogRts.Sim;
using Vec2 = System.Numerics.Vector2;

namespace LogRts.Game;

/// <summary>Draws the ground, water, roads and neutral scenery from the simulation's map.</summary>
public partial class TerrainView : Node3D
{
    static readonly string[] GroundColors = { "#6F7550", "#8C8459", "#7D6B52", "#4C5A3A", "#77736A", "#6E6A63", "#4F564F" }; // order of Ground

    BattleSim _sim = null!;
    MapState _map = null!;
    MeshInstance3D[] _chunks = null!;
    ShaderMaterial _material = null!;
    ImageTexture _groundTex = null!, _roadTex = null!;
    InstanceBatch _trees = null!;
    int _clearedForest = -1;
    int _roadVersion = -1, _queueVersion = -1, _buildingsVersion = -1;

    public TerrainView() { }

    public TerrainView(BattleSim sim)
    {
        _sim = sim;
        _map = sim.Map;
        _material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/terrain.gdshader") };
        _material.SetShaderParameter("world_size", _map.WorldSize);

        int side = _map.Size / MapState.ChunkCells;
        _chunks = new MeshInstance3D[side * side];
        for (int c = 0; c < _chunks.Length; c++)
        {
            _chunks[c] = new MeshInstance3D { Mesh = ChunkMesh(c) };
            AddChild(_chunks[c]);
        }
        _groundTex = ImageTexture.CreateFromImage(GroundImage());
        _roadTex = ImageTexture.CreateFromImage(RoadImage());
        _material.SetShaderParameter("ground_tex", _groundTex);
        _material.SetShaderParameter("road_tex", _roadTex);
        _map.DirtyChunks.Clear();

        AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = Vector2.One * _map.WorldSize },
            Position = new Vector3(_map.WorldSize / 2, MapState.WaterLevel, _map.WorldSize / 2),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.16f, 0.24f, 0.25f, 0.88f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.25f, MetallicSpecular = 0.4f,
            },
        });
        AddScenery();
    }

    public bool ShowGrid { set => _material.SetShaderParameter("show_grid", value); }

    public void Refresh()
    {
        if (_roadVersion != _map.RoadVersion || _buildingsVersion != _sim.BuildingsVersion) PlantTrees();
        if (_map.DirtyChunks.Count > 0)
        {
            foreach (int c in _map.DirtyChunks) _chunks[c].Mesh = ChunkMesh(c);
            _map.DirtyChunks.Clear();
            _groundTex.Update(GroundImage());
        }
        if (_roadVersion != _map.RoadVersion || _queueVersion != _sim.RoadQueueVersion)
        {
            _roadVersion = _map.RoadVersion;
            _queueVersion = _sim.RoadQueueVersion;
            _roadTex.Update(RoadImage());
        }
        if (_buildingsVersion != _sim.BuildingsVersion)
        {
            _buildingsVersion = _sim.BuildingsVersion;
            var rings = _sim.Hubs.Where(h => _sim.Stats.Buildings[h.Type].HubRadius > 0).Take(64)
                .Select(h => new Vector4(h.Center.X, h.Center.Y, _sim.Stats.Buildings[h.Type].HubRadius, 0)).ToArray();
            _material.SetShaderParameter("hub_count", rings.Length);
            _material.SetShaderParameter("hubs", rings.Concat(Enumerable.Repeat(Vector4.Zero, 64 - rings.Length)).ToArray());
        }
    }

    ArrayMesh ChunkMesh(int chunk)
    {
        const int n = MapState.ChunkCells;
        int side = _map.Size / n, x0 = chunk % side * n, z0 = chunk / side * n, w = _map.Size + 1;
        var vertices = new Vector3[(n + 1) * (n + 1)];
        var normals = new Vector3[vertices.Length];
        var indices = new int[n * n * 6];
        float H(int x, int z) => _map.Heights[Mathf.Clamp(z, 0, _map.Size) * w + Mathf.Clamp(x, 0, _map.Size)];
        for (int z = 0; z <= n; z++)
            for (int x = 0; x <= n; x++)
            {
                int gx = x0 + x, gz = z0 + z, i = z * (n + 1) + x;
                vertices[i] = new Vector3(gx * MapState.CellSize, H(gx, gz), gz * MapState.CellSize);
                normals[i] = new Vector3(H(gx - 1, gz) - H(gx + 1, gz), 2 * MapState.CellSize, H(gx, gz - 1) - H(gx, gz + 1)).Normalized();
            }
        int k = 0;
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int a = z * (n + 1) + x, b = a + 1, c = a + n + 1, d = c + 1;
                foreach (int i in new[] { a, b, c, b, d, c }) indices[k++] = i;
            }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, _material);
        return mesh;
    }

    Image GroundImage()
    {
        var palette = GroundColors.Select(c => Color.FromHtml(c)).ToArray();
        var bytes = new byte[_map.Size * _map.Size * 3];
        for (int i = 0; i < _map.GroundCells.Length; i++)
        {
            var c = palette[_map.GroundCells[i]];
            if (_map.DepositGood[i] != 0) c = c.Lerp(Color.FromHtml(_sim.Data.Goods[_map.DepositGood[i] - 1].Color), 0.75f);
            bytes[i * 3] = (byte)c.R8; bytes[i * 3 + 1] = (byte)c.G8; bytes[i * 3 + 2] = (byte)c.B8;
        }
        return Image.CreateFromData(_map.Size, _map.Size, false, Image.Format.Rgb8, bytes);
    }

    /// <summary>Road texels per map cell, half the width of a road, and how far either side of its edge the texture counts.</summary>
    const int RoadTexels = 4;
    const float RoadHalfWidth = 3.6f, EdgeRange = 3;

    /// <summary>
    /// Distance to the road's edge, one channel per kind (existing, built, planned): 0.5 is the edge, more is inside.
    /// The shader cuts at 0.5, so the edge stays sharp however close the camera is.
    /// </summary>
    Image RoadImage()
    {
        int side = _map.Size * RoadTexels;
        var bytes = new byte[side * side * 3];
        var queued = _sim.State.RoadQueue.ToHashSet();
        float texel = MapState.CellSize / RoadTexels;
        void Stamp(Vec2 a, Vec2 b, int channel)
        {
            float reach = RoadHalfWidth + EdgeRange;
            int x0 = Math.Max(0, (int)((Math.Min(a.X, b.X) - reach) / texel)), x1 = Math.Min(side - 1, (int)((Math.Max(a.X, b.X) + reach) / texel));
            int z0 = Math.Max(0, (int)((Math.Min(a.Y, b.Y) - reach) / texel)), z1 = Math.Min(side - 1, (int)((Math.Max(a.Y, b.Y) + reach) / texel));
            var along = b - a;
            float length2 = along.LengthSquared();
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    var p = new Vec2((x + 0.5f) * texel, (z + 0.5f) * texel);
                    float t = length2 < 1e-6f ? 0 : Math.Clamp(Vec2.Dot(p - a, along) / length2, 0, 1);
                    float value = 0.5f + (RoadHalfWidth - Vec2.Distance(p, a + along * t)) / (2 * EdgeRange);
                    byte v = (byte)(Math.Clamp(value, 0, 1) * 255);
                    int i = (z * side + x) * 3 + channel;
                    if (v > bytes[i]) bytes[i] = v;
                }
        }
        int Kind(int cell) => _map.RoadCells[cell] == 0 ? 2 : _map.RoadCells[cell] == (byte)RoadKind.Built ? 1 : 0;

        foreach (var run in RoadGeometry.Runs(_map.Size, i => _map.RoadCells[i] != 0 || queued.Contains(i)))
        {
            var line = RoadGeometry.Smooth(run.ConvertAll(_map.Center));
            if (line.Length == 1) Stamp(line[0], line[0], Kind(run[0]));
            // A stretch is planned if either end is, and otherwise the player's if either end is.
            for (int i = 1; i < line.Length; i++) Stamp(line[i - 1], line[i], Math.Max(Kind(run[i - 1]), Kind(run[i])));
        }
        return Image.CreateFromData(side, side, false, Image.Format.Rgb8, bytes);
    }

    /// <summary>Neutral buildings, rail tracks and trees: static, weathered and darker than anything the player owns.</summary>
    void AddScenery()
    {
        const float cell = MapState.CellSize;
        InstanceBatch Batch(Mesh mesh)
        {
            var b = new InstanceBatch(mesh, _map.WorldSize);
            AddChild(b);
            b.Begin();
            return b;
        }
        var houses = Batch(new MeshBuilder().Box(0, -0.1f, 0, 1, 1.1f, 1, "#66605A").Box(0, 1, 0, 0.9f, 0.06f, 0.9f, "#4C4744").Build(Models.Instanced));
        var factories = Batch(new MeshBuilder().Box(0, -0.1f, 0, 1, 1.0f, 1, "#5E5149").Box(-0.25f, 0.9f, 0, 0.22f, 0.14f, 0.96f, "#473F3B")
            .Box(0.05f, 0.9f, 0, 0.22f, 0.14f, 0.96f, "#473F3B").Box(0.35f, 0.9f, 0, 0.22f, 0.14f, 0.96f, "#473F3B").Build(Models.Instanced));
        var rails = Batch(new MeshBuilder().Box(0, 0, 0, 8, 0.25f, 4.5f, "#5A534B").Box(0, 0.25f, -0.9f, 8, 0.2f, 0.25f, "#3D3A38").Box(0, 0.25f, 0.9f, 8, 0.2f, 0.25f, "#3D3A38").Build(Models.Instanced));
        foreach (var s in _map.Neutrals)
        {
            var p = new System.Numerics.Vector2((s.X + s.W * 0.5f) * cell, (s.Z + s.H * 0.5f) * cell);
            var at = new Vector3(p.X, _map.HeightAt(p), p.Y);
            if (s.Kind == "rail") rails.Add(Basis.Identity, at, default);
            else (s.Kind == "factory" ? factories : houses).Add(Basis.FromScale(new Vector3(s.W * cell * 0.82f, s.Height, s.H * cell * 0.82f)), at, default);
        }

        _trees = Batch(new MeshBuilder().Cylinder(0, 0, 0, 0.35f, 0.3f, 1.6f, "#4A3F33", 5).Cylinder(0, 1.4f, 0, 2.3f, 0, 6, "#3F4D30", 6).Build(Models.Instanced));
        foreach (var b in new[] { houses, factories, rails }) b.End();
    }

    /// <summary>Trees on every forest cell that hasn't been built over. Only replanted when that set changes.</summary>
    void PlantTrees()
    {
        bool Cleared(int i) => _map.RoadCells[i] != 0 || _map.Occupant[i] != 0;
        int cleared = 0;
        for (int i = 0; i < _map.GroundCells.Length; i++)
            if (_map.GroundAt(i) == Ground.Forest && Cleared(i)) cleared++;
        if (cleared == _clearedForest) return;
        _clearedForest = cleared;
        _trees.Begin();
        for (int i = 0; i < _map.GroundCells.Length; i++)
        {
            if (_map.GroundAt(i) != Ground.Forest || Cleared(i)) continue;
            var rng = new Rng((ulong)i); // per cell, so the other trees stay put
            for (int k = 0; k < 2; k++)
            {
                var p = _map.Center(i) + new System.Numerics.Vector2(rng.Range(-3.6f, 3.6f), rng.Range(-3.6f, 3.6f));
                _trees.Add(Basis.FromScale(Vector3.One * rng.Range(0.8f, 1.5f)), new Vector3(p.X, _map.HeightAt(p), p.Y), default);
            }
        }
        _trees.End();
    }
}
