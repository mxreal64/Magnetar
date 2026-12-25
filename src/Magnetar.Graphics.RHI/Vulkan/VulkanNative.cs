using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Magnetar.Graphics.RHI.Vulkan;

/// <summary>
/// Minimal, ABI-exact Vulkan 1.3 native bindings using source-generated <see cref="LibraryImportAttribute"/>.
/// Covers instance/device creation, dynamic rendering, synchronization2, timeline semaphores,
/// swapchain management, shader modules, pipelines, and command recording.
/// </summary>
internal static unsafe partial class Vk
{
    private const string LibraryName = "vulkan";

    static Vk()
    {
        NativeLibrary.SetDllImportResolver(typeof(Vk).Assembly, static (name, _, _) =>
        {
            if (name != LibraryName)
            {
                return nint.Zero;
            }

            if (OperatingSystem.IsLinux())
            {
                if (NativeLibrary.TryLoad("libvulkan.so.1", out nint handle))
                {
                    return handle;
                }
                if (NativeLibrary.TryLoad("libvulkan.so", out handle))
                {
                    return handle;
                }
            }
            else if (OperatingSystem.IsWindows())
            {
                if (NativeLibrary.TryLoad("vulkan-1.dll", out nint handle))
                {
                    return handle;
                }
            }
            else if (OperatingSystem.IsMacOS())
            {
                if (NativeLibrary.TryLoad("libvulkan.1.dylib", out nint handle))
                {
                    return handle;
                }
            }

            return nint.Zero;
        });
    }

    public static uint MakeApiVersion(uint variant, uint major, uint minor, uint patch) =>
        (variant << 29) | (major << 22) | (minor << 12) | patch;

    public static uint VersionMajor(uint v) => (v >> 22) & 0x7Fu;
    public static uint VersionMinor(uint v) => (v >> 12) & 0x3FFu;
    public static uint VersionPatch(uint v) => v & 0xFFFu;

    public static readonly uint API_VERSION_1_3 = MakeApiVersion(0, 1, 3, 0);

    // VkResult
    public const int VK_SUCCESS = 0;
    public const int VK_SUBOPTIMAL_KHR = 1000001003;
    public const int VK_ERROR_OUT_OF_DATE_KHR = -1000001004;

    // VkStructureType
    public const uint VK_STRUCTURE_TYPE_APPLICATION_INFO = 0;
    public const uint VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO = 1;
    public const uint VK_STRUCTURE_TYPE_DEVICE_QUEUE_CREATE_INFO = 2;
    public const uint VK_STRUCTURE_TYPE_DEVICE_CREATE_INFO = 3;
    public const uint VK_STRUCTURE_TYPE_SUBMIT_INFO = 4;
    public const uint VK_STRUCTURE_TYPE_FENCE_CREATE_INFO = 8;
    public const uint VK_STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO = 9;
    public const uint VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO = 15;
    public const uint VK_STRUCTURE_TYPE_SHADER_MODULE_CREATE_INFO = 16;
    public const uint VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO = 18;
    public const uint VK_STRUCTURE_TYPE_PIPELINE_VERTEX_INPUT_STATE_CREATE_INFO = 19;
    public const uint VK_STRUCTURE_TYPE_PIPELINE_INPUT_ASSEMBLY_STATE_CREATE_INFO = 20;
    public const uint VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_STATE_CREATE_INFO = 22;
    public const uint VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_STATE_CREATE_INFO = 23;
    public const uint VK_STRUCTURE_TYPE_PIPELINE_MULTISAMPLE_STATE_CREATE_INFO = 24;
    public const uint VK_STRUCTURE_TYPE_PIPELINE_COLOR_BLEND_STATE_CREATE_INFO = 26;
    public const uint VK_STRUCTURE_TYPE_PIPELINE_DYNAMIC_STATE_CREATE_INFO = 27;
    public const uint VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_CREATE_INFO = 28;
    public const uint VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO = 30;
    public const uint VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO = 39;
    public const uint VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO = 40;
    public const uint VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO = 42;
    public const uint VK_STRUCTURE_TYPE_PRESENT_INFO_KHR = 1000001001;
    public const uint VK_STRUCTURE_TYPE_SWAPCHAIN_CREATE_INFO_KHR = 1000001000;
    public const uint VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FEATURES_2 = 1000059000;
    public const uint VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_1_FEATURES = 49;
    public const uint VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_2_FEATURES = 51;
    public const uint VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_3_FEATURES = 53;
    public const uint VK_STRUCTURE_TYPE_RENDERING_INFO = 1000044000;
    public const uint VK_STRUCTURE_TYPE_RENDERING_ATTACHMENT_INFO = 1000044001;
    public const uint VK_STRUCTURE_TYPE_PIPELINE_RENDERING_CREATE_INFO = 1000044002;
    public const uint VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER_2 = 1000314002;
    public const uint VK_STRUCTURE_TYPE_DEPENDENCY_INFO = 1000314003;
    public const uint VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO = 5;
    public const uint VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO = 12;
    public const uint VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO = 14;
    public const uint VK_STRUCTURE_TYPE_PIPELINE_DEPTH_STENCIL_STATE_CREATE_INFO = 25;
    public const uint VK_STRUCTURE_TYPE_SAMPLER_CREATE_INFO = 31;
    public const uint VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_CREATE_INFO = 32;
    public const uint VK_STRUCTURE_TYPE_DESCRIPTOR_POOL_CREATE_INFO = 33;
    public const uint VK_STRUCTURE_TYPE_DESCRIPTOR_SET_ALLOCATE_INFO = 34;
    public const uint VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET = 35;

