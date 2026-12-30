using System;
using System.Numerics;
using App1.Gpu.Angle;
using AwAUI;

namespace App1.Gpu;

/// <summary>
/// GLES example rendered through ANGLE (EGL + OpenGL ES 2 on D3D11): a lit, rotating
/// colored cube drawn into a shared D3D11 texture composited by AwAUI.
/// </summary>
public sealed class AngleSpinningCubeControl : AngleControl
{
    private const string VertexShaderSource = """
        attribute vec3 aPosition;
        attribute vec3 aNormal;
        attribute vec3 aColor;

        uniform mat4 uWorldViewProj;
        uniform mat4 uWorld;

        varying vec3 vNormal;
        varying vec3 vColor;
        varying vec3 vWorldPos;

        void main()
        {
            vec4 worldPos = uWorld * vec4(aPosition, 1.0);
            gl_Position = uWorldViewProj * vec4(aPosition, 1.0);
            vNormal = mat3(uWorld) * aNormal;
            vColor = aColor;
            vWorldPos = worldPos.xyz;
        }
        """;

    private const string FragmentShaderSource = """
        precision mediump float;

        varying vec3 vNormal;
        varying vec3 vColor;
        varying vec3 vWorldPos;

        void main()
        {
            vec3 n = normalize(vNormal);
            vec3 keyDir = normalize(vec3(0.5, 0.8, 0.6));
            vec3 fillDir = normalize(vec3(-0.7, 0.2, -0.4));
            vec3 bounceDir = normalize(vec3(0.0, -1.0, 0.2));
            vec3 viewDir = normalize(vec3(0.0, 1.25, 4.2) - vWorldPos);
            vec3 halfVec = normalize(keyDir + viewDir);
            float key = max(dot(n, keyDir), 0.0);
            float fill = max(dot(n, fillDir), 0.0) * 0.35;
            float bounce = max(dot(n, bounceDir), 0.0) * 0.25;
            float spec = pow(max(dot(n, halfVec), 0.0), 32.0) * 0.35;
            vec3 lit = vColor * (0.30 + key * 0.85 + fill + bounce) + vec3(1.0) * spec;
            gl_FragColor = vec4(clamp(lit, 0.0, 1.0), 1.0);
        }
        """;

    private uint _program;
    private uint _vertexBuffer;
    private uint _indexBuffer;
    private int _worldViewProjLocation;
    private int _worldLocation;
    private int _indexCount;
    private double _lastElapsed;
    private float _rotationTime;

    public bool Paused { get; set; }
    public float Speed { get; set; } = 1f;

    public void ResetRotation() => _rotationTime = 0f;

    protected override void OnCreateResources(AngleContext context)
    {
        _lastElapsed = 0;

        uint vertexShader = Gles.BuildShader(Gles.VERTEX_SHADER, VertexShaderSource);
        try
        {
            uint fragmentShader = Gles.BuildShader(Gles.FRAGMENT_SHADER, FragmentShaderSource);
            try
            {
                _program = Gles.BuildProgram(vertexShader, fragmentShader,
                    (0u, "aPosition"), (1u, "aNormal"), (2u, "aColor"));
            }
            finally
            {
                Gles.DeleteShader(fragmentShader);
            }
        }
        finally
        {
            Gles.DeleteShader(vertexShader);
        }

        _worldViewProjLocation = Gles.GetUniformLocation(_program, "uWorldViewProj");
        _worldLocation = Gles.GetUniformLocation(_program, "uWorld");

        unsafe
        {
            uint vertexBuffer = 0;
            Gles.GenBuffers(1, &vertexBuffer);
            Gles.BindBuffer(Gles.ARRAY_BUFFER, vertexBuffer);
            float[] vertices = BuildCubeVertices();
            fixed (float* p = vertices)
                Gles.BufferData(Gles.ARRAY_BUFFER, (IntPtr)(vertices.Length * sizeof(float)), p, Gles.STATIC_DRAW);
            _vertexBuffer = vertexBuffer;

            uint indexBuffer = 0;
            Gles.GenBuffers(1, &indexBuffer);
            Gles.BindBuffer(Gles.ELEMENT_ARRAY_BUFFER, indexBuffer);
            ushort[] indices = BuildCubeIndices();
            _indexCount = indices.Length;
            fixed (ushort* p = indices)
                Gles.BufferData(Gles.ELEMENT_ARRAY_BUFFER, (IntPtr)(indices.Length * sizeof(ushort)), p, Gles.STATIC_DRAW);
            _indexBuffer = indexBuffer;
        }
    }

