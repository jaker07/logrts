using Godot;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>Darkens what the player has never seen, and dims what they have seen but can't see now.</summary>
public partial class FogView : MeshInstance3D
{
    BattleSim _sim = null!;
    ImageTexture _texture = null!;
    byte[] _pixels = null!;
    int _seen = -1;

    public FogView() { }

    public FogView(BattleSim sim)
    {
        _sim = sim;
        _pixels = new byte[sim.Map.Size * sim.Map.Size];
        _texture = ImageTexture.CreateFromImage(Image());
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/fog.gdshader"), RenderPriority = -1 };
        material.SetShaderParameter("mask", _texture);
        material.SetShaderParameter("world_size", sim.Map.WorldSize);
        Mesh = new QuadMesh { Size = Vector2.One * 2 };
        MaterialOverride = material;
        CastShadow = ShadowCastingSetting.Off;
        // It covers the screen wherever the camera is, so it must never be culled.
        CustomAabb = new Aabb(Vector3.One * -100000, Vector3.One * 200000);
    }

    Image Image() => Godot.Image.CreateFromData(_sim.Map.Size, _sim.Map.Size, false, Godot.Image.Format.R8, _pixels);

    public void Refresh()
    {
        if (_seen == _sim.FogVersion) return;
        _seen = _sim.FogVersion;
        for (int i = 0; i < _pixels.Length; i++)
            _pixels[i] = _sim.CellInSight(i) ? (byte)255 : _sim.CellExplored(i) ? (byte)128 : (byte)0;
        _texture.Update(Image());
    }
}