    // Memory / Buffer / Image / Sampler / Descriptor flags
    public const uint VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT = 0x00000001u;
    public const uint VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT = 0x00000002u;
    public const uint VK_MEMORY_PROPERTY_HOST_COHERENT_BIT = 0x00000004u;
    public const uint VK_BUFFER_USAGE_TRANSFER_SRC_BIT = 0x00000001u;
    public const uint VK_BUFFER_USAGE_TRANSFER_DST_BIT = 0x00000002u;
    public const uint VK_BUFFER_USAGE_INDEX_BUFFER_BIT = 0x00000040u;
    public const uint VK_BUFFER_USAGE_VERTEX_BUFFER_BIT = 0x00000080u;
    public const uint VK_IMAGE_TYPE_2D = 1;
    public const uint VK_IMAGE_TILING_OPTIMAL = 0;
    public const uint VK_IMAGE_USAGE_SAMPLED_BIT = 0x00000004u;
    public const uint VK_IMAGE_USAGE_DEPTH_STENCIL_ATTACHMENT_BIT = 0x00000020u;
    public const uint VK_IMAGE_ASPECT_DEPTH_BIT = 0x00000002u;
    public const uint VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL = 5;
    public const uint VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL = 7;
    public const uint VK_IMAGE_LAYOUT_DEPTH_ATTACHMENT_OPTIMAL = 1000241000;
    public const uint VK_COMPARE_OP_LESS = 1;
    public const uint VK_COMPARE_OP_GREATER_OR_EQUAL = 6;
    public const uint VK_COMPARE_OP_LESS_OR_EQUAL = 3;
    public const uint VK_BLEND_FACTOR_ZERO = 0;
    public const uint VK_BLEND_FACTOR_ONE = 1;
    public const uint VK_BLEND_FACTOR_SRC_ALPHA = 6;
    public const uint VK_BLEND_FACTOR_ONE_MINUS_SRC_ALPHA = 7;
    public const uint VK_BLEND_OP_ADD = 0;
    public const uint VK_FILTER_NEAREST = 0;
    public const uint VK_FILTER_LINEAR = 1;
    public const uint VK_SAMPLER_MIPMAP_MODE_NEAREST = 0;
    public const uint VK_SAMPLER_MIPMAP_MODE_LINEAR = 1;
    public const uint VK_SAMPLER_ADDRESS_MODE_REPEAT = 0;
    public const uint VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_EDGE = 2;
    public const uint VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER = 1;
    public const uint VK_INDEX_TYPE_UINT32 = 1;
    public const uint VK_ATTACHMENT_LOAD_OP_LOAD = 0;
    public const uint VK_FRONT_FACE_COUNTER_CLOCKWISE = 0;
    public const ulong VK_PIPELINE_STAGE_2_TRANSFER_BIT = 0x00001000UL;
    public const ulong VK_PIPELINE_STAGE_2_EARLY_FRAGMENT_TESTS_BIT = 0x00000100UL;
    public const ulong VK_PIPELINE_STAGE_2_LATE_FRAGMENT_TESTS_BIT = 0x00000200UL;
    public const ulong VK_PIPELINE_STAGE_2_FRAGMENT_SHADER_BIT = 0x00000080UL;
    public const ulong VK_ACCESS_2_TRANSFER_WRITE_BIT = 0x00001000UL;
    public const ulong VK_ACCESS_2_SHADER_READ_BIT = 0x00000020UL;
    public const ulong VK_ACCESS_2_DEPTH_STENCIL_ATTACHMENT_READ_BIT = 0x00000200UL;
    public const ulong VK_ACCESS_2_DEPTH_STENCIL_ATTACHMENT_WRITE_BIT = 0x00000400UL;

    // Flags / Enums
    public const uint VK_QUEUE_GRAPHICS_BIT = 0x00000001u;
    public const uint VK_QUEUE_COMPUTE_BIT = 0x00000002u;
    public const uint VK_PHYSICAL_DEVICE_TYPE_INTEGRATED_GPU = 1;
    public const uint VK_PHYSICAL_DEVICE_TYPE_DISCRETE_GPU = 2;
    public const uint VK_FENCE_CREATE_SIGNALED_BIT = 0x00000001u;
    public const uint VK_COMMAND_POOL_CREATE_RESET_COMMAND_BUFFER_BIT = 0x00000002u;
    public const uint VK_COMMAND_BUFFER_LEVEL_PRIMARY = 0;
    public const uint VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT = 0x00000001u;
    public const uint VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT = 0x00000010u;
    public const uint VK_IMAGE_USAGE_TRANSFER_DST_BIT = 0x00000002u;
    public const uint VK_SHARING_MODE_EXCLUSIVE = 0;
    public const uint VK_COMPOSITE_ALPHA_OPAQUE_BIT_KHR = 0x00000001u;
    public const uint VK_PRESENT_MODE_FIFO_KHR = 2;
    public const uint VK_PRESENT_MODE_MAILBOX_KHR = 1;
    public const uint VK_COLOR_SPACE_SRGB_NONLINEAR_KHR = 0;
    public const uint VK_IMAGE_VIEW_TYPE_2D = 1;
    public const uint VK_IMAGE_ASPECT_COLOR_BIT = 0x00000001u;
    public const uint VK_PRIMITIVE_TOPOLOGY_TRIANGLE_LIST = 3;
    public const uint VK_POLYGON_MODE_FILL = 0;
    public const uint VK_CULL_MODE_NONE = 0;
    public const uint VK_CULL_MODE_BACK_BIT = 0x00000002u;
    public const uint VK_FRONT_FACE_CLOCKWISE = 1;
    public const uint VK_SAMPLE_COUNT_1_BIT = 1;
    public const uint VK_COLOR_COMPONENT_RGBA_BITS = 0xFu;
    public const uint VK_DYNAMIC_STATE_VIEWPORT = 0;
    public const uint VK_DYNAMIC_STATE_SCISSOR = 1;
    public const uint VK_PIPELINE_BIND_POINT_GRAPHICS = 0;
    public const uint VK_ATTACHMENT_LOAD_OP_CLEAR = 1;
    public const uint VK_ATTACHMENT_STORE_OP_STORE = 0;
    public const uint VK_IMAGE_LAYOUT_UNDEFINED = 0;
    public const uint VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL = 2;
    public const uint VK_IMAGE_LAYOUT_PRESENT_SRC_KHR = 1000001002;
    public const uint VK_QUEUE_FAMILY_IGNORED = ~0u;
    public const uint VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT = 0x00000400u;
    public const ulong VK_PIPELINE_STAGE_2_TOP_OF_PIPE_BIT = 0x00000001UL;
    public const ulong VK_PIPELINE_STAGE_2_COLOR_ATTACHMENT_OUTPUT_BIT = 0x00000400UL;
    public const ulong VK_PIPELINE_STAGE_2_BOTTOM_OF_PIPE_BIT = 0x00002000UL;
    public const ulong VK_ACCESS_2_NONE = 0UL;
    public const ulong VK_ACCESS_2_COLOR_ATTACHMENT_WRITE_BIT = 0x00000100UL;
    public const uint VK_SHADER_STAGE_VERTEX_BIT = 0x00000001u;
    public const uint VK_SHADER_STAGE_FRAGMENT_BIT = 0x00000010u;
    public const uint VK_SHADER_STAGE_ALL_GRAPHICS = 0x0000001Fu;

