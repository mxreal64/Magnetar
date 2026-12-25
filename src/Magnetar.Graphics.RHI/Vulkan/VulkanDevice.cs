using System.Runtime.InteropServices;
using Magnetar.Foundation;
using Magnetar.Platform;

namespace Magnetar.Graphics.RHI.Vulkan;

/// <summary>
/// Manages a Vulkan 1.3 <c>VkInstance</c>, <c>VkPhysicalDevice</c>, logical <c>VkDevice</c>,
/// and graphics/compute/present queues. Supports both windowed and headless initialization.
/// </summary>
public sealed unsafe class VulkanDevice : IDisposable
{
    public nint Instance { get; private set; }
    public nint PhysicalDevice { get; private set; }
    public nint Device { get; private set; }
    public nint GraphicsQueue { get; private set; }
    public nint PresentQueue { get; private set; }
    public uint GraphicsQueueFamily { get; private set; }
    public uint PresentQueueFamily { get; private set; }
    public ulong Surface { get; private set; }
    public GpuCapabilities Capabilities { get; private set; }

    private bool _disposed;

    /// <summary>Creates a Vulkan 1.3 device. Pass <paramref name="window"/> for windowed rendering or <see langword="null"/> for headless.</summary>
    public VulkanDevice(string applicationName, PlatformWindow? window = null, bool enableValidation = true)
    {
        bool validationEnabled = enableValidation && IsValidationLayerAvailable();
        if (enableValidation && !validationEnabled)
        {
            Logger.Warn("Vulkan", "VK_LAYER_KHRONOS_validation is not installed; continuing without validation layers.");
        }

        string[] instanceExtensions = window is not null
            ? PlatformWindow.GetRequiredVulkanInstanceExtensions()
            : [];

        Instance = CreateInstance(applicationName, instanceExtensions, validationEnabled);

        if (window is not null)
        {
            Surface = window.CreateVulkanSurface(Instance);
        }

        SelectPhysicalDevice(window is not null, validationEnabled);
        CreateLogicalDevice(window is not null);

        Logger.Info(
            "Vulkan",
            $"Initialized {Capabilities.DeviceName} (Vulkan {Capabilities.ApiVersionString}, " +
            $"DynRender={Capabilities.DynamicRendering}, Sync2={Capabilities.Synchronization2}, " +
            $"Timeline={Capabilities.TimelineSemaphore}, BDA={Capabilities.BufferDeviceAddress}, " +
            $"Bindless={Capabilities.DescriptorIndexing}).");
    }

    public void WaitIdle()
    {
        if (Device != nint.Zero)
        {
            _ = Vk.DeviceWaitIdle(Device);
        }
    }

