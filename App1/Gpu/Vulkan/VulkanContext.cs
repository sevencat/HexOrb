using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace App1.Gpu.Vulkan;

/// <summary>
/// Owns a native Vulkan device (via <c>vulkan-1.dll</c>) and renders the demo's lit cube
/// into a D3D11 shared NT-handle texture imported with
/// <c>VK_EXTERNAL_MEMORY_HANDLE_TYPE_D3D11_TEXTURE_BIT</c>. Everything is offscreen:
/// one render pass, a graphics pipeline with push constants, one command buffer and a
/// fence that is waited on so D3D11/AwAUI can safely sample the texture afterwards.
/// </summary>
public sealed unsafe class VulkanContext : IDisposable
{
    private const uint VulkanApiVersion11 = 0x00401000; // VK_MAKE_API_VERSION(0, 1, 1, 0)
    private const int PushConstantSize = 128;            // two mat4: WorldViewProj + World

    private IntPtr _instance;
    private IntPtr _physicalDevice;
    private IntPtr _device;
    private IntPtr _queue;
    private uint _queueFamily;

    private IntPtr _commandPool;
    private IntPtr _commandBuffer;
    private IntPtr _fence;

    private IntPtr _renderPass;
    private IntPtr _pipelineLayout;
    private IntPtr _pipeline;

    private IntPtr _vertexBuffer;
    private IntPtr _vertexMemory;
    private IntPtr _indexBuffer;
    private IntPtr _indexMemory;
    private uint _indexCount;

    private IntPtr _colorImage;
    private IntPtr _colorView;
    private IntPtr _importedMemory;
    private IntPtr _depthImage;
    private IntPtr _depthMemory;
    private IntPtr _depthView;
    private IntPtr _framebuffer;
    private uint _width;
    private uint _height;

    private VkPhysicalDeviceMemoryProperties _memoryProperties;
    private delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr, VkMemoryWin32HandlePropertiesKHR*, int> _getMemoryWin32HandleProperties;
    private bool _disposed;

    public string DeviceName { get; private set; } = "";
    public string ApiVersionText { get; private set; } = "";
    public bool HasSurface => _framebuffer != IntPtr.Zero;
    public bool HasPipeline => _pipeline != IntPtr.Zero;