    public const string KHR_SWAPCHAIN_EXTENSION = "VK_KHR_swapchain";
    public const string KHRONOS_VALIDATION_LAYER = "VK_LAYER_KHRONOS_validation";

    [StructLayout(LayoutKind.Sequential)]
    public struct VkApplicationInfo
    {
        public uint sType;
        public void* pNext;
        public byte* pApplicationName;
        public uint applicationVersion;
        public byte* pEngineName;
        public uint engineVersion;
        public uint apiVersion;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkInstanceCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public VkApplicationInfo* pApplicationInfo;
        public uint enabledLayerCount;
        public byte** ppEnabledLayerNames;
        public uint enabledExtensionCount;
        public byte** ppEnabledExtensionNames;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkLayerProperties
    {
        public fixed byte layerName[256];
        public uint specVersion;
        public uint implementationVersion;
        public fixed byte description[256];
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkExtensionProperties
    {
        public fixed byte extensionName[256];
        public uint specVersion;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkPhysicalDeviceProperties
    {
        public uint apiVersion;
        public uint driverVersion;
        public uint vendorID;
        public uint deviceID;
        public uint deviceType;
        public fixed byte deviceName[256];
        public fixed byte pipelineCacheUUID[16];
        private uint _padBeforeLimits; // Aligns VkPhysicalDeviceLimits to 8-byte boundary (offset 296)
        public fixed byte limits[504];
        public fixed byte sparseProperties[20];
        private uint _padEnd;          // Total ABI size: 824 bytes
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkPhysicalDeviceVulkan11Features
    {
        public uint sType;
        public void* pNext;
        public uint storageBuffer16BitAccess;
        public uint uniformAndStorageBuffer16BitAccess;
        public uint storagePushConstant16;
        public uint storageInputOutput16;
        public uint multiview;
        public uint multiviewGeometryShader;
        public uint multiviewTessellationShader;
        public uint variablePointersStorageBuffer;
        public uint variablePointers;
        public uint protectedMemory;
        public uint samplerYcbcrConversion;
        public uint shaderDrawParameters;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkPhysicalDeviceVulkan12Features
    {
        public uint sType;
        public void* pNext;
        public uint samplerMirrorClampToEdge;
        public uint drawIndirectCount;
        public uint storageBuffer8BitAccess;
        public uint uniformAndStorageBuffer8BitAccess;
        public uint storagePushConstant8;
        public uint shaderBufferInt64Atomics;
        public uint shaderSharedInt64Atomics;
        public uint shaderFloat16;
        public uint shaderInt8;
        public uint descriptorIndexing;
        public uint shaderInputAttachmentArrayDynamicIndexing;
        public uint shaderUniformTexelBufferArrayDynamicIndexing;
        public uint shaderStorageTexelBufferArrayDynamicIndexing;
        public uint shaderUniformBufferArrayNonUniformIndexing;
        public uint shaderSampledImageArrayNonUniformIndexing;
        public uint shaderStorageBufferArrayNonUniformIndexing;
        public uint shaderStorageImageArrayNonUniformIndexing;
        public uint shaderInputAttachmentArrayNonUniformIndexing;
        public uint shaderUniformTexelBufferArrayNonUniformIndexing;
        public uint shaderStorageTexelBufferArrayNonUniformIndexing;
        public uint descriptorBindingUniformBufferUpdateAfterBind;
        public uint descriptorBindingSampledImageUpdateAfterBind;
        public uint descriptorBindingStorageImageUpdateAfterBind;
        public uint descriptorBindingStorageBufferUpdateAfterBind;
        public uint descriptorBindingUniformTexelBufferUpdateAfterBind;
        public uint descriptorBindingStorageTexelBufferUpdateAfterBind;
        public uint descriptorBindingUpdateUnusedWhilePending;
        public uint descriptorBindingPartiallyBound;
        public uint descriptorBindingVariableDescriptorCount;
        public uint runtimeDescriptorArray;
        public uint samplerFilterMinmax;
        public uint scalarBlockLayout;
        public uint imagelessFramebuffer;
        public uint uniformBufferStandardLayout;
        public uint shaderSubgroupExtendedTypes;
        public uint separateDepthStencilLayouts;
        public uint hostQueryReset;
        public uint timelineSemaphore;
        public uint bufferDeviceAddress;
        public uint bufferDeviceAddressCaptureReplay;
        public uint bufferDeviceAddressMultiDevice;
        public uint vulkanMemoryModel;
        public uint vulkanMemoryModelDeviceScope;
        public uint vulkanMemoryModelAvailabilityVisibilityChains;
        public uint shaderOutputViewportIndex;
        public uint shaderOutputLayer;
        public uint subgroupBroadcastDynamicId;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkPhysicalDeviceVulkan13Features
    {
        public uint sType;
        public void* pNext;
        public uint robustImageAccess;
        public uint inlineUniformBlock;
        public uint descriptorBindingInlineUniformBlockUpdateAfterBind;
        public uint pipelineCreationCacheControl;
        public uint privateData;
        public uint shaderDemoteToHelperInvocation;
        public uint shaderTerminateInvocation;
        public uint subgroupSizeControl;
        public uint computeFullSubgroups;
        public uint synchronization2;
        public uint textureCompressionASTC_HDR;
        public uint shaderZeroInitializeWorkgroupMemory;
        public uint dynamicRendering;
        public uint shaderIntegerDotProduct;
        public uint maintenance4;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkPhysicalDeviceFeatures2
    {
        public uint sType;
        public void* pNext;
        public fixed uint features[55];
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkQueueFamilyProperties
    {
        public uint queueFlags;
        public uint queueCount;
        public uint timestampValidBits;
        public uint minImageTransferGranularityW;
        public uint minImageTransferGranularityH;
        public uint minImageTransferGranularityD;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkDeviceQueueCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public uint queueFamilyIndex;
        public uint queueCount;
        public float* pQueuePriorities;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkDeviceCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public uint queueCreateInfoCount;
        public VkDeviceQueueCreateInfo* pQueueCreateInfos;
        public uint enabledLayerCount;
        public byte** ppEnabledLayerNames;
        public uint enabledExtensionCount;
        public byte** ppEnabledExtensionNames;
        public void* pEnabledFeatures;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkExtent2D { public uint width; public uint height; }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkOffset2D { public int x; public int y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkRect2D { public VkOffset2D offset; public VkExtent2D extent; }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkViewport
    {
        public float x; public float y; public float width; public float height; public float minDepth; public float maxDepth;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkSurfaceCapabilitiesKHR
    {
        public uint minImageCount;
        public uint maxImageCount;
        public VkExtent2D currentExtent;
        public VkExtent2D minImageExtent;
        public VkExtent2D maxImageExtent;
        public uint maxImageArrayLayers;
        public uint supportedTransforms;
        public uint currentTransform;
        public uint supportedCompositeAlpha;
        public uint supportedUsageFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkSurfaceFormatKHR
    {
        public uint format;
        public uint colorSpace;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkSwapchainCreateInfoKHR
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public ulong surface;
        public uint minImageCount;
        public uint imageFormat;
        public uint imageColorSpace;
        public VkExtent2D imageExtent;
        public uint imageArrayLayers;
        public uint imageUsage;
        public uint imageSharingMode;
        public uint queueFamilyIndexCount;
        public uint* pQueueFamilyIndices;
        public uint preTransform;
        public uint compositeAlpha;
        public uint presentMode;
        public uint clipped;
        public ulong oldSwapchain;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkComponentMapping { public uint r; public uint g; public uint b; public uint a; }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkImageSubresourceRange
    {
        public uint aspectMask;
        public uint baseMipLevel;
        public uint levelCount;
        public uint baseArrayLayer;
        public uint layerCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkImageViewCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public ulong image;
        public uint viewType;
        public uint format;
        public VkComponentMapping components;
        public VkImageSubresourceRange subresourceRange;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkCommandPoolCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public uint queueFamilyIndex;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkCommandBufferAllocateInfo
    {
        public uint sType;
        public void* pNext;
        public ulong commandPool;
        public uint level;
        public uint commandBufferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkCommandBufferBeginInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public void* pInheritanceInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkSemaphoreCreateInfo { public uint sType; public void* pNext; public uint flags; }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkFenceCreateInfo { public uint sType; public void* pNext; public uint flags; }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkShaderModuleCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public nuint codeSize;
        public uint* pCode;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkPushConstantRange { public uint stageFlags; public uint offset; public uint size; }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkPipelineLayoutCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public uint setLayoutCount;
        public ulong* pSetLayouts;
        public uint pushConstantRangeCount;
        public VkPushConstantRange* pPushConstantRanges;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkPipelineShaderStageCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public uint stage;
        public ulong module;
        public byte* pName;
        public void* pSpecializationInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkPipelineVertexInputStateCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public uint vertexBindingDescriptionCount;
        public void* pVertexBindingDescriptions;
        public uint vertexAttributeDescriptionCount;
        public void* pVertexAttributeDescriptions;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkPipelineInputAssemblyStateCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public uint topology;
        public uint primitiveRestartEnable;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkPipelineViewportStateCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public uint viewportCount;
        public VkViewport* pViewports;
        public uint scissorCount;
        public VkRect2D* pScissors;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkPipelineRasterizationStateCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public uint depthClampEnable;
        public uint rasterizerDiscardEnable;
        public uint polygonMode;
        public uint cullMode;
        public uint frontFace;
        public uint depthBiasEnable;
        public float depthBiasConstantFactor;
        public float depthBiasClamp;
        public float depthBiasSlopeFactor;
        public float lineWidth;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkPipelineMultisampleStateCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public uint rasterizationSamples;
        public uint sampleShadingEnable;
        public float minSampleShading;
        public uint* pSampleMask;
        public uint alphaToCoverageEnable;
        public uint alphaToOneEnable;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkPipelineColorBlendAttachmentState
    {
        public uint blendEnable;
        public uint srcColorBlendFactor;
        public uint dstColorBlendFactor;
        public uint colorBlendOp;
        public uint srcAlphaBlendFactor;
        public uint dstAlphaBlendFactor;
        public uint alphaBlendOp;
        public uint colorWriteMask;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkPipelineColorBlendStateCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public uint logicOpEnable;
        public uint logicOp;
        public uint attachmentCount;
        public VkPipelineColorBlendAttachmentState* pAttachments;
        public fixed float blendConstants[4];
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkPipelineDynamicStateCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public uint dynamicStateCount;
        public uint* pDynamicStates;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkPipelineRenderingCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint viewMask;
        public uint colorAttachmentCount;
        public uint* pColorAttachmentFormats;
        public uint depthAttachmentFormat;
        public uint stencilAttachmentFormat;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkGraphicsPipelineCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public uint stageCount;
        public VkPipelineShaderStageCreateInfo* pStages;
        public VkPipelineVertexInputStateCreateInfo* pVertexInputState;
        public VkPipelineInputAssemblyStateCreateInfo* pInputAssemblyState;
        public void* pTessellationState;
        public VkPipelineViewportStateCreateInfo* pViewportState;
        public VkPipelineRasterizationStateCreateInfo* pRasterizationState;
        public VkPipelineMultisampleStateCreateInfo* pMultisampleState;
        public void* pDepthStencilState;
        public VkPipelineColorBlendStateCreateInfo* pColorBlendState;
        public VkPipelineDynamicStateCreateInfo* pDynamicState;
        public ulong layout;
        public ulong renderPass;
        public uint subpass;
        public ulong basePipelineHandle;
        public int basePipelineIndex;
    }

    [StructLayout(LayoutKind.Explicit, Size = 16)]
    public struct VkClearValue
    {
        [FieldOffset(0)] public float r;
        [FieldOffset(4)] public float g;
        [FieldOffset(8)] public float b;
        [FieldOffset(12)] public float a;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkRenderingAttachmentInfo
    {
        public uint sType;
        public void* pNext;
        public ulong imageView;
        public uint imageLayout;
        public uint resolveMode;
        public ulong resolveImageView;
        public uint resolveImageLayout;
        public uint loadOp;
        public uint storeOp;
        public VkClearValue clearValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkRenderingInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public VkRect2D renderArea;
        public uint layerCount;
        public uint viewMask;
        public uint colorAttachmentCount;
        public VkRenderingAttachmentInfo* pColorAttachments;
        public VkRenderingAttachmentInfo* pDepthAttachment;
        public VkRenderingAttachmentInfo* pStencilAttachment;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkImageMemoryBarrier2
    {
        public uint sType;
        public void* pNext;
        public ulong srcStageMask;
        public ulong srcAccessMask;
        public ulong dstStageMask;
        public ulong dstAccessMask;
        public uint oldLayout;
        public uint newLayout;
        public uint srcQueueFamilyIndex;
        public uint dstQueueFamilyIndex;
        public ulong image;
        public VkImageSubresourceRange subresourceRange;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkDependencyInfo
    {
        public uint sType;
        public void* pNext;
        public uint dependencyFlags;
        public uint memoryBarrierCount;
        public void* pMemoryBarriers;
        public uint bufferMemoryBarrierCount;
        public void* pBufferMemoryBarriers;
        public uint imageMemoryBarrierCount;
        public VkImageMemoryBarrier2* pImageMemoryBarriers;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkSubmitInfo
    {
        public uint sType;
        public void* pNext;
        public uint waitSemaphoreCount;
        public ulong* pWaitSemaphores;
        public uint* pWaitDstStageMask;
        public uint commandBufferCount;
        public nint* pCommandBuffers;
        public uint signalSemaphoreCount;
        public ulong* pSignalSemaphores;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkPresentInfoKHR
    {
        public uint sType;
        public void* pNext;
        public uint waitSemaphoreCount;
        public ulong* pWaitSemaphores;
        public uint swapchainCount;
        public ulong* pSwapchains;
        public uint* pImageIndices;
        public int* pResults;
    }

    // Core Vulkan 1.3 entry points
    [LibraryImport(LibraryName, EntryPoint = "vkEnumerateInstanceLayerProperties")]
    public static partial int EnumerateInstanceLayerProperties(ref uint propertyCount, VkLayerProperties* properties);

    [LibraryImport(LibraryName, EntryPoint = "vkCreateInstance")]
    public static partial int CreateInstance(VkInstanceCreateInfo* createInfo, void* allocator, out nint instance);

    [LibraryImport(LibraryName, EntryPoint = "vkDestroyInstance")]
    public static partial void DestroyInstance(nint instance, void* allocator);

    [LibraryImport(LibraryName, EntryPoint = "vkEnumeratePhysicalDevices")]
    public static partial int EnumeratePhysicalDevices(nint instance, ref uint count, nint* devices);

    [LibraryImport(LibraryName, EntryPoint = "vkGetPhysicalDeviceProperties")]
    public static partial void GetPhysicalDeviceProperties(nint physicalDevice, out VkPhysicalDeviceProperties props);

    [LibraryImport(LibraryName, EntryPoint = "vkGetPhysicalDeviceFeatures2")]
    public static partial void GetPhysicalDeviceFeatures2(nint physicalDevice, VkPhysicalDeviceFeatures2* features);

    [LibraryImport(LibraryName, EntryPoint = "vkGetPhysicalDeviceQueueFamilyProperties")]
    public static partial void GetPhysicalDeviceQueueFamilyProperties(nint physicalDevice, ref uint count, VkQueueFamilyProperties* props);

    [LibraryImport(LibraryName, EntryPoint = "vkEnumerateDeviceExtensionProperties")]
    public static partial int EnumerateDeviceExtensionProperties(nint physicalDevice, byte* layerName, ref uint count, VkExtensionProperties* props);

    [LibraryImport(LibraryName, EntryPoint = "vkCreateDevice")]
    public static partial int CreateDevice(nint physicalDevice, VkDeviceCreateInfo* createInfo, void* allocator, out nint device);

    [LibraryImport(LibraryName, EntryPoint = "vkDestroyDevice")]
    public static partial void DestroyDevice(nint device, void* allocator);

    [LibraryImport(LibraryName, EntryPoint = "vkDeviceWaitIdle")]
    public static partial int DeviceWaitIdle(nint device);

    [LibraryImport(LibraryName, EntryPoint = "vkGetDeviceQueue")]
    public static partial void GetDeviceQueue(nint device, uint queueFamilyIndex, uint queueIndex, out nint queue);

    [LibraryImport(LibraryName, EntryPoint = "vkGetPhysicalDeviceSurfaceSupportKHR")]
    public static partial int GetPhysicalDeviceSurfaceSupportKHR(nint physicalDevice, uint queueFamilyIndex, ulong surface, out uint supported);

    [LibraryImport(LibraryName, EntryPoint = "vkGetPhysicalDeviceSurfaceCapabilitiesKHR")]
    public static partial int GetPhysicalDeviceSurfaceCapabilitiesKHR(nint physicalDevice, ulong surface, out VkSurfaceCapabilitiesKHR capabilities);

    [LibraryImport(LibraryName, EntryPoint = "vkGetPhysicalDeviceSurfaceFormatsKHR")]
    public static partial int GetPhysicalDeviceSurfaceFormatsKHR(nint physicalDevice, ulong surface, ref uint count, VkSurfaceFormatKHR* formats);

    [LibraryImport(LibraryName, EntryPoint = "vkGetPhysicalDeviceSurfacePresentModesKHR")]
    public static partial int GetPhysicalDeviceSurfacePresentModesKHR(nint physicalDevice, ulong surface, ref uint count, uint* modes);

    [LibraryImport(LibraryName, EntryPoint = "vkCreateSwapchainKHR")]
    public static partial int CreateSwapchainKHR(nint device, VkSwapchainCreateInfoKHR* createInfo, void* allocator, out ulong swapchain);

    [LibraryImport(LibraryName, EntryPoint = "vkDestroySwapchainKHR")]
    public static partial void DestroySwapchainKHR(nint device, ulong swapchain, void* allocator);

    [LibraryImport(LibraryName, EntryPoint = "vkGetSwapchainImagesKHR")]
    public static partial int GetSwapchainImagesKHR(nint device, ulong swapchain, ref uint count, ulong* images);

    [LibraryImport(LibraryName, EntryPoint = "vkAcquireNextImageKHR")]
    public static partial int AcquireNextImageKHR(nint device, ulong swapchain, ulong timeout, ulong semaphore, ulong fence, out uint imageIndex);

    [LibraryImport(LibraryName, EntryPoint = "vkQueuePresentKHR")]
    public static partial int QueuePresentKHR(nint queue, VkPresentInfoKHR* presentInfo);

    [LibraryImport(LibraryName, EntryPoint = "vkCreateImageView")]
    public static partial int CreateImageView(nint device, VkImageViewCreateInfo* createInfo, void* allocator, out ulong view);

    [LibraryImport(LibraryName, EntryPoint = "vkDestroyImageView")]
    public static partial void DestroyImageView(nint device, ulong view, void* allocator);

    [LibraryImport(LibraryName, EntryPoint = "vkCreateCommandPool")]
    public static partial int CreateCommandPool(nint device, VkCommandPoolCreateInfo* createInfo, void* allocator, out ulong pool);

    [LibraryImport(LibraryName, EntryPoint = "vkDestroyCommandPool")]
    public static partial void DestroyCommandPool(nint device, ulong pool, void* allocator);

    [LibraryImport(LibraryName, EntryPoint = "vkAllocateCommandBuffers")]
    public static partial int AllocateCommandBuffers(nint device, VkCommandBufferAllocateInfo* allocInfo, nint* commandBuffers);

    [LibraryImport(LibraryName, EntryPoint = "vkResetCommandBuffer")]
    public static partial int ResetCommandBuffer(nint cmd, uint flags);

    [LibraryImport(LibraryName, EntryPoint = "vkBeginCommandBuffer")]
    public static partial int BeginCommandBuffer(nint cmd, VkCommandBufferBeginInfo* beginInfo);

    [LibraryImport(LibraryName, EntryPoint = "vkEndCommandBuffer")]
    public static partial int EndCommandBuffer(nint cmd);

    [LibraryImport(LibraryName, EntryPoint = "vkCreateSemaphore")]
    public static partial int CreateSemaphore(nint device, VkSemaphoreCreateInfo* createInfo, void* allocator, out ulong semaphore);

    [LibraryImport(LibraryName, EntryPoint = "vkDestroySemaphore")]
    public static partial void DestroySemaphore(nint device, ulong semaphore, void* allocator);

    [LibraryImport(LibraryName, EntryPoint = "vkCreateFence")]
    public static partial int CreateFence(nint device, VkFenceCreateInfo* createInfo, void* allocator, out ulong fence);

    [LibraryImport(LibraryName, EntryPoint = "vkDestroyFence")]
    public static partial void DestroyFence(nint device, ulong fence, void* allocator);

    [LibraryImport(LibraryName, EntryPoint = "vkWaitForFences")]
    public static partial int WaitForFences(nint device, uint fenceCount, ulong* fences, uint waitAll, ulong timeout);

    [LibraryImport(LibraryName, EntryPoint = "vkResetFences")]
    public static partial int ResetFences(nint device, uint fenceCount, ulong* fences);

    [LibraryImport(LibraryName, EntryPoint = "vkQueueSubmit")]
    public static partial int QueueSubmit(nint queue, uint submitCount, VkSubmitInfo* submits, ulong fence);

    [LibraryImport(LibraryName, EntryPoint = "vkCreateShaderModule")]
    public static partial int CreateShaderModule(nint device, VkShaderModuleCreateInfo* createInfo, void* allocator, out ulong module);

    [LibraryImport(LibraryName, EntryPoint = "vkDestroyShaderModule")]
    public static partial void DestroyShaderModule(nint device, ulong module, void* allocator);

    [LibraryImport(LibraryName, EntryPoint = "vkCreatePipelineLayout")]
    public static partial int CreatePipelineLayout(nint device, VkPipelineLayoutCreateInfo* createInfo, void* allocator, out ulong layout);

    [LibraryImport(LibraryName, EntryPoint = "vkDestroyPipelineLayout")]
    public static partial void DestroyPipelineLayout(nint device, ulong layout, void* allocator);

    [LibraryImport(LibraryName, EntryPoint = "vkCreateGraphicsPipelines")]
    public static partial int CreateGraphicsPipelines(nint device, ulong cache, uint count, VkGraphicsPipelineCreateInfo* infos, void* allocator, ulong* pipelines);

    [LibraryImport(LibraryName, EntryPoint = "vkDestroyPipeline")]
    public static partial void DestroyPipeline(nint device, ulong pipeline, void* allocator);

    [LibraryImport(LibraryName, EntryPoint = "vkCmdPipelineBarrier2")]
    public static partial void CmdPipelineBarrier2(nint cmd, VkDependencyInfo* dependencyInfo);

    [LibraryImport(LibraryName, EntryPoint = "vkCmdBeginRendering")]
    public static partial void CmdBeginRendering(nint cmd, VkRenderingInfo* renderingInfo);

    [LibraryImport(LibraryName, EntryPoint = "vkCmdEndRendering")]
    public static partial void CmdEndRendering(nint cmd);

    [LibraryImport(LibraryName, EntryPoint = "vkCmdBindPipeline")]
    public static partial void CmdBindPipeline(nint cmd, uint bindPoint, ulong pipeline);

    [LibraryImport(LibraryName, EntryPoint = "vkCmdSetViewport")]
    public static partial void CmdSetViewport(nint cmd, uint first, uint count, VkViewport* viewports);

    [LibraryImport(LibraryName, EntryPoint = "vkCmdSetScissor")]
    public static partial void CmdSetScissor(nint cmd, uint first, uint count, VkRect2D* scissors);

    [LibraryImport(LibraryName, EntryPoint = "vkCmdPushConstants")]
    public static partial void CmdPushConstants(nint cmd, ulong layout, uint stageFlags, uint offset, uint size, void* values);

    [StructLayout(LayoutKind.Sequential)]
    public struct VkMemoryType
    {
        public uint propertyFlags;
        public uint heapIndex;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkMemoryHeap
    {
        public ulong size;
        public uint flags;
        private uint _pad;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkPhysicalDeviceMemoryProperties
    {
        public uint memoryTypeCount;
        public fixed byte memoryTypesRaw[32 * 8]; // 32 * VkMemoryType (8 bytes each, offset 4!)
        public uint memoryHeapCount;
        private uint _padBeforeHeaps;             // Aligns VkMemoryHeap array to 8-byte boundary (offset 264)
        public fixed byte memoryHeapsRaw[16 * 16]; // 16 * VkMemoryHeap (16 bytes each)
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkMemoryRequirements
    {
        public ulong size;
        public ulong alignment;
        public uint memoryTypeBits;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkMemoryAllocateInfo
    {
        public uint sType;
        public void* pNext;
        public ulong allocationSize;
        public uint memoryTypeIndex;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkBufferCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public ulong size;
        public uint usage;
        public uint sharingMode;
        public uint queueFamilyIndexCount;
        public uint* pQueueFamilyIndices;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkExtent3D { public uint width; public uint height; public uint depth; }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkOffset3D { public int x; public int y; public int z; }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkImageCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public uint imageType;
        public uint format;
        public VkExtent3D extent;
        public uint mipLevels;
        public uint arrayLayers;
        public uint samples;
        public uint tiling;
        public uint usage;
        public uint sharingMode;
        public uint queueFamilyIndexCount;
        public uint* pQueueFamilyIndices;
        public uint initialLayout;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkImageSubresourceLayers
    {
        public uint aspectMask;
        public uint mipLevel;
        public uint baseArrayLayer;
        public uint layerCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkBufferImageCopy
    {
        public ulong bufferOffset;
        public uint bufferRowLength;
        public uint bufferImageHeight;
        public VkImageSubresourceLayers imageSubresource;
        public VkOffset3D imageOffset;
        public VkExtent3D imageExtent;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkVertexInputBindingDescription
    {
        public uint binding;
        public uint stride;
        public uint inputRate;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkVertexInputAttributeDescription
    {
        public uint location;
        public uint binding;
        public uint format;
        public uint offset;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkStencilOpState
    {
        public uint failOp;
        public uint passOp;
        public uint depthFailOp;
        public uint compareOp;
        public uint compareMask;
        public uint writeMask;
        public uint reference;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkPipelineDepthStencilStateCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public uint depthTestEnable;
        public uint depthWriteEnable;
        public uint depthCompareOp;
        public uint depthBoundsTestEnable;
        public uint stencilTestEnable;
        public VkStencilOpState front;
        public VkStencilOpState back;
        public float minDepthBounds;
        public float maxDepthBounds;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkSamplerCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public uint magFilter;
        public uint minFilter;
        public uint mipmapMode;
        public uint addressModeU;
        public uint addressModeV;
        public uint addressModeW;
        public float mipLodBias;
        public uint anisotropyEnable;
        public float maxAnisotropy;
        public uint compareEnable;
        public uint compareOp;
        public float minLod;
        public float maxLod;
        public uint borderColor;
        public uint unnormalizedCoordinates;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkDescriptorSetLayoutBinding
    {
        public uint binding;
        public uint descriptorType;
        public uint descriptorCount;
        public uint stageFlags;
        public ulong* pImmutableSamplers;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkDescriptorSetLayoutCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public uint bindingCount;
        public VkDescriptorSetLayoutBinding* pBindings;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkDescriptorPoolSize
    {
        public uint type;
        public uint descriptorCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkDescriptorPoolCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public uint maxSets;
        public uint poolSizeCount;
        public VkDescriptorPoolSize* pPoolSizes;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkDescriptorSetAllocateInfo
    {
        public uint sType;
        public void* pNext;
        public ulong descriptorPool;
        public uint descriptorSetCount;
        public ulong* pSetLayouts;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkDescriptorImageInfo
    {
        public ulong sampler;
        public ulong imageView;
        public uint imageLayout;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VkWriteDescriptorSet
    {
        public uint sType;
        public void* pNext;
        public ulong dstSet;
        public uint dstBinding;
        public uint dstArrayElement;
        public uint descriptorCount;
        public uint descriptorType;
        public VkDescriptorImageInfo* pImageInfo;
        public void* pBufferInfo;
        public void* pTexelBufferView;
    }

    [LibraryImport(LibraryName, EntryPoint = "vkGetPhysicalDeviceMemoryProperties")]
    public static partial void GetPhysicalDeviceMemoryProperties(nint physicalDevice, out VkPhysicalDeviceMemoryProperties props);

    [LibraryImport(LibraryName, EntryPoint = "vkAllocateMemory")]
    public static partial int AllocateMemory(nint device, VkMemoryAllocateInfo* allocInfo, void* allocator, out ulong memory);

    [LibraryImport(LibraryName, EntryPoint = "vkFreeMemory")]
    public static partial void FreeMemory(nint device, ulong memory, void* allocator);

    [LibraryImport(LibraryName, EntryPoint = "vkMapMemory")]
    public static partial int MapMemory(nint device, ulong memory, ulong offset, ulong size, uint flags, out void* data);

    [LibraryImport(LibraryName, EntryPoint = "vkUnmapMemory")]
    public static partial void UnmapMemory(nint device, ulong memory);

    [LibraryImport(LibraryName, EntryPoint = "vkCreateBuffer")]
    public static partial int CreateBuffer(nint device, VkBufferCreateInfo* createInfo, void* allocator, out ulong buffer);

    [LibraryImport(LibraryName, EntryPoint = "vkDestroyBuffer")]
    public static partial void DestroyBuffer(nint device, ulong buffer, void* allocator);

    [LibraryImport(LibraryName, EntryPoint = "vkGetBufferMemoryRequirements")]
    public static partial void GetBufferMemoryRequirements(nint device, ulong buffer, out VkMemoryRequirements reqs);

    [LibraryImport(LibraryName, EntryPoint = "vkBindBufferMemory")]
    public static partial int BindBufferMemory(nint device, ulong buffer, ulong memory, ulong memoryOffset);

    [LibraryImport(LibraryName, EntryPoint = "vkCreateImage")]
    public static partial int CreateImage(nint device, VkImageCreateInfo* createInfo, void* allocator, out ulong image);

    [LibraryImport(LibraryName, EntryPoint = "vkDestroyImage")]
    public static partial void DestroyImage(nint device, ulong image, void* allocator);

    [LibraryImport(LibraryName, EntryPoint = "vkGetImageMemoryRequirements")]
    public static partial void GetImageMemoryRequirements(nint device, ulong image, out VkMemoryRequirements reqs);

    [LibraryImport(LibraryName, EntryPoint = "vkBindImageMemory")]
    public static partial int BindImageMemory(nint device, ulong image, ulong memory, ulong memoryOffset);

    [LibraryImport(LibraryName, EntryPoint = "vkCreateSampler")]
    public static partial int CreateSampler(nint device, VkSamplerCreateInfo* createInfo, void* allocator, out ulong sampler);

    [LibraryImport(LibraryName, EntryPoint = "vkDestroySampler")]
    public static partial void DestroySampler(nint device, ulong sampler, void* allocator);

    [LibraryImport(LibraryName, EntryPoint = "vkCreateDescriptorSetLayout")]
    public static partial int CreateDescriptorSetLayout(nint device, VkDescriptorSetLayoutCreateInfo* createInfo, void* allocator, out ulong layout);

    [LibraryImport(LibraryName, EntryPoint = "vkDestroyDescriptorSetLayout")]
    public static partial void DestroyDescriptorSetLayout(nint device, ulong layout, void* allocator);

    [LibraryImport(LibraryName, EntryPoint = "vkCreateDescriptorPool")]
    public static partial int CreateDescriptorPool(nint device, VkDescriptorPoolCreateInfo* createInfo, void* allocator, out ulong pool);

    [LibraryImport(LibraryName, EntryPoint = "vkDestroyDescriptorPool")]
    public static partial void DestroyDescriptorPool(nint device, ulong pool, void* allocator);

    [LibraryImport(LibraryName, EntryPoint = "vkAllocateDescriptorSets")]
    public static partial int AllocateDescriptorSets(nint device, VkDescriptorSetAllocateInfo* allocInfo, ulong* sets);

    [LibraryImport(LibraryName, EntryPoint = "vkUpdateDescriptorSets")]
    public static partial void UpdateDescriptorSets(nint device, uint writeCount, VkWriteDescriptorSet* writes, uint copyCount, void* copies);

    [LibraryImport(LibraryName, EntryPoint = "vkQueueWaitIdle")]
    public static partial int QueueWaitIdle(nint queue);

    [StructLayout(LayoutKind.Sequential)]
    public struct VkBufferCopy { public ulong srcOffset; public ulong dstOffset; public ulong size; }

    [LibraryImport(LibraryName, EntryPoint = "vkCmdCopyBuffer")]
    public static partial void CmdCopyBuffer(nint cmd, ulong srcBuffer, ulong dstBuffer, uint regionCount, VkBufferCopy* regions);

    [LibraryImport(LibraryName, EntryPoint = "vkCmdCopyBufferToImage")]
    public static partial void CmdCopyBufferToImage(nint cmd, ulong srcBuffer, ulong dstImage, uint dstImageLayout, uint regionCount, VkBufferImageCopy* regions);

    [LibraryImport(LibraryName, EntryPoint = "vkCmdBindVertexBuffers")]
    public static partial void CmdBindVertexBuffers(nint cmd, uint firstBinding, uint bindingCount, ulong* buffers, ulong* offsets);

    [LibraryImport(LibraryName, EntryPoint = "vkCmdBindIndexBuffer")]
    public static partial void CmdBindIndexBuffer(nint cmd, ulong buffer, ulong offset, uint indexType);

    [LibraryImport(LibraryName, EntryPoint = "vkCmdDrawIndexed")]
    public static partial void CmdDrawIndexed(nint cmd, uint indexCount, uint instanceCount, uint firstIndex, int vertexOffset, uint firstInstance);

    [LibraryImport(LibraryName, EntryPoint = "vkCmdBindDescriptorSets")]
    public static partial void CmdBindDescriptorSets(nint cmd, uint bindPoint, ulong layout, uint firstSet, uint setCount, ulong* sets, uint dynamicOffsetCount, uint* dynamicOffsets);

    public const uint VK_STRUCTURE_TYPE_COMPUTE_PIPELINE_CREATE_INFO = 29;
    public const uint VK_SHADER_STAGE_COMPUTE_BIT = 0x00000020u;
    public const uint VK_PIPELINE_BIND_POINT_COMPUTE = 1;

    [StructLayout(LayoutKind.Sequential)]
    public struct VkComputePipelineCreateInfo
    {
        public uint sType;
        public void* pNext;
        public uint flags;
        public VkPipelineShaderStageCreateInfo stage;
        public ulong layout;
        public ulong basePipelineHandle;
        public int basePipelineIndex;
    }

    [LibraryImport(LibraryName, EntryPoint = "vkCreateComputePipelines")]
    public static partial int CreateComputePipelines(nint device, ulong cache, uint count, VkComputePipelineCreateInfo* infos, void* allocator, ulong* pipelines);

    [LibraryImport(LibraryName, EntryPoint = "vkCmdDispatch")]
    public static partial void CmdDispatch(nint cmd, uint groupCountX, uint groupCountY, uint groupCountZ);

    [LibraryImport(LibraryName, EntryPoint = "vkCmdDraw")]
    public static partial void CmdDraw(nint cmd, uint vertexCount, uint instanceCount, uint firstVertex, uint firstInstance);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Check(int result, string operation)
    {
        if (result != VK_SUCCESS)
        {
            throw new InvalidOperationException($"Vulkan call '{operation}' failed with VkResult = {result}.");
        }
    }
}
