using System;
using AwAUI;
using AwAUI.Graphics.Interop;
using AwAUI.UI;

namespace App1.Gpu;

/// <summary>
/// AwAUI counterpart of Avalonia's <c>OpenGlControlBase</c> / <c>OpenGLControl</c>.
/// Owns an <see cref="AwAUI.UI.GpuViewport"/> node, which exposes the hosting renderer's
/// native GPU device handle and a <see cref="GpuSurface"/> composited into the UI.
/// Lifecycle mirrors Avalonia: <see cref="OnInitialize"/>, <see cref="OnRender"/>,
/// <see cref="OnDeinitialize"/>, <see cref="OnContextLost"/> and <see cref="RequestNextFrameRendering"/>.
/// Insert <see cref="Viewport"/> into an .awaui tree (e.g. <c>@_control.Viewport</c>).
/// </summary>
public abstract class GpuControl : IDisposable
{
    private readonly GpuViewport _viewport = new();
    private GpuViewportElement? _element;
    private bool _disposed;

    public GpuViewport Viewport => _viewport;
    public float? Width { get => _viewport.Width; set => _viewport.Width = value; }
    public float? Height { get => _viewport.Height; set => _viewport.Height = value; }
    public bool ContinuousRendering
    {
        get => _viewport.ContinuousRendering;
        set => _viewport.ContinuousRendering = value;
    }

    public bool IsInitialized { get; private set; }
    public PixelSize PixelSize { get; private set; }
    public IntPtr NativeDeviceHandle { get; private set; }
    public GpuInteropFeature? InteropFeature { get; private set; }
    public GpuSurface? ActiveSurface { get; private set; }
    public string? InitializationError { get; private set; }

    public event EventHandler? Initialized;
    public event EventHandler<Exception>? InitializationFailed;
    public event EventHandler? ContextLost;

    protected GpuControl()
    {
        _viewport.Class = "aw-gpu-viewport";
        _viewport.ContinuousRendering = true;
        _viewport.OnInteropReady = HandleInteropReady;
        _viewport.OnViewportResize = HandleViewportResize;
        _viewport.OnRenderTick = HandleRenderTick;
        _viewport.OnContextLost = HandleContextLost;
        _viewport.OnResourcesInvalidated = HandleResourcesInvalidated;
    }

    /// <summary>Called once after the native GPU device and viewport surface are ready.</summary>
    protected abstract void OnInitialize();

    /// <summary>Called on every frame (or on demand when ContinuousRendering is false).</summary>
    protected abstract void OnRender(PixelSize size, TimeSpan timestamp);

    protected virtual void OnResize(PixelSize size) { }
    protected virtual void OnDeinitialize() { }
    protected virtual void OnLost() { }
    protected virtual void OnResourcesInvalidated() { }

    public void RequestNextFrameRendering() => _element?.RequestRender();

    private void HandleInteropReady(GpuViewportReadyEventArgs e)
    {
        _element = e.Element;
        InteropFeature = e.Interop;
        ActiveSurface = e.Surface;
        NativeDeviceHandle = e.Interop?.NativeDeviceHandle ?? IntPtr.Zero;
        PixelSize = e.PixelSize;
        EnsureInitialized();
    }

    private void HandleViewportResize(PixelSize size)
    {
        PixelSize = size;
        if (IsInitialized) OnResize(size);
    }

    private void HandleRenderTick(GpuViewportFrameEventArgs e)
    {
        // A device replacement (e.g. after GPU reset) changes NativeDeviceHandle.
        var device = InteropFeature?.NativeDeviceHandle ?? IntPtr.Zero;
        if (device != NativeDeviceHandle)
        {
            TearDown();
            NativeDeviceHandle = device;
        }

        if (!IsInitialized) EnsureInitialized();
        if (!IsInitialized) return;

        PixelSize = e.PixelSize;
        OnRender(e.PixelSize, e.Timestamp);
    }

    private void EnsureInitialized()
    {
        if (_disposed || IsInitialized || NativeDeviceHandle == IntPtr.Zero ||
            InteropFeature is not { IsAvailable: true })
            return;

        try
        {
            OnInitialize();
            InitializationError = null;
            IsInitialized = true;
            Initialized?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            InitializationError = ex.Message;
            InitializationFailed?.Invoke(this, ex);
            Console.Error.WriteLine($"[GpuControl] {GetType().Name} initialization failed: {ex}");
        }
    }

    private void TearDown()
    {
        if (!IsInitialized) return;
        IsInitialized = false;
        try { OnDeinitialize(); }
        catch (Exception ex) { Console.Error.WriteLine($"[GpuControl] cleanup failed: {ex}"); }
    }

    private void HandleContextLost()
    {
        TearDown();
        try { OnLost(); }
        catch (Exception ex) { Console.Error.WriteLine($"[GpuControl] context lost handler failed: {ex}"); }
        ContextLost?.Invoke(this, EventArgs.Empty);
    }

    private void HandleResourcesInvalidated()
    {
        TearDown();
        try { OnResourcesInvalidated(); }
        catch (Exception ex) { Console.Error.WriteLine($"[GpuControl] resource invalidation failed: {ex}"); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        TearDown();
        _element = null;
        ActiveSurface = null;
        InteropFeature = null;
    }
}
