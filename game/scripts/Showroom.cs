using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>
/// The art review screen (.\run.ps1 --showroom). Each row is one asset: the gray box, then the generated model in
/// player and enemy colors, all from the game's default camera angle. A sound board plays every sound.
/// </summary>
public partial class Showroom : Node3D
{
    readonly GameData _data = null!;
    readonly Camera3D _camera = new() { Fov = 38, Near = 1, Far = 4000 };
    readonly List<(MeshInstance3D Mesh, AssetModel.Part Part)> _detailed = new();
    Vector3 _focus;
    float _distance = 200, _yaw;
    Label _status = null!;
    int _detail;

    public Showroom() { }
    public Showroom(GameData data) => _data = data;

    public void SetView(float x, float z, float distance, float yawDegrees)
    {
        _focus = new Vector3(x, 0, z);
        _distance = distance;
        _yaw = Mathf.DegToRad(yawDegrees);
        Place();
    }

    public override void _Ready()
    {
        AddChild(_camera);
        AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(2000, 2000) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("#77755F"), Roughness = 1 },
        });
        float z = 0, widest = 0;
        foreach (var (def, asset, building) in ModelLibrary.Entries)
        {
            var size = Footprint(def, building);
            float spacing = size.X + (building ? 12 : 8);
            z += size.Y / 2;
            for (int column = 0; column < 3; column++)
            {
                var node = column == 0 ? GrayBox(def, building) : Generated(def, building, column == 1 ? Owners.Player : Owners.Enemy);
                if (node == null) continue;
                node.Position = new Vector3((column - 1) * spacing, 0, z);
                AddChild(node);
            }
            bool present = (building ? ModelLibrary.Building(def, Owners.Player) : ModelLibrary.Unit(def)) != null;
            AddChild(new Label3D
            {
                Text = present ? asset : asset + " (not made yet)", Position = new Vector3(-spacing - size.X / 2 - 2, 1, z),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 32, OutlineSize = 8, PixelSize = 0.06f,
                HorizontalAlignment = HorizontalAlignment.Right,
            });
            widest = Mathf.Max(widest, spacing);
            z += size.Y / 2 + 6;
        }
        _focus = new Vector3(0, 0, z / 2);
        _distance = Mathf.Clamp(Mathf.Max(z * 1.35f, widest * 3), 80, 600);
        BuildPanel();
        SetDetail(0);
        Place();
    }

    Vector2 Footprint(string def, bool building)
    {
        if (building)
        {
            var cells = _data.Buildings[_data.Building(def)].Size;
            return new Vector2(cells[0], cells[1]) * MapState.CellSize;
        }
        var size = _data.Units[_data.Unit(def)].Size;
        return new Vector2(size[2], size[2]); // room to stand at an angle
    }

    Node3D GrayBox(string def, bool building)
    {
        if (building) return new MeshInstance3D { Mesh = Models.Building(_data.Buildings[_data.Building(def)], _data, Owners.Player) };
        var unit = _data.Units[_data.Unit(def)];
        var mesh = (ArrayMesh)Models.Unit(unit).Duplicate();
        var material = (ShaderMaterial)Models.Instanced.Duplicate();
        material.SetShaderParameter("instanced", false);
        material.SetShaderParameter("team_color", Palette.Player);
        mesh.SurfaceSetMaterial(0, material);
        return new MeshInstance3D { Mesh = mesh, RotationDegrees = new Vector3(0, 35, 0) };
    }

    Node3D? Generated(string def, bool building, int owner)
    {
        // Buildings carry their team color on the material, so units are loaded here the same way.
        var model = building ? ModelLibrary.Building(def, owner) : ModelLibrary.Unit(def);
        if (model == null) return null;
        var node = new Node3D { RotationDegrees = new Vector3(0, building ? 0 : 35, 0) };
        foreach (var part in model.Parts)
        {
            var mesh = new MeshInstance3D { Mesh = part.Lods[0], Transform = part.Place };
            if (!building)
            {
                var material = (ShaderMaterial)((ShaderMaterial)part.Lods[0].SurfaceGetMaterial(0)).Duplicate();
                material.SetShaderParameter("instanced", false);
                material.SetShaderParameter("team_color", Palette.Team(owner));
                mesh.MaterialOverride = material;
            }
            node.AddChild(mesh);
            _detailed.Add((mesh, part));
        }
        return node;
    }

    void SetDetail(int lod)
    {
        _detail = lod;
        foreach (var (mesh, part) in _detailed) mesh.Mesh = part.Lods[lod];
        _status.Text = $"Detail level {lod}. Keys 1-3 change it; WASD moves, Q/E turns, wheel zooms.";
    }

    void BuildPanel()
    {
        var layer = new CanvasLayer();
        AddChild(layer);
        _status = new Label { Position = new Vector2(14, 12) };
        _status.AddThemeColorOverride("font_outline_color", Colors.Black);
        _status.AddThemeConstantOverride("outline_size", 5);
        layer.AddChild(_status);

        var panel = new PanelContainer();
        layer.AddChild(panel);
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight, margin: 10);
        panel.GrowHorizontal = Control.GrowDirection.Begin;
        var column = new VBoxContainer();
        panel.AddChild(column);
        column.AddChild(new Label { Text = "Sounds (click to play; loops toggle)" });
        var grid = new GridContainer { Columns = 2 };
        column.AddChild(grid);
        foreach (var (id, def) in SoundBank.Defs)
        {
            var files = SoundBank.Files(id);
            var button = new Button
            {
                Text = files.Length == 0 ? $"{id} (no file)" : files.Length == 1 ? id : $"{id} ×{files.Length}",
                Disabled = files.Length == 0, ToggleMode = def.Loop, FocusMode = Control.FocusModeEnum.None,
            };
            var player = new AudioStreamPlayer { VolumeDb = def.Volume };
            AddChild(player);
            int next = 0;
            if (def.Loop)
                button.Toggled += on => { if (on) { player.Stream = files[0]; player.Play(); } else player.Stop(); };
            else
                // Step through the variations in order, so each one gets heard.
                button.Pressed += () => { player.Stream = files[next++ % files.Length]; player.PitchScale = SoundBank.PitchFor(def); player.Play(); };
            grid.AddChild(button);
        }
    }

    void Place()
    {
        var basis = new Basis(Vector3.Up, _yaw) * new Basis(Vector3.Right, -Mathf.DegToRad(55));
        _camera.Transform = new Transform3D(basis, _focus + basis.Z * _distance);
        _camera.MakeCurrent();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true } b)
        {
            if (b.ButtonIndex == MouseButton.WheelUp) _distance = Mathf.Max(20, _distance / 1.15f);
            if (b.ButtonIndex == MouseButton.WheelDown) _distance = Mathf.Min(800, _distance * 1.15f);
        }
        if (e is InputEventKey { Pressed: true, Echo: false } key && key.Keycode is >= Key.Key1 and <= Key.Key3)
            SetDetail((int)(key.Keycode - Key.Key1));
    }

    public override void _Process(double delta)
    {
        float Axis(Key minus, Key plus) => (Input.IsKeyPressed(plus) ? 1 : 0) - (Input.IsKeyPressed(minus) ? 1 : 0);
        _focus += new Basis(Vector3.Up, _yaw) * new Vector3(Axis(Key.A, Key.D), 0, Axis(Key.W, Key.S)) * _distance * 0.8f * (float)delta;
        _yaw += Axis(Key.E, Key.Q) * 1.6f * (float)delta;
        Place();
    }

    /// <summary>Draws each generated model alone against nothing, for the build buttons.</summary>
    public async Task RenderIcons(string folder)
    {
        DirAccess.MakeDirRecursiveAbsolute(folder);
        foreach (var (def, asset, building) in ModelLibrary.Entries)
        {
            var model = Generated(def, building, Owners.Player);
            if (model == null) continue;
            var view = new SubViewport { Size = new Vector2I(128, 128), TransparentBg = true, OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa4X };
            var size = Footprint(def, building);
            float span = Mathf.Max(size.X, size.Y);
            var camera = new Camera3D { Fov = 25, Far = 2000 };
            var basis = new Basis(Vector3.Right, -Mathf.DegToRad(40));
            camera.Transform = new Transform3D(basis, Vector3.Up * span * 0.12f + basis.Z * span * 2.5f);
            view.AddChild(camera);
            view.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-45, 35, 0), LightEnergy = 1.4f });
            view.AddChild(new WorldEnvironment
            {
                Environment = new Godot.Environment
                {
                    AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.72f, 0.8f, 0.9f),
                    AmbientLightEnergy = 0.6f, TonemapMode = Godot.Environment.ToneMapper.Agx,
                },
            });
            view.AddChild(model);
            AddChild(view);
            view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var path = $"{folder}/{asset}.png";
            GD.Print($"icon {path}: {view.GetTexture().GetImage().SavePng(path)}");
            view.QueueFree();
        }
    }
}
