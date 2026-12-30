using System;
using System.Runtime.InteropServices;
using App1.Gpu.D3D11;
using App1.Gpu.Vulkan;
using AwAUI;
using AwAUI.Graphics.Interop;

namespace App1.Gpu;

/// <summary>
/// Native Vulkan GPU control. AwAUI's D3D11 device creates a shared RGBA8 texture with an
/// NT handle; Vulkan imports that handle as a <c>D3D11_TEXTURE_BIT</c> external image and
/// renders into it directly; AwAUI then composites the same texture through
/// <see cref="GpuSurface"/> (no CPU readback). Rendering is standard Vulkan.
/// </summary>
public class VulkanControl : GpuControl
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    private D3D11Context? _device;
    private VulkanContext? _vulkan;
    private IntPtr _colorTexture;
    private IntPtr _renderTargetView;
    private ImportedGpuTexture? _importedTexture;
    private int _width;
    private int _height;
    private TimeSpan _lastTimestamp;
    private double _elapsedSeconds;

    public VulkanContext? Context => _vulkan;
    public double ElapsedSeconds => _elapsedSeconds;
    public string? RenderError { get; private set; }

    /// <summary>Raised when a frame fails (e.g. the driver rejects the NT shared texture).</summary>
    public event EventHandler<Exception>? RenderFailed;

    protected override void OnInitialize()
    {
        try
        {
            // Textures are allocated on AwAUI's D3D11 device so AwAUI can open the same NT
            // handle with OpenSharedResource1; Vulkan imports that handle directly. Passing
            // the DXGI adapter LUID makes Vulkan pick the same physical GPU as D3D11.
            _device = D3D11Context.Attach(NativeDeviceHandle);
            _vulkan = new VulkanContext(_device.GetAdapterLuid());
            OnCreateResources(_vulkan);
        }
        catch
        {
            _vulkan?.Dispose();
            _vulkan = null;
            _device?.Dispose();
            _device = null;
            throw;
        }
    }

    /// <summary>Called once after the Vulkan device/pipeline objects are ready.</summary>
    protected virtual void OnCreateResources(VulkanContext context) { }
    protected virtual void OnDestroyResources() { }
    protected virtual void OnDraw(VulkanContext context, PixelSize size, double elapsedSeconds) { }

    protected override void OnDeinitialize()
    {
        OnDestroyResources();
        ReleaseRenderTargets();
        _vulkan?.Dispose();
        _vulkan = null;
        _device?.Dispose();
        _device = null;
        _width = _height = 0;
        _lastTimestamp = TimeSpan.Zero;
    }

    protected override void OnRender(PixelSize size, TimeSpan timestamp)
    {
        try
        {
            RenderCore(size, timestamp);
            RenderError = null;
        }
        catch (Exception ex)
        {
            RenderError = ex.Message;
            RenderFailed?.Invoke(this, ex);
        }
    }

    private void RenderCore(PixelSize size, TimeSpan timestamp)
    {
        var device = _device!;
        var vulkan = _vulkan!;

        if (_lastTimestamp != TimeSpan.Zero && timestamp > _lastTimestamp)
            _elapsedSeconds += (timestamp - _lastTimestamp).TotalSeconds;
        _lastTimestamp = timestamp;

        if (size.Width < 1 || size.Height < 1) return;
        int width = size.Width;
        int height = size.Height;

        EnsureRenderTargets(device, vulkan, width, height);
        OnDraw(vulkan, size, _elapsedSeconds);

        var sync = new ExternalGpuFrameSync { Kind = ExternalGpuSyncKind.ImplicitSameQueue };
        ActiveSurface!.Present(_importedTexture!, in sync, null);
    }

    private void EnsureRenderTargets(D3D11Context device, VulkanContext vulkan, int width, int height)
    {
        if (_renderTargetView != IntPtr.Zero && width == _width && height == _height) return;

        ReleaseRenderTargets();
        IntPtr ntHandle = IntPtr.Zero;
        try
        {
            _colorTexture = device.CreateSharedNtRenderTarget(width, height, out _renderTargetView, out ntHandle);
            _width = width;
            _height = height;

            // 1) AwAUI opens the shared resource on its own D3D11 device.
            var desc = new ExternalGpuTextureDesc
            {
                HandleKind = ExternalGpuHandleKind.DxgiNtHandle,
                Handle = ntHandle,
                Width = width,
                Height = height,
                Format = ExternalGpuPixelFormat.Rgba8Unorm,
                TopLeftOrigin = true,
                IsPremultiplied = true,
                OwnsHandle = false
            };
            _importedTexture = InteropFeature!.ImportTexture(desc);

            // 2) Vulkan imports the same NT handle as external memory (D3D11_TEXTURE_BIT).
            vulkan.ImportSharedTexture(ntHandle, width, height);
        }
        catch
        {
            ReleaseRenderTargets();
            throw;
        }
        finally
        {
            // Importing does not transfer NT handle ownership: both AwAUI and Vulkan now hold
            // their own references to the resource, so the original handle can be closed.
            if (ntHandle != IntPtr.Zero) CloseHandle(ntHandle);
        }
    }

    private void ReleaseRenderTargets()
    {
        _vulkan?.ClearSurface();
        _importedTexture?.Dispose();
        _importedTexture = null;
        if (_device != null)
        {
            _device.Release(_renderTargetView);
            _device.Release(_colorTexture);
        }
        _renderTargetView = _colorTexture = IntPtr.Zero;
        _width = _height = 0;
    }
}
