using System;
using System.Runtime.InteropServices;

namespace App1.Gpu.Vulkan;

/// <summary>
/// Minimal Vulkan 1.1 C API bindings against the system <c>vulkan-1.dll</c> loader:
/// instance/device setup, D3D11 NT handle import (<c>VK_KHR_external_memory_win32</c>),
/// offscreen rendering with a single render pass, push constants and one graphics pipeline.
/// </summary>
internal static unsafe class Vk
{
    private const string Library = "vulkan-1.dll";

    public const int VK_SUCCESS = 0;
    public const int VK_TIMEOUT = 2;

    public const uint VK_QUEUE_GRAPHICS_BIT = 0x1;
    public const uint VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT = 0x1;
    public const uint VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT = 0x2;
    public const uint VK_MEMORY_PROPERTY_HOST_COHERENT_BIT = 0x4;

    public const int VK_STRUCTURE_TYPE_APPLICATION_INFO = 0;
    public const int VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO = 1;
    public const int VK_STRUCTURE_TYPE_DEVICE_QUEUE_CREATE_INFO = 2;
    public const int VK_STRUCTURE_TYPE_DEVICE_CREATE_INFO = 3;
    public const int VK_STRUCTURE_TYPE_SUBMIT_INFO = 4;
    public const int VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO = 5;
    public const int VK_STRUCTURE_TYPE_FENCE_CREATE_INFO = 8;
    public const int VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO = 12;
    public const int VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO = 14;
    public const int VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO = 15;
    public const int VK_STRUCTURE_TYPE_SHADER_MODULE_CREATE_INFO = 16;
    public const int VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO = 18;
    public const int VK_STRUCTURE_TYPE_PIPELINE_VERTEX_INPUT_STATE_CREATE_INFO = 19;
    public const int VK_STRUCTURE_TYPE_PIPELINE_INPUT_ASSEMBLY_STATE_CREATE_INFO = 20;
    public const int VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_STATE_CREATE_INFO = 22;
    public const int VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_STATE_CREATE_INFO = 23;
    public const int VK_STRUCTURE_TYPE_PIPELINE_MULTISAMPLE_STATE_CREATE_INFO = 24;
    public const int VK_STRUCTURE_TYPE_PIPELINE_DEPTH_STENCIL_STATE_CREATE_INFO = 25;
    public const int VK_STRUCTURE_TYPE_PIPELINE_COLOR_BLEND_STATE_CREATE_INFO = 26;
    public const int VK_STRUCTURE_TYPE_PIPELINE_DYNAMIC_STATE_CREATE_INFO = 27;
    public const int VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_CREATE_INFO = 28;
    public const int VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO = 30;
    public const int VK_STRUCTURE_TYPE_FRAMEBUFFER_CREATE_INFO = 37;
    public const int VK_STRUCTURE_TYPE_RENDER_PASS_CREATE_INFO = 38;
    public const int VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO = 39;
    public const int VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO = 40;
    public const int VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO = 42;
    public const int VK_STRUCTURE_TYPE_RENDER_PASS_BEGIN_INFO = 43;
    public const int VK_STRUCTURE_TYPE_EXTERNAL_MEMORY_IMAGE_CREATE_INFO = 1000072001;
    public const int VK_STRUCTURE_TYPE_IMPORT_MEMORY_WIN32_HANDLE_INFO_KHR = 1000073000;
    public const int VK_STRUCTURE_TYPE_MEMORY_WIN32_HANDLE_PROPERTIES_KHR = 1000073002;
    public const int VK_STRUCTURE_TYPE_MEMORY_DEDICATED_ALLOCATE_INFO = 1000127001;

    public const int VK_FORMAT_R8G8B8A8_UNORM = 37;
    public const int VK_FORMAT_R32G32B32_SFLOAT = 106;
    public const int VK_FORMAT_D32_SFLOAT = 126;

