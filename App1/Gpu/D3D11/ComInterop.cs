using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace App1.Gpu.D3D11;

/// <summary>Minimal, allocation-free COM vtable bindings for the subset of D3D11 / DXGI used by the demo.</summary>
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

    /// <summary>ID3D11DeviceContext methods all return void, so no HRESULT is available.</summary>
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

    /// <summary>
    /// Creates an NT shared handle for a resource created with
    /// <c>D3D11_RESOURCE_MISC_SHARED_NTHANDLE</c> (IDXGIResource1::CreateSharedHandle).
    /// </summary>
    public static IntPtr GetSharedNtHandle(IntPtr texture)
    {
        int hr = QueryInterface(texture, IidxgiResource1, out IntPtr dxgiResource1);
        Check(hr, "QueryInterface(IDXGIResource1)");
        try
        {
            // GENERIC_ALL (0x10000000) grants full access to the sharing process.
            hr = Call(dxgiResource1, VTable.DxgiResource1.CreateSharedHandle,
                IntPtr.Zero, (IntPtr)0x10000000, IntPtr.Zero, out IntPtr handle);
            Check(hr, "IDXGIResource1::CreateSharedHandle");
            return handle;
        }
        finally
        {
            SafeRelease(ref dxgiResource1);
        }
    }

    public static int Call(IntPtr obj, int slot, out IntPtr result)
    {
        IntPtr r = IntPtr.Zero;
        int hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(obj, slot))(obj, (IntPtr)(&r));
        result = r;
        return hr;
    }

    public static int Call(IntPtr obj, int slot, IntPtr a, out IntPtr result)
    {
        IntPtr* args = stackalloc IntPtr[1] { a };
        return CallOut(obj, slot, args, 1, out result);
    }

    public static int Call(IntPtr obj, int slot, IntPtr a, IntPtr b, out IntPtr result)
    {
        IntPtr* args = stackalloc IntPtr[2] { a, b };
        return CallOut(obj, slot, args, 2, out result);
    }

    public static int Call(IntPtr obj, int slot, IntPtr a, IntPtr b, IntPtr c, out IntPtr result)
    {
        IntPtr* args = stackalloc IntPtr[3] { a, b, c };
        return CallOut(obj, slot, args, 3, out result);
    }

    public static int Call(IntPtr obj, int slot, IntPtr a, IntPtr b, IntPtr c, IntPtr d, out IntPtr result)
    {
        IntPtr* args = stackalloc IntPtr[4] { a, b, c, d };
        return CallOut(obj, slot, args, 4, out result);
    }

    private static int CallOut(IntPtr obj, int slot, IntPtr* args, int count, out IntPtr result)
    {
        IntPtr r = IntPtr.Zero;
        IntPtr* stack = stackalloc IntPtr[5];
        for (int i = 0; i < 5; i++) stack[i] = IntPtr.Zero;
        for (int i = 0; i < count; i++) stack[i] = args[i];
        stack[count] = (IntPtr)(&r);
        int hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, int>)Slot(obj, slot))(
            obj, stack[0], stack[1], stack[2], stack[3], stack[4]);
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
        public const int CreateRasterizerState = 22;
        public const int CreateDepthStencilState = 21;
        public const int GetImmediateContext = 40;
    }

    public static class Context
    {
        public const int VSSetConstantBuffers = 7;
        public const int PSSetShader = 9;
        public const int VSSetShader = 11;
        public const int DrawIndexed = 12;
        public const int Draw = 13;
        public const int PSSetConstantBuffers = 16;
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
internal struct D3D11BufferDesc
{
    public uint ByteWidth;
    public uint Usage;
    public uint BindFlags;
    public uint CPUAccessFlags;
    public uint MiscFlags;
    public uint StructureByteStride;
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
    public uint CPUAccessFlags;
    public uint MiscFlags;
}

[StructLayout(LayoutKind.Sequential)]
internal struct D3D11SubresourceData
{
    public IntPtr Data;
    public uint RowPitch;
    public uint DepthPitch;
}

[StructLayout(LayoutKind.Sequential)]
internal struct D3D11Viewport
{
    public float X;
    public float Y;
    public float Width;
    public float Height;
    public float MinDepth;
    public float MaxDepth;
}

[StructLayout(LayoutKind.Sequential)]
internal struct D3D11InputElementDesc
{
    public IntPtr SemanticName;
    public uint SemanticIndex;
    public int Format;
    public uint InputSlot;
    public uint AlignedByteOffset;
    public uint InputSlotClass;
    public uint InstanceDataStepRate;
}

[StructLayout(LayoutKind.Sequential)]
internal struct D3D11RasterizerDesc
{
    public int FillMode;
    public int CullMode;
    public int FrontCounterClockwise;
    public int DepthBias;
    public float DepthBiasClamp;
    public float SlopeScaledDepthBias;
    public int DepthClipEnable;
    public int ScissorEnable;
    public int MultisampleEnable;
    public int AntialiasedLineEnable;
}

[StructLayout(LayoutKind.Sequential)]
internal struct D3D11DepthStencilOpDesc
{
    public int StencilFailOp;
    public int StencilDepthFailOp;
    public int StencilPassOp;
    public int StencilFunc;
}

[StructLayout(LayoutKind.Sequential)]
internal struct D3D11DepthStencilDesc
{
    public int DepthEnable;
    public int DepthWriteMask;
    public int DepthFunc;
    public int StencilEnable;
    public byte StencilReadMask;
    public byte StencilWriteMask;
    public ushort Padding;
    public D3D11DepthStencilOpDesc FrontFace;
    public D3D11DepthStencilOpDesc BackFace;
}
