using System;
using System.Numerics;
using System.Runtime.InteropServices;
using App1.Gpu.D3D11;
using AwAUI;

namespace App1.Gpu;

/// <summary>
/// Simple 3D example: a lit, rotating colored cube rendered with direct D3D11 on
/// AwAUI's own ID3D11Device (no ANGLE context, no second device, no CPU readback).
/// </summary>
public sealed class SpinningCubeControl : D3D11Control
{
    private const string VertexShaderHlsl = """
        cbuffer Constants
        {
            float4x4 WorldViewProj;
            float4x4 World;
        };

        struct VSInput
        {
            float3 Position : POSITION;
            float3 Normal   : NORMAL;
            float3 Color    : COLOR;
        };

        struct PSInput
        {
            float4 Position : SV_POSITION;
            float3 Normal   : NORMAL;
            float3 Color    : COLOR;
            float3 WorldPos : TEXCOORD0;
        };

        PSInput VSMain(VSInput input)
        {
            PSInput o;
            float4 wp = mul(float4(input.Position, 1.0), World);
            o.Position = mul(float4(input.Position, 1.0), WorldViewProj);
            o.Normal = normalize(mul(input.Normal, (float3x3)World));
            o.Color = input.Color;
            o.WorldPos = wp.xyz;
            return o;
        }

        float4 PSMain(PSInput input) : SV_TARGET
        {
            float3 n = normalize(input.Normal);
            float3 keyDir = normalize(float3(0.5, 0.8, 0.6));
            float3 fillDir = normalize(float3(-0.7, 0.2, -0.4));
            float3 bounceDir = normalize(float3(0.0, -1.0, 0.2));
            float3 viewDir = normalize(float3(0.0, 1.25, 4.2) - input.WorldPos);
            float3 halfVec = normalize(keyDir + viewDir);
            float key = max(dot(n, keyDir), 0.0);
            float fill = max(dot(n, fillDir), 0.0) * 0.35;
            float bounce = max(dot(n, bounceDir), 0.0) * 0.25;
            float spec = pow(max(dot(n, halfVec), 0.0), 32.0) * 0.35;
            float3 lit = input.Color * (0.30 + key * 0.85 + fill + bounce) + float3(1.0, 1.0, 1.0) * spec;
            return float4(saturate(lit), 1.0);
        }
        """;

    private IntPtr _vertexShader;
    private IntPtr _pixelShader;
    private IntPtr _inputLayout;
    private IntPtr _vertexBuffer;
    private IntPtr _indexBuffer;
    private IntPtr _constantBuffer;
    private int _indexCount;
    private double _lastElapsed;
    private float _rotationTime;

    public bool Paused { get; set; }
    public float Speed { get; set; } = 1f;

    public void ResetRotation() => _rotationTime = 0f;

    protected override void OnCreateResources(D3D11Context ctx)
    {
        _lastElapsed = 0;
        byte[] vs = D3D11Context.CompileShader(VertexShaderHlsl, "VSMain", "vs_4_0");
        byte[] ps = D3D11Context.CompileShader(VertexShaderHlsl, "PSMain", "ps_4_0");

        _vertexShader = ctx.CreateVertexShader(vs);
        _pixelShader = ctx.CreatePixelShader(ps);
        _inputLayout = ctx.CreateInputLayout(
        [
            new InputElement("POSITION", 0, Com.DXGI_FORMAT_R32G32B32_FLOAT, 0),
            new InputElement("NORMAL",   0, Com.DXGI_FORMAT_R32G32B32_FLOAT, 12),
            new InputElement("COLOR",    0, Com.DXGI_FORMAT_R32G32B32_FLOAT, 24)
        ], vs);

        float[] vertices = BuildCubeVertices();
        uint[] indices = BuildCubeIndices();
        _indexCount = indices.Length;

        _vertexBuffer = ctx.CreateBuffer<float>(vertices, Com.D3D11_BIND_VERTEX_BUFFER);
        _indexBuffer = ctx.CreateBuffer<uint>(indices, Com.D3D11_BIND_INDEX_BUFFER);
        _constantBuffer = ctx.CreateBuffer<byte>(new byte[128], Com.D3D11_BIND_CONSTANT_BUFFER);
    }

    protected override void OnDestroyResources()
    {
        _vertexShader = _pixelShader = _inputLayout = IntPtr.Zero;
        _vertexBuffer = _indexBuffer = _constantBuffer = IntPtr.Zero;
        // D3D11Context owns and releases all created resources on disposal.
    }

    protected override void OnDraw(D3D11Context ctx, PixelSize size, double elapsedSeconds)
    {
        float aspect = size.Height > 0 ? (float)size.Width / size.Height : 1f;
        var view = Matrix4x4.CreateLookAt(new Vector3(0f, 1.25f, 4.2f), Vector3.Zero, Vector3.UnitY);
        var proj = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 4f, aspect, 0.1f, 100f);

        if (!Paused)
            _rotationTime += (float)Math.Min(0.1, Math.Max(0, elapsedSeconds - _lastElapsed)) * Speed;
        _lastElapsed = elapsedSeconds;

        var world = Matrix4x4.CreateRotationY(_rotationTime * 0.75f) * Matrix4x4.CreateRotationX(_rotationTime * 0.45f);
        Span<Matrix4x4> constants = stackalloc Matrix4x4[2];
        // HLSL float4x4 is column-major: upload transposed System.Numerics matrices.
        constants[0] = Matrix4x4.Transpose(world * view * proj);
        constants[1] = Matrix4x4.Transpose(world);
        ctx.UpdateBuffer(_constantBuffer, MemoryMarshal.AsBytes(constants));

        ctx.SetShaders(_vertexShader, _pixelShader);
        ctx.SetInputLayout(_inputLayout);
        ctx.SetPrimitiveTopology(Com.D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        ctx.SetVertexBuffer(_vertexBuffer, 9 * sizeof(float));
        ctx.SetIndexBuffer(_indexBuffer);
        ctx.SetConstantBuffer(_constantBuffer);
        ctx.DrawIndexed(_indexCount);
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