    public const int VK_IMAGE_TYPE_2D = 1;
    public const int VK_IMAGE_TILING_OPTIMAL = 0;
    public const int VK_IMAGE_LAYOUT_UNDEFINED = 0;
    public const int VK_IMAGE_LAYOUT_GENERAL = 1;
    public const int VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL = 2;
    public const int VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL = 3;
    public const uint VK_IMAGE_USAGE_SAMPLED_BIT = 0x4;
    public const uint VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT = 0x10;
    public const uint VK_IMAGE_USAGE_DEPTH_STENCIL_ATTACHMENT_BIT = 0x20;
    public const uint VK_IMAGE_ASPECT_COLOR_BIT = 0x1;
    public const uint VK_IMAGE_ASPECT_DEPTH_BIT = 0x2;
    public const int VK_IMAGE_VIEW_TYPE_2D = 1;
    public const int VK_SHARING_MODE_EXCLUSIVE = 0;
    public const int VK_SAMPLE_COUNT_1_BIT = 1;

    public const int VK_ATTACHMENT_LOAD_OP_CLEAR = 1;
    public const int VK_ATTACHMENT_STORE_OP_STORE = 0;
    public const int VK_ATTACHMENT_STORE_OP_DONT_CARE = 1;

    public const uint VK_EXTERNAL_MEMORY_HANDLE_TYPE_D3D11_TEXTURE_BIT = 0x8;

    public const uint VK_BUFFER_USAGE_INDEX_BUFFER_BIT = 0x40;
    public const uint VK_BUFFER_USAGE_VERTEX_BUFFER_BIT = 0x80;

    public const int VK_VERTEX_INPUT_RATE_VERTEX = 0;
    public const int VK_PRIMITIVE_TOPOLOGY_TRIANGLE_LIST = 3;
    public const int VK_POLYGON_MODE_FILL = 0;
    public const uint VK_CULL_MODE_NONE = 0;
    public const int VK_FRONT_FACE_COUNTER_CLOCKWISE = 0;
    public const int VK_COMPARE_OP_LESS = 1;
    public const int VK_PIPELINE_BIND_POINT_GRAPHICS = 0;
    public const int VK_DYNAMIC_STATE_VIEWPORT = 0;
    public const int VK_DYNAMIC_STATE_SCISSOR = 1;
    public const uint VK_SHADER_STAGE_VERTEX_BIT = 0x1;
    public const uint VK_SHADER_STAGE_FRAGMENT_BIT = 0x10;
    public const int VK_INDEX_TYPE_UINT32 = 1;

    public const uint VK_COLOR_COMPONENT_RGBA = 0xF;

    public const uint VK_COMMAND_POOL_CREATE_RESET_COMMAND_BUFFER_BIT = 0x2;
    public const int VK_COMMAND_BUFFER_LEVEL_PRIMARY = 0;
    public const uint VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT = 0x1;

    public const uint VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT = 0x400;
    public const uint VK_PIPELINE_STAGE_BOTTOM_OF_PIPE_BIT = 0x2000;
    public const uint VK_ACCESS_COLOR_ATTACHMENT_WRITE_BIT = 0x100;
    public const uint VK_SUBPASS_EXTERNAL = 0xFFFFFFFF;
    public const int VK_SUBPASS_CONTENTS_INLINE = 0;

    public const int VK_DESCRIPTOR_TYPE_MAX_ENUM = 0x7FFFFFFF;

