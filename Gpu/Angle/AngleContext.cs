using System;

namespace HexOrb.Gpu.Angle;

/// <summary>
/// ANGLE EGL + OpenGL ES 3.0 context that renders into a DXGI shared D3D11 texture owned by
/// AwAUI's <c>ID3D11Device</c>.
///
/// ANGLE 的 D3D11 后端会自己枚举适配器创建设备，而 DXGI 共享句柄只在同一适配器（相同 LUID）
/// 的设备间有效。因此构造时必须传入 AwAUI 设备的适配器 LUID，并通过
/// <c>EGL_PLATFORM_ANGLE_D3D_LUID_LOW/HIGH_ANGLE</c> 锁定 ANGLE 的设备；否则双显卡环境下
/// <c>OpenSharedResource</c> 会失败或取到错误资源，表现为黑屏。
/// </summary>
public sealed class AngleContext : IDisposable
{
    private const int RequestedClientVersion = 3;

    private readonly int _luidLow;
    private readonly int _luidHigh;
    private IntPtr _display;
    private IntPtr _config;
    private IntPtr _context;
    private IntPtr _surface;
    private bool _disposed;

    public string Vendor { get; private set; } = "";
    public string Renderer { get; private set; } = "";
    public string Version { get; private set; } = "";
    public bool HasSurface => _surface != IntPtr.Zero;

    /// <summary>设置给 ANGLE 的平台属性（LUID 或 device type），便于诊断。</summary>
    public string PlatformMode { get; private set; } = "";
    public string DisplayExtensions { get; private set; } = "";

    /// <summary>实际使用的 EGL 显示（诊断/测试用）。</summary>
    internal IntPtr Display => _display;

    private AngleContext(IntPtr display, int luidLow, int luidHigh, string mode)
    {
        _display = display;
        _luidLow = luidLow;
        _luidHigh = luidHigh;
        PlatformMode = mode;
    }

    /// <summary>
    /// Creates an EGL display for ANGLE's D3D11 backend bound to the adapter identified by
    /// <paramref name="luid"/> (the adapter of AwAUI's ID3D11Device).
    /// </summary>
    public static AngleContext Create(ulong luid)
    {
        int low = unchecked((int)(luid & 0xFFFFFFFFUL));
        int high = unchecked((int)(luid >> 32));

        // 1) 首选：用 EGL_PLATFORM_ANGLE_D3D_LUID_LOW/HIGH_ANGLE 把 ANGLE 的 D3D11 设备
        //    锁定到 AwAUI 设备所在的同一适配器（DXGI 共享句柄只在该适配器上有效）。
        //    该 ANGLE 构建（av_libglesv2 2.1.27548）接受这两个属性：LUID 不存在的适配器会让
        //    eglGetPlatformDisplayEXT 返回 EGL_BAD_PARAMETER，说明属性被解析并已生效。
        var luidAttribs = new[]
        {
            Egl.PLATFORM_ANGLE_TYPE_ANGLE, Egl.PLATFORM_ANGLE_TYPE_D3D11_ANGLE,
            Egl.PLATFORM_ANGLE_DEVICE_TYPE_ANGLE, Egl.PLATFORM_ANGLE_DEVICE_TYPE_HARDWARE_ANGLE,
            Egl.PLATFORM_ANGLE_D3D_LUID_HIGH_ANGLE, high,
            Egl.PLATFORM_ANGLE_D3D_LUID_LOW_ANGLE, low,
            Egl.NONE
        };

        string lastError = "";
        IntPtr display = Egl.GetPlatformDisplayEXT(Egl.PLATFORM_ANGLE_ANGLE, (IntPtr)Egl.DEFAULT_DISPLAY, luidAttribs);
        if (display != IntPtr.Zero)
        {
            int major, minor;
            if (Egl.Initialize(display, out major, out minor) != 0)
            {
                // 记录显示扩展并放入诊断字段，便于确认 ANGLE 实际使用的后端。
                var ctx = new AngleContext(display, low, high, "LUID");
                ctx.RefreshDisplayExtensions();
                return ctx;
            }
            lastError = $"LUID: eglInitialize failed (EGL error 0x{Egl.GetError():X4})";
            Egl.Terminate(display);
        }
        else
        {
            lastError = $"LUID: eglGetPlatformDisplayEXT failed (EGL error 0x{Egl.GetError():X4})";
        }

        // 2) 回退：硬编码的硬件设备（与 App1 相同，不锁定适配器）；之后由 pbuffer 创建结果
        //    暴露是否同适配器，避免静默黑屏。
        var hardwareAttribs = new[]
        {
            Egl.PLATFORM_ANGLE_TYPE_ANGLE, Egl.PLATFORM_ANGLE_TYPE_D3D11_ANGLE,
            Egl.PLATFORM_ANGLE_DEVICE_TYPE_ANGLE, Egl.PLATFORM_ANGLE_DEVICE_TYPE_HARDWARE_ANGLE,
            Egl.NONE
        };
        display = Egl.GetPlatformDisplayEXT(Egl.PLATFORM_ANGLE_ANGLE, (IntPtr)Egl.DEFAULT_DISPLAY, hardwareAttribs);
        if (display != IntPtr.Zero)
        {
            int major, minor;
            if (Egl.Initialize(display, out major, out minor) != 0)
                return new AngleContext(display, low, high, "HARDWARE");
            lastError += $"; HARDWARE: eglInitialize failed (EGL error 0x{Egl.GetError():X4})";
            Egl.Terminate(display);
        }
        else
        {
            lastError += $"; HARDWARE: eglGetPlatformDisplayEXT failed (EGL error 0x{Egl.GetError():X4})";
        }

        throw new InvalidOperationException(
            $"ANGLE D3D11 display creation failed for LUID 0x{luid:X16} ({lastError}).");
    }

