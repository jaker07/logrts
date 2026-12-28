using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Sim;
using Vec2 = System.Numerics.Vector2;

namespace LogRts.Game;

/// <summary>Steel truss bridges, built in code along the roads that cross water; a fallen one lies broken in the river. A pontoon is
/// floats and a narrow deck, one cell wide. Bridges on order show as a faint span that fills as they are built.</summary>
public partial class BridgesView : Node3D
{
    /// <summary>Half the deck's width: a little short of the decked cells vehicles can use.</summary>
    const float Half = 10.5f, Truss = 4;

    static readonly StandardMaterial3D Steel = new() { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.55f, Metallic = 0.45f };
    static readonly Color Girder = Color.FromHtml("#6E757C"), Rust = Color.FromHtml("#77584A"), Plate = Color.FromHtml("#4A4D50"), Pier = Color.FromHtml("#8E8A80");

    // A pontoon: dark floats with a pale deck of planks, so that it is told from a steel bridge from above.
    static readonly Color Float = Color.FromHtml("#6B7556"), Plank = Color.FromHtml("#B39B6B"), Curb = Color.FromHtml("#6E5B3D");
    static readonly StandardMaterial3D Planned = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(Color.FromHtml(Palette.Hazard), 0.3f),
    };
    static readonly StandardMaterial3D Laid = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(Color.FromHtml(Palette.Hazard), 0.8f),
    };

    readonly BattleSim _sim = null!;
    (int Roads, int Decks, int Down, int Works) _seen = (-1, -1, -1, -1);

    public BridgesView() { }
    public BridgesView(BattleSim sim) => _sim = sim;

    public void Refresh()
    {
        var map = _sim.Map;
        // Drawn as last seen: a span that falls out of sight looks whole until someone looks.
        int down = 0;
        foreach (var bridge in _sim.State.Bridges) down = down * 31 + (bridge.SeenDown ? 2 : 1);
        int works = 0;
        foreach (var work in _sim.State.BridgeWorks)
            if (work.Owner == Owners.Player) works = works * 31 + work.Id * 64 + (int)(work.Progress * 40);
        if (_seen == (_sim.KnownVersion, map.DeckVersion, down, works)) return;
        _seen = (_sim.KnownVersion, map.DeckVersion, down, works);
        foreach (var old in GetChildren()) { RemoveChild(old); old.QueueFree(); }
        foreach (var bridge in _sim.State.Bridges)
        {
            bool pontoon = bridge.Kind == BridgeKind.Pontoon;
            if (pontoon && !bridge.Known) continue;
            AddChild(new MeshInstance3D { Mesh = pontoon ? BuildPontoon(bridge) : Build(bridge), Name = $"Span_{bridge.Id}" });
        }
        foreach (var work in _sim.State.BridgeWorks)
            if (work.Owner == Owners.Player) ShowWork(work);
    }

    /// <summary>The whole span faintly, and as much of it from the start as is built in full color.</summary>
    void ShowWork(BridgeWork work)
    {
        var (a, b) = (_sim.Map.Center(work.Line[0]), _sim.Map.Center(work.Line[^1]));
        float width = work.Kind == BridgeKind.Pontoon ? 6 : Half * 2;
        void Slab(Vec2 to, float height, Material material, string name)
        {
            float length = Vec2.Distance(a, to);
            if (length < 0.5f) return;
            var mid = (a + to) / 2;
            AddChild(new MeshInstance3D
            {
                Name = name, Mesh = new BoxMesh { Size = new Vector3(length, height, width) }, MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(mid.X, MapState.DeckHeight - 0.3f, mid.Y), Rotation = new Vector3(0, -Mathf.Atan2(to.Y - a.Y, to.X - a.X), 0),
            });
        }
        Slab(b, 0.3f, Planned, $"Work_{work.Id}");
        Slab(Vec2.Lerp(a, b, work.Progress), 0.5f, Laid, $"Work_{work.Id}_built");
    }

    ArrayMesh BuildPontoon(Bridge bridge)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var (a, b) = (_sim.Map.Center(bridge.Line[0]), _sim.Map.Center(bridge.Line[^1]));
        Vector3 from = new(a.X, MapState.DeckHeight - 0.2f, a.Y), to = new(b.X, MapState.DeckHeight - 0.2f, b.Y);
        var along = (to - from).Normalized();
        var side = along.Cross(Vector3.Up).Normalized();
        float length = from.DistanceTo(to);
        Beam(st, from, to, 5, 0.4f, Plank);
        foreach (float s in new[] { -1f, 1f }) Beam(st, from + side * (s * 2.7f) + Vector3.Up * 0.35f, to + side * (s * 2.7f) + Vector3.Up * 0.35f, 0.5f, 0.5f, Curb);
        // Floats lie across under the deck, well out either side; the banks are dry, so they start a little in.
        for (float d = MapState.CellSize * 0.75f; d <= length - MapState.CellSize * 0.5f; d += 6)
        {
            var at = from + along * d - Vector3.Up * 0.3f;
            Beam(st, at - side * 6, at + side * 6, 3.4f, 1.2f, Float);
            foreach (float s in new[] { -1f, 1f }) Beam(st, at + side * (s * 6), at + side * (s * 7.2f), 1.8f, 0.8f, Float);
        }
        st.GenerateNormals();
        var mesh = st.Commit();
        mesh.SurfaceSetMaterial(0, Steel);
        return mesh;
    }

    ArrayMesh Build(Bridge bridge)
    {
        var map = _sim.Map;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // One the enemy has built shows only as far as the player has seen it.
        var spans = new HashSet<(int, int)>();
        foreach (int cell in bridge.Cells.Where(c => _sim.KnownRoad(c)))
        {
            int x = cell % map.Size, z = cell / map.Size;
            bool Road(int dx, int dz) => map.InBounds(x + dx, z + dz) && _sim.KnownRoad(map.Index(x + dx, z + dz));
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if ((dx == 0 && dz == 0) || !Road(dx, dz)) continue;
                    // A corner step is only part of the road where no square one covers it.
                    if (dx != 0 && dz != 0 && (Road(dx, 0) || Road(0, dz))) continue;
                    int other = map.Index(x + dx, z + dz);
                    spans.Add((Math.Min(cell, other), Math.Max(cell, other)));
                }
        }

        var middle = _sim.BridgeCenter(bridge);
        float broken = MathF.Max(9, _sim.BridgeLength(bridge) * MapState.CellSize * 0.28f);
        Vector3 At(int cell)
        {
            var p = map.Center(cell);
            return new Vector3(p.X, map.Deck[cell] != MapState.NoDeck ? MapState.DeckHeight : MathF.Max(map.HeightAt(p), 0) + 0.15f, p.Y);
        }

        foreach (var (a, b) in spans)
        {
            Vector3 from = At(a), to = At(b);
            var along = (to - from).Normalized();
            var side = along.Cross(Vector3.Up).Normalized();
            bool fallen = bridge.SeenDown && Vec2.Distance((map.Center(a) + map.Center(b)) / 2, middle) < broken;
            if (fallen)
            {
                // The deck has dropped and twisted; only stubs of girder stick out of the water.
                var rng = new Rng((ulong)(a * 31 + b));
                var drop = new Vector3(rng.Range(-2, 2), -MapState.DeckHeight - rng.Range(-0.3f, 0.9f), rng.Range(-2, 2));
                Beam(st, from + drop + Vector3.Up * rng.Range(-0.8f, 0.8f), to + drop - Vector3.Up * rng.Range(-0.2f, 1.2f), Half * 1.7f, 0.6f, Plate);
                foreach (float s in new[] { -1f, 1f })
                {
                    var foot = from.Lerp(to, rng.Range(0.1f, 0.9f)) + side * (s * Half * rng.Range(0.6f, 1.1f)) + drop;
                    Beam(st, foot, foot + new Vector3(rng.Range(-4, 4), rng.Range(0.8f, 3.5f), rng.Range(-4, 4)), 0.5f, 0.5f, Rust);
                }
                continue;
            }
            // Overlap a little so that bends don't gape.
            Beam(st, from - along * 0.6f - Vector3.Up * 0.2f, to + along * 0.6f - Vector3.Up * 0.2f, Half * 2, 0.6f, Plate);
            bool overWater = map.Deck[a] != MapState.NoDeck || map.Deck[b] != MapState.NoDeck;
            if (!overWater) continue;
            foreach (float s in new[] { -1f, 1f })
            {
                var edge = side * (s * Half);
                Vector3 low0 = from + edge, low1 = to + edge, high0 = low0 + Vector3.Up * Truss, high1 = low1 + Vector3.Up * Truss;
                var mid = (high0 + high1) / 2;
                Beam(st, low0, low1, 0.8f, 0.8f, Girder);
                Beam(st, high0, high1, 0.55f, 0.55f, Girder);
                Beam(st, low0, high0, 0.45f, 0.45f, Girder);
                Beam(st, low1, high1, 0.45f, 0.45f, Girder);
                Beam(st, low0, mid, 0.35f, 0.35f, Rust);
                Beam(st, mid, low1, 0.35f, 0.35f, Rust);
                // Cross girders under the deck.
                if (s > 0 && map.Deck[a] != MapState.NoDeck) Beam(st, from - edge - Vector3.Up * 1.1f, from + edge - Vector3.Up * 1.1f, 0.6f, 0.7f, Rust);
            }
        }

        foreach (int cell in bridge.Cells.Where(c => _sim.KnownRoad(c)))
        {
            var at = At(cell);
            var p = map.Center(cell);
            float bed = map.HeightAt(p) - 1;
            bool gone = bridge.SeenDown && Vec2.Distance(p, middle) < broken;
            float top = gone ? 0.6f : MapState.DeckHeight - 0.8f;
            Beam(st, new Vector3(at.X, bed, at.Z), new Vector3(at.X, top, at.Z), 3, 3, Pier);
        }

        st.GenerateNormals();
        var mesh = st.Commit();
        mesh.SurfaceSetMaterial(0, Steel);
        return mesh;
    }

    /// <summary>A box running from one point to another.</summary>
    static void Beam(SurfaceTool st, Vector3 a, Vector3 b, float width, float height, Color color)
    {
        var along = b - a;
        if (along.LengthSquared() < 0.01f) return;
        var forward = along.Normalized();
        var side = forward.Cross(Mathf.Abs(forward.Y) > 0.95f ? Vector3.Right : Vector3.Up).Normalized() * (width / 2);
        var up = side.Cross(forward).Normalized() * (height / 2);
        Vector3[] v = { a - side - up, a + side - up, a + side + up, a - side + up, b - side - up, b + side - up, b + side + up, b - side + up };
        foreach (var face in new[] { new[] { 0, 1, 2, 3 }, new[] { 5, 4, 7, 6 }, new[] { 4, 0, 3, 7 }, new[] { 1, 5, 6, 2 }, new[] { 3, 2, 6, 7 }, new[] { 4, 5, 1, 0 } })
            foreach (int k in new[] { 0, 1, 2, 0, 2, 3 })
            {
                st.SetSmoothGroup(uint.MaxValue);
                st.SetColor(color);
                st.AddVertex(v[face[k]]);
            }
    }
}
