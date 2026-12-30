using System;
using AwAUI;
using AwAUI.Graphics.Interop;
using App1.Gpu.D3D11;

namespace App1.Gpu;

/// <summary>
/// Avalonia <c>OpenGLControl</c> equivalent backed directly by D3D11 on the UI's own
/// <c>ID3D11Device</c>. Renders into a shared render target texture and hands it to
/// AwAUI's <see cref="GpuSurface"/> with zero CPU readback and no second device.
/// </summary>
public class D3D11Control : GpuControl
{
    private D3D11Context? _context;
    private IntPtr _colorTexture;
    private IntPtr _renderTargetView;
    private IntPtr _depthTexture;
    private IntPtr _depthStencilView;
    private IntPtr _sharedHandle;
    private ImportedGpuTexture? _importedTexture;
    private int _width;
    private int _height;
    private TimeSpan _lastTimestamp;
    private double _elapsedSeconds;

    public D3D11Context? Context => _context;
    public double ElapsedSeconds => _elapsedSeconds;

    /// <summary>Optional Avalonia-style render callback, invoked after <see cref="OnDraw"/>.</summary>
    public Action<D3D11Context, PixelSize, double>? RenderCallback { get; set; }

    protected override void OnInitialize()
    {
        _context = D3D11Context.Attach(NativeDeviceHandle);
        OnCreateResources(_context);
    }

    protected virtual void OnCreateResources(D3D11Context context) { }
    protected virtual void OnDestroyResources() { }

    protected override void OnDeinitialize()
    {
        OnDestroyResources();
        ReleaseRenderTargets();
        _context?.Dispose();
        _context = null;
        _width = _height = 0;
        _lastTimestamp = TimeSpan.Zero;
    }

    protected override void OnRender(PixelSize size, TimeSpan timestamp)
    {
        var ctx = _context!;
        if (_lastTimestamp != TimeSpan.Zero && timestamp > _lastTimestamp)
            _elapsedSeconds += (timestamp - _lastTimestamp).TotalSeconds;
        _lastTimestamp = timestamp;

        if (size.Width < 1 || size.Height < 1) return;
        int width = size.Width;
        int height = size.Height;
        EnsureRenderTargets(width, height);

        ctx.ApplyDefaultStates();
        ctx.SetRenderTargets(_renderTargetView, _depthStencilView);
        ctx.SetViewport(width, height);
        ctx.ClearRenderTarget(_renderTargetView, 0.04f, 0.06f, 0.12f);
        ctx.ClearDepth(_depthStencilView);
        OnDraw(ctx, size, _elapsedSeconds);
        RenderCallback?.Invoke(ctx, size, _elapsedSeconds);

        var sync = new ExternalGpuFrameSync { Kind = ExternalGpuSyncKind.ImplicitSameQueue };
        ActiveSurface!.Present(_importedTexture!, in sync, null);
    }

    protected virtual void OnDraw(D3D11Context context, PixelSize size, double elapsedSeconds) { }

    private void EnsureRenderTargets(int width, int height)
    {
        if (_renderTargetView != IntPtr.Zero && width == _width && height == _height) return;
        ReleaseRenderTargets();
        var ctx = _context!;
        _colorTexture = ctx.CreateSharedRenderTarget(width, height, out _renderTargetView,
            out _sharedHandle);
        _depthTexture = ctx.CreateDepthBuffer(width, height, out _depthStencilView);
        _width = width;
        _height = height;

        var desc = new ExternalGpuTextureDesc
        {
            HandleKind = ExternalGpuHandleKind.DxgiGlobalHandle,
            Handle = _sharedHandle,
            Width = width,
            Height = height,
            Format = ExternalGpuPixelFormat.Rgba8Unorm,
            TopLeftOrigin = true,
            IsPremultiplied = true,
            OwnsHandle = false
        };
        _importedTexture = InteropFeature!.ImportTexture(desc);
    }

    private void ReleaseRenderTargets()
    {
        _importedTexture?.Dispose();
        _importedTexture = null;
        // Legacy DXGI shared handles are not NT handles and must not be passed to CloseHandle.
        _sharedHandle = IntPtr.Zero;
        if (_context != null)
        {
            _context.Release(_renderTargetView);
            _context.Release(_depthStencilView);
            _context.Release(_colorTexture);
            _context.Release(_depthTexture);
        }
        _renderTargetView = _depthStencilView = _colorTexture = _depthTexture = IntPtr.Zero;
    }
}