    /// <summary>是否通过 LUID 属性锁定了适配器（否则处于 HARDWARE 回退模式）。</summary>
    public bool LuidBound => PlatformMode == "LUID";

    /// <summary>读取 EGL 显示扩展串（诊断用）。</summary>
    public void RefreshDisplayExtensions()
    {
        IntPtr ptr = Egl.QueryString(_display, Egl.EXTENSIONS);
        DisplayExtensions = ptr == IntPtr.Zero
            ? ""
            : System.Runtime.InteropServices.Marshal.PtrToStringUTF8(ptr) ?? "";
    }

    private bool TryChooseCandidateConfigs(out string error)
    {
        var attribsList = new[]
        {
            new[]
            {
                Egl.SURFACE_TYPE, Egl.PBUFFER_BIT,
                Egl.RENDERABLE_TYPE, Egl.OPENGL_ES3_BIT,
                Egl.RED_SIZE, 8, Egl.GREEN_SIZE, 8, Egl.BLUE_SIZE, 8, Egl.ALPHA_SIZE, 8,
                Egl.DEPTH_SIZE, 24,
                Egl.NONE
            },
            new[]
            {
                Egl.SURFACE_TYPE, Egl.PBUFFER_BIT,
                Egl.RENDERABLE_TYPE, Egl.OPENGL_ES2_BIT,
                Egl.RED_SIZE, 8, Egl.GREEN_SIZE, 8, Egl.BLUE_SIZE, 8, Egl.ALPHA_SIZE, 8,
                Egl.DEPTH_SIZE, 24,
                Egl.NONE
            },
        };

        foreach (int[] attribs in attribsList)
        {
            var configs = new IntPtr[256];
            if (Egl.ChooseConfig(_display, attribs, configs, configs.Length, out int count) == 0 || count == 0)
                continue;

            for (int i = 0; i < count; i++)
            {
                IntPtr config = configs[i];
                Egl.GetConfigAttrib(_display, config, Egl.SAMPLES, out int samples);
                Egl.GetConfigAttrib(_display, config, Egl.SAMPLE_BUFFERS, out int sampleBuffers);
                Egl.GetConfigAttrib(_display, config, Egl.DEPTH_SIZE, out int depth);
                if (samples == 0 && sampleBuffers == 0 && depth >= 24)
                    _configCandidates.Add(config);
            }
            if (_configCandidates.Count > 0)
            {
                error = "";
                return true;
            }
        }

        error = "No suitable EGL config (RGBA8, depth 24, no MSAA) was found.";
        return false;
    }

