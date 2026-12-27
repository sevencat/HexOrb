using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace HexOrb.Gpu.D3D11;

/// <summary>
/// Wraps the <c>ID3D11Device</c> that AwAUI itself uses, plus its immediate context.
/// The device is AddRef'd (never created a second time), so all resources live on the
/// same GPU device and command queue as the surrounding AwAUI UI.
/// </summary>
public sealed unsafe class D3D11Context : IDisposable
{
    private readonly List<IntPtr> _owned = new();

    public IntPtr Device { get; private set; }
    public IntPtr Context { get; private set; }
    public bool IsDisposed => Device == IntPtr.Zero;

    private D3D11Context(IntPtr device, IntPtr context)
    {
        Device = device;
        Context = context;
    }

    /// <summary>Attaches to an existing ID3D11Device pointer (e.g. GpuInteropFeature.NativeDeviceHandle).</summary>
    public static D3D11Context Attach(IntPtr nativeDevice)
    {
        if (nativeDevice == IntPtr.Zero)
            throw new ArgumentException("Native ID3D11Device handle is null.", nameof(nativeDevice));

        Com.AddRef(nativeDevice);
        IntPtr context = IntPtr.Zero;
        try
        {
            // ID3D11Device::GetImmediateContext returns void (not HRESULT).
            var fn = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, void>)Com.Slot(nativeDevice, VTable.Device.GetImmediateContext);
            fn(nativeDevice, &context);
            if (context == IntPtr.Zero)
                throw new InvalidOperationException("ID3D11Device::GetImmediateContext returned null.");
            Com.AddRef(context);
        }
        catch
        {
            Com.Release(nativeDevice);
            throw;
        }

        try
        {
            return new D3D11Context(nativeDevice, context);
        }
        catch
        {
            Com.Release(context);
            Com.Release(nativeDevice);
            throw;
        }
    }

    private IntPtr Track(IntPtr ptr)
    {
        if (ptr != IntPtr.Zero) _owned.Add(ptr);
        return ptr;
    }

    /// <summary>
    /// Returns the DXGI adapter LUID of this device: low 32 bits = LUID.LowPart,
    /// high 32 bits = LUID.HighPart (DXGI_ADAPTER_DESC.AdapterLuid is at offset 296).
    /// </summary>
    public ulong GetAdapterLuid()
    {
        var iidDxgiDevice = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
        int hr = Com.QueryInterface(Device, in iidDxgiDevice, out IntPtr dxgiDevice);
        Com.Check(hr, "QueryInterface(IDXGIDevice)");
        try
        {
            // IDXGIDevice::GetAdapter (slot 7)
            IntPtr adapter = IntPtr.Zero;
            hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Com.Slot(dxgiDevice, 7))(dxgiDevice, &adapter);
            Com.Check(hr, "IDXGIDevice::GetAdapter");
            try
            {
                // IDXGIAdapter::GetDesc (slot 8); AdapterLuid is at offset 296 in DXGI_ADAPTER_DESC.
                byte* desc = stackalloc byte[304];
                hr = ((delegate* unmanaged[Stdcall]<IntPtr, byte*, int>)Com.Slot(adapter, 8))(adapter, desc);
                Com.Check(hr, "IDXGIAdapter::GetDesc");
                return *(ulong*)(desc + 296);
            }
            finally
            {
                Com.SafeRelease(ref adapter);
            }
        }
        finally
        {
            Com.SafeRelease(ref dxgiDevice);
        }
    }

    /// <summary>Releases a tracked resource early (used when the viewport is resized).</summary>
    public void Release(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero) return;
        for (int i = _owned.Count - 1; i >= 0; i--)
        {
            if (_owned[i] == ptr)
            {
                _owned.RemoveAt(i);
                break;
            }
        }
        Com.SafeRelease(ref ptr);
    }

    internal IntPtr CreateTexture2D(in D3D11Texture2DDesc desc)
    {
        IntPtr texture;
        fixed (D3D11Texture2DDesc* p = &desc)
            Com.Check(Com.Call3Out(Device, VTable.Device.CreateTexture2D, (IntPtr)p, IntPtr.Zero, out texture),
                "ID3D11Device::CreateTexture2D");
        return Track(texture);
    }

    public IntPtr CreateRenderTargetView(IntPtr texture)
    {
        Com.Check(Com.Call3Out(Device, VTable.Device.CreateRenderTargetView, texture, IntPtr.Zero, out IntPtr view),
            "ID3D11Device::CreateRenderTargetView");
        return Track(view);
    }

    /// <summary>
    /// Creates a shared RGBA8 render target texture on the shared device, returning its
    /// DXGI global shared handle so ANGLE can wrap it as a pbuffer and AwAUI can import it.
    /// </summary>
    public IntPtr CreateSharedRenderTarget(int width, int height, out IntPtr renderTargetView,
        out IntPtr sharedHandle)
    {
        var desc = new D3D11Texture2DDesc
        {
            Width = (uint)Math.Max(1, width),
            Height = (uint)Math.Max(1, height),
            MipLevels = 1,
            ArraySize = 1,
            Format = Com.DXGI_FORMAT_R8G8B8A8_UNORM,
            SampleDesc = new DxgiSampleDesc { Count = 1, Quality = 0 },
            Usage = Com.D3D11_USAGE_DEFAULT,
            BindFlags = Com.D3D11_BIND_RENDER_TARGET | Com.D3D11_BIND_SHADER_RESOURCE,
            MiscFlags = Com.D3D11_RESOURCE_MISC_SHARED
        };
        IntPtr texture = CreateTexture2D(desc);
        renderTargetView = CreateRenderTargetView(texture);
        sharedHandle = Com.GetSharedHandle(texture);
        return texture;
    }

    public void Dispose()
    {
        if (Device == IntPtr.Zero) return;
        for (int i = _owned.Count - 1; i >= 0; i--)
            Com.Release(_owned[i]);
        _owned.Clear();
        IntPtr ctx = Context, dev = Device;
        Com.SafeRelease(ref ctx);
        Com.SafeRelease(ref dev);
        Context = IntPtr.Zero;
        Device = IntPtr.Zero;
    }
}
