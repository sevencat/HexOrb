using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace App1.Gpu.D3D11;

/// <summary>Input layout element description (position / normal / color / ...).</summary>
public readonly record struct InputElement(string SemanticName, uint SemanticIndex, int Format, uint AlignedByteOffset);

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
    public IntPtr RasterizerState { get; }
    public IntPtr DepthStencilState { get; }
    public bool IsDisposed => Device == IntPtr.Zero;

    private D3D11Context(IntPtr device, IntPtr context)
    {
        Device = device;
        Context = context;

        var rasterizerDesc = new D3D11RasterizerDesc
        {
            FillMode = 3,       // D3D11_FILL_SOLID
            CullMode = 1,       // D3D11_CULL_NONE (depth test handles occlusion)
            DepthClipEnable = 1
        };
        RasterizerState = CreateRasterizerState(rasterizerDesc);

        var depthDesc = new D3D11DepthStencilDesc
        {
            DepthEnable = 1,
            DepthWriteMask = 1, // ALL
            DepthFunc = 2,      // LESS
            StencilEnable = 0,
            StencilReadMask = 0xFF,
            StencilWriteMask = 0xFF,
            FrontFace = new D3D11DepthStencilOpDesc { StencilFailOp = 1, StencilDepthFailOp = 1, StencilPassOp = 1, StencilFunc = 8 },
            BackFace = new D3D11DepthStencilOpDesc { StencilFailOp = 1, StencilDepthFailOp = 1, StencilPassOp = 1, StencilFunc = 8 }
        };
        DepthStencilState = CreateDepthStencilState(depthDesc);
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

    /// <summary>Returns the DXGI adapter LUID (low part + high part) of this device.</summary>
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

    public static byte[] CompileShader(string hlsl, string entryPoint, string target)
    {
        byte[] src = Encoding.ASCII.GetBytes(hlsl + "\0");
        byte[] entry = Encoding.ASCII.GetBytes(entryPoint + "\0");
        byte[] profile = Encoding.ASCII.GetBytes(target + "\0");

        IntPtr code, errors;
        int hr;
        fixed (byte* pSrc = src, pEntry = entry, pProfile = profile)
        {
            hr = Native.D3DCompile((IntPtr)pSrc, (UIntPtr)(src.Length - 1), IntPtr.Zero,
                IntPtr.Zero, IntPtr.Zero, (IntPtr)pEntry, (IntPtr)pProfile,
                0, 0, out code, out errors);
        }

        string? message = null;
        if (errors != IntPtr.Zero)
        {
            nuint size = Com.BlobSize(errors);
            if (size > 1)
                message = Marshal.PtrToStringAnsi(Com.BlobPointer(errors), (int)size - 1);
            Com.Release(errors);
        }

        if (hr < 0 || code == IntPtr.Zero)
            throw new InvalidOperationException($"HLSL compile failed for {entryPoint} ({target}) [0x{hr:X8}]: {message}");

        try
        {
            nuint size = Com.BlobSize(code);
            byte[] bytecode = new byte[size];
            Marshal.Copy(Com.BlobPointer(code), bytecode, 0, bytecode.Length);
            return bytecode;
        }
        finally
        {
            Com.Release(code);
        }
    }

    public IntPtr CreateVertexShader(byte[] bytecode)
    {
        IntPtr shader;
        fixed (byte* p = bytecode)
            Com.Check(Com.Call(Device, VTable.Device.CreateVertexShader, (IntPtr)p, (IntPtr)bytecode.Length,
                IntPtr.Zero, out shader), "ID3D11Device::CreateVertexShader");
        return Track(shader);
    }

    public IntPtr CreatePixelShader(byte[] bytecode)
    {
        IntPtr shader;
        fixed (byte* p = bytecode)
            Com.Check(Com.Call(Device, VTable.Device.CreatePixelShader, (IntPtr)p, (IntPtr)bytecode.Length,
                IntPtr.Zero, out shader), "ID3D11Device::CreatePixelShader");
        return Track(shader);
    }

    public IntPtr CreateInputLayout(ReadOnlySpan<InputElement> elements, byte[] vertexShaderBytecode)
    {
        var names = new IntPtr[elements.Length];
        try
        {
            var descs = new D3D11InputElementDesc[elements.Length];
            for (int i = 0; i < elements.Length; i++)
            {
                names[i] = Marshal.StringToHGlobalAnsi(elements[i].SemanticName);
                descs[i] = new D3D11InputElementDesc
                {
                    SemanticName = names[i],
                    SemanticIndex = elements[i].SemanticIndex,
                    Format = elements[i].Format,
                    InputSlot = 0,
                    AlignedByteOffset = elements[i].AlignedByteOffset,
                    InputSlotClass = Com.D3D11_INPUT_PER_VERTEX_DATA,
                    InstanceDataStepRate = 0
                };
            }

            fixed (D3D11InputElementDesc* pDescs = descs)
            fixed (byte* pCode = vertexShaderBytecode)
            {
                Com.Check(Com.Call(Device, VTable.Device.CreateInputLayout,
                    (IntPtr)pDescs, (IntPtr)descs.Length, (IntPtr)pCode, (IntPtr)vertexShaderBytecode.Length,
                    out IntPtr layout), "ID3D11Device::CreateInputLayout");
                return Track(layout);
            }
        }
        finally
        {
            foreach (var n in names)
                if (n != IntPtr.Zero) Marshal.FreeHGlobal(n);
        }
    }

    public IntPtr CreateBuffer<T>(ReadOnlySpan<T> data, uint bindFlags, uint usage = Com.D3D11_USAGE_DEFAULT,
        uint cpuAccess = 0) where T : unmanaged
    {
        var desc = new D3D11BufferDesc
        {
            ByteWidth = (uint)(data.Length * sizeof(T)),
            Usage = usage,
            BindFlags = bindFlags,
            CPUAccessFlags = cpuAccess
        };

        fixed (T* pData = data)
        {
            var initial = new D3D11SubresourceData { Data = (IntPtr)pData };
            Com.Check(Com.Call(Device, VTable.Device.CreateBuffer,
                (IntPtr)(&desc), (IntPtr)(&initial), out IntPtr buffer), "ID3D11Device::CreateBuffer");
            return Track(buffer);
        }
    }

    internal IntPtr CreateTexture2D(in D3D11Texture2DDesc desc)
    {
        IntPtr texture;
        fixed (D3D11Texture2DDesc* p = &desc)
            Com.Check(Com.Call(Device, VTable.Device.CreateTexture2D, (IntPtr)p, IntPtr.Zero, out texture),
                "ID3D11Device::CreateTexture2D");
        return Track(texture);
    }

    public IntPtr CreateRenderTargetView(IntPtr texture)
    {
        Com.Check(Com.Call(Device, VTable.Device.CreateRenderTargetView, texture, IntPtr.Zero, out IntPtr view),
            "ID3D11Device::CreateRenderTargetView");
        return Track(view);
    }

    public IntPtr CreateDepthStencilView(IntPtr texture)
    {
        Com.Check(Com.Call(Device, VTable.Device.CreateDepthStencilView, texture, IntPtr.Zero, out IntPtr view),
            "ID3D11Device::CreateDepthStencilView");
        return Track(view);
    }

    private IntPtr CreateRasterizerState(in D3D11RasterizerDesc desc)
    {
        IntPtr state;
        fixed (D3D11RasterizerDesc* p = &desc)
            Com.Check(Com.Call(Device, VTable.Device.CreateRasterizerState, (IntPtr)p, out state),
                "ID3D11Device::CreateRasterizerState");
        return Track(state);
    }

    private IntPtr CreateDepthStencilState(in D3D11DepthStencilDesc desc)
    {
        IntPtr state;
        fixed (D3D11DepthStencilDesc* p = &desc)
            Com.Check(Com.Call(Device, VTable.Device.CreateDepthStencilState, (IntPtr)p, out state),
                "ID3D11Device::CreateDepthStencilState");
        return Track(state);
    }

    /// <summary>
    /// Creates a shared RGBA8 render target texture on the shared device, returning its
    /// DXGI global shared handle so AwAUI can import it via GpuInteropFeature.ImportTexture.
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

    /// <summary>
    /// Creates a shared RGBA8 render target with an NT shared handle
    /// (<c>D3D11_RESOURCE_MISC_SHARED_NTHANDLE</c> + IDXGIResource1::CreateSharedHandle).
    /// The NT handle can be imported by a Vulkan image via
    /// <c>VK_EXTERNAL_MEMORY_HANDLE_TYPE_D3D11_TEXTURE_BIT</c> and opened by AwAUI via
    /// OpenSharedResource1.
    /// </summary>
    public IntPtr CreateSharedNtRenderTarget(int width, int height, out IntPtr renderTargetView,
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
            MiscFlags = Com.D3D11_RESOURCE_MISC_SHARED | Com.D3D11_RESOURCE_MISC_SHARED_NTHANDLE
        };
        IntPtr texture = CreateTexture2D(desc);
        renderTargetView = CreateRenderTargetView(texture);
        sharedHandle = Com.GetSharedNtHandle(texture);
        return texture;
    }

    public IntPtr CreateDepthBuffer(int width, int height, out IntPtr depthStencilView)
    {
        var desc = new D3D11Texture2DDesc
        {
            Width = (uint)Math.Max(1, width),
            Height = (uint)Math.Max(1, height),
            MipLevels = 1,
            ArraySize = 1,
            Format = 45, // DXGI_FORMAT_D24_UNORM_S8_UINT
            SampleDesc = new DxgiSampleDesc { Count = 1, Quality = 0 },
            Usage = Com.D3D11_USAGE_DEFAULT,
            BindFlags = Com.D3D11_BIND_DEPTH_STENCIL
        };
        IntPtr texture = CreateTexture2D(desc);
        depthStencilView = CreateDepthStencilView(texture);
        return texture;
    }

    public void ApplyDefaultStates()
    {
        Com.Invoke(Context, VTable.Context.RSSetState, RasterizerState);
        Com.Invoke(Context, VTable.Context.OMSetDepthStencilState, DepthStencilState, IntPtr.Zero);
    }

    public void SetRenderTargets(IntPtr rtv, IntPtr dsv)
        => Com.Invoke(Context, VTable.Context.OMSetRenderTargets, (IntPtr)1, (IntPtr)(&rtv), dsv);

    public void SetViewport(float width, float height)
    {
        var vp = new D3D11Viewport { Width = width, Height = height, MinDepth = 0, MaxDepth = 1 };
        Com.Invoke(Context, VTable.Context.RSSetViewports, (IntPtr)1, (IntPtr)(&vp));
    }

    public void ClearRenderTarget(IntPtr rtv, float r, float g, float b, float a = 1f)
    {
        float* color = stackalloc float[4] { r, g, b, a };
        Com.Invoke(Context, VTable.Context.ClearRenderTargetView, rtv, (IntPtr)color);
    }

    public void ClearDepth(IntPtr dsv, float depth = 1f)
    {
        // ID3D11DeviceContext::ClearDepthStencilView takes a FLOAT Depth by value,
        // so it must be called with a float in the right ABI register (not IntPtr).
        var fn = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, float, byte, void>)
            Com.Slot(Context, VTable.Context.ClearDepthStencilView);
        fn(Context, dsv, Com.D3D11_CLEAR_DEPTH, depth, 0);
    }

    public void SetShaders(IntPtr vertexShader, IntPtr pixelShader)
    {
        Com.Invoke(Context, VTable.Context.VSSetShader, vertexShader, IntPtr.Zero, IntPtr.Zero);
        Com.Invoke(Context, VTable.Context.PSSetShader, pixelShader, IntPtr.Zero, IntPtr.Zero);
    }

    public void SetInputLayout(IntPtr layout)
        => Com.Invoke(Context, VTable.Context.IASetInputLayout, layout);

    public void SetVertexBuffer(IntPtr buffer, uint stride)
    {
        uint offset = 0;
        Com.Invoke(Context, VTable.Context.IASetVertexBuffers, IntPtr.Zero, (IntPtr)1,
            (IntPtr)(&buffer), (IntPtr)(&stride), (IntPtr)(&offset));
    }

    public void SetIndexBuffer(IntPtr buffer)
        => Com.Invoke(Context, VTable.Context.IASetIndexBuffer, buffer, (IntPtr)Com.DXGI_FORMAT_R32_UINT, IntPtr.Zero);

    public void SetPrimitiveTopology(int topology)
        => Com.Invoke(Context, VTable.Context.IASetPrimitiveTopology, (IntPtr)topology);

    public void SetConstantBuffer(IntPtr buffer, int slot = 0)
        => Com.Invoke(Context, VTable.Context.VSSetConstantBuffers, (IntPtr)slot, (IntPtr)1, (IntPtr)(&buffer));

    public void SetPixelConstantBuffer(IntPtr buffer, int slot = 0)
        => Com.Invoke(Context, VTable.Context.PSSetConstantBuffers, (IntPtr)slot, (IntPtr)1, (IntPtr)(&buffer));

    public void Draw(int vertexCount, int startVertex = 0)
        => Com.Invoke(Context, VTable.Context.Draw, (IntPtr)vertexCount, (IntPtr)startVertex);

    public void UpdateBuffer(IntPtr buffer, ReadOnlySpan<byte> data)
    {
        fixed (byte* p = data)
        {
            Com.Invoke(Context, VTable.Context.UpdateSubresource, buffer, IntPtr.Zero, IntPtr.Zero,
                (IntPtr)p, (IntPtr)(uint)data.Length, IntPtr.Zero);
        }
    }

    public void DrawIndexed(int indexCount, int startIndex = 0, int baseVertex = 0)
        => Com.Invoke(Context, VTable.Context.DrawIndexed, (IntPtr)indexCount,
            (IntPtr)startIndex, (IntPtr)baseVertex);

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

    private static class Native
    {
        [DllImport("d3dcompiler_47.dll", EntryPoint = "D3DCompile", CallingConvention = CallingConvention.StdCall)]
        public static extern int D3DCompile(IntPtr src, UIntPtr srcSize, IntPtr sourceName,
            IntPtr defines, IntPtr include, IntPtr entryPoint, IntPtr target,
            uint flags1, uint flags2, out IntPtr code, out IntPtr errors);
    }
}