    private readonly System.Collections.Generic.List<IntPtr> _configCandidates = new();

    /// <summary>
    /// Wraps <paramref name="sharedHandle"/> (legacy DXGI shared handle of an RGBA8 render
    /// target) as the current EGL draw surface. Resizing replaces the surface while keeping
    /// the same GL context and config.
    /// </summary>
    public void SetSurface(IntPtr sharedHandle, int width, int height)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(AngleContext));
        if (sharedHandle == IntPtr.Zero)
            throw new ArgumentException("Shared texture handle is null.", nameof(sharedHandle));

        if (_configCandidates.Count == 0 && !TryChooseCandidateConfigs(out string error))
            throw new InvalidOperationException(error);

        ClearSurface();

        int[] surfaceAttribs = [Egl.WIDTH, width, Egl.HEIGHT, height, Egl.NONE];
        if (_config == IntPtr.Zero)
        {
            // EGL configs do not expose their DXGI format; try candidates until ANGLE accepts
            // the shared texture, which validates it against the config's color format.
            foreach (IntPtr candidate in _configCandidates)
            {
                IntPtr surface = Egl.CreatePbufferFromClientBuffer(_display,
                    Egl.D3D_TEXTURE_2D_SHARE_HANDLE_ANGLE, sharedHandle, candidate, surfaceAttribs);
                if (surface != IntPtr.Zero)
                {
                    _config = candidate;
                    _surface = surface;
                    break;
                }
                Egl.GetError();
            }
            if (_surface == IntPtr.Zero)
                throw new InvalidOperationException(
                    $"eglCreatePbufferFromClientBuffer failed for all {_configCandidates.Count} configs " +
                    $"(EGL error 0x{Egl.GetError():X4}). Shared handle may belong to another adapter/LUID.");
        }
        else
        {
            _surface = Egl.CreatePbufferFromClientBuffer(_display,
                Egl.D3D_TEXTURE_2D_SHARE_HANDLE_ANGLE, sharedHandle, _config, surfaceAttribs);
            if (_surface == IntPtr.Zero)
                throw new InvalidOperationException(
                    $"eglCreatePbufferFromClientBuffer failed (EGL error 0x{Egl.GetError():X4}).");
        }

        if (_context == IntPtr.Zero)
        {
            Egl.BindAPI(Egl.OPENGL_ES_API);
            int[] contextAttribs = [Egl.CONTEXT_CLIENT_VERSION, RequestedClientVersion, Egl.NONE];
            _context = Egl.CreateContext(_display, _config, IntPtr.Zero, contextAttribs);
            if (_context == IntPtr.Zero)
                throw new InvalidOperationException($"eglCreateContext failed (EGL error 0x{Egl.GetError():X4}).");
        }

        if (!MakeCurrent())
            throw new InvalidOperationException($"eglMakeCurrent failed (EGL error 0x{Egl.GetError():X4}).");

        if (Renderer.Length == 0)
        {
            Vendor = Gles.GetStringValue(Gles.VENDOR);
            Renderer = Gles.GetStringValue(Gles.RENDERER);
            Version = Gles.GetStringValue(Gles.VERSION);
        }
    }

    /// <summary>Binds this context and its pbuffer surface to the calling thread.</summary>
    public bool MakeCurrent() =>
        _display != IntPtr.Zero && _context != IntPtr.Zero && _surface != IntPtr.Zero &&
        Egl.MakeCurrent(_display, _surface, _surface, _context) != 0;

    /// <summary>Detaches and destroys the current surface; the GL context stays alive.</summary>
    public void ClearSurface()
    {
        if (_display == IntPtr.Zero || _surface == IntPtr.Zero) return;
        Egl.MakeCurrent(_display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        Egl.DestroySurface(_display, _surface);
        _surface = IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        Egl.MakeCurrent(_display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (_surface != IntPtr.Zero)
        {
            Egl.DestroySurface(_display, _surface);
            _surface = IntPtr.Zero;
        }
        if (_context != IntPtr.Zero)
        {
            Egl.DestroyContext(_display, _context);
            _context = IntPtr.Zero;
        }
        Egl.Terminate(_display);
        Egl.ReleaseThread();
        _display = IntPtr.Zero;
    }
}