    public VulkanContext(ulong? preferredAdapterLuid = null)
    {
        CreateInstance();
        try
        {
            SelectPhysicalDevice(preferredAdapterLuid);
            CreateDevice();
            CreateCommandObjects();
            CreateRenderPass();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void CreateInstance()
    {
        var appInfo = new VkApplicationInfo
        {
            SType = Vk.VK_STRUCTURE_TYPE_APPLICATION_INFO,
            ApplicationVersion = 1,
            EngineVersion = 1,
            ApiVersion = VulkanApiVersion11
        };
        var createInfo = new VkInstanceCreateInfo
        {
            SType = Vk.VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO,
            PApplicationInfo = (IntPtr)(&appInfo)
        };
        IntPtr instance;
        int result = Vk.vkCreateInstance(&createInfo, IntPtr.Zero, &instance);
        if (result != Vk.VK_SUCCESS || instance == IntPtr.Zero)
            throw new InvalidOperationException($"vkCreateInstance 失败 (VkResult {result})。");
        _instance = instance;
    }

    private void SelectPhysicalDevice(ulong? preferredAdapterLuid)
    {
        uint deviceCount = 0;
        Vk.vkEnumeratePhysicalDevices(_instance, &deviceCount, null);
        if (deviceCount == 0)
            throw new InvalidOperationException("系统没有可用的 Vulkan 物理设备（请检查显卡驱动）。");

        var devices = new IntPtr[deviceCount];
        fixed (IntPtr* pDevices = devices)
            Vk.vkEnumeratePhysicalDevices(_instance, &deviceCount, pDevices);

        bool found = false;
        byte* props = stackalloc byte[1024];
        byte* props2 = stackalloc byte[2048];
        for (int i = 0; i < devices.Length; i++)
        {
            IntPtr candidate = devices[i];
            if (!TryGetGraphicsQueueFamily(candidate, out uint queueFamily))
                continue;
            if (!SupportsDeviceExtension(candidate, "VK_KHR_external_memory_win32"))
                continue;

            Vk.vkGetPhysicalDeviceProperties(candidate, props);
            uint apiVersion = *(uint*)props;
            string name = Marshal.PtrToStringUTF8((IntPtr)(props + 20)) ?? "Vulkan Device";

            // Cross-API shared textures only work on the same physical GPU as AwAUI's D3D11
            // device (DXGI adapter LUID). This matters on laptops with an iGPU + dGPU.
            bool luidMatches = false;
            if (preferredAdapterLuid.HasValue)
            {
                new Span<byte>(props2, 2048).Clear();
                *(int*)props2 = 1000059001; // VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PROPERTIES_2
                var idProps = new VkPhysicalDeviceIDProperties
                {
                    SType = 1000071004 // VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ID_PROPERTIES
                };
                *(IntPtr*)(props2 + 8) = (IntPtr)(&idProps);
                Vk.vkGetPhysicalDeviceProperties2(candidate, props2);
                if (idProps.DeviceLuidValid != 0)
                {
                    ulong luid = *(ulong*)idProps.DeviceLuid;
                    luidMatches = luid == preferredAdapterLuid.Value;
                }
            }

            if (!luidMatches && found)
                continue;

            _physicalDevice = candidate;
            _queueFamily = queueFamily;
            DeviceName = name;
            ApiVersionText = $"{((apiVersion >> 22) & 0x7F)}.{((apiVersion >> 12) & 0x3FF)}";
            VkPhysicalDeviceMemoryProperties memoryProperties;
            Vk.vkGetPhysicalDeviceMemoryProperties(candidate, &memoryProperties);
            _memoryProperties = memoryProperties;
            found = true;
            if (luidMatches) break;
        }

        if (!found)
            throw new InvalidOperationException(
                "没有找到支持图形队列和 VK_KHR_external_memory_win32 的 Vulkan 物理设备。");
    }

    private static bool TryGetGraphicsQueueFamily(IntPtr physicalDevice, out uint family)
    {
        uint count = 0;
        Vk.vkGetPhysicalDeviceQueueFamilyProperties(physicalDevice, &count, null);
        if (count == 0) { family = 0; return false; }

        var properties = new VkQueueFamilyProperties[count];
        fixed (VkQueueFamilyProperties* pProperties = properties)
            Vk.vkGetPhysicalDeviceQueueFamilyProperties(physicalDevice, &count, pProperties);

        for (int i = 0; i < properties.Length; i++)
        {
            if ((properties[i].QueueFlags & Vk.VK_QUEUE_GRAPHICS_BIT) != 0 && properties[i].QueueCount > 0)
            {
                family = (uint)i;
                return true;
            }
        }
        family = 0;
        return false;
    }

    private static bool SupportsDeviceExtension(IntPtr physicalDevice, string extensionName)
    {
        uint count = 0;
        Vk.vkEnumerateDeviceExtensionProperties(physicalDevice, IntPtr.Zero, &count, null);
        if (count == 0) return false;

        var extensions = new VkExtensionProperties[count];
        fixed (VkExtensionProperties* pExtensions = extensions)
        {
            Vk.vkEnumerateDeviceExtensionProperties(physicalDevice, IntPtr.Zero, &count, pExtensions);
            for (int i = 0; i < extensions.Length; i++)
            {
                string name = Marshal.PtrToStringAnsi((IntPtr)pExtensions[i].ExtensionName) ?? "";
                if (name == extensionName) return true;
            }
        }
        return false;
    }

    private void CreateDevice()
    {
        float priority = 1f;
        var queueInfo = new VkDeviceQueueCreateInfo
        {
            SType = Vk.VK_STRUCTURE_TYPE_DEVICE_QUEUE_CREATE_INFO,
            QueueFamilyIndex = _queueFamily,
            QueueCount = 1,
            PQueuePriorities = (IntPtr)(&priority)
        };

        IntPtr extensionName = Marshal.StringToHGlobalAnsi("VK_KHR_external_memory_win32");
        try
        {
            var deviceInfo = new VkDeviceCreateInfo
            {
                SType = Vk.VK_STRUCTURE_TYPE_DEVICE_CREATE_INFO,
                QueueCreateInfoCount = 1,
                PQueueCreateInfos = (IntPtr)(&queueInfo),
                EnabledExtensionCount = 1,
                PpEnabledExtensionNames = (IntPtr)(&extensionName)
            };

            IntPtr device;
            int result = Vk.vkCreateDevice(_physicalDevice, &deviceInfo, IntPtr.Zero, &device);
            if (result != Vk.VK_SUCCESS || device == IntPtr.Zero)
                throw new InvalidOperationException($"vkCreateDevice 失败 (VkResult {result})。");
            _device = device;
        }
        finally
        {
            Marshal.FreeHGlobal(extensionName);
        }

        IntPtr queue;
        Vk.vkGetDeviceQueue(_device, _queueFamily, 0, &queue);
        if (queue == IntPtr.Zero)
            throw new InvalidOperationException("vkGetDeviceQueue 返回空队列。");
        _queue = queue;

        IntPtr procName = Marshal.StringToHGlobalAnsi("vkGetMemoryWin32HandlePropertiesKHR");
        IntPtr proc = Vk.vkGetDeviceProcAddr(_device, procName);
        Marshal.FreeHGlobal(procName);
        if (proc == IntPtr.Zero)
            throw new InvalidOperationException("Vulkan 设备不支持 vkGetMemoryWin32HandlePropertiesKHR。");
        _getMemoryWin32HandleProperties =
            (delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr, VkMemoryWin32HandlePropertiesKHR*, int>)proc;
    }

    private void CreateCommandObjects()
    {
        var poolInfo = new VkCommandPoolCreateInfo
        {
            SType = Vk.VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO,
            Flags = Vk.VK_COMMAND_POOL_CREATE_RESET_COMMAND_BUFFER_BIT,
            QueueFamilyIndex = _queueFamily
        };
        IntPtr pool;
        int result = Vk.vkCreateCommandPool(_device, &poolInfo, IntPtr.Zero, &pool);
        if (result != Vk.VK_SUCCESS)
            throw new InvalidOperationException($"vkCreateCommandPool 失败 (VkResult {result})。");
        _commandPool = pool;

        var allocInfo = new VkCommandBufferAllocateInfo
        {
            SType = Vk.VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO,
            CommandPool = _commandPool,
            Level = Vk.VK_COMMAND_BUFFER_LEVEL_PRIMARY,
            CommandBufferCount = 1
        };
        IntPtr commandBuffer;
        result = Vk.vkAllocateCommandBuffers(_device, &allocInfo, &commandBuffer);
        if (result != Vk.VK_SUCCESS)
            throw new InvalidOperationException($"vkAllocateCommandBuffers 失败 (VkResult {result})。");
        _commandBuffer = commandBuffer;

        var fenceInfo = new VkFenceCreateInfo { SType = Vk.VK_STRUCTURE_TYPE_FENCE_CREATE_INFO };
        IntPtr fence;
        result = Vk.vkCreateFence(_device, &fenceInfo, IntPtr.Zero, &fence);
        if (result != Vk.VK_SUCCESS)
            throw new InvalidOperationException($"vkCreateFence 失败 (VkResult {result})。");
        _fence = fence;
    }

    private void CreateRenderPass()
    {
        // Color attachment: the imported D3D11 texture, kept in GENERAL layout so it can be
        // shared with another API.
        var attachments = stackalloc VkAttachmentDescription[2];
        attachments[0] = new VkAttachmentDescription
        {
            Format = Vk.VK_FORMAT_R8G8B8A8_UNORM,
            Samples = Vk.VK_SAMPLE_COUNT_1_BIT,
            LoadOp = Vk.VK_ATTACHMENT_LOAD_OP_CLEAR,
            StoreOp = Vk.VK_ATTACHMENT_STORE_OP_STORE,
            StencilLoadOp = 0,
            StencilStoreOp = 0,
            InitialLayout = Vk.VK_IMAGE_LAYOUT_GENERAL,
            FinalLayout = Vk.VK_IMAGE_LAYOUT_GENERAL
        };
        attachments[1] = new VkAttachmentDescription
        {
            Format = Vk.VK_FORMAT_D32_SFLOAT,
            Samples = Vk.VK_SAMPLE_COUNT_1_BIT,
            LoadOp = Vk.VK_ATTACHMENT_LOAD_OP_CLEAR,
            StoreOp = Vk.VK_ATTACHMENT_STORE_OP_DONT_CARE,
            StencilLoadOp = 0,
            StencilStoreOp = 0,
            InitialLayout = Vk.VK_IMAGE_LAYOUT_UNDEFINED,
            FinalLayout = Vk.VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL
        };

        var colorRef = new VkAttachmentReference
        {
            Attachment = 0,
            Layout = Vk.VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL
        };
        var depthRef = new VkAttachmentReference
        {
            Attachment = 1,
            Layout = Vk.VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL
        };

        var subpass = new VkSubpassDescription
        {
            PipelineBindPoint = Vk.VK_PIPELINE_BIND_POINT_GRAPHICS,
            ColorAttachmentCount = 1,
            PColorAttachments = (IntPtr)(&colorRef),
            PDepthStencilAttachment = (IntPtr)(&depthRef)
        };

        var dependencies = stackalloc VkSubpassDependency[2];
        dependencies[0] = new VkSubpassDependency
        {
            SrcSubpass = Vk.VK_SUBPASS_EXTERNAL,
            DstSubpass = 0,
            SrcStageMask = Vk.VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT,
            DstStageMask = Vk.VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT,
            SrcAccessMask = 0,
            DstAccessMask = Vk.VK_ACCESS_COLOR_ATTACHMENT_WRITE_BIT
        };
        dependencies[1] = new VkSubpassDependency
        {
            SrcSubpass = 0,
            DstSubpass = Vk.VK_SUBPASS_EXTERNAL,
            SrcStageMask = Vk.VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT,
            DstStageMask = Vk.VK_PIPELINE_STAGE_BOTTOM_OF_PIPE_BIT,
            SrcAccessMask = Vk.VK_ACCESS_COLOR_ATTACHMENT_WRITE_BIT,
            DstAccessMask = 0
        };

        var renderPassInfo = new VkRenderPassCreateInfo
        {
            SType = Vk.VK_STRUCTURE_TYPE_RENDER_PASS_CREATE_INFO,
            AttachmentCount = 2,
            PAttachments = (IntPtr)attachments,
            SubpassCount = 1,
            PSubpasses = (IntPtr)(&subpass),
            DependencyCount = 2,
            PDependencies = (IntPtr)dependencies
        };

        IntPtr renderPass;
        int result = Vk.vkCreateRenderPass(_device, &renderPassInfo, IntPtr.Zero, &renderPass);
        if (result != Vk.VK_SUCCESS)
            throw new InvalidOperationException($"vkCreateRenderPass 失败 (VkResult {result})。");
        _renderPass = renderPass;
    }

    /// <summary>
    /// Builds the graphics pipeline for the interleaved position/normal/color float3 vertex
    /// layout (stride 36) with two mat4 push constants, and uploads the geometry.
    /// </summary>
    public void InitializePipeline(byte[] vertexSpirv, byte[] fragmentSpirv, float[] vertices, uint[] indices)
    {
        IntPtr vertexShader = CreateShaderModule(vertexSpirv);
        IntPtr fragmentShader = IntPtr.Zero;
        IntPtr entryPoint = IntPtr.Zero;
        try
        {
            fragmentShader = CreateShaderModule(fragmentSpirv);
            entryPoint = Marshal.StringToHGlobalAnsi("main");

            var pushRange = new VkPushConstantRange
            {
                StageFlags = Vk.VK_SHADER_STAGE_VERTEX_BIT,
                Offset = 0,
                Size = PushConstantSize
            };
            var layoutInfo = new VkPipelineLayoutCreateInfo
            {
                SType = Vk.VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO,
                PushConstantRangeCount = 1,
                PPushConstantRanges = (IntPtr)(&pushRange)
            };
            IntPtr pipelineLayout;
            int result = Vk.vkCreatePipelineLayout(_device, &layoutInfo, IntPtr.Zero, &pipelineLayout);
            if (result != Vk.VK_SUCCESS)
                throw new InvalidOperationException($"vkCreatePipelineLayout 失败 (VkResult {result})。");
            _pipelineLayout = pipelineLayout;

            var stages = stackalloc VkPipelineShaderStageCreateInfo[2];
            stages[0] = new VkPipelineShaderStageCreateInfo
            {
                SType = Vk.VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO,
                Stage = Vk.VK_SHADER_STAGE_VERTEX_BIT,
                Module = vertexShader,
                PName = entryPoint
            };
            stages[1] = new VkPipelineShaderStageCreateInfo
            {
                SType = Vk.VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO,
                Stage = Vk.VK_SHADER_STAGE_FRAGMENT_BIT,
                Module = fragmentShader,
                PName = entryPoint
            };

            var binding = new VkVertexInputBindingDescription
            {
                Binding = 0,
                Stride = 9 * sizeof(float),
                InputRate = Vk.VK_VERTEX_INPUT_RATE_VERTEX
            };
            var attributes = stackalloc VkVertexInputAttributeDescription[3];
            attributes[0] = new VkVertexInputAttributeDescription
            {
                Location = 0, Binding = 0, Format = Vk.VK_FORMAT_R32G32B32_SFLOAT, Offset = 0
            };
            attributes[1] = new VkVertexInputAttributeDescription
            {
                Location = 1, Binding = 0, Format = Vk.VK_FORMAT_R32G32B32_SFLOAT, Offset = 12
            };
            attributes[2] = new VkVertexInputAttributeDescription
            {
                Location = 2, Binding = 0, Format = Vk.VK_FORMAT_R32G32B32_SFLOAT, Offset = 24
            };
            var vertexInput = new VkPipelineVertexInputStateCreateInfo
            {
                SType = Vk.VK_STRUCTURE_TYPE_PIPELINE_VERTEX_INPUT_STATE_CREATE_INFO,
                VertexBindingDescriptionCount = 1,
                PVertexBindingDescriptions = (IntPtr)(&binding),
                VertexAttributeDescriptionCount = 3,
                PVertexAttributeDescriptions = (IntPtr)attributes
            };

            var inputAssembly = new VkPipelineInputAssemblyStateCreateInfo
            {
                SType = Vk.VK_STRUCTURE_TYPE_PIPELINE_INPUT_ASSEMBLY_STATE_CREATE_INFO,
                Topology = Vk.VK_PRIMITIVE_TOPOLOGY_TRIANGLE_LIST
            };

            var dummyViewport = new VkViewport { Width = 1, Height = 1, MaxDepth = 1 };
            var dummyScissor = new VkRect2D { Extent = new VkExtent2D { Width = 1, Height = 1 } };
            var viewportState = new VkPipelineViewportStateCreateInfo
            {
                SType = Vk.VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_STATE_CREATE_INFO,
                ViewportCount = 1,
                PViewports = (IntPtr)(&dummyViewport),
                ScissorCount = 1,
                PScissors = (IntPtr)(&dummyScissor)
            };

            var rasterizer = new VkPipelineRasterizationStateCreateInfo
            {
                SType = Vk.VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_STATE_CREATE_INFO,
                PolygonMode = Vk.VK_POLYGON_MODE_FILL,
                CullMode = Vk.VK_CULL_MODE_NONE,
                FrontFace = Vk.VK_FRONT_FACE_COUNTER_CLOCKWISE,
                LineWidth = 1f
            };

            var multisample = new VkPipelineMultisampleStateCreateInfo
            {
                SType = Vk.VK_STRUCTURE_TYPE_PIPELINE_MULTISAMPLE_STATE_CREATE_INFO,
                RasterizationSamples = Vk.VK_SAMPLE_COUNT_1_BIT
            };

            var depthStencil = new VkPipelineDepthStencilStateCreateInfo
            {
                SType = Vk.VK_STRUCTURE_TYPE_PIPELINE_DEPTH_STENCIL_STATE_CREATE_INFO,
                DepthTestEnable = 1,
                DepthWriteEnable = 1,
                DepthCompareOp = Vk.VK_COMPARE_OP_LESS
            };

            var blendAttachment = new VkPipelineColorBlendAttachmentState
            {
                BlendEnable = 0,
                ColorWriteMask = Vk.VK_COLOR_COMPONENT_RGBA
            };
            var colorBlend = new VkPipelineColorBlendStateCreateInfo
            {
                SType = Vk.VK_STRUCTURE_TYPE_PIPELINE_COLOR_BLEND_STATE_CREATE_INFO,
                AttachmentCount = 1,
                PAttachments = (IntPtr)(&blendAttachment)
            };

            var dynamicStates = stackalloc int[2]
            {
                Vk.VK_DYNAMIC_STATE_VIEWPORT,
                Vk.VK_DYNAMIC_STATE_SCISSOR
            };
            var dynamicState = new VkPipelineDynamicStateCreateInfo
            {
                SType = Vk.VK_STRUCTURE_TYPE_PIPELINE_DYNAMIC_STATE_CREATE_INFO,
                DynamicStateCount = 2,
                PDynamicStates = (IntPtr)dynamicStates
            };

            var pipelineInfo = new VkGraphicsPipelineCreateInfo
            {
                SType = Vk.VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_CREATE_INFO,
                StageCount = 2,
                PStages = (IntPtr)stages,
                PVertexInputState = (IntPtr)(&vertexInput),
                PInputAssemblyState = (IntPtr)(&inputAssembly),
                PViewportState = (IntPtr)(&viewportState),
                PRasterizationState = (IntPtr)(&rasterizer),
                PMultisampleState = (IntPtr)(&multisample),
                PDepthStencilState = (IntPtr)(&depthStencil),
                PColorBlendState = (IntPtr)(&colorBlend),
                PDynamicState = (IntPtr)(&dynamicState),
                Layout = _pipelineLayout,
                RenderPass = _renderPass,
                Subpass = 0,
                BasePipelineIndex = -1
            };

            IntPtr pipeline;
            result = Vk.vkCreateGraphicsPipelines(_device, IntPtr.Zero, 1, &pipelineInfo, IntPtr.Zero, &pipeline);
            if (result != Vk.VK_SUCCESS)
                throw new InvalidOperationException($"vkCreateGraphicsPipelines 失败 (VkResult {result})。");
            _pipeline = pipeline;
        }
        finally
        {
            if (entryPoint != IntPtr.Zero) Marshal.FreeHGlobal(entryPoint);
            if (vertexShader != IntPtr.Zero) Vk.vkDestroyShaderModule(_device, vertexShader, IntPtr.Zero);
            if (fragmentShader != IntPtr.Zero) Vk.vkDestroyShaderModule(_device, fragmentShader, IntPtr.Zero);
        }

        fixed (float* pVertices = vertices)
            CreateHostBuffer((IntPtr)pVertices, (ulong)(vertices.Length * sizeof(float)),
                Vk.VK_BUFFER_USAGE_VERTEX_BUFFER_BIT, out _vertexBuffer, out _vertexMemory);
        fixed (uint* pIndices = indices)
            CreateHostBuffer((IntPtr)pIndices, (ulong)(indices.Length * sizeof(uint)),
                Vk.VK_BUFFER_USAGE_INDEX_BUFFER_BIT, out _indexBuffer, out _indexMemory);
        _indexCount = (uint)indices.Length;
    }

    private IntPtr CreateShaderModule(byte[] spirv)
    {
        if (spirv.Length == 0 || spirv.Length % 4 != 0)
            throw new ArgumentException("SPIR-V 字节码长度无效。", nameof(spirv));

        var words = new uint[spirv.Length / 4];
        Buffer.BlockCopy(spirv, 0, words, 0, spirv.Length);
        fixed (uint* pWords = words)
        {
            var info = new VkShaderModuleCreateInfo
            {
                SType = Vk.VK_STRUCTURE_TYPE_SHADER_MODULE_CREATE_INFO,
                CodeSize = (UIntPtr)(uint)spirv.Length,
                PCode = (IntPtr)pWords
            };
            IntPtr module;
            int result = Vk.vkCreateShaderModule(_device, &info, IntPtr.Zero, &module);
            if (result != Vk.VK_SUCCESS)
                throw new InvalidOperationException($"vkCreateShaderModule 失败 (VkResult {result})。");
            return module;
        }
    }

    private void CreateHostBuffer(IntPtr source, ulong size, uint usage, out IntPtr buffer, out IntPtr memory)
    {
        var bufferInfo = new VkBufferCreateInfo
        {
            SType = Vk.VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO,
            Size = size,
            Usage = usage,
            SharingMode = Vk.VK_SHARING_MODE_EXCLUSIVE
        };
        IntPtr createdBuffer;
        int result = Vk.vkCreateBuffer(_device, &bufferInfo, IntPtr.Zero, &createdBuffer);
        if (result != Vk.VK_SUCCESS)
            throw new InvalidOperationException($"vkCreateBuffer 失败 (VkResult {result})。");

        try
        {
            VkMemoryRequirements requirements;
            Vk.vkGetBufferMemoryRequirements(_device, createdBuffer, &requirements);
            uint memoryType = FindMemoryType(requirements.MemoryTypeBits,
                Vk.VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT, Vk.VK_MEMORY_PROPERTY_HOST_COHERENT_BIT);
            IntPtr allocatedMemory;
            var allocInfo = new VkMemoryAllocateInfo
            {
                SType = Vk.VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO,
                AllocationSize = requirements.Size,
                MemoryTypeIndex = memoryType
            };
            result = Vk.vkAllocateMemory(_device, &allocInfo, IntPtr.Zero, &allocatedMemory);
            if (result != Vk.VK_SUCCESS)
                throw new InvalidOperationException($"vkAllocateMemory 失败 (VkResult {result})。");

            try
            {
                result = Vk.vkBindBufferMemory(_device, createdBuffer, allocatedMemory, 0);
                if (result != Vk.VK_SUCCESS)
                    throw new InvalidOperationException($"vkBindBufferMemory 失败 (VkResult {result})。");

                IntPtr mapped = IntPtr.Zero;
                result = Vk.vkMapMemory(_device, allocatedMemory, 0, size, 0, ref mapped);
                if (result != Vk.VK_SUCCESS)
                    throw new InvalidOperationException($"vkMapMemory 失败 (VkResult {result})。");
                try
                {
                    Buffer.MemoryCopy((void*)source, (void*)mapped, size, size);
                }
                finally
                {
                    Vk.vkUnmapMemory(_device, allocatedMemory);
                }
            }
            catch
            {
                Vk.vkFreeMemory(_device, allocatedMemory, IntPtr.Zero);
                throw;
            }

            buffer = createdBuffer;
            memory = allocatedMemory;
        }
        catch
        {
            Vk.vkDestroyBuffer(_device, createdBuffer, IntPtr.Zero);
            throw;
        }
    }

    /// <summary>
    /// Imports the D3D11 NT shared handle as a Vulkan image and builds the color/depth
    /// framebuffer. The caller keeps ownership of <paramref name="ntHandle"/> and must close
    /// it after this call (the Vulkan memory object holds its own reference to the payload).
    /// </summary>
    public void ImportSharedTexture(IntPtr ntHandle, int width, int height)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(VulkanContext));
        if (ntHandle == IntPtr.Zero) throw new ArgumentException("NT 共享句柄为空。", nameof(ntHandle));
        if (width < 1 || height < 1) throw new ArgumentOutOfRangeException(nameof(width));
        if (_device == IntPtr.Zero) throw new InvalidOperationException("Vulkan 设备尚未初始化。");

        ClearSurface();
        try
        {
            var externalInfo = new VkExternalMemoryImageCreateInfo
            {
                SType = Vk.VK_STRUCTURE_TYPE_EXTERNAL_MEMORY_IMAGE_CREATE_INFO,
                HandleTypes = Vk.VK_EXTERNAL_MEMORY_HANDLE_TYPE_D3D11_TEXTURE_BIT
            };
            var imageInfo = new VkImageCreateInfo
            {
                SType = Vk.VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO,
                PNext = (IntPtr)(&externalInfo),
                ImageType = Vk.VK_IMAGE_TYPE_2D,
                Format = Vk.VK_FORMAT_R8G8B8A8_UNORM,
                Extent = new VkExtent3D { Width = (uint)width, Height = (uint)height, Depth = 1 },
                MipLevels = 1,
                ArrayLayers = 1,
                Samples = Vk.VK_SAMPLE_COUNT_1_BIT,
                Tiling = Vk.VK_IMAGE_TILING_OPTIMAL,
                Usage = Vk.VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT | Vk.VK_IMAGE_USAGE_SAMPLED_BIT,
                SharingMode = Vk.VK_SHARING_MODE_EXCLUSIVE,
                InitialLayout = Vk.VK_IMAGE_LAYOUT_UNDEFINED
            };
            IntPtr colorImage;
            int result = Vk.vkCreateImage(_device, &imageInfo, IntPtr.Zero, &colorImage);
            if (result != Vk.VK_SUCCESS)
                throw new InvalidOperationException(
                    $"vkCreateImage(D3D11 共享纹理) 失败 (VkResult {result})；当前驱动可能不支持 D3D11/Vulkan 共享纹理。");
            _colorImage = colorImage;

            VkMemoryRequirements requirements;
            Vk.vkGetImageMemoryRequirements(_device, _colorImage, &requirements);

            var handleProperties = new VkMemoryWin32HandlePropertiesKHR
            {
                SType = Vk.VK_STRUCTURE_TYPE_MEMORY_WIN32_HANDLE_PROPERTIES_KHR
            };
            result = _getMemoryWin32HandleProperties(_device, (int)Vk.VK_EXTERNAL_MEMORY_HANDLE_TYPE_D3D11_TEXTURE_BIT,
                ntHandle, &handleProperties);
            if (result != Vk.VK_SUCCESS)
                throw new InvalidOperationException(
                    $"vkGetMemoryWin32HandlePropertiesKHR 失败 (VkResult {result})。");

            uint memoryBits = requirements.MemoryTypeBits & handleProperties.MemoryTypeBits;
            if (memoryBits == 0)
                throw new InvalidOperationException("共享纹理没有同时被 Vulkan 与 D3D11 支持的内存类型。");
            uint memoryType = FindMemoryType(memoryBits, 0, Vk.VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT);

            var dedicated = new VkMemoryDedicatedAllocateInfo
            {
                SType = Vk.VK_STRUCTURE_TYPE_MEMORY_DEDICATED_ALLOCATE_INFO,
                Image = _colorImage
            };
            var importInfo = new VkImportMemoryWin32HandleInfoKHR
            {
                SType = Vk.VK_STRUCTURE_TYPE_IMPORT_MEMORY_WIN32_HANDLE_INFO_KHR,
                PNext = (IntPtr)(&dedicated),
                HandleType = (int)Vk.VK_EXTERNAL_MEMORY_HANDLE_TYPE_D3D11_TEXTURE_BIT,
                Handle = ntHandle
            };
            var allocInfo = new VkMemoryAllocateInfo
            {
                SType = Vk.VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO,
                PNext = (IntPtr)(&importInfo),
                AllocationSize = requirements.Size,
                MemoryTypeIndex = memoryType
            };
            IntPtr importedMemory;
            result = Vk.vkAllocateMemory(_device, &allocInfo, IntPtr.Zero, &importedMemory);
            if (result != Vk.VK_SUCCESS)
                throw new InvalidOperationException($"vkAllocateMemory(导入共享纹理) 失败 (VkResult {result})。");
            _importedMemory = importedMemory;

            result = Vk.vkBindImageMemory(_device, _colorImage, _importedMemory, 0);
            if (result != Vk.VK_SUCCESS)
                throw new InvalidOperationException($"vkBindImageMemory 失败 (VkResult {result})。");

            _colorView = CreateImageView(_colorImage, Vk.VK_FORMAT_R8G8B8A8_UNORM,
                Vk.VK_IMAGE_ASPECT_COLOR_BIT);

            CreateDepthTarget((uint)width, (uint)height);

            var attachments = stackalloc IntPtr[2] { _colorView, _depthView };
            var framebufferInfo = new VkFramebufferCreateInfo
            {
                SType = Vk.VK_STRUCTURE_TYPE_FRAMEBUFFER_CREATE_INFO,
                RenderPass = _renderPass,
                AttachmentCount = 2,
                PAttachments = (IntPtr)attachments,
                Width = (uint)width,
                Height = (uint)height,
                Layers = 1
            };
            IntPtr framebuffer;
            result = Vk.vkCreateFramebuffer(_device, &framebufferInfo, IntPtr.Zero, &framebuffer);
            if (result != Vk.VK_SUCCESS)
                throw new InvalidOperationException($"vkCreateFramebuffer 失败 (VkResult {result})。");
            _framebuffer = framebuffer;
            _width = (uint)width;
            _height = (uint)height;
        }
        catch
        {
            ClearSurface();
            throw;
        }
    }