    protected override unsafe void OnDestroyResources()
    {
        uint program = _program;
        _program = 0;
        if (program != 0)
        {
            Gles.UseProgram(0);
            Gles.DeleteProgram(program);
        }

        uint vertexBuffer = _vertexBuffer;
        _vertexBuffer = 0;
        if (vertexBuffer != 0)
            Gles.DeleteBuffers(1, &vertexBuffer);

        uint indexBuffer = _indexBuffer;
        _indexBuffer = 0;
        if (indexBuffer != 0)
            Gles.DeleteBuffers(1, &indexBuffer);
    }

    protected override unsafe void OnDraw(AngleContext context, PixelSize size, double elapsedSeconds)
    {
        float aspect = size.Height > 0 ? (float)size.Width / size.Height : 1f;
        var view = Matrix4x4.CreateLookAt(new Vector3(0f, 1.25f, 4.2f), Vector3.Zero, Vector3.UnitY);
        var proj = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 4f, aspect, 0.1f, 100f);

        if (!Paused)
            _rotationTime += (float)Math.Min(0.1, Math.Max(0, elapsedSeconds - _lastElapsed)) * Speed;
        _lastElapsed = elapsedSeconds;

        Matrix4x4 world = Matrix4x4.CreateRotationY(_rotationTime * 0.75f) * Matrix4x4.CreateRotationX(_rotationTime * 0.45f);
        Matrix4x4 worldViewProj = world * view * proj;

        // System.Numerics stores row-major matrices; uploaded as-is GLSL treats them as
        // column-major, which matches the row-vector convention used by these matrices.
        Gles.UseProgram(_program);
        Gles.UniformMatrix4fv(_worldViewProjLocation, 1, 0, (float*)&worldViewProj);
        Gles.UniformMatrix4fv(_worldLocation, 1, 0, (float*)&world);

        const int stride = 9 * sizeof(float);
        Gles.BindBuffer(Gles.ARRAY_BUFFER, _vertexBuffer);
        Gles.BindBuffer(Gles.ELEMENT_ARRAY_BUFFER, _indexBuffer);

        Gles.EnableVertexAttribArray(0);
        Gles.VertexAttribPointer(0, 3, Gles.FLOAT, 0, stride, (IntPtr)0);
        Gles.EnableVertexAttribArray(1);
        Gles.VertexAttribPointer(1, 3, Gles.FLOAT, 0, stride, (IntPtr)(3 * sizeof(float)));
        Gles.EnableVertexAttribArray(2);
        Gles.VertexAttribPointer(2, 3, Gles.FLOAT, 0, stride, (IntPtr)(6 * sizeof(float)));

        Gles.DrawElements(Gles.TRIANGLES, _indexCount, Gles.UNSIGNED_SHORT, IntPtr.Zero);

        Gles.DisableVertexAttribArray(0);
        Gles.DisableVertexAttribArray(1);
        Gles.DisableVertexAttribArray(2);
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

    private static ushort[] BuildCubeIndices()
    {
        var indices = new ushort[36];
        for (int face = 0; face < 6; face++)
        {
            ushort b = (ushort)(face * 4);
            int i = face * 6;
            indices[i] = b; indices[i + 1] = (ushort)(b + 1); indices[i + 2] = (ushort)(b + 2);
            indices[i + 3] = b; indices[i + 4] = (ushort)(b + 2); indices[i + 5] = (ushort)(b + 3);
        }
        return indices;
    }
}
