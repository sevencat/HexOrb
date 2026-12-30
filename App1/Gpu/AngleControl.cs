using System;
using App1.Gpu.Angle;
using App1.Gpu.D3D11;
using AwAUI;
using AwAUI.Graphics.Interop;

namespace App1.Gpu;

/// <summary>
/// ANGLE counterpart of <see cref="D3D11Control"/>: draws with OpenGL ES 2 through EGL on
/// ANGLE's D3D11 backend into a shared D3D11 render target, then hands that texture to
/// AwAUI's <see cref="GpuSurface"/> (zero CPU readback).
/// </summary>
public class AngleControl : GpuControl
{
    private D3D11Context? _device;
    private AngleContext? _angle;
    private IntPtr _colorTexture;
    private IntPtr _renderTargetView;
    private IntPtr _sharedHandle;
    private ImportedGpuTexture? _importedTexture;
    private int _width;
    private int _height;
    private TimeSpan _lastTimestamp;
    private double _elapsedSeconds;
    private bool _resourcesCreated;
    private bool _contextReadyRaised;

    public AngleContext? Context => _angle;
    public double ElapsedSeconds => _elapsedSeconds;

    /// <summary>Raised once GL is current and renderer/version strings are available.</summary>
    public event EventHandler? ContextReady;

    /// <summary>Optional callback invoked after <see cref="OnDraw"/> with the GL context current.</summary>
    public Action<AngleContext, PixelSize, double>? RenderCallback { get; set; }

    protected override void OnInitialize()
    {
        // Reuse AwAUI's ID3D11Device for the shared texture; ANGLE gets its own D3D11 device
        // (same adapter) and opens the texture by its DXGI shared handle.
        _device = D3D11Context.Attach(NativeDeviceHandle);
        _angle = new AngleContext();
    }

    /// <summary>Called once after the EGL context is current, so GL objects can be created.</summary>
    protected virtual void OnCreateResources(AngleContext context) { }
    protected virtual void OnDestroyResources() { }
    protected virtual void OnDraw(AngleContext context, PixelSize size, double elapsedSeconds) { }

    protected override void OnDeinitialize()
    {
        if (_resourcesCreated)
        {
            OnDestroyResources();
            _resourcesCreated = false;
        }
        ReleaseRenderTargets();
        _angle?.Dispose();
        _angle = null;
        _device?.Dispose();
        _device = null;
        _width = _height = 0;
        _lastTimestamp = TimeSpan.Zero;
        _contextReadyRaised = false;
    }

    protected override void OnRender(PixelSize size, TimeSpan timestamp)
    {
        var angle = _angle!;
        var device = _device!;

        if (_lastTimestamp != TimeSpan.Zero && timestamp > _lastTimestamp)
            _elapsedSeconds += (timestamp - _lastTimestamp).TotalSeconds;
        _lastTimestamp = timestamp;

        if (size.Width < 1 || size.Height < 1) return;
        int width = size.Width;
        int height = size.Height;

        EnsureRenderTargets(device, angle, width, height);
        if (!angle.MakeCurrent()) return;

        if (!_resourcesCreated)
        {
            OnCreateResources(angle);
            _resourcesCreated = true;
        }
        if (!_contextReadyRaised && angle.Renderer.Length > 0)
        {
            _contextReadyRaised = true;
            ContextReady?.Invoke(this, EventArgs.Empty);
        }

        Gles.Viewport(0, 0, width, height);
        Gles.Enable(Gles.DEPTH_TEST);
        Gles.DepthFunc(Gles.LESS);
        Gles.Disable(Gles.CULL_FACE);
        Gles.ClearColor(0.04f, 0.06f, 0.12f, 1f);
        Gles.Clear(Gles.COLOR_BUFFER_BIT | Gles.DEPTH_BUFFER_BIT);
        OnDraw(angle, size, _elapsedSeconds);
        RenderCallback?.Invoke(angle, size, _elapsedSeconds);
        // glFinish waits for ANGLE's D3D11 work so the shared texture is ready for AwAUI.
        Gles.Finish();

        var sync = new ExternalGpuFrameSync { Kind = ExternalGpuSyncKind.ImplicitSameQueue };
        ActiveSurface!.Present(_importedTexture!, in sync, null);
    }

    private void EnsureRenderTargets(D3D11Context device, AngleContext angle, int width, int height)
    {
        if (_renderTargetView != IntPtr.Zero && width == _width && height == _height) return;

        ReleaseRenderTargets();
        try
        {
            _colorTexture = device.CreateSharedRenderTarget(width, height, out _renderTargetView, out _sharedHandle);
            _width = width;
            _height = height;

            angle.SetSurface(_sharedHandle, width, height);

            var desc = new ExternalGpuTextureDesc
            {
                HandleKind = ExternalGpuHandleKind.DxgiGlobalHandle,
                Handle = _sharedHandle,
                Width = width,
                Height = height,
                Format = ExternalGpuPixelFormat.Rgba8Unorm,
                // OpenGL ES rendered images have their origin at the bottom-left.
                TopLeftOrigin = false,
                IsPremultiplied = true,
                OwnsHandle = false
            };
            _importedTexture = InteropFeature!.ImportTexture(desc);
        }
        catch
        {
            ReleaseRenderTargets();
            throw;
        }
    }

    private void ReleaseRenderTargets()
    {
        _angle?.ClearSurface();
        _importedTexture?.Dispose();
        _importedTexture = null;
        // Legacy DXGI shared handles are not NT handles and must not be passed to CloseHandle.
        _sharedHandle = IntPtr.Zero;
        if (_device != null)
        {
            _device.Release(_renderTargetView);
            _device.Release(_colorTexture);
        }
        _renderTargetView = _colorTexture = IntPtr.Zero;
        _width = _height = 0;
    }
}
