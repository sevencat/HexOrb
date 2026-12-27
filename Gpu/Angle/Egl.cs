using System;
using System.Runtime.InteropServices;

namespace HexOrb.Gpu.Angle;

/// <summary>
/// Minimal EGL bindings for ANGLE's <c>av_libglesv2.dll</c>. This ANGLE build exports its
/// EGL entry points with an <c>EGL_</c> prefix (e.g. <c>EGL_Initialize</c>).
/// </summary>
internal static class Egl
{
    private const string Library = "av_libglesv2.dll";

    public const int DEFAULT_DISPLAY = 0;
    public const int NONE = 0x3038;

    public const int SURFACE_TYPE = 0x3033;
    public const int PBUFFER_BIT = 0x0001;

    public const int RENDERABLE_TYPE = 0x3040;
    public const int OPENGL_ES2_BIT = 0x0004;
    public const int OPENGL_ES3_BIT = 0x0040;

    public const int ALPHA_SIZE = 0x3021;
    public const int BLUE_SIZE = 0x3022;
    public const int GREEN_SIZE = 0x3023;
    public const int RED_SIZE = 0x3024;
    public const int DEPTH_SIZE = 0x3025;
    public const int SAMPLES = 0x3031;
    public const int SAMPLE_BUFFERS = 0x3032;

    public const int HEIGHT = 0x3056;
    public const int WIDTH = 0x3057;

    public const int CONTEXT_CLIENT_VERSION = 0x3098;
    public const int OPENGL_ES_API = 0x30A0;

    // EGL_ANGLE_d3d_share_handle_client_buffer
    public const int D3D_TEXTURE_2D_SHARE_HANDLE_ANGLE = 0x3200;

    // EGL_ANGLE_platform_angle
    public const int PLATFORM_ANGLE_ANGLE = 0x3202;
    public const int PLATFORM_ANGLE_TYPE_ANGLE = 0x3203;
    public const int PLATFORM_ANGLE_TYPE_D3D11_ANGLE = 0x3208;
    public const int PLATFORM_ANGLE_DEVICE_TYPE_ANGLE = 0x3209;
    public const int PLATFORM_ANGLE_DEVICE_TYPE_HARDWARE_ANGLE = 0x320A;
    public const int PLATFORM_ANGLE_DEVICE_TYPE_D3D_WARP_ANGLE = 0x320B;

    // EGL_ANGLE_platform_angle_d3d_luid：把 ANGLE 的 D3D11 设备锁定到指定适配器（DXGI LUID）
    public const int PLATFORM_ANGLE_D3D_LUID_HIGH_ANGLE = 0x34A0;
    public const int PLATFORM_ANGLE_D3D_LUID_LOW_ANGLE = 0x34A1;

    public const int EXTENSIONS = 0x3055;

    [DllImport(Library, EntryPoint = "EGL_GetPlatformDisplayEXT", CallingConvention = CallingConvention.StdCall)]
    public static extern IntPtr GetPlatformDisplayEXT(int platform, IntPtr nativeDisplay, int[] attribList);

    [DllImport(Library, EntryPoint = "EGL_Initialize", CallingConvention = CallingConvention.StdCall)]
    public static extern int Initialize(IntPtr display, out int major, out int minor);

    [DllImport(Library, EntryPoint = "EGL_ChooseConfig", CallingConvention = CallingConvention.StdCall)]
    public static extern int ChooseConfig(IntPtr display, int[] attribList, [Out] IntPtr[] configs, int configSize, out int numConfig);

    [DllImport(Library, EntryPoint = "EGL_GetConfigAttrib", CallingConvention = CallingConvention.StdCall)]
    public static extern int GetConfigAttrib(IntPtr display, IntPtr config, int attribute, out int value);

    [DllImport(Library, EntryPoint = "EGL_BindAPI", CallingConvention = CallingConvention.StdCall)]
    public static extern int BindAPI(int api);

    [DllImport(Library, EntryPoint = "EGL_CreateContext", CallingConvention = CallingConvention.StdCall)]
    public static extern IntPtr CreateContext(IntPtr display, IntPtr config, IntPtr shareContext, int[] attribList);

    [DllImport(Library, EntryPoint = "EGL_CreatePbufferFromClientBuffer", CallingConvention = CallingConvention.StdCall)]
    public static extern IntPtr CreatePbufferFromClientBuffer(IntPtr display, int bufferType, IntPtr buffer, IntPtr config, int[] attribList);

    [DllImport(Library, EntryPoint = "EGL_MakeCurrent", CallingConvention = CallingConvention.StdCall)]
    public static extern int MakeCurrent(IntPtr display, IntPtr draw, IntPtr read, IntPtr context);

    [DllImport(Library, EntryPoint = "EGL_DestroySurface", CallingConvention = CallingConvention.StdCall)]
    public static extern int DestroySurface(IntPtr display, IntPtr surface);

    [DllImport(Library, EntryPoint = "EGL_DestroyContext", CallingConvention = CallingConvention.StdCall)]
    public static extern int DestroyContext(IntPtr display, IntPtr context);

    [DllImport(Library, EntryPoint = "EGL_Terminate", CallingConvention = CallingConvention.StdCall)]
    public static extern int Terminate(IntPtr display);

    [DllImport(Library, EntryPoint = "EGL_GetError", CallingConvention = CallingConvention.StdCall)]
    public static extern int GetError();

    [DllImport(Library, EntryPoint = "EGL_QueryString", CallingConvention = CallingConvention.StdCall)]
    public static extern IntPtr QueryString(IntPtr display, int name);

    [DllImport(Library, EntryPoint = "EGL_ReleaseThread", CallingConvention = CallingConvention.StdCall)]
    public static extern int ReleaseThread();

    [DllImport(Library, EntryPoint = "EGL_QueryDisplayAttribEXT", CallingConvention = CallingConvention.StdCall)]
    public static extern int QueryDisplayAttribEXT(IntPtr display, int attrib, out IntPtr value);

    [DllImport(Library, EntryPoint = "EGL_QueryDisplayAttribANGLE", CallingConvention = CallingConvention.StdCall)]
    public static extern int QueryDisplayAttribANGLE(IntPtr display, int attrib, out int value);

    [DllImport(Library, EntryPoint = "EGL_QueryDeviceAttribEXT", CallingConvention = CallingConvention.StdCall)]
    public static extern int QueryDeviceAttribEXT(IntPtr device, int attrib, out int value);

    public static string GetExtensionString(IntPtr display)
    {
        IntPtr ptr = QueryString(display, EXTENSIONS);
        return ptr == IntPtr.Zero ? string.Empty : Marshal.PtrToStringUTF8(ptr) ?? string.Empty;
    }
}
