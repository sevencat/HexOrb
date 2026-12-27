using System;
using System.Runtime.InteropServices;
using System.Text;

namespace HexOrb.Gpu.Angle;

/// <summary>
/// OpenGL ES 3.0 绑定：对角 <c>av_libglesv2.dll</c> 的 <c>gl*</c> 导出。
/// 标准 GLES 3.0 函数在这里用 P/Invoke；扩展函数（如 glDrawElementsInstanced 在 ES 3.0 中是
/// 核心，无需扩展）直接导出。
/// </summary>
internal static unsafe class Gles
{
    private const string Library = "av_libglesv2.dll";

    public const int NO_ERROR = 0;

    public const uint COLOR_BUFFER_BIT = 0x00004000;
    public const uint DEPTH_BUFFER_BIT = 0x00000100;

    public const uint DEPTH_TEST = 0x0B71;
    public const uint CULL_FACE = 0x0B44;
    public const uint BLEND = 0x0BE2;
    public const uint BACK = 0x0405;
    public const uint LESS = 0x0201;
    public const uint TRIANGLES = 0x0004;

    public const uint SRC_ALPHA = 0x0302;
    public const uint ONE_MINUS_SRC_ALPHA = 0x0303;
    public const uint ONE = 0x0001;

    public const uint FLOAT = 0x1406;
    public const uint UNSIGNED_SHORT = 0x1403;
    public const uint UNSIGNED_INT = 0x1405;

    public const uint ARRAY_BUFFER = 0x8892;
    public const uint ELEMENT_ARRAY_BUFFER = 0x8893;
    public const uint STATIC_DRAW = 0x88E4;
    public const uint DYNAMIC_DRAW = 0x88E8;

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

    [DllImport(Library, EntryPoint = "glDepthMask", CallingConvention = CallingConvention.StdCall)]
    public static extern void DepthMask(byte flag);

    [DllImport(Library, EntryPoint = "glBlendFunc", CallingConvention = CallingConvention.StdCall)]
    public static extern void BlendFunc(uint sfactor, uint dfactor);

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

    [DllImport(Library, EntryPoint = "glUniform1f", CallingConvention = CallingConvention.StdCall)]
    public static extern void Uniform1f(int location, float v0);

    [DllImport(Library, EntryPoint = "glUniform3f", CallingConvention = CallingConvention.StdCall)]
    public static extern void Uniform3f(int location, float v0, float v1, float v2);

    [DllImport(Library, EntryPoint = "glUniform4f", CallingConvention = CallingConvention.StdCall)]
    public static extern void Uniform4f(int location, float v0, float v1, float v2, float v3);

    [DllImport(Library, EntryPoint = "glUniformMatrix4fv", CallingConvention = CallingConvention.StdCall)]
    public static extern void UniformMatrix4fv(int location, int count, byte transpose, float* value);

    [DllImport(Library, EntryPoint = "glGenBuffers", CallingConvention = CallingConvention.StdCall)]
    public static extern void GenBuffers(int count, uint* buffers);

    [DllImport(Library, EntryPoint = "glBindBuffer", CallingConvention = CallingConvention.StdCall)]
    public static extern void BindBuffer(uint target, uint buffer);

    [DllImport(Library, EntryPoint = "glBufferData", CallingConvention = CallingConvention.StdCall)]
    public static extern void BufferData(uint target, IntPtr size, void* data, uint usage);

    [DllImport(Library, EntryPoint = "glBufferSubData", CallingConvention = CallingConvention.StdCall)]
    public static extern void BufferSubData(uint target, IntPtr offset, IntPtr size, void* data);

    [DllImport(Library, EntryPoint = "glDeleteBuffers", CallingConvention = CallingConvention.StdCall)]
    public static extern void DeleteBuffers(int count, uint* buffers);

    [DllImport(Library, EntryPoint = "glGenVertexArrays", CallingConvention = CallingConvention.StdCall)]
    public static extern void GenVertexArrays(int count, uint* arrays);

    [DllImport(Library, EntryPoint = "glBindVertexArray", CallingConvention = CallingConvention.StdCall)]
    public static extern void BindVertexArray(uint array);

    [DllImport(Library, EntryPoint = "glDeleteVertexArrays", CallingConvention = CallingConvention.StdCall)]
    public static extern void DeleteVertexArrays(int count, uint* arrays);

    [DllImport(Library, EntryPoint = "glEnableVertexAttribArray", CallingConvention = CallingConvention.StdCall)]
    public static extern void EnableVertexAttribArray(uint index);

    [DllImport(Library, EntryPoint = "glDisableVertexAttribArray", CallingConvention = CallingConvention.StdCall)]
    public static extern void DisableVertexAttribArray(uint index);

    [DllImport(Library, EntryPoint = "glVertexAttribPointer", CallingConvention = CallingConvention.StdCall)]
    public static extern void VertexAttribPointer(uint index, int size, uint type, byte normalized, int stride, IntPtr pointer);

    [DllImport(Library, EntryPoint = "glDrawElements", CallingConvention = CallingConvention.StdCall)]
    public static extern void DrawElements(uint mode, int count, uint type, IntPtr indices);

    // ES 3.0 核心实例化函数（该 ANGLE 构建同时导出了核心名与 *ANGLE 扩展名，这里用核心名）。
    [DllImport(Library, EntryPoint = "glVertexAttribDivisor", CallingConvention = CallingConvention.StdCall)]
    public static extern void VertexAttribDivisor(uint index, uint divisor);

    [DllImport(Library, EntryPoint = "glDrawElementsInstanced", CallingConvention = CallingConvention.StdCall)]
    public static extern void DrawElementsInstanced(uint mode, int count, uint type, IntPtr indices, int instanceCount);

    [DllImport(Library, EntryPoint = "glReadPixels", CallingConvention = CallingConvention.StdCall)]
    public static extern void ReadPixels(int x, int y, int width, int height, uint format, uint type, IntPtr data);

    [DllImport(Library, EntryPoint = "glPixelStorei", CallingConvention = CallingConvention.StdCall)]
    public static extern void PixelStorei(uint pname, int param);

    public const uint RGBA = 0x1908;
    public const uint UNSIGNED_BYTE = 0x1401;
    public const uint PACK_ALIGNMENT = 0x0D05;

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
