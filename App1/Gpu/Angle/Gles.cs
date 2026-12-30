using System;
using System.Runtime.InteropServices;
using System.Text;

namespace App1.Gpu.Angle;

/// <summary>
/// Minimal OpenGL ES 2.0 bindings against ANGLE's <c>av_libglesv2.dll</c>
/// (which exports standard <c>gl*</c> entry points).
/// </summary>
internal static unsafe class Gles
{
    private const string Library = "av_libglesv2.dll";

    public const int NO_ERROR = 0;

    public const uint COLOR_BUFFER_BIT = 0x00004000;
    public const uint DEPTH_BUFFER_BIT = 0x00000100;

    public const uint DEPTH_TEST = 0x0B71;
    public const uint CULL_FACE = 0x0B44;
    public const uint BACK = 0x0405;
    public const uint LESS = 0x0201;
    public const uint TRIANGLES = 0x0004;

    public const uint FLOAT = 0x1406;
    public const uint UNSIGNED_SHORT = 0x1403;

    public const uint ARRAY_BUFFER = 0x8892;
    public const uint ELEMENT_ARRAY_BUFFER = 0x8893;
    public const uint STATIC_DRAW = 0x88E4;

    public const uint VERTEX_SHADER = 0x8B31;
    public const uint FRAGMENT_SHADER = 0x8B30;
    public const uint COMPILE_STATUS = 0x8B81;
    public const uint LINK_STATUS = 0x8B82;
    public const uint INFO_LOG_LENGTH = 0x8B84;

    public const uint VENDOR = 0x1F00;
    public const uint RENDERER = 0x1F01;
    public const uint VERSION = 0x1F02;

    [DllImport(Library, EntryPoint = "glViewport", CallingConvention = CallingConvention.StdCall)]
    public static extern void Viewport(int x, int y, int width, int height);

    [DllImport(Library, EntryPoint = "glClearColor", CallingConvention = CallingConvention.StdCall)]
    public static extern void ClearColor(float red, float green, float blue, float alpha);

    [DllImport(Library, EntryPoint = "glClear", CallingConvention = CallingConvention.StdCall)]
    public static extern void Clear(uint mask);

    [DllImport(Library, EntryPoint = "glEnable", CallingConvention = CallingConvention.StdCall)]
    public static extern void Enable(uint cap);

    [DllImport(Library, EntryPoint = "glDisable", CallingConvention = CallingConvention.StdCall)]
    public static extern void Disable(uint cap);

    [DllImport(Library, EntryPoint = "glDepthFunc", CallingConvention = CallingConvention.StdCall)]
    public static extern void DepthFunc(uint func);

    [DllImport(Library, EntryPoint = "glFinish", CallingConvention = CallingConvention.StdCall)]
    public static extern void Finish();

    [DllImport(Library, EntryPoint = "glFlush", CallingConvention = CallingConvention.StdCall)]
    public static extern void Flush();

    [DllImport(Library, EntryPoint = "glGetError", CallingConvention = CallingConvention.StdCall)]
    public static extern uint GetError();

    [DllImport(Library, EntryPoint = "glGetString", CallingConvention = CallingConvention.StdCall)]
    public static extern IntPtr GetString(uint name);

    [DllImport(Library, EntryPoint = "glCreateShader", CallingConvention = CallingConvention.StdCall)]
    public static extern uint CreateShader(uint type);

    [DllImport(Library, EntryPoint = "glShaderSource", CallingConvention = CallingConvention.StdCall)]
    public static extern void ShaderSource(uint shader, int count, IntPtr* strings, int* lengths);

    [DllImport(Library, EntryPoint = "glCompileShader", CallingConvention = CallingConvention.StdCall)]
    public static extern void CompileShader(uint shader);

    [DllImport(Library, EntryPoint = "glGetShaderiv", CallingConvention = CallingConvention.StdCall)]
    public static extern void GetShaderiv(uint shader, uint pname, out int value);

    [DllImport(Library, EntryPoint = "glGetShaderInfoLog", CallingConvention = CallingConvention.StdCall)]
    public static extern void GetShaderInfoLog(uint shader, int bufferSize, out int length, byte[] infoLog);

    [DllImport(Library, EntryPoint = "glDeleteShader", CallingConvention = CallingConvention.StdCall)]
    public static extern void DeleteShader(uint shader);

    [DllImport(Library, EntryPoint = "glCreateProgram", CallingConvention = CallingConvention.StdCall)]
    public static extern uint CreateProgram();

    [DllImport(Library, EntryPoint = "glAttachShader", CallingConvention = CallingConvention.StdCall)]
    public static extern void AttachShader(uint program, uint shader);

    [DllImport(Library, EntryPoint = "glBindAttribLocation", CallingConvention = CallingConvention.StdCall)]
    public static extern void BindAttribLocation(uint program, uint index, string name);

    [DllImport(Library, EntryPoint = "glLinkProgram", CallingConvention = CallingConvention.StdCall)]
    public static extern void LinkProgram(uint program);

    [DllImport(Library, EntryPoint = "glGetProgramiv", CallingConvention = CallingConvention.StdCall)]
    public static extern void GetProgramiv(uint program, uint pname, out int value);

