using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HexOrb.Gpu.D3D11;

/// <summary>Minimal, allocation-free COM vtable bindings for the subset of D3D11 / DXGI used by HexOrb.</summary>
internal static unsafe class Com
{
    public const int S_OK = 0;

    public const int DXGI_FORMAT_R32G32B32_FLOAT = 6;
    public const int DXGI_FORMAT_R32_UINT = 42;
    public const int DXGI_FORMAT_R8G8B8A8_UNORM = 28;

    public const uint D3D11_USAGE_DEFAULT = 0;
    public const uint D3D11_BIND_VERTEX_BUFFER = 0x1;
    public const uint D3D11_BIND_INDEX_BUFFER = 0x2;
    public const uint D3D11_BIND_CONSTANT_BUFFER = 0x4;
    public const uint D3D11_BIND_SHADER_RESOURCE = 0x8;
    public const uint D3D11_BIND_RENDER_TARGET = 0x20;
    public const uint D3D11_BIND_DEPTH_STENCIL = 0x40;
    public const uint D3D11_RESOURCE_MISC_SHARED = 0x2;
    public const uint D3D11_RESOURCE_MISC_SHARED_NTHANDLE = 0x800;

    public const int D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST = 4;
    public const int D3D11_CLEAR_DEPTH = 1;
    public const int D3D11_INPUT_PER_VERTEX_DATA = 0;

    private static readonly Guid IidxgiResource = new("035f3ab4-482e-4e50-b41f-8a7f8bd8960b");
    private static readonly Guid IidxgiResource1 = new("30961379-4609-4a41-998e-54fe567ee0c1");

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IntPtr Slot(IntPtr obj, int index) => *((IntPtr*)*(IntPtr*)obj + index);

    public static int Call(IntPtr obj, int slot)
        => ((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(obj, slot))(obj);

    public static int Call(IntPtr obj, int slot, IntPtr a)
        => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(obj, slot))(obj, a);

    public static int Call(IntPtr obj, int slot, IntPtr a, IntPtr b)
        => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, int>)Slot(obj, slot))(obj, a, b);

    public static int Call(IntPtr obj, int slot, IntPtr a, IntPtr b, IntPtr c)
        => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, int>)Slot(obj, slot))(obj, a, b, c);

    public static int Call(IntPtr obj, int slot, IntPtr a, IntPtr b, IntPtr c, IntPtr d)
        => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, int>)Slot(obj, slot))(obj, a, b, c, d);

    public static int Call(IntPtr obj, int slot, IntPtr a, IntPtr b, IntPtr c, IntPtr d, IntPtr e)
        => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, int>)Slot(obj, slot))(obj, a, b, c, d, e);

    public static int Call(IntPtr obj, int slot, IntPtr a, IntPtr b, IntPtr c, IntPtr d, IntPtr e, IntPtr f)
        => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, int>)Slot(obj, slot))(obj, a, b, c, d, e, f);

    /// <summary>ID3D11DeviceContext methods return void, so no HRESULT is available.</summary>
    public static void Invoke(IntPtr obj, int slot)
        => ((delegate* unmanaged[Stdcall]<IntPtr, void>)Slot(obj, slot))(obj);

    public static void Invoke(IntPtr obj, int slot, IntPtr a)
        => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void>)Slot(obj, slot))(obj, a);

    public static void Invoke(IntPtr obj, int slot, IntPtr a, IntPtr b)
        => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, void>)Slot(obj, slot))(obj, a, b);

    public static void Invoke(IntPtr obj, int slot, IntPtr a, IntPtr b, IntPtr c)
        => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, void>)Slot(obj, slot))(obj, a, b, c);

    public static void Invoke(IntPtr obj, int slot, IntPtr a, IntPtr b, IntPtr c, IntPtr d)
        => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, void>)Slot(obj, slot))(obj, a, b, c, d);

    public static void Invoke(IntPtr obj, int slot, IntPtr a, IntPtr b, IntPtr c, IntPtr d, IntPtr e)
        => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, void>)Slot(obj, slot))(obj, a, b, c, d, e);

    public static void Invoke(IntPtr obj, int slot, IntPtr a, IntPtr b, IntPtr c, IntPtr d, IntPtr e, IntPtr f)
        => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, void>)Slot(obj, slot))(obj, a, b, c, d, e, f);

    public static int QueryInterface(IntPtr obj, in Guid iid, out IntPtr result)
    {
        IntPtr r = IntPtr.Zero;
        int hr;
        fixed (Guid* pIid = &iid)
            hr = ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Slot(obj, 0))(obj, pIid, &r);
        result = r;
        return hr;
    }

    public static uint AddRef(IntPtr obj)
        => ((delegate* unmanaged[Stdcall]<IntPtr, uint>)Slot(obj, 1))(obj);

    public static uint Release(IntPtr obj)
        => ((delegate* unmanaged[Stdcall]<IntPtr, uint>)Slot(obj, 2))(obj);

    public static void SafeRelease(ref IntPtr obj)
    {
        if (obj == IntPtr.Zero) return;
        Release(obj);
        obj = IntPtr.Zero;
    }

    public static IntPtr BlobPointer(IntPtr blob)
        => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)Slot(blob, 3))(blob);

    public static nuint BlobSize(IntPtr blob)
        => ((delegate* unmanaged[Stdcall]<IntPtr, nuint>)Slot(blob, 4))(blob);

    /// <summary>Obtains the legacy DXGI global shared handle of a D3D11_RESOURCE_MISC_SHARED resource.</summary>
    public static IntPtr GetSharedHandle(IntPtr texture)
    {
        int hr = QueryInterface(texture, IidxgiResource, out IntPtr dxgiResource);
        Check(hr, "QueryInterface(IDXGIResource)");
        try
        {
            hr = Call(dxgiResource, VTable.DxgiResource.GetSharedHandle, out IntPtr handle);
            Check(hr, "IDXGIResource::GetSharedHandle");
            return handle;
        }
        finally
        {
            SafeRelease(ref dxgiResource);
        }
    }

    public static int Call(IntPtr obj, int slot, out IntPtr result)
    {
        IntPtr r = IntPtr.Zero;
        int hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(obj, slot))(obj, (IntPtr)(&r));
        result = r;
        return hr;
    }

    /// <summary>
    /// 调用 (obj, a, b, out IntPtr result) 形式的 COM 方法：
    /// 如 <c>ID3D11Device::CreateTexture2D(desc, initialData, &amp;texture)</c> 与
    /// <c>CreateRenderTargetView(tex, desc, &amp;view)</c>。
    /// </summary>
    public static int Call3Out(IntPtr obj, int slot, IntPtr a, IntPtr b, out IntPtr result)
    {
        IntPtr r = IntPtr.Zero;
        int hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr*, int>)Slot(obj, slot))(
            obj, a, b, &r);
        result = r;
        return hr;
    }

    /// <summary>
    /// 调用 (obj, a, out IntPtr result, ...) 形式的 COM 方法，例如
    /// <c>IDXGIResource::GetSharedHandle(HANDLE *pSharedHandle)</c>：a=0 参数，out 指针在末尾。
    /// 这里保留给需要 (obj, out p) 的方法：slot 方法签名 (obj, IntPtr*, int)。
    /// </summary>
    public static int Call1Out(IntPtr obj, int slot, out IntPtr result)
    {
        IntPtr r = IntPtr.Zero;
        int hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Slot(obj, slot))(obj, &r);
        result = r;
        return hr;
    }

    public static void Check(int hr, string op)
    {
        if (hr < 0)
            throw new InvalidOperationException($"D3D11 {op} failed (HRESULT 0x{hr:X8}).");
    }
}