    private void CreateDepthTarget(uint width, uint height)
    {
        var imageInfo = new VkImageCreateInfo
        {
            SType = Vk.VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO,
            ImageType = Vk.VK_IMAGE_TYPE_2D,
            Format = Vk.VK_FORMAT_D32_SFLOAT,
            Extent = new VkExtent3D { Width = width, Height = height, Depth = 1 },
            MipLevels = 1,
            ArrayLayers = 1,
            Samples = Vk.VK_SAMPLE_COUNT_1_BIT,
            Tiling = Vk.VK_IMAGE_TILING_OPTIMAL,
            Usage = Vk.VK_IMAGE_USAGE_DEPTH_STENCIL_ATTACHMENT_BIT,
            SharingMode = Vk.VK_SHARING_MODE_EXCLUSIVE,
            InitialLayout = Vk.VK_IMAGE_LAYOUT_UNDEFINED
        };
        IntPtr depthImage;
        int result = Vk.vkCreateImage(_device, &imageInfo, IntPtr.Zero, &depthImage);
        if (result != Vk.VK_SUCCESS)
            throw new InvalidOperationException($"vkCreateImage(深度) 失败 (VkResult {result})。");
        _depthImage = depthImage;

        VkMemoryRequirements requirements;
        Vk.vkGetImageMemoryRequirements(_device, _depthImage, &requirements);
        uint memoryType = FindMemoryType(requirements.MemoryTypeBits, 0, Vk.VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT);
        var allocInfo = new VkMemoryAllocateInfo
        {
            SType = Vk.VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO,
            AllocationSize = requirements.Size,
            MemoryTypeIndex = memoryType
        };
        IntPtr depthMemory;
        result = Vk.vkAllocateMemory(_device, &allocInfo, IntPtr.Zero, &depthMemory);
        if (result != Vk.VK_SUCCESS)
            throw new InvalidOperationException($"vkAllocateMemory(深度) 失败 (VkResult {result})。");
        _depthMemory = depthMemory;

        result = Vk.vkBindImageMemory(_device, _depthImage, _depthMemory, 0);
        if (result != Vk.VK_SUCCESS)
            throw new InvalidOperationException($"vkBindImageMemory(深度) 失败 (VkResult {result})。");

        _depthView = CreateImageView(_depthImage, Vk.VK_FORMAT_D32_SFLOAT, Vk.VK_IMAGE_ASPECT_DEPTH_BIT);
    }