    [DllImport(Library, EntryPoint = "glGetProgramInfoLog", CallingConvention = CallingConvention.StdCall)]
    public static extern void GetProgramInfoLog(uint program, int bufferSize, out int length, byte[] infoLog);

    [DllImport(Library, EntryPoint = "glDeleteProgram", CallingConvention = CallingConvention.StdCall)]
    public static extern void DeleteProgram(uint program);

    [DllImport(Library, EntryPoint = "glUseProgram", CallingConvention = CallingConvention.StdCall)]
    public static extern void UseProgram(uint program);

    [DllImport(Library, EntryPoint = "glGetUniformLocation", CallingConvention = CallingConvention.StdCall)]
    public static extern int GetUniformLocation(uint program, string name);

    [DllImport(Library, EntryPoint = "glUniformMatrix4fv", CallingConvention = CallingConvention.StdCall)]
    public static extern void UniformMatrix4fv(int location, int count, byte transpose, float* value);

    [DllImport(Library, EntryPoint = "glGenBuffers", CallingConvention = CallingConvention.StdCall)]
    public static extern void GenBuffers(int count, uint* buffers);

    [DllImport(Library, EntryPoint = "glBindBuffer", CallingConvention = CallingConvention.StdCall)]
    public static extern void BindBuffer(uint target, uint buffer);

    [DllImport(Library, EntryPoint = "glBufferData", CallingConvention = CallingConvention.StdCall)]
    public static extern void BufferData(uint target, IntPtr size, void* data, uint usage);

    [DllImport(Library, EntryPoint = "glDeleteBuffers", CallingConvention = CallingConvention.StdCall)]
    public static extern void DeleteBuffers(int count, uint* buffers);

    [DllImport(Library, EntryPoint = "glEnableVertexAttribArray", CallingConvention = CallingConvention.StdCall)]
    public static extern void EnableVertexAttribArray(uint index);

    [DllImport(Library, EntryPoint = "glDisableVertexAttribArray", CallingConvention = CallingConvention.StdCall)]
    public static extern void DisableVertexAttribArray(uint index);

    [DllImport(Library, EntryPoint = "glVertexAttribPointer", CallingConvention = CallingConvention.StdCall)]
    public static extern void VertexAttribPointer(uint index, int size, uint type, byte normalized, int stride, IntPtr pointer);

    [DllImport(Library, EntryPoint = "glDrawElements", CallingConvention = CallingConvention.StdCall)]
    public static extern void DrawElements(uint mode, int count, uint type, IntPtr indices);

    public static string GetStringValue(uint name)
    {
        IntPtr ptr = GetString(name);
        return ptr == IntPtr.Zero ? string.Empty : Marshal.PtrToStringUTF8(ptr) ?? string.Empty;
    }

    public static uint BuildShader(uint type, string source)
    {
        uint shader = CreateShader(type);
        if (shader == 0)
            throw new InvalidOperationException("glCreateShader returned 0.");

        byte[] utf8 = Encoding.UTF8.GetBytes(source);
        fixed (byte* p = utf8)
        {
            IntPtr ptr = (IntPtr)p;
            int length = utf8.Length;
            ShaderSource(shader, 1, &ptr, &length);
        }

        CompileShader(shader);
        GetShaderiv(shader, COMPILE_STATUS, out int compiled);
        if (compiled == 0)
        {
            string log = ReadShaderLog(shader);
            DeleteShader(shader);
            throw new InvalidOperationException($"OpenGL ES shader compilation failed: {log}");
        }
        return shader;
    }

    public static uint BuildProgram(uint vertexShader, uint fragmentShader,
        params (uint Index, string Name)[] attributes)
    {
        uint program = CreateProgram();
        if (program == 0)
            throw new InvalidOperationException("glCreateProgram returned 0.");

        AttachShader(program, vertexShader);
        AttachShader(program, fragmentShader);
        foreach (var attribute in attributes)
            BindAttribLocation(program, attribute.Index, attribute.Name);

        LinkProgram(program);
        GetProgramiv(program, LINK_STATUS, out int linked);
        if (linked == 0)
        {
            string log = ReadProgramLog(program);
            DeleteProgram(program);
            throw new InvalidOperationException($"OpenGL ES program link failed: {log}");
        }
        return program;
    }

    private static string ReadShaderLog(uint shader)
    {
        GetShaderiv(shader, INFO_LOG_LENGTH, out int length);
        if (length <= 1) return string.Empty;
        byte[] log = new byte[length];
        GetShaderInfoLog(shader, log.Length, out int written, log);
        return Encoding.UTF8.GetString(log, 0, Math.Clamp(written, 0, log.Length)).TrimEnd('\0');
    }

    private static string ReadProgramLog(uint program)
    {
        GetProgramiv(program, INFO_LOG_LENGTH, out int length);
        if (length <= 1) return string.Empty;
        byte[] log = new byte[length];
        GetProgramInfoLog(program, log.Length, out int written, log);
        return Encoding.UTF8.GetString(log, 0, Math.Clamp(written, 0, log.Length)).TrimEnd('\0');
    }
}