internal static class VTable
{
    public const int AddRef = 1;
    public const int Release = 2;

    public static class Device
    {
        public const int CreateBuffer = 3;
        public const int CreateTexture2D = 5;
        public const int CreateRenderTargetView = 9;
        public const int CreateDepthStencilView = 10;
        public const int CreateInputLayout = 11;
        public const int CreateVertexShader = 12;
        public const int CreatePixelShader = 15;
        public const int CreateDepthStencilState = 21;
        public const int CreateRasterizerState = 22;
        public const int GetImmediateContext = 40;
    }

    public static class Context
    {
        public const int VSSetConstantBuffers = 7;
        public const int PSSetShader = 9;
        public const int VSSetShader = 11;
        public const int DrawIndexed = 12;
        public const int IASetInputLayout = 17;
        public const int IASetVertexBuffers = 18;
        public const int IASetIndexBuffer = 19;
        public const int IASetPrimitiveTopology = 24;
        public const int OMSetRenderTargets = 33;
        public const int OMSetDepthStencilState = 36;
        public const int RSSetState = 43;
        public const int RSSetViewports = 44;
        public const int UpdateSubresource = 48;
        public const int ClearRenderTargetView = 50;
        public const int ClearDepthStencilView = 53;
        public const int Flush = 111;
    }

    public static class DxgiResource
    {
        public const int GetSharedHandle = 8;
    }

    public static class DxgiResource1
    {
        public const int CreateSharedHandle = 13;
    }

    public static class Blob
    {
        public const int GetBufferPointer = 3;
        public const int GetBufferSize = 4;
    }
}

[StructLayout(LayoutKind.Sequential)]
internal struct DxgiSampleDesc
{
    public uint Count;
    public uint Quality;
}

[StructLayout(LayoutKind.Sequential)]
internal struct D3D11Texture2DDesc
{
    public uint Width;
    public uint Height;
    public uint MipLevels;
    public uint ArraySize;
    public int Format;
    public DxgiSampleDesc SampleDesc;
    public uint Usage;
    public uint BindFlags;
    public uint CpuAccessFlags;
    public uint MiscFlags;
}
