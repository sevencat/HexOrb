using System;
using HexOrb.Gpu.Angle;
using HexOrb.Gpu.D3D11;
using AwAUI;
using AwAUI.Graphics.Interop;

namespace HexOrb.Gpu;

/// <summary>
/// ANGLE 渲染控件：用 OpenGL ES 3.0（EGL，D3D11 后端）绘制到 AwAUI 设备上的 DXGI 共享纹理，
/// 再交给 <see cref="GpuSurface"/> 合成（零 CPU 读回）。
///
/// 与 <c>F:\test\App1</c> 的差异：构造 <see cref="AngleContext"/> 时传入 AwAUI 设备的适配器
/// LUID，让 ANGLE 的 D3D11 设备与共享纹理落在同一块 GPU 上。共享句柄只在同适配器设备间有效，
/// 这条 LUID 匹配是共享纹理能被 ANGLE 正确打开的前提。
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

    /// <summary>AwAUI 设备的适配器 LUID；ANGLE 设备通过它锁定到同一适配器。</summary>
    public ulong AdapterLuid { get; private set; }

    /// <summary>在 GL 上下文 current 且 Renderer/Version 字符串可用后触发一次。</summary>
    public event EventHandler? ContextReady;

    /// <summary>可选回调，在 <see cref="OnDraw"/> 之后、GL 上下文 current 时调用。</summary>
    public Action<AngleContext, PixelSize, double>? RenderCallback { get; set; }

    protected override void OnInitialize()
    {
        // 复用 AwAUI 的 ID3D11Device 创建共享纹理；ANGLE 用自己运行在同一适配器（相同 LUID）
        // 上的 D3D11 设备，通过共享句柄打开该纹理。
        _device = D3D11Context.Attach(NativeDeviceHandle);
        AdapterLuid = _device.GetAdapterLuid();
        _angle = AngleContext.Create(AdapterLuid);
    }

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
        Gles.DepthMask(1);
        Gles.Disable(Gles.CULL_FACE);
        Gles.Disable(Gles.BLEND);
        Gles.ClearColor(0.07f, 0.09f, 0.14f, 1f);
        Gles.Clear(Gles.COLOR_BUFFER_BIT | Gles.DEPTH_BUFFER_BIT);
        OnDraw(angle, size, _elapsedSeconds);
        RenderCallback?.Invoke(angle, size, _elapsedSeconds);
        // glFinish 等待 ANGLE 的 D3D11 工作完成，AwAUI 设备才能采样到正确像素。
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

            // ANGLE 在同适配器上打开该共享句柄；若 LUID 不匹配这里会失败（明确报错而非黑屏）。
            angle.SetSurface(_sharedHandle, width, height);

            var desc = new ExternalGpuTextureDesc
            {
                HandleKind = ExternalGpuHandleKind.DxgiGlobalHandle,
                Handle = _sharedHandle,
                Width = width,
                Height = height,
                Format = ExternalGpuPixelFormat.Rgba8Unorm,
                // OpenGL ES 渲染结果原点在左下角。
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
