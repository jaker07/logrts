using System;
using Godot;

namespace LogRts.Game;

/// <summary>A MultiMesh that is refilled every frame. One draw call per mesh, however many instances.</summary>
public partial class InstanceBatch : MultiMeshInstance3D
{
    const int Stride = 16; // 3x4 transform + custom data (a color)
    float[] _buffer = Array.Empty<float>();
    int _count;

    public InstanceBatch() { }

    public InstanceBatch(Mesh mesh, float worldSize, bool shadows = true)
    {
        Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = mesh };
        // Instances are spread over the whole map, so culling the batch as a unit would be wrong or useless.
        CustomAabb = new Aabb(new Vector3(0, -50, 0), new Vector3(worldSize, 300, worldSize));
        CastShadow = shadows ? ShadowCastingSetting.On : ShadowCastingSetting.Off;
    }

    public void Begin() => _count = 0;

    public void Add(in Basis b, Vector3 o, Color custom)
    {
        if ((_count + 1) * Stride > _buffer.Length) Array.Resize(ref _buffer, Math.Max(64 * Stride, _buffer.Length * 2));
        var f = _buffer.AsSpan(_count++ * Stride, Stride);
        f[0] = b.X.X; f[1] = b.Y.X; f[2] = b.Z.X; f[3] = o.X;
        f[4] = b.X.Y; f[5] = b.Y.Y; f[6] = b.Z.Y; f[7] = o.Y;
        f[8] = b.X.Z; f[9] = b.Y.Z; f[10] = b.Z.Z; f[11] = o.Z;
        f[12] = custom.R; f[13] = custom.G; f[14] = custom.B; f[15] = custom.A;
    }

    public void End()
    {
        int capacity = _buffer.Length / Stride;
        if (Multimesh.InstanceCount != capacity) Multimesh.InstanceCount = capacity;
        Multimesh.VisibleInstanceCount = _count;
        if (_count > 0) RenderingServer.MultimeshSetBuffer(Multimesh.GetRid(), _buffer);
    }
}
