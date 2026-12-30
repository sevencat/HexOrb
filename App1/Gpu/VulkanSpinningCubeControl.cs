using System;
using System.Numerics;
using App1.Gpu.Vulkan;
using AwAUI;

namespace App1.Gpu;

/// <summary>
/// Native Vulkan example: a lit, rotating colored cube drawn with GLSL 450 shaders
/// (precompiled to SPIR-V) into the shared D3D11 texture composited by AwAUI.
/// </summary>
public sealed class VulkanSpinningCubeControl : VulkanControl
{
    private double _lastElapsed;
    private float _rotationTime;

    public bool Paused { get; set; }
    public float Speed { get; set; } = 1f;

    public void ResetRotation() => _rotationTime = 0f;

    protected override void OnCreateResources(VulkanContext context)
    {
        _lastElapsed = 0;
        context.InitializePipeline(CubeSpirv.VertexShader, CubeSpirv.FragmentShader,
            BuildCubeVertices(), BuildCubeIndices());
    }

    protected override void OnDraw(VulkanContext context, PixelSize size, double elapsedSeconds)
    {
        float aspect = size.Height > 0 ? (float)size.Width / size.Height : 1f;
        var view = Matrix4x4.CreateLookAt(new Vector3(0f, 1.25f, 4.2f), Vector3.Zero, Vector3.UnitY);
        var proj = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 4f, aspect, 0.1f, 100f);

        if (!Paused)
            _rotationTime += (float)Math.Min(0.1, Math.Max(0, elapsedSeconds - _lastElapsed)) * Speed;
        _lastElapsed = elapsedSeconds;

        var world = Matrix4x4.CreateRotationY(_rotationTime * 0.75f) * Matrix4x4.CreateRotationX(_rotationTime * 0.45f);
        context.RenderCube(world * view * proj, world);
    }

    private static float[] BuildCubeVertices()
    {
        var faces = new (Vector3 Normal, Vector3 Color, Vector3[] Corners)[]
        {
            (new Vector3(0, 0, 1),  new Vector3(0.95f, 0.32f, 0.36f),
                [new Vector3(-1,-1, 1), new Vector3( 1,-1, 1), new Vector3( 1, 1, 1), new Vector3(-1, 1, 1)]),
            (new Vector3(0, 0,-1),  new Vector3(0.30f, 0.72f, 0.95f),
                [new Vector3( 1,-1,-1), new Vector3(-1,-1,-1), new Vector3(-1, 1,-1), new Vector3( 1, 1,-1)]),
            (new Vector3(1, 0, 0),  new Vector3(0.36f, 0.88f, 0.55f),
                [new Vector3( 1,-1, 1), new Vector3( 1,-1,-1), new Vector3( 1, 1,-1), new Vector3( 1, 1, 1)]),
            (new Vector3(-1,0, 0),  new Vector3(0.98f, 0.78f, 0.28f),
                [new Vector3(-1,-1,-1), new Vector3(-1,-1, 1), new Vector3(-1, 1, 1), new Vector3(-1, 1,-1)]),
            (new Vector3(0, 1, 0),  new Vector3(0.72f, 0.55f, 0.98f),
                [new Vector3(-1, 1, 1), new Vector3( 1, 1, 1), new Vector3( 1, 1,-1), new Vector3(-1, 1,-1)]),
            (new Vector3(0,-1, 0),  new Vector3(0.32f, 0.90f, 0.90f),
                [new Vector3(-1,-1,-1), new Vector3( 1,-1,-1), new Vector3( 1,-1, 1), new Vector3(-1,-1, 1)])
        };

        var vertices = new float[faces.Length * 4 * 9];
        int k = 0;
        foreach (var face in faces)
        {
            foreach (var p in face.Corners)
            {
                vertices[k++] = p.X; vertices[k++] = p.Y; vertices[k++] = p.Z;
                vertices[k++] = face.Normal.X; vertices[k++] = face.Normal.Y; vertices[k++] = face.Normal.Z;
                vertices[k++] = face.Color.X; vertices[k++] = face.Color.Y; vertices[k++] = face.Color.Z;
            }
        }
        return vertices;
    }

    private static uint[] BuildCubeIndices()
    {
        var indices = new uint[36];
        for (int face = 0; face < 6; face++)
        {
            uint b = (uint)(face * 4);
            int i = face * 6;
            indices[i] = b; indices[i + 1] = b + 1; indices[i + 2] = b + 2;
            indices[i + 3] = b; indices[i + 4] = b + 2; indices[i + 5] = b + 3;
        }
        return indices;
    }
}