    public ulong CreateShaderModule(ReadOnlySpan<byte> spirvBytes)
    {
        if (spirvBytes.Length == 0 || (spirvBytes.Length % 4) != 0)
        {
            throw new ArgumentException("SPIR-V bytecode must be non-empty and 4-byte aligned.", nameof(spirvBytes));
        }

        fixed (byte* codePtr = spirvBytes)
        {
            var info = new Vk.VkShaderModuleCreateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_SHADER_MODULE_CREATE_INFO,
                codeSize = (nuint)spirvBytes.Length,
                pCode = (uint*)codePtr
            };
            Vk.Check(Vk.CreateShaderModule(Device, &info, null, out ulong module), nameof(Vk.CreateShaderModule));
            return module;
        }
    }

    public void DestroyShaderModule(ulong module)
    {
        if (module != 0 && Device != nint.Zero)
        {
            Vk.DestroyShaderModule(Device, module, null);
        }
    }

    public uint FindMemoryType(uint typeFilter, uint requiredProperties)
    {
        Vk.GetPhysicalDeviceMemoryProperties(PhysicalDevice, out var memProps);
        Vk.VkMemoryType* types = (Vk.VkMemoryType*)memProps.memoryTypesRaw;
        for (uint i = 0; i < memProps.memoryTypeCount; i++)
        {
            if ((typeFilter & (1u << (int)i)) != 0 &&
                (types[i].propertyFlags & requiredProperties) == requiredProperties)
            {
                return i;
            }
        }

        throw new InvalidOperationException($"Failed to find suitable Vulkan memory type (filter=0x{typeFilter:X}, props=0x{requiredProperties:X}).");
    }

    public void SubmitOneTimeCommand(Action<nint> record)
    {
        var poolInfo = new Vk.VkCommandPoolCreateInfo
        {
            sType = Vk.VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO,
            flags = Vk.VK_COMMAND_POOL_CREATE_RESET_COMMAND_BUFFER_BIT,
            queueFamilyIndex = GraphicsQueueFamily
        };
        Vk.Check(Vk.CreateCommandPool(Device, &poolInfo, null, out ulong pool), nameof(Vk.CreateCommandPool));

        try
        {
            var allocInfo = new Vk.VkCommandBufferAllocateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO,
                commandPool = pool,
                level = Vk.VK_COMMAND_BUFFER_LEVEL_PRIMARY,
                commandBufferCount = 1
            };
            nint cmd = nint.Zero;
            Vk.Check(Vk.AllocateCommandBuffers(Device, &allocInfo, &cmd), nameof(Vk.AllocateCommandBuffers));

            var beginInfo = new Vk.VkCommandBufferBeginInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO,
                flags = Vk.VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT
            };
            Vk.Check(Vk.BeginCommandBuffer(cmd, &beginInfo), nameof(Vk.BeginCommandBuffer));
            record(cmd);
            Vk.Check(Vk.EndCommandBuffer(cmd), nameof(Vk.EndCommandBuffer));

            var submitInfo = new Vk.VkSubmitInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_SUBMIT_INFO,
                commandBufferCount = 1,
                pCommandBuffers = &cmd
            };
            Vk.Check(Vk.QueueSubmit(GraphicsQueue, 1, &submitInfo, 0), nameof(Vk.QueueSubmit));
            Vk.Check(Vk.QueueWaitIdle(GraphicsQueue), nameof(Vk.QueueWaitIdle));
        }
        finally
        {
            Vk.DestroyCommandPool(Device, pool, null);
        }
    }

    private static bool IsValidationLayerAvailable()
    {
        uint count = 0;
        if (Vk.EnumerateInstanceLayerProperties(ref count, null) != Vk.VK_SUCCESS || count == 0)
        {
            return false;
        }

        var layers = new Vk.VkLayerProperties[count];
        fixed (Vk.VkLayerProperties* ptr = layers)
        {
            if (Vk.EnumerateInstanceLayerProperties(ref count, ptr) != Vk.VK_SUCCESS)
            {
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                string? name = Marshal.PtrToStringUTF8((nint)ptr[i].layerName);
                if (name == Vk.KHRONOS_VALIDATION_LAYER)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static nint CreateInstance(string appName, string[] extensions, bool validation)
    {
        byte* appNamePtr = (byte*)Marshal.StringToCoTaskMemUTF8(appName);
        byte* engineNamePtr = (byte*)Marshal.StringToCoTaskMemUTF8("Magnetar");
        byte** extPtrs = (byte**)NativeMemory.AllocZeroed((nuint)Math.Max(1, extensions.Length), (nuint)sizeof(byte*));
        byte* layerPtr = null;

        try
        {
            for (int i = 0; i < extensions.Length; i++)
            {
                extPtrs[i] = (byte*)Marshal.StringToCoTaskMemUTF8(extensions[i]);
            }

            if (validation)
            {
                layerPtr = (byte*)Marshal.StringToCoTaskMemUTF8(Vk.KHRONOS_VALIDATION_LAYER);
            }

            var appInfo = new Vk.VkApplicationInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_APPLICATION_INFO,
                pApplicationName = appNamePtr,
                applicationVersion = Vk.MakeApiVersion(0, 0, 1, 0),
                pEngineName = engineNamePtr,
                engineVersion = Vk.MakeApiVersion(0, 0, 1, 0),
                apiVersion = Vk.API_VERSION_1_3
            };

            var createInfo = new Vk.VkInstanceCreateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO,
                pApplicationInfo = &appInfo,
                enabledLayerCount = validation ? 1u : 0u,
                ppEnabledLayerNames = validation ? &layerPtr : null,
                enabledExtensionCount = (uint)extensions.Length,
                ppEnabledExtensionNames = extensions.Length > 0 ? extPtrs : null
            };

            Vk.Check(Vk.CreateInstance(&createInfo, null, out nint instance), nameof(Vk.CreateInstance));
            return instance;
        }
        finally
        {
            Marshal.FreeCoTaskMem((nint)appNamePtr);
            Marshal.FreeCoTaskMem((nint)engineNamePtr);
            for (int i = 0; i < extensions.Length; i++)
            {
                if (extPtrs[i] != null)
                {
                    Marshal.FreeCoTaskMem((nint)extPtrs[i]);
                }
            }
            NativeMemory.Free(extPtrs);
            if (layerPtr != null)
            {
                Marshal.FreeCoTaskMem((nint)layerPtr);
            }
        }
    }

    private void SelectPhysicalDevice(bool needsSurface, bool validationEnabled)
    {
        uint deviceCount = 0;
        Vk.Check(Vk.EnumeratePhysicalDevices(Instance, ref deviceCount, null), nameof(Vk.EnumeratePhysicalDevices));
        if (deviceCount == 0)
        {
            throw new InvalidOperationException("No Vulkan-capable physical devices found.");
        }

        var devices = new nint[deviceCount];
        fixed (nint* devicesPtr = devices)
        {
            Vk.Check(Vk.EnumeratePhysicalDevices(Instance, ref deviceCount, devicesPtr), nameof(Vk.EnumeratePhysicalDevices));
        }

        int bestScore = int.MinValue;
        nint bestDevice = nint.Zero;
        uint bestGfx = 0;
        uint bestPresent = 0;
        GpuCapabilities bestCaps = default;

        foreach (nint pd in devices)
        {
            Vk.GetPhysicalDeviceProperties(pd, out var props);
            if (props.apiVersion < Vk.API_VERSION_1_3)
            {
                continue;
            }

            if (!TryFindQueues(pd, needsSurface, out uint gfxFamily, out uint presentFamily))
            {
                continue;
            }

            var v13 = new Vk.VkPhysicalDeviceVulkan13Features
            {
                sType = Vk.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_3_FEATURES
            };
            var v12 = new Vk.VkPhysicalDeviceVulkan12Features
            {
                sType = Vk.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_2_FEATURES,
                pNext = &v13
            };
            var f2 = new Vk.VkPhysicalDeviceFeatures2
            {
                sType = Vk.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FEATURES_2,
                pNext = &v12
            };
            Vk.GetPhysicalDeviceFeatures2(pd, &f2);

            if (v13.dynamicRendering == 0 || v13.synchronization2 == 0)
            {
                continue;
            }

            int score = props.deviceType switch
            {
                Vk.VK_PHYSICAL_DEVICE_TYPE_DISCRETE_GPU => 1000,
                Vk.VK_PHYSICAL_DEVICE_TYPE_INTEGRATED_GPU => 500,
                _ => 100
            };

            if (v12.bufferDeviceAddress != 0) score += 50;
            if (v12.descriptorIndexing != 0) score += 50;
            if (v12.timelineSemaphore != 0) score += 25;

            if (score > bestScore)
            {
                bestScore = score;
                bestDevice = pd;
                bestGfx = gfxFamily;
                bestPresent = presentFamily;
                string name = Marshal.PtrToStringUTF8((nint)props.deviceName) ?? "Unknown GPU";
                bestCaps = new GpuCapabilities(
                    DeviceName: name,
                    ApiVersionMajor: Vk.VersionMajor(props.apiVersion),
                    ApiVersionMinor: Vk.VersionMinor(props.apiVersion),
                    ApiVersionPatch: Vk.VersionPatch(props.apiVersion),
                    IsDiscreteGpu: props.deviceType == Vk.VK_PHYSICAL_DEVICE_TYPE_DISCRETE_GPU,
                    DynamicRendering: v13.dynamicRendering != 0,
                    Synchronization2: v13.synchronization2 != 0,
                    TimelineSemaphore: v12.timelineSemaphore != 0,
                    BufferDeviceAddress: v12.bufferDeviceAddress != 0,
                    DescriptorIndexing: v12.descriptorIndexing != 0,
                    ValidationEnabled: validationEnabled);
            }
        }

        if (bestDevice == nint.Zero)
        {
            throw new InvalidOperationException("No Vulkan 1.3 device supporting dynamicRendering & synchronization2 found.");
        }

        PhysicalDevice = bestDevice;
        GraphicsQueueFamily = bestGfx;
        PresentQueueFamily = bestPresent;
        Capabilities = bestCaps;
    }

    private bool TryFindQueues(nint pd, bool needsSurface, out uint gfxFamily, out uint presentFamily)
    {
        gfxFamily = 0;
        presentFamily = 0;
        bool foundGfx = false;
        bool foundPresent = !needsSurface;

        uint qCount = 0;
        Vk.GetPhysicalDeviceQueueFamilyProperties(pd, ref qCount, null);
        var qProps = new Vk.VkQueueFamilyProperties[qCount];
        fixed (Vk.VkQueueFamilyProperties* qPtr = qProps)
        {
            Vk.GetPhysicalDeviceQueueFamilyProperties(pd, ref qCount, qPtr);
        }

        for (uint i = 0; i < qCount; i++)
        {
            if ((qProps[i].queueFlags & Vk.VK_QUEUE_GRAPHICS_BIT) != 0 && !foundGfx)
            {
                gfxFamily = i;
                foundGfx = true;
            }

            if (needsSurface && !foundPresent)
            {
                _ = Vk.GetPhysicalDeviceSurfaceSupportKHR(pd, i, Surface, out uint supported);
                if (supported != 0)
                {
                    presentFamily = i;
                    foundPresent = true;
                }
            }
        }

        if (!needsSurface)
        {
            presentFamily = gfxFamily;
        }

        return foundGfx && foundPresent;
    }

    private void CreateLogicalDevice(bool needsSwapchain)
    {
        float priority = 1.0f;
        uint uniqueCount = GraphicsQueueFamily == PresentQueueFamily ? 1u : 2u;
        var queueInfos = stackalloc Vk.VkDeviceQueueCreateInfo[2];
        queueInfos[0] = new Vk.VkDeviceQueueCreateInfo
        {
            sType = Vk.VK_STRUCTURE_TYPE_DEVICE_QUEUE_CREATE_INFO,
            queueFamilyIndex = GraphicsQueueFamily,
            queueCount = 1,
            pQueuePriorities = &priority
        };
        if (uniqueCount == 2)
        {
            queueInfos[1] = new Vk.VkDeviceQueueCreateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_DEVICE_QUEUE_CREATE_INFO,
                queueFamilyIndex = PresentQueueFamily,
                queueCount = 1,
                pQueuePriorities = &priority
            };
        }

        var v13 = new Vk.VkPhysicalDeviceVulkan13Features
        {
            sType = Vk.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_3_FEATURES,
            dynamicRendering = 1,
            synchronization2 = 1
        };
        var v12 = new Vk.VkPhysicalDeviceVulkan12Features
        {
            sType = Vk.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_2_FEATURES,
            pNext = &v13,
            timelineSemaphore = Capabilities.TimelineSemaphore ? 1u : 0u,
            bufferDeviceAddress = Capabilities.BufferDeviceAddress ? 1u : 0u,
            descriptorIndexing = Capabilities.DescriptorIndexing ? 1u : 0u,
            runtimeDescriptorArray = Capabilities.DescriptorIndexing ? 1u : 0u,
            descriptorBindingPartiallyBound = Capabilities.DescriptorIndexing ? 1u : 0u,
            descriptorBindingSampledImageUpdateAfterBind = Capabilities.DescriptorIndexing ? 1u : 0u,
            shaderSampledImageArrayNonUniformIndexing = Capabilities.DescriptorIndexing ? 1u : 0u
        };
        var v11 = new Vk.VkPhysicalDeviceVulkan11Features
        {
            sType = Vk.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_1_FEATURES,
            pNext = &v12,
            shaderDrawParameters = 1
        };

        byte* swapchainExt = needsSwapchain ? (byte*)Marshal.StringToCoTaskMemUTF8(Vk.KHR_SWAPCHAIN_EXTENSION) : null;
        try
        {
            var deviceInfo = new Vk.VkDeviceCreateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_DEVICE_CREATE_INFO,
                pNext = &v11,
                queueCreateInfoCount = uniqueCount,
                pQueueCreateInfos = queueInfos,
                enabledExtensionCount = needsSwapchain ? 1u : 0u,
                ppEnabledExtensionNames = needsSwapchain ? &swapchainExt : null
            };

            Vk.Check(Vk.CreateDevice(PhysicalDevice, &deviceInfo, null, out nint device), nameof(Vk.CreateDevice));
            Device = device;

            Vk.GetDeviceQueue(Device, GraphicsQueueFamily, 0, out nint gfxQueue);
            GraphicsQueue = gfxQueue;
            Vk.GetDeviceQueue(Device, PresentQueueFamily, 0, out nint presentQueue);
            PresentQueue = presentQueue;
        }
        finally
        {
            if (swapchainExt != null)
            {
                Marshal.FreeCoTaskMem((nint)swapchainExt);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        WaitIdle();

        if (Device != nint.Zero)
        {
            Vk.DestroyDevice(Device, null);
            Device = nint.Zero;
        }

        if (Surface != 0 && Instance != nint.Zero)
        {
            PlatformWindow.DestroyVulkanSurface(Instance, Surface);
            Surface = 0;
        }

        if (Instance != nint.Zero)
        {
            Vk.DestroyInstance(Instance, null);
            Instance = nint.Zero;
        }
    }
}
