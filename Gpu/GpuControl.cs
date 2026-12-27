using System;
using AwAUI;
using AwAUI.Graphics.Interop;
using AwAUI.UI;

namespace HexOrb.Gpu;

/// <summary>
/// AwAUI 的 GPU 控件基类：托管一个 <see cref="GpuViewport"/> 节点，暴露宿主渲染器的原生 GPU
/// 设备句柄与 <see cref="GpuSurface"/>。生命周期为 OnInitialize → OnRender → OnDeinitialize。
/// 插入 .awaui 树时写 <c>@_control.Viewport</c>。
/// </summary>
public abstract class GpuControl : IDisposable
{
    private readonly GpuViewport _viewport = new();
    private GpuViewportElement? _element;
    private bool _disposed;

    public GpuViewport Viewport => _viewport;

    /// <summary>
    /// 视口逻辑尺寸。GpuViewport 是固有尺寸节点（不像普通 div 的百分比尺寸），
    /// 不设置时布局给它的尺寸是 0×0，渲染帧的 PixelSize 也为 0，导致不创建共享纹理、画面全黑。
    /// 需要随容器自适应时由调用方在 resize 时更新 Width/Height（MainPage 的 viewportFrame 尺寸即可）。
    /// </summary>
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
        // 必须给视口一个初始尺寸，否则布局得到 0×0，PixelSize 恒为 0。
        _viewport.Width ??= 900;
        _viewport.Height ??= 640;
        _viewport.OnInteropReady = HandleInteropReady;
        _viewport.OnViewportResize = HandleViewportResize;
        _viewport.OnRenderTick = HandleRenderTick;
        _viewport.OnContextLost = HandleContextLost;
        _viewport.OnResourcesInvalidated = HandleResourcesInvalidated;
    }

    protected abstract void OnInitialize();
    protected abstract void OnRender(PixelSize size, TimeSpan timestamp);

    protected virtual void OnResize(PixelSize size) { }
    protected virtual void OnDeinitialize() { }
    protected virtual void OnLost() { }
    protected virtual void OnResourcesInvalidated() { }

    /// <summary>GpuViewport 元素在窗口客户区的原点与尺寸（用于把客户区指针坐标换算为视口本地坐标）。</summary>
    protected bool TryGetViewportBounds(out float x, out float y, out float width, out float height)
    {
        x = y = width = height = 0f;
        if (_element == null) return false;
        try
        {
            var rect = _element.BoundingRect;
            x = rect.X; y = rect.Y; width = rect.Width; height = rect.Height;
            return width > 0 && height > 0;
        }
        catch
        {
            return false;
        }
    }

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