    private IntPtr CreateImageView(IntPtr image, int format, uint aspectMask)
    {
        var info = new VkImageViewCreateInfo
        {
            SType = Vk.VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO,
            Image = image,
            ViewType = Vk.VK_IMAGE_VIEW_TYPE_2D,
            Format = format,
            SubresourceRange = new VkImageSubresourceRange
            {
                AspectMask = aspectMask,
                BaseMipLevel = 0,
                LevelCount = 1,
                BaseArrayLayer = 0,
                LayerCount = 1
            }
        };
        IntPtr view;
        int result = Vk.vkCreateImageView(_device, &info, IntPtr.Zero, &view);
        if (result != Vk.VK_SUCCESS)
            throw new InvalidOperationException($"vkCreateImageView 失败 (VkResult {result})。");
        return view;
    }

    private uint FindMemoryType(uint typeBits, uint requiredFlags, uint preferredFlags)
    {
        uint fallback = uint.MaxValue;
        VkPhysicalDeviceMemoryProperties memoryProperties = _memoryProperties;
        VkMemoryType* types = &memoryProperties.MemoryTypes0;
        for (int i = 0; i < memoryProperties.MemoryTypeCount; i++)
        {
            if ((typeBits & (1u << i)) == 0) continue;
            uint flags = types[i].PropertyFlags;
            if ((flags & requiredFlags) != requiredFlags) continue;
            if ((flags & preferredFlags) == preferredFlags) return (uint)i;
            if (fallback == uint.MaxValue) fallback = (uint)i;
        }
        if (fallback != uint.MaxValue) return fallback;
        throw new InvalidOperationException("找不到符合要求的 Vulkan 内存类型。");
    }