    [DllImport(Library, EntryPoint = "vkCreateInstance", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkCreateInstance(VkInstanceCreateInfo* pCreateInfo, IntPtr pAllocator, IntPtr* pInstance);

    [DllImport(Library, EntryPoint = "vkDestroyInstance", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkDestroyInstance(IntPtr instance, IntPtr pAllocator);

    [DllImport(Library, EntryPoint = "vkEnumeratePhysicalDevices", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkEnumeratePhysicalDevices(IntPtr instance, uint* pPhysicalDeviceCount, IntPtr* pPhysicalDevices);

    [DllImport(Library, EntryPoint = "vkGetPhysicalDeviceProperties", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkGetPhysicalDeviceProperties(IntPtr physicalDevice, byte* pProperties);

    [DllImport(Library, EntryPoint = "vkGetPhysicalDeviceProperties2", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkGetPhysicalDeviceProperties2(IntPtr physicalDevice, byte* pProperties);

    [DllImport(Library, EntryPoint = "vkGetPhysicalDeviceQueueFamilyProperties", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkGetPhysicalDeviceQueueFamilyProperties(IntPtr physicalDevice, uint* pQueueFamilyPropertyCount, VkQueueFamilyProperties* pQueueFamilyProperties);

    [DllImport(Library, EntryPoint = "vkEnumerateDeviceExtensionProperties", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkEnumerateDeviceExtensionProperties(IntPtr physicalDevice, IntPtr pLayerName, uint* pPropertyCount, VkExtensionProperties* pProperties);

    [DllImport(Library, EntryPoint = "vkGetPhysicalDeviceMemoryProperties", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkGetPhysicalDeviceMemoryProperties(IntPtr physicalDevice, VkPhysicalDeviceMemoryProperties* pMemoryProperties);

    [DllImport(Library, EntryPoint = "vkCreateDevice", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkCreateDevice(IntPtr physicalDevice, VkDeviceCreateInfo* pCreateInfo, IntPtr pAllocator, IntPtr* pDevice);

    [DllImport(Library, EntryPoint = "vkDestroyDevice", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkDestroyDevice(IntPtr device, IntPtr pAllocator);

    [DllImport(Library, EntryPoint = "vkGetDeviceQueue", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkGetDeviceQueue(IntPtr device, uint queueFamilyIndex, uint queueIndex, IntPtr* pQueue);

    [DllImport(Library, EntryPoint = "vkGetDeviceProcAddr", CallingConvention = CallingConvention.StdCall)]
    public static extern IntPtr vkGetDeviceProcAddr(IntPtr device, IntPtr pName);

    [DllImport(Library, EntryPoint = "vkDeviceWaitIdle", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkDeviceWaitIdle(IntPtr device);

    [DllImport(Library, EntryPoint = "vkCreateImage", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkCreateImage(IntPtr device, VkImageCreateInfo* pCreateInfo, IntPtr pAllocator, IntPtr* pImage);

    [DllImport(Library, EntryPoint = "vkDestroyImage", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkDestroyImage(IntPtr device, IntPtr image, IntPtr pAllocator);

    [DllImport(Library, EntryPoint = "vkGetImageMemoryRequirements", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkGetImageMemoryRequirements(IntPtr device, IntPtr image, VkMemoryRequirements* pMemoryRequirements);

    [DllImport(Library, EntryPoint = "vkAllocateMemory", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkAllocateMemory(IntPtr device, VkMemoryAllocateInfo* pAllocateInfo, IntPtr pAllocator, IntPtr* pMemory);

    [DllImport(Library, EntryPoint = "vkFreeMemory", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkFreeMemory(IntPtr device, IntPtr memory, IntPtr pAllocator);

    [DllImport(Library, EntryPoint = "vkBindImageMemory", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkBindImageMemory(IntPtr device, IntPtr image, IntPtr memory, ulong memoryOffset);

    [DllImport(Library, EntryPoint = "vkCreateImageView", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkCreateImageView(IntPtr device, VkImageViewCreateInfo* pCreateInfo, IntPtr pAllocator, IntPtr* pView);

    [DllImport(Library, EntryPoint = "vkDestroyImageView", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkDestroyImageView(IntPtr device, IntPtr imageView, IntPtr pAllocator);

    [DllImport(Library, EntryPoint = "vkCreateBuffer", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkCreateBuffer(IntPtr device, VkBufferCreateInfo* pCreateInfo, IntPtr pAllocator, IntPtr* pBuffer);

    [DllImport(Library, EntryPoint = "vkDestroyBuffer", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkDestroyBuffer(IntPtr device, IntPtr buffer, IntPtr pAllocator);

    [DllImport(Library, EntryPoint = "vkGetBufferMemoryRequirements", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkGetBufferMemoryRequirements(IntPtr device, IntPtr buffer, VkMemoryRequirements* pMemoryRequirements);

    [DllImport(Library, EntryPoint = "vkBindBufferMemory", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkBindBufferMemory(IntPtr device, IntPtr buffer, IntPtr memory, ulong memoryOffset);

    [DllImport(Library, EntryPoint = "vkMapMemory", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkMapMemory(IntPtr device, IntPtr memory, ulong offset, ulong size, uint flags, ref IntPtr ppData);

    [DllImport(Library, EntryPoint = "vkUnmapMemory", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkUnmapMemory(IntPtr device, IntPtr memory);

    [DllImport(Library, EntryPoint = "vkCreateRenderPass", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkCreateRenderPass(IntPtr device, VkRenderPassCreateInfo* pCreateInfo, IntPtr pAllocator, IntPtr* pRenderPass);

    [DllImport(Library, EntryPoint = "vkDestroyRenderPass", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkDestroyRenderPass(IntPtr device, IntPtr renderPass, IntPtr pAllocator);

    [DllImport(Library, EntryPoint = "vkCreateFramebuffer", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkCreateFramebuffer(IntPtr device, VkFramebufferCreateInfo* pCreateInfo, IntPtr pAllocator, IntPtr* pFramebuffer);

    [DllImport(Library, EntryPoint = "vkDestroyFramebuffer", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkDestroyFramebuffer(IntPtr device, IntPtr framebuffer, IntPtr pAllocator);

    [DllImport(Library, EntryPoint = "vkCreateShaderModule", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkCreateShaderModule(IntPtr device, VkShaderModuleCreateInfo* pCreateInfo, IntPtr pAllocator, IntPtr* pShaderModule);

    [DllImport(Library, EntryPoint = "vkDestroyShaderModule", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkDestroyShaderModule(IntPtr device, IntPtr shaderModule, IntPtr pAllocator);

    [DllImport(Library, EntryPoint = "vkCreatePipelineLayout", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkCreatePipelineLayout(IntPtr device, VkPipelineLayoutCreateInfo* pCreateInfo, IntPtr pAllocator, IntPtr* pPipelineLayout);

    [DllImport(Library, EntryPoint = "vkDestroyPipelineLayout", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkDestroyPipelineLayout(IntPtr device, IntPtr pipelineLayout, IntPtr pAllocator);

    [DllImport(Library, EntryPoint = "vkCreateGraphicsPipelines", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkCreateGraphicsPipelines(IntPtr device, IntPtr pipelineCache, uint createInfoCount, VkGraphicsPipelineCreateInfo* pCreateInfos, IntPtr pAllocator, IntPtr* pPipelines);

    [DllImport(Library, EntryPoint = "vkDestroyPipeline", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkDestroyPipeline(IntPtr device, IntPtr pipeline, IntPtr pAllocator);

    [DllImport(Library, EntryPoint = "vkCreateCommandPool", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkCreateCommandPool(IntPtr device, VkCommandPoolCreateInfo* pCreateInfo, IntPtr pAllocator, IntPtr* pCommandPool);

    [DllImport(Library, EntryPoint = "vkDestroyCommandPool", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkDestroyCommandPool(IntPtr device, IntPtr commandPool, IntPtr pAllocator);

    [DllImport(Library, EntryPoint = "vkAllocateCommandBuffers", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkAllocateCommandBuffers(IntPtr device, VkCommandBufferAllocateInfo* pAllocateInfo, IntPtr* pCommandBuffers);

    [DllImport(Library, EntryPoint = "vkResetCommandBuffer", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkResetCommandBuffer(IntPtr commandBuffer, uint flags);

    [DllImport(Library, EntryPoint = "vkBeginCommandBuffer", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkBeginCommandBuffer(IntPtr commandBuffer, VkCommandBufferBeginInfo* pBeginInfo);

    [DllImport(Library, EntryPoint = "vkEndCommandBuffer", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkEndCommandBuffer(IntPtr commandBuffer);

    [DllImport(Library, EntryPoint = "vkCmdBeginRenderPass", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkCmdBeginRenderPass(IntPtr commandBuffer, VkRenderPassBeginInfo* pRenderPassBegin, int contents);

    [DllImport(Library, EntryPoint = "vkCmdEndRenderPass", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkCmdEndRenderPass(IntPtr commandBuffer);

    [DllImport(Library, EntryPoint = "vkCmdBindPipeline", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkCmdBindPipeline(IntPtr commandBuffer, int pipelineBindPoint, IntPtr pipeline);

    [DllImport(Library, EntryPoint = "vkCmdSetViewport", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkCmdSetViewport(IntPtr commandBuffer, uint firstViewport, uint viewportCount, VkViewport* pViewports);

    [DllImport(Library, EntryPoint = "vkCmdSetScissor", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkCmdSetScissor(IntPtr commandBuffer, uint firstScissor, uint scissorCount, VkRect2D* pScissors);

    [DllImport(Library, EntryPoint = "vkCmdBindVertexBuffers", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkCmdBindVertexBuffers(IntPtr commandBuffer, uint firstBinding, uint bindingCount, IntPtr* pBuffers, ulong* pOffsets);

    [DllImport(Library, EntryPoint = "vkCmdBindIndexBuffer", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkCmdBindIndexBuffer(IntPtr commandBuffer, IntPtr buffer, ulong offset, int indexType);

    [DllImport(Library, EntryPoint = "vkCmdPushConstants", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkCmdPushConstants(IntPtr commandBuffer, IntPtr layout, uint stageFlags, uint offset, uint size, void* pValues);

    [DllImport(Library, EntryPoint = "vkCmdDrawIndexed", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkCmdDrawIndexed(IntPtr commandBuffer, uint indexCount, uint instanceCount, uint firstIndex, int vertexOffset, uint firstInstance);

    [DllImport(Library, EntryPoint = "vkCreateFence", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkCreateFence(IntPtr device, VkFenceCreateInfo* pCreateInfo, IntPtr pAllocator, IntPtr* pFence);

    [DllImport(Library, EntryPoint = "vkDestroyFence", CallingConvention = CallingConvention.StdCall)]
    public static extern void vkDestroyFence(IntPtr device, IntPtr fence, IntPtr pAllocator);

    [DllImport(Library, EntryPoint = "vkWaitForFences", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkWaitForFences(IntPtr device, uint fenceCount, IntPtr* pFences, uint waitAll, ulong timeout);

    [DllImport(Library, EntryPoint = "vkResetFences", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkResetFences(IntPtr device, uint fenceCount, IntPtr* pFences);

    [DllImport(Library, EntryPoint = "vkQueueSubmit", CallingConvention = CallingConvention.StdCall)]
    public static extern int vkQueueSubmit(IntPtr queue, uint submitCount, VkSubmitInfo* pSubmits, IntPtr fence);
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkApplicationInfo
{
    public int SType;
    public IntPtr PNext;
    public IntPtr PApplicationName;
    public uint ApplicationVersion;
    public IntPtr PEngineName;
    public uint EngineVersion;
    public uint ApiVersion;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkInstanceCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public IntPtr PApplicationInfo;
    public uint EnabledLayerCount;
    public IntPtr PpEnabledLayerNames;
    public uint EnabledExtensionCount;
    public IntPtr PpEnabledExtensionNames;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct VkPhysicalDeviceIDProperties
{
    public int SType;
    public IntPtr PNext;
    public fixed byte DeviceUUID[16];
    public fixed byte DriverUUID[16];
    public fixed byte DeviceLuid[8];
    public uint DeviceNodeMask;
    public uint DeviceLuidValid;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkExtent3D
{
    public uint Width;
    public uint Height;
    public uint Depth;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkExtent2D
{
    public uint Width;
    public uint Height;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkOffset2D
{
    public int X;
    public int Y;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkRect2D
{
    public VkOffset2D Offset;
    public VkExtent2D Extent;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkViewport
{
    public float X;
    public float Y;
    public float Width;
    public float Height;
    public float MinDepth;
    public float MaxDepth;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkQueueFamilyProperties
{
    public uint QueueFlags;
    public uint QueueCount;
    public uint TimestampValidBits;
    public VkExtent3D MinImageTransferGranularity;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct VkExtensionProperties
{
    public fixed byte ExtensionName[256];
    public uint SpecVersion;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkDeviceQueueCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public uint QueueFamilyIndex;
    public uint QueueCount;
    public IntPtr PQueuePriorities;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkDeviceCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public uint QueueCreateInfoCount;
    public IntPtr PQueueCreateInfos;
    public uint EnabledLayerCount;
    public IntPtr PpEnabledLayerNames;
    public uint EnabledExtensionCount;
    public IntPtr PpEnabledExtensionNames;
    public IntPtr PEnabledFeatures;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkMemoryType
{
    public uint PropertyFlags;
    public uint HeapIndex;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkMemoryHeap
{
    public ulong Size;
    public uint Flags;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkPhysicalDeviceMemoryProperties
{
    public uint MemoryTypeCount;
    public VkMemoryType MemoryTypes0;
    public VkMemoryType MemoryTypes1;
    public VkMemoryType MemoryTypes2;
    public VkMemoryType MemoryTypes3;
    public VkMemoryType MemoryTypes4;
    public VkMemoryType MemoryTypes5;
    public VkMemoryType MemoryTypes6;
    public VkMemoryType MemoryTypes7;
    public VkMemoryType MemoryTypes8;
    public VkMemoryType MemoryTypes9;
    public VkMemoryType MemoryTypes10;
    public VkMemoryType MemoryTypes11;
    public VkMemoryType MemoryTypes12;
    public VkMemoryType MemoryTypes13;
    public VkMemoryType MemoryTypes14;
    public VkMemoryType MemoryTypes15;
    public VkMemoryType MemoryTypes16;
    public VkMemoryType MemoryTypes17;
    public VkMemoryType MemoryTypes18;
    public VkMemoryType MemoryTypes19;
    public VkMemoryType MemoryTypes20;
    public VkMemoryType MemoryTypes21;
    public VkMemoryType MemoryTypes22;
    public VkMemoryType MemoryTypes23;
    public VkMemoryType MemoryTypes24;
    public VkMemoryType MemoryTypes25;
    public VkMemoryType MemoryTypes26;
    public VkMemoryType MemoryTypes27;
    public VkMemoryType MemoryTypes28;
    public VkMemoryType MemoryTypes29;
    public VkMemoryType MemoryTypes30;
    public VkMemoryType MemoryTypes31;
    public uint MemoryHeapCount;
    public VkMemoryHeap Heap0;
    public VkMemoryHeap Heap1;
    public VkMemoryHeap Heap2;
    public VkMemoryHeap Heap3;
    public VkMemoryHeap Heap4;
    public VkMemoryHeap Heap5;
    public VkMemoryHeap Heap6;
    public VkMemoryHeap Heap7;
    public VkMemoryHeap Heap8;
    public VkMemoryHeap Heap9;
    public VkMemoryHeap Heap10;
    public VkMemoryHeap Heap11;
    public VkMemoryHeap Heap12;
    public VkMemoryHeap Heap13;
    public VkMemoryHeap Heap14;
    public VkMemoryHeap Heap15;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkImageCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public int ImageType;
    public int Format;
    public VkExtent3D Extent;
    public uint MipLevels;
    public uint ArrayLayers;
    public int Samples;
    public int Tiling;
    public uint Usage;
    public int SharingMode;
    public uint QueueFamilyIndexCount;
    public IntPtr PQueueFamilyIndices;
    public int InitialLayout;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkExternalMemoryImageCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint HandleTypes;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkMemoryAllocateInfo
{
    public int SType;
    public IntPtr PNext;
    public ulong AllocationSize;
    public uint MemoryTypeIndex;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkMemoryDedicatedAllocateInfo
{
    public int SType;
    public IntPtr PNext;
    public IntPtr Image;
    public IntPtr Buffer;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkImportMemoryWin32HandleInfoKHR
{
    public int SType;
    public IntPtr PNext;
    public int HandleType;
    public IntPtr Handle;
    public IntPtr Name;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkMemoryWin32HandlePropertiesKHR
{
    public int SType;
    public IntPtr PNext;
    public uint MemoryTypeBits;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkMemoryRequirements
{
    public ulong Size;
    public ulong Alignment;
    public uint MemoryTypeBits;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkComponentMapping
{
    public int R;
    public int G;
    public int B;
    public int A;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkImageSubresourceRange
{
    public uint AspectMask;
    public uint BaseMipLevel;
    public uint LevelCount;
    public uint BaseArrayLayer;
    public uint LayerCount;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkImageViewCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public IntPtr Image;
    public int ViewType;
    public int Format;
    public VkComponentMapping Components;
    public VkImageSubresourceRange SubresourceRange;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkBufferCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public ulong Size;
    public uint Usage;
    public int SharingMode;
    public uint QueueFamilyIndexCount;
    public IntPtr PQueueFamilyIndices;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkAttachmentDescription
{
    public uint Flags;
    public int Format;
    public int Samples;
    public int LoadOp;
    public int StoreOp;
    public int StencilLoadOp;
    public int StencilStoreOp;
    public int InitialLayout;
    public int FinalLayout;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkAttachmentReference
{
    public uint Attachment;
    public int Layout;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkSubpassDescription
{
    public uint Flags;
    public int PipelineBindPoint;
    public uint InputAttachmentCount;
    public IntPtr PInputAttachments;
    public uint ColorAttachmentCount;
    public IntPtr PColorAttachments;
    public IntPtr PResolveAttachments;
    public IntPtr PDepthStencilAttachment;
    public uint PreserveAttachmentCount;
    public IntPtr PPreserveAttachments;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkSubpassDependency
{
    public uint SrcSubpass;
    public uint DstSubpass;
    public uint SrcStageMask;
    public uint DstStageMask;
    public uint SrcAccessMask;
    public uint DstAccessMask;
    public uint DependencyFlags;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkRenderPassCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public uint AttachmentCount;
    public IntPtr PAttachments;
    public uint SubpassCount;
    public IntPtr PSubpasses;
    public uint DependencyCount;
    public IntPtr PDependencies;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkFramebufferCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public IntPtr RenderPass;
    public uint AttachmentCount;
    public IntPtr PAttachments;
    public uint Width;
    public uint Height;
    public uint Layers;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkShaderModuleCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public UIntPtr CodeSize;
    public IntPtr PCode;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkPipelineShaderStageCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public uint Stage;
    public IntPtr Module;
    public IntPtr PName;
    public IntPtr PSpecializationInfo;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkVertexInputBindingDescription
{
    public uint Binding;
    public uint Stride;
    public int InputRate;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkVertexInputAttributeDescription
{
    public uint Location;
    public uint Binding;
    public int Format;
    public uint Offset;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkPipelineVertexInputStateCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public uint VertexBindingDescriptionCount;
    public IntPtr PVertexBindingDescriptions;
    public uint VertexAttributeDescriptionCount;
    public IntPtr PVertexAttributeDescriptions;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkPipelineInputAssemblyStateCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public int Topology;
    public uint PrimitiveRestartEnable;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkPipelineViewportStateCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public uint ViewportCount;
    public IntPtr PViewports;
    public uint ScissorCount;
    public IntPtr PScissors;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkPipelineRasterizationStateCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public uint DepthClampEnable;
    public uint RasterizerDiscardEnable;
    public int PolygonMode;
    public uint CullMode;
    public int FrontFace;
    public uint DepthBiasEnable;
    public float DepthBiasConstantFactor;
    public float DepthBiasClamp;
    public float DepthBiasSlopeFactor;
    public float LineWidth;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkPipelineMultisampleStateCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public int RasterizationSamples;
    public uint SampleShadingEnable;
    public float MinSampleShading;
    public IntPtr PSampleMask;
    public uint AlphaToCoverageEnable;
    public uint AlphaToOneEnable;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkStencilOpState
{
    public int FailOp;
    public int PassOp;
    public int DepthFailOp;
    public int CompareOp;
    public uint CompareMask;
    public uint WriteMask;
    public uint Reference;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkPipelineDepthStencilStateCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public uint DepthTestEnable;
    public uint DepthWriteEnable;
    public int DepthCompareOp;
    public uint DepthBoundsTestEnable;
    public uint StencilTestEnable;
    public VkStencilOpState Front;
    public VkStencilOpState Back;
    public float MinDepthBounds;
    public float MaxDepthBounds;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkPipelineColorBlendAttachmentState
{
    public uint BlendEnable;
    public int SrcColorBlendFactor;
    public int DstColorBlendFactor;
    public int ColorBlendOp;
    public int SrcAlphaBlendFactor;
    public int DstAlphaBlendFactor;
    public int AlphaBlendOp;
    public uint ColorWriteMask;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkPipelineColorBlendStateCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public uint LogicOpEnable;
    public int LogicOp;
    public uint AttachmentCount;
    public IntPtr PAttachments;
    public float BlendConstants0;
    public float BlendConstants1;
    public float BlendConstants2;
    public float BlendConstants3;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkPushConstantRange
{
    public uint StageFlags;
    public uint Offset;
    public uint Size;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkPipelineLayoutCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public uint SetLayoutCount;
    public IntPtr PSetLayouts;
    public uint PushConstantRangeCount;
    public IntPtr PPushConstantRanges;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkPipelineDynamicStateCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public uint DynamicStateCount;
    public IntPtr PDynamicStates;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkGraphicsPipelineCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public uint StageCount;
    public IntPtr PStages;
    public IntPtr PVertexInputState;
    public IntPtr PInputAssemblyState;
    public IntPtr PTessellationState;
    public IntPtr PViewportState;
    public IntPtr PRasterizationState;
    public IntPtr PMultisampleState;
    public IntPtr PDepthStencilState;
    public IntPtr PColorBlendState;
    public IntPtr PDynamicState;
    public IntPtr Layout;
    public IntPtr RenderPass;
    public uint Subpass;
    public IntPtr BasePipelineHandle;
    public int BasePipelineIndex;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkCommandPoolCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public uint QueueFamilyIndex;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkCommandBufferAllocateInfo
{
    public int SType;
    public IntPtr PNext;
    public IntPtr CommandPool;
    public int Level;
    public uint CommandBufferCount;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkCommandBufferBeginInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
    public IntPtr PInheritanceInfo;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkRenderPassBeginInfo
{
    public int SType;
    public IntPtr PNext;
    public IntPtr RenderPass;
    public IntPtr Framebuffer;
    public VkRect2D RenderArea;
    public uint ClearValueCount;
    public IntPtr PClearValues;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkSubmitInfo
{
    public int SType;
    public IntPtr PNext;
    public uint WaitSemaphoreCount;
    public IntPtr PWaitSemaphores;
    public IntPtr PWaitDstStageMask;
    public uint CommandBufferCount;
    public IntPtr PCommandBuffers;
    public uint SignalSemaphoreCount;
    public IntPtr PSignalSemaphores;
}

[StructLayout(LayoutKind.Sequential)]
internal struct VkFenceCreateInfo
{
    public int SType;
    public IntPtr PNext;
    public uint Flags;
}
