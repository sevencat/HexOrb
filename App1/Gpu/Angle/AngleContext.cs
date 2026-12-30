using System;
using System.Collections.Generic;

namespace App1.Gpu.Angle;

/// <summary>
/// ANGLE EGL + OpenGL ES 2 context that renders into a DXGI shared D3D11 texture owned by
/// AwAUI's <c>ID3D11Device</c>. The shared handle is wrapped as a pbuffer via
/// <c>EGL_ANGLE_d3d_share_handle_client_buffer</c>, so GLES draws land directly in the
/// texture AwAUI composites (no CPU readback, no extra composite pass).
/// </summary>
public sealed class AngleContext : IDisposable
{
    private readonly List<IntPtr> _configCandidates = new();
    private IntPtr _display;
    private IntPtr _config;
    private IntPtr _context;
    private IntPtr _surface;
    private bool _disposed;

    public string Vendor { get; private set; } = "";
    public string Renderer { get; private set; } = "";
    public string Version { get; private set; } = "";
    public bool HasSurface => _surface != IntPtr.Zero;

    public AngleContext()
    {
        int[] displayAttribs =
        [
            Egl.PLATFORM_ANGLE_TYPE_ANGLE, Egl.PLATFORM_ANGLE_TYPE_D3D11_ANGLE,
            Egl.PLATFORM_ANGLE_DEVICE_TYPE_ANGLE, Egl.PLATFORM_ANGLE_DEVICE_TYPE_HARDWARE_ANGLE,
            Egl.NONE
        ];
        _display = Egl.GetPlatformDisplayEXT(Egl.PLATFORM_ANGLE_ANGLE, (IntPtr)Egl.DEFAULT_DISPLAY, displayAttribs);
        if (_display == IntPtr.Zero)
            throw new InvalidOperationException($"eglGetPlatformDisplayEXT failed (EGL error 0x{Egl.GetError():X4}).");

        try
        {
            if (Egl.Initialize(_display, out _, out _) == 0)
                throw new InvalidOperationException($"eglInitialize failed (EGL error 0x{Egl.GetError():X4}).");
            ChooseCandidateConfigs();
        }
        catch
        {
            Egl.Terminate(_display);
            _display = IntPtr.Zero;
            throw;
        }
    }

    private void ChooseCandidateConfigs()
    {
        int[] attribs =
        [
            Egl.SURFACE_TYPE, Egl.PBUFFER_BIT,
            Egl.RENDERABLE_TYPE, Egl.OPENGL_ES2_BIT,
            Egl.RED_SIZE, 8, Egl.GREEN_SIZE, 8, Egl.BLUE_SIZE, 8, Egl.ALPHA_SIZE, 8,
            Egl.DEPTH_SIZE, 24,
            Egl.NONE
        ];
        var configs = new IntPtr[256];
        if (Egl.ChooseConfig(_display, attribs, configs, configs.Length, out int count) == 0 || count == 0)
            throw new InvalidOperationException($"eglChooseConfig failed (EGL error 0x{Egl.GetError():X4}).");

        for (int i = 0; i < count; i++)
        {
            IntPtr config = configs[i];
            Egl.GetConfigAttrib(_display, config, Egl.SAMPLES, out int samples);
            Egl.GetConfigAttrib(_display, config, Egl.SAMPLE_BUFFERS, out int sampleBuffers);
            Egl.GetConfigAttrib(_display, config, Egl.DEPTH_SIZE, out int depth);
            if (samples == 0 && sampleBuffers == 0 && depth >= 24)
                _configCandidates.Add(config);
        }

        if (_configCandidates.Count == 0)
            throw new InvalidOperationException("No suitable EGL config (RGBA8, depth 24, no MSAA) was found.");
    }

    /// <summary>
    /// Wraps <paramref name="sharedHandle"/> (a legacy DXGI shared handle of an RGBA8
    /// render target) as the current EGL draw surface. Resizing replaces the surface
    /// while keeping the same GL context and config.
    /// </summary>
    public void SetSurface(IntPtr sharedHandle, int width, int height)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(AngleContext));
        if (sharedHandle == IntPtr.Zero)
            throw new ArgumentException("Shared texture handle is null.", nameof(sharedHandle));

        ClearSurface();

        int[] surfaceAttribs = [Egl.WIDTH, width, Egl.HEIGHT, height, Egl.NONE];
        if (_config == IntPtr.Zero)
        {
            // EGL configs do not expose their DXGI format; try candidates until ANGLE accepts
            // the shared texture, which validates the format against the config's color format.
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
                    $"eglCreatePbufferFromClientBuffer failed for all {_configCandidates.Count} configs (EGL error 0x{Egl.GetError():X4}).");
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
            int[] contextAttribs = [Egl.CONTEXT_CLIENT_VERSION, 2, Egl.NONE];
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