    /// <summary>
    /// Records and submits the cube draw into the current imported framebuffer, then waits
    /// for the fence so the D3D11 side can sample the shared texture.
    /// </summary>
    public void RenderCube(Matrix4x4 worldViewProj, Matrix4x4 world)
    {
        if (_framebuffer == IntPtr.Zero || _pipeline == IntPtr.Zero || _width == 0 || _height == 0)
            return;

        IntPtr fence = _fence;
        int result = Vk.vkResetFences(_device, 1, &fence);
        if (result != Vk.VK_SUCCESS)
            throw new InvalidOperationException($"vkResetFences 失败 (VkResult {result})。");
        result = Vk.vkResetCommandBuffer(_commandBuffer, 0);
        if (result != Vk.VK_SUCCESS)
            throw new InvalidOperationException($"vkResetCommandBuffer 失败 (VkResult {result})。");

        var beginInfo = new VkCommandBufferBeginInfo
        {
            SType = Vk.VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO,
            Flags = Vk.VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT
        };
        result = Vk.vkBeginCommandBuffer(_commandBuffer, &beginInfo);
        if (result != Vk.VK_SUCCESS)
            throw new InvalidOperationException($"vkBeginCommandBuffer 失败 (VkResult {result})。");

        var viewport = new VkViewport
        {
            X = 0, Y = 0, Width = _width, Height = _height, MinDepth = 0, MaxDepth = 1
        };
        var scissor = new VkRect2D
        {
            Offset = new VkOffset2D { X = 0, Y = 0 },
            Extent = new VkExtent2D { Width = _width, Height = _height }
        };
        // 2 clear values x 16 bytes: color (RGBA float) and depth (first float = 1.0f).
        float* clearValues = stackalloc float[8] { 0.04f, 0.06f, 0.12f, 1f, 1f, 0f, 0f, 0f };
        var renderPassInfo = new VkRenderPassBeginInfo
        {
            SType = Vk.VK_STRUCTURE_TYPE_RENDER_PASS_BEGIN_INFO,
            RenderPass = _renderPass,
            Framebuffer = _framebuffer,
            RenderArea = scissor,
            ClearValueCount = 2,
            PClearValues = (IntPtr)clearValues
        };

        Vk.vkCmdBeginRenderPass(_commandBuffer, &renderPassInfo, Vk.VK_SUBPASS_CONTENTS_INLINE);
        Vk.vkCmdBindPipeline(_commandBuffer, Vk.VK_PIPELINE_BIND_POINT_GRAPHICS, _pipeline);
        Vk.vkCmdSetViewport(_commandBuffer, 0, 1, &viewport);
        Vk.vkCmdSetScissor(_commandBuffer, 0, 1, &scissor);

        IntPtr vertexBuffer = _vertexBuffer;
        ulong offset = 0;
        Vk.vkCmdBindVertexBuffers(_commandBuffer, 0, 1, &vertexBuffer, &offset);
        Vk.vkCmdBindIndexBuffer(_commandBuffer, _indexBuffer, 0, Vk.VK_INDEX_TYPE_UINT32);

        // System.Numerics row-major matrices copied raw are interpreted by GLSL as the
        // transposed column-major matrix, matching the row-vector math used by the D3D11 path.
        var constants = stackalloc Matrix4x4[2];
        constants[0] = worldViewProj;
        constants[1] = world;
        Vk.vkCmdPushConstants(_commandBuffer, _pipelineLayout, Vk.VK_SHADER_STAGE_VERTEX_BIT,
            0, PushConstantSize, constants);

        Vk.vkCmdDrawIndexed(_commandBuffer, _indexCount, 1, 0, 0, 0);
        Vk.vkCmdEndRenderPass(_commandBuffer);

        result = Vk.vkEndCommandBuffer(_commandBuffer);
        if (result != Vk.VK_SUCCESS)
            throw new InvalidOperationException($"vkEndCommandBuffer 失败 (VkResult {result})。");

        IntPtr commandBuffer = _commandBuffer;
        var submitInfo = new VkSubmitInfo
        {
            SType = Vk.VK_STRUCTURE_TYPE_SUBMIT_INFO,
            CommandBufferCount = 1,
            PCommandBuffers = (IntPtr)(&commandBuffer)
        };
        result = Vk.vkQueueSubmit(_queue, 1, &submitInfo, _fence);
        if (result != Vk.VK_SUCCESS)
            throw new InvalidOperationException($"vkQueueSubmit 失败 (VkResult {result})。");

        result = Vk.vkWaitForFences(_device, 1, &fence, 1, 5_000_000_000UL);
        if (result != Vk.VK_SUCCESS)
            throw new InvalidOperationException($"vkWaitForFences 失败 (VkResult {result})。");
    }

