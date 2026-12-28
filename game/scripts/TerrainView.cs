using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;
using Vec2 = System.Numerics.Vector2;

namespace LogRts.Game;

/// <summary>Draws the ground, water, roads and neutral scenery from the simulation's map.</summary>
public partial class TerrainView : Node3D
{
    static readonly string[] GroundColors = { "#69704A", "#8A8158", "#77654E", "#475236", "#77736A", "#6E6A63", "#5A5A4C", "#A39A80" }; // order of Ground
    /// <summary>Which photo texture each kind of ground uses, and how many meters one tile covers. Water shows its bed.</summary>
    static readonly (string Name, float Meters)[] Layers =
    {
        ("grass", 14), ("dry_grass", 14), ("dirt", 12), ("forest_floor", 11), ("concrete", 16), ("rock", 18), ("bare_earth", 14), ("dirt", 9),
    };
    static Texture2DArray? _albedo, _normal;
    static Vector3[] _averages = Array.Empty<Vector3>();
    ImageTexture _typeTex = null!;

    BattleSim _sim = null!;
    MapState _map = null!;
    MeshInstance3D[] _chunks = null!;
    ShaderMaterial _material = null!;
    ImageTexture _groundTex = null!, _roadTex = null!;
    // The deposits the player knows of, as the ground was last painted with them.
    int _depositsKnown, _fogVersion = -1;
    InstanceBatch[] _trees = Array.Empty<InstanceBatch>();
    int _clearedForest = -1;
    /// <summary>Grass tufts, one batch per square of the map so that far ones can be left out.</summary>
    InstanceBatch[] _tufts = Array.Empty<InstanceBatch>();
    int[] _tuftsCleared = Array.Empty<int>();
    const int TuftCells = 24;
    BridgesView _bridges = null!;
    int _roadVersion = -1, _queueVersion = -1, _buildingsVersion = -1, _ringsVersion = -1;
    /// <summary>Cells under a building, as far as the player knows.</summary>
    bool[] _built = Array.Empty<bool>();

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
        _depositsKnown = sim.KnownDepositCells();
        _groundTex = ImageTexture.CreateFromImage(GroundImage());
        _roadTex = ImageTexture.CreateFromImage(RoadImage());
        _material.SetShaderParameter("ground_tex", _groundTex);
        _material.SetShaderParameter("road_tex", _roadTex);
        _typeTex = ImageTexture.CreateFromImage(TypeImage());
        _material.SetShaderParameter("type_tex", _typeTex);
        LoadLayers();
        _material.SetShaderParameter("albedo_tex", _albedo!);
        _material.SetShaderParameter("normal_tex", _normal!);
        _material.SetShaderParameter("layer_average", _averages);
        _material.SetShaderParameter("layer_meters", Layers.Select(l => l.Meters).ToArray());
        _material.SetShaderParameter("gravel_tex", TreeMeshes.Load("gravel_color.jpg"));
        _map.DirtyChunks.Clear();

        AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = Vector2.One * _map.WorldSize },
            Position = new Vector3(_map.WorldSize / 2, MapState.WaterLevel, _map.WorldSize / 2),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // Under the fog, which is drawn over everything with depth.
            MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/water.gdshader"), RenderPriority = -2 },
        });
        AddScenery();
        AddChild(_bridges = new BridgesView(sim));
    }

    public bool ShowGrid { set => _material.SetShaderParameter("show_grid", value); }

    public void Refresh()
    {
        _bridges.Refresh();
        PaintFoundDeposits();
        if (_roadVersion != _sim.KnownVersion || _buildingsVersion != _sim.BuildingsVersion)
        {
            MarkBuilt();
            PlantTrees();
            PlantGrass();
        }
        if (_map.DirtyChunks.Count > 0)
        {
            foreach (int c in _map.DirtyChunks) _chunks[c].Mesh = ChunkMesh(c);
            _map.DirtyChunks.Clear();
            _groundTex.Update(GroundImage());
            _typeTex.Update(TypeImage());
        }
        if (_roadVersion != _sim.KnownVersion || _queueVersion != _sim.RoadQueueVersion)
        {
            _roadVersion = _sim.KnownVersion;
            _queueVersion = _sim.RoadQueueVersion;
            _roadTex.Update(RoadImage());
        }
        if (_buildingsVersion != _sim.BuildingsVersion || _ringsVersion != _sim.KnownVersion)
        {
            _ringsVersion = _sim.KnownVersion;
            _buildingsVersion = _sim.BuildingsVersion;
            var rings = KnownBuildings.Where(h => h.Complete && _sim.StatsOf(h).HubRadius > 0).Take(64)
                .Select(h => new Vector4(h.Center.X, h.Center.Y, _sim.StatsOf(h).HubRadius, 0)).ToArray();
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
        GC.KeepAlive(arrays); // the engine still reads it when nothing here refers to it any more
        mesh.SurfaceSetMaterial(0, _material);
        return mesh;
    }

    /// <summary>Loads the textures once; every battle shares them.</summary>
    static void LoadLayers()
    {
        if (_albedo != null) return;
        Image Load(string name)
        {
            var image = GD.Load<Texture2D>($"res://assets/textures/{name}.jpg").GetImage();
            if (image.IsCompressed()) image.Decompress();
            image.Convert(Image.Format.Rgb8);
            if (image.GetWidth() != 1024 || image.GetHeight() != 1024) image.Resize(1024, 1024);
            image.GenerateMipmaps();
            return image;
        }
        var colors = new Godot.Collections.Array<Image>();
        var normals = new Godot.Collections.Array<Image>();
        _averages = new Vector3[Layers.Length];
        for (int i = 0; i < Layers.Length; i++)
        {
            var color = Load(Layers[i].Name + "_color");
            colors.Add(color);
            normals.Add(Load(Layers[i].Name + "_normal"));
            // The shader divides by the average, in linear light, so that only the texture's variation is left.
            var small = (Image)color.Duplicate();
            small.ClearMipmaps();
            small.Resize(64, 64, Image.Interpolation.Bilinear);
            var sum = Vector3.Zero;
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    var c = small.GetPixel(x, y).SrgbToLinear();
                    sum += new Vector3(c.R, c.G, c.B);
                }
            _averages[i] = sum / (64 * 64);
        }
        _albedo = new Texture2DArray();
        _albedo.CreateFromImages(colors);
        _normal = new Texture2DArray();
        _normal.CreateFromImages(normals);
    }

    /// <summary>Deposits show once their ground has been explored: only the two ground textures are made again, when more are.</summary>
    void PaintFoundDeposits()
    {
        if (_fogVersion == _sim.FogVersion) return;
        _fogVersion = _sim.FogVersion;
        int known = _sim.KnownDepositCells();
        if (known == _depositsKnown) return;
        _depositsKnown = known;
        _groundTex.Update(GroundImage());
        _typeTex.Update(TypeImage());
        System.Array.Fill(_tuftsCleared, -1);
        PlantGrass();
    }

    /// <summary>The ground as the player sees it: an unfound deposit looks like what is round it.</summary>
    byte[] SeenCells()
    {
        var cells = (byte[])_map.GroundCells.Clone();
        for (int i = 0; i < cells.Length; i++)
            if (_map.DepositGood[i] != 0) cells[i] = (byte)_sim.SeenGround(i);
        return cells;
    }

    Image TypeImage() => Image.CreateFromData(_map.Size, _map.Size, false, Image.Format.R8, SeenCells());

    Image GroundImage()
    {
        var palette = GroundColors.Select(c => Color.FromHtml(c)).ToArray();
        var bytes = new byte[_map.Size * _map.Size * 3];
        var cells = SeenCells();
        for (int i = 0; i < cells.Length; i++)
        {
            var c = palette[cells[i]];
            if (_sim.DepositKnown(i)) c = c.Lerp(Color.FromHtml(_sim.Data.Goods[_map.DepositGood[i] - 1].Color), 0.55f);
            bytes[i * 3] = (byte)c.R8; bytes[i * 3 + 1] = (byte)c.G8; bytes[i * 3 + 2] = (byte)c.B8;
        }
        return Image.CreateFromData(_map.Size, _map.Size, false, Image.Format.Rgb8, bytes);
    }

    /// <summary>Road texels per map cell, half the width of a road, and how far either side of its edge the texture counts.</summary>
    const int RoadTexels = 4;
    const float RoadHalfWidth = 4.4f, EdgeRange = 3;

    /// <summary>
    /// Distance to the road's edge, one channel per kind (existing, built, planned): 0.5 is the edge, more is inside.
    /// The shader cuts at 0.5, so the edge stays sharp however close the camera is.
    /// </summary>
    Image RoadImage()
    {
        int side = _map.Size * RoadTexels;
        var bytes = new byte[side * side * 3];
        var queued = _sim.PlannedRoad(Owners.Player);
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
        int Kind(int cell) => _sim.KnownRoadKind(cell) switch { RoadKind.None => 2, RoadKind.Built => 1, _ => 0 };

        foreach (var run in RoadGeometry.Runs(_map.Size, i => _sim.KnownRoad(i) || queued.Contains(i)))
        {
            var line = RoadGeometry.Smooth(run.ConvertAll(_map.Center));
            if (line.Length == 1) Stamp(line[0], line[0], Kind(run[0]));
            // A stretch is planned if either end is, and otherwise the player's if either end is.
            for (int i = 1; i < line.Length; i++)
                // Over water the bridge is the road.
                if (_map.Deck[run[i - 1]] == MapState.NoDeck || _map.Deck[run[i]] == MapState.NoDeck)
                    Stamp(line[i - 1], line[i], Math.Max(Kind(run[i - 1]), Kind(run[i])));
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
            if (s.Kind.StartsWith("railway")) continue; // one line, drawn below
            if (s.Kind == "rail") rails.Add(Basis.Identity, at, default);
            else (s.Kind == "factory" ? factories : houses).Add(Basis.FromScale(new Vector3(s.W * cell * 0.82f, s.Height, s.H * cell * 0.82f)), at, default);
        }

        // Stones in a ford, some of them just out of the water. Low enough to drive over.
        var stones = Batch(new MeshBuilder().Box(0, -0.5f, 0, 1, 1, 0.8f, "#A29C8D").Box(0.1f, -0.35f, 0.05f, 0.7f, 0.95f, 1.1f, "#8F897B").Build(Models.Instanced));
        for (int i = 0; i < _map.GroundCells.Length; i++)
        {
            if (_map.GroundAt(i) != Ground.Ford) continue;
            var rng = new Rng((ulong)i + 9_000_000);
            for (int k = rng.Int(3, 7); k > 0; k--)
            {
                var p = _map.Center(i) + new Vec2(rng.Range(-4f, 4f), rng.Range(-4f, 4f));
                float size = rng.Range(0.5f, 1.5f);
                var basis = new Basis(Vector3.Up, rng.Range(0, Mathf.Tau)) * new Basis(Vector3.Right, rng.Range(-0.35f, 0.35f)) * Basis.FromScale(new Vector3(size, size * 0.6f, size));
                stones.Add(basis, new Vector3(p.X, Mathf.Max(_map.HeightAt(p), MapState.WaterLevel - 0.3f) + size * 0.12f, p.Y), default);
            }
        }

        var trestles = Batch(new MeshBuilder().Box(0, -0.9f, 0, 1, 0.9f, 1, "#6E6A62").Box(0, -7, 0, 0.16f, 6.2f, 0.7f, "#57534D").Build(Models.Instanced));
        LayRailway(rails, trestles);

        ArrayMesh[] kinds =
        {
            TreeMeshes.Broadleaf(1, TreeMeshes.Maple, 2.9f, 4.8f), TreeMeshes.Broadleaf(2, TreeMeshes.Lime, 2.4f, 5.6f),
            TreeMeshes.Broadleaf(3, TreeMeshes.Oak, 3.4f, 4.6f), TreeMeshes.Conifer(4, 2.5f, 9.5f), TreeMeshes.Conifer(5, 2.0f, 8.0f),
            TreeMeshes.Bush(6, TreeMeshes.Shrub),
        };
        _trees = kinds.Select(Batch).ToArray();
        foreach (var b in new[] { houses, factories, rails, trestles, stones }.Concat(_trees)) b.End();
    }

    /// <summary>The region's rail line, one or two tracks along a smooth curve through its cells, on a trestle wherever the ground
    /// falls away or there is water.</summary>
    void LayRailway(InstanceBatch rails, InstanceBatch trestles)
    {
        var cells = _map.Neutrals.Where(s => s.Kind.StartsWith("railway")).ToDictionary(s => _map.Index(s.X, s.Z), s => s.Kind == "railway_double");
        foreach (var run in RoadGeometry.Runs(_map.Size, cells.ContainsKey))
        {
            var line = RoadGeometry.Smooth(run.ConvertAll(_map.Center));
            // A train climbs gently: the height is evened out along the line, and never under the ground.
            var heights = line.Select(p => Mathf.Max(_map.HeightAt(p), MapState.DeckHeight)).ToArray();
            for (int pass = 0; pass < 4; pass++)
                for (int i = 1; i < heights.Length - 1; i++)
                    heights[i] = Mathf.Max(_map.HeightAt(line[i]), (heights[i - 1] + heights[i] * 2 + heights[i + 1]) / 4);
            for (int i = 1; i < line.Length; i++)
            {
                Vector3 from = new(line[i - 1].X, heights[i - 1], line[i - 1].Y), to = new(line[i].X, heights[i], line[i].Y);
                float length = from.DistanceTo(to);
                if (length < 0.1f) continue;
                var along = (to - from) / length;
                var across = along.Cross(Vector3.Up).Normalized();
                var up = across.Cross(along);
                bool twin = cells[run[i]];
                var middle = (from + to) / 2;
                // A little longer than the stretch, so that no gap opens on the outside of a bend.
                var basis = new Basis(along * (length + 0.5f) / MapState.CellSize, up, across);
                foreach (float off in twin ? new[] { -2.6f, 2.6f } : new[] { 0f }) rails.Add(basis, middle + across * off, default);
                var under = new System.Numerics.Vector2(middle.X, middle.Z);
                if (middle.Y - _map.HeightAt(under) > 1.2f) trestles.Add(new Basis(along * (length + 0.2f), Vector3.Up, across * (twin ? 11 : 6)), middle, default);
            }
        }
    }

    /// <summary>The player's own buildings, and the enemy's as last seen.</summary>
    IEnumerable<Building> KnownBuildings => _sim.State.Buildings.Where(b => b.Owner == Owners.Player).Concat(_sim.State.Memories);

    void MarkBuilt()
    {
        _built = new bool[_map.Size * _map.Size];
        foreach (var b in KnownBuildings)
            for (int z = b.Z; z < b.Z + b.H; z++)
                for (int x = b.X; x < b.X + b.W; x++) _built[_map.Index(x, z)] = true;
    }

    /// <summary>Built or driven over, as far as the player knows: a clearing would give an unseen base away.</summary>
    bool Cleared(int cell) => _built[cell] || _sim.KnownRoad(cell);

    /// <summary>Long grass in drifts across open ground, gone where it has been built or driven over.</summary>
    void PlantGrass()
    {
        int side = (_map.Size + TuftCells - 1) / TuftCells;
        if (_tufts.Length == 0)
        {
            var mesh = TreeMeshes.Tuft();
            const float span = TuftCells * MapState.CellSize;
            _tufts = new InstanceBatch[side * side];
            _tuftsCleared = Enumerable.Repeat(-1, side * side).ToArray();
            for (int c = 0; c < _tufts.Length; c++)
                AddChild(_tufts[c] = new InstanceBatch(mesh, _map.WorldSize, shadows: false)
                {
                    CustomAabb = new Aabb(new Vector3(c % side * span, -10, c / side * span), new Vector3(span, 80, span)),
                    VisibilityRangeEnd = 750,
                });
        }
        bool Open(int i) => _sim.SeenGround(i) is Ground.Grass or Ground.DryGrass;
        for (int c = 0; c < _tufts.Length; c++)
        {
            int x0 = c % side * TuftCells, z0 = c / side * TuftCells;
            int x1 = Math.Min(x0 + TuftCells, _map.Size), z1 = Math.Min(z0 + TuftCells, _map.Size);
            int cleared = 0;
            for (int z = z0; z < z1; z++)
                for (int x = x0; x < x1; x++)
                    if (Cleared(_map.Index(x, z))) cleared++;
            if (cleared == _tuftsCleared[c]) continue;
            _tuftsCleared[c] = cleared;
            _tufts[c].Begin();
            for (int z = z0; z < z1; z++)
                for (int x = x0; x < x1; x++)
                {
                    int i = _map.Index(x, z);
                    if (!Open(i) || Cleared(i)) continue;
                    float drift = LogRts.Sim.Noise.Fbm(x / 5f, z / 5f, 977, 3);
                    if (drift < 0.52f) continue;
                    var rng = new Rng((ulong)i + 5_000_000);
                    for (int k = (int)((drift - 0.52f) * 24) + 1; k > 0; k--)
                    {
                        var p = _map.Center(i) + new System.Numerics.Vector2(rng.Range(-4f, 4f), rng.Range(-4f, 4f));
                        var basis = new Basis(Vector3.Up, rng.Range(0, Mathf.Tau)) * Basis.FromScale(Vector3.One * rng.Range(0.6f, 1.3f));
                        _tufts[c].Add(basis, new Vector3(p.X, _map.HeightAt(p) - 0.05f, p.Y), default);
                    }
                }
            _tufts[c].End();
        }
    }

    /// <summary>Trees on every wooded cell that hasn't been built over. Only replanted when that set changes.</summary>
    void PlantTrees()
    {
        int cleared = 0;
        for (int i = 0; i < _map.GroundCells.Length; i++)
            if (_map.GroundAt(i) == Ground.Forest && Cleared(i)) cleared++;
        if (cleared == _clearedForest) return;
        _clearedForest = cleared;
        foreach (var batch in _trees) batch.Begin();
        for (int i = 0; i < _map.GroundCells.Length; i++)
        {
            if (_map.GroundAt(i) != Ground.Forest || Cleared(i)) continue;
            var rng = new Rng((ulong)i); // per cell, so the other trees stay put
            // Stands of one sort of tree here and there, rather than an even mixture.
            bool dark = LogRts.Sim.Noise.Fbm(i % _map.Size / 9f, i / _map.Size / 9f, 4242, 2) > 0.57f;
            int count = rng.Chance(0.35f) ? 2 : 1;
            for (int k = 0; k <= count; k++)
            {
                bool bush = k == count;
                if (bush && !rng.Chance(0.45f)) continue;
                int kind = bush ? 5 : dark ? rng.Int(3, 5) : rng.Int(0, 3);
                var p = _map.Center(i) + new System.Numerics.Vector2(rng.Range(-4f, 4f), rng.Range(-4f, 4f));
                var basis = new Basis(Vector3.Up, rng.Range(0, Mathf.Tau))
                    * Basis.FromScale(new Vector3(1, rng.Range(0.85f, 1.2f), 1) * rng.Range(0.7f, 1.3f));
                _trees[kind].Add(basis, new Vector3(p.X, _map.HeightAt(p), p.Y), default);
            }
        }
        foreach (var batch in _trees) batch.End();
    }
}