    /// <summary>Destroys the imported image/framebuffer; pipelines and buffers stay alive.</summary>
    public void ClearSurface()
    {
        if (_device == IntPtr.Zero) return;
        if (_framebuffer == IntPtr.Zero && _colorImage == IntPtr.Zero && _depthImage == IntPtr.Zero) return;

        Vk.vkDeviceWaitIdle(_device);
        if (_framebuffer != IntPtr.Zero)
        {
            Vk.vkDestroyFramebuffer(_device, _framebuffer, IntPtr.Zero);
            _framebuffer = IntPtr.Zero;
        }
        if (_depthView != IntPtr.Zero)
        {
            Vk.vkDestroyImageView(_device, _depthView, IntPtr.Zero);
            _depthView = IntPtr.Zero;
        }
        if (_depthImage != IntPtr.Zero)
        {
            Vk.vkDestroyImage(_device, _depthImage, IntPtr.Zero);
            _depthImage = IntPtr.Zero;
        }
        if (_depthMemory != IntPtr.Zero)
        {
            Vk.vkFreeMemory(_device, _depthMemory, IntPtr.Zero);
            _depthMemory = IntPtr.Zero;
        }
        if (_colorView != IntPtr.Zero)
        {
            Vk.vkDestroyImageView(_device, _colorView, IntPtr.Zero);
            _colorView = IntPtr.Zero;
        }
        if (_colorImage != IntPtr.Zero)
        {
            Vk.vkDestroyImage(_device, _colorImage, IntPtr.Zero);
            _colorImage = IntPtr.Zero;
        }
        if (_importedMemory != IntPtr.Zero)
        {
            Vk.vkFreeMemory(_device, _importedMemory, IntPtr.Zero);
            _importedMemory = IntPtr.Zero;
        }
        _width = 0;
        _height = 0;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_device != IntPtr.Zero)
        {
            ClearSurface();
            Vk.vkDeviceWaitIdle(_device);
            DestroyBuffer(ref _vertexBuffer, ref _vertexMemory);
            DestroyBuffer(ref _indexBuffer, ref _indexMemory);
            if (_pipeline != IntPtr.Zero)
            {
                Vk.vkDestroyPipeline(_device, _pipeline, IntPtr.Zero);
                _pipeline = IntPtr.Zero;
            }
            if (_pipelineLayout != IntPtr.Zero)
            {
                Vk.vkDestroyPipelineLayout(_device, _pipelineLayout, IntPtr.Zero);
                _pipelineLayout = IntPtr.Zero;
            }
            if (_renderPass != IntPtr.Zero)
            {
                Vk.vkDestroyRenderPass(_device, _renderPass, IntPtr.Zero);
                _renderPass = IntPtr.Zero;
            }
            if (_fence != IntPtr.Zero)
            {
                Vk.vkDestroyFence(_device, _fence, IntPtr.Zero);
                _fence = IntPtr.Zero;
            }
            if (_commandPool != IntPtr.Zero)
            {
                Vk.vkDestroyCommandPool(_device, _commandPool, IntPtr.Zero);
                _commandPool = IntPtr.Zero;
                _commandBuffer = IntPtr.Zero;
            }
            Vk.vkDestroyDevice(_device, IntPtr.Zero);
            _device = IntPtr.Zero;
        }
        if (_instance != IntPtr.Zero)
        {
            Vk.vkDestroyInstance(_instance, IntPtr.Zero);
            _instance = IntPtr.Zero;
        }
    }

    private void DestroyBuffer(ref IntPtr buffer, ref IntPtr memory)
    {
        if (buffer != IntPtr.Zero)
        {
            Vk.vkDestroyBuffer(_device, buffer, IntPtr.Zero);
            buffer = IntPtr.Zero;
        }
        if (memory != IntPtr.Zero)
        {
            Vk.vkFreeMemory(_device, memory, IntPtr.Zero);
            memory = IntPtr.Zero;
        }
    }
}
