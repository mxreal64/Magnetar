using Magnetar.Foundation;

namespace Magnetar.Graphics.RHI.Vulkan;

/// <summary>
/// Manages a Vulkan swapchain and its image views, handling resize recreation cleanly.
/// Prefers <c>MAILBOX</c> present mode (low-latency tear-free) and falls back to <c>FIFO</c>.
/// </summary>
public sealed unsafe class VulkanSwapchain : IDisposable
{
    private readonly VulkanDevice _device;
    private ulong _swapchain;
    private ulong[] _images = [];
    private ulong[] _imageViews = [];
    private bool _disposed;

    public VulkanSwapchain(VulkanDevice device, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(device);
        if (device.Surface == 0)
        {
            throw new InvalidOperationException("Cannot create a swapchain on a headless VulkanDevice.");
        }

        _device = device;
        Create(width, height, oldSwapchain: 0);
    }

    public ulong Handle => _swapchain;
    public TextureFormat Format { get; private set; }
    public uint Width { get; private set; }
    public uint Height { get; private set; }
    public int ImageCount => _images.Length;

    public ulong GetImage(uint index) => _images[index];
    public ulong GetImageView(uint index) => _imageViews[index];

    public void Recreate(int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            return;
        }

        _device.WaitIdle();

        // A minimized window can report a zero-sized surface; keep the old swapchain until restored.
        Vk.Check(
            Vk.GetPhysicalDeviceSurfaceCapabilitiesKHR(_device.PhysicalDevice, _device.Surface, out var caps),
            nameof(Vk.GetPhysicalDeviceSurfaceCapabilitiesKHR));
        if (caps.currentExtent.width == 0 || caps.currentExtent.height == 0)
        {
            return;
        }

        DestroyImageViews();
        ulong old = _swapchain;
        _swapchain = 0;
        Create(width, height, old);
        if (old != 0)
        {
            Vk.DestroySwapchainKHR(_device.Device, old, null);
        }
    }

    private void Create(int requestedWidth, int requestedHeight, ulong oldSwapchain)
    {
        Vk.Check(
            Vk.GetPhysicalDeviceSurfaceCapabilitiesKHR(_device.PhysicalDevice, _device.Surface, out var caps),
            nameof(Vk.GetPhysicalDeviceSurfaceCapabilitiesKHR));

        uint formatCount = 0;
        Vk.Check(
            Vk.GetPhysicalDeviceSurfaceFormatsKHR(_device.PhysicalDevice, _device.Surface, ref formatCount, null),
            nameof(Vk.GetPhysicalDeviceSurfaceFormatsKHR));
        var formats = new Vk.VkSurfaceFormatKHR[formatCount];
        fixed (Vk.VkSurfaceFormatKHR* fPtr = formats)
        {
            Vk.Check(
                Vk.GetPhysicalDeviceSurfaceFormatsKHR(_device.PhysicalDevice, _device.Surface, ref formatCount, fPtr),
                nameof(Vk.GetPhysicalDeviceSurfaceFormatsKHR));
        }

        Vk.VkSurfaceFormatKHR chosenFormat = formats[0];
        foreach (var fmt in formats)
        {
            if (fmt.format == (uint)TextureFormat.B8G8R8A8_SRgb && fmt.colorSpace == Vk.VK_COLOR_SPACE_SRGB_NONLINEAR_KHR)
            {
                chosenFormat = fmt;
                break;
            }
        }

        uint modeCount = 0;
        Vk.Check(
            Vk.GetPhysicalDeviceSurfacePresentModesKHR(_device.PhysicalDevice, _device.Surface, ref modeCount, null),
            nameof(Vk.GetPhysicalDeviceSurfacePresentModesKHR));
        var modes = new uint[modeCount];
        fixed (uint* mPtr = modes)
        {
            Vk.Check(
                Vk.GetPhysicalDeviceSurfacePresentModesKHR(_device.PhysicalDevice, _device.Surface, ref modeCount, mPtr),
                nameof(Vk.GetPhysicalDeviceSurfacePresentModesKHR));
        }

        uint presentMode = Vk.VK_PRESENT_MODE_FIFO_KHR;
        foreach (uint m in modes)
        {
            if (m == Vk.VK_PRESENT_MODE_MAILBOX_KHR)
            {
                presentMode = m;
                break;
            }
        }

        uint width = caps.currentExtent.width != uint.MaxValue
            ? caps.currentExtent.width
            : Math.Clamp((uint)requestedWidth, caps.minImageExtent.width, caps.maxImageExtent.width);
        uint height = caps.currentExtent.height != uint.MaxValue
            ? caps.currentExtent.height
            : Math.Clamp((uint)requestedHeight, caps.minImageExtent.height, caps.maxImageExtent.height);

        uint imageCount = caps.minImageCount + 1;
        if (caps.maxImageCount > 0 && imageCount > caps.maxImageCount)
        {
            imageCount = caps.maxImageCount;
        }

        uint* qFamilies = stackalloc uint[2] { _device.GraphicsQueueFamily, _device.PresentQueueFamily };
        bool shared = _device.GraphicsQueueFamily != _device.PresentQueueFamily;

        var info = new Vk.VkSwapchainCreateInfoKHR
        {
            sType = Vk.VK_STRUCTURE_TYPE_SWAPCHAIN_CREATE_INFO_KHR,
            surface = _device.Surface,
            minImageCount = imageCount,
            imageFormat = chosenFormat.format,
            imageColorSpace = chosenFormat.colorSpace,
            imageExtent = new Vk.VkExtent2D { width = width, height = height },
            imageArrayLayers = 1,
            imageUsage = Vk.VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT | Vk.VK_IMAGE_USAGE_TRANSFER_DST_BIT,
            imageSharingMode = shared ? 1u : Vk.VK_SHARING_MODE_EXCLUSIVE,
            queueFamilyIndexCount = shared ? 2u : 0u,
            pQueueFamilyIndices = shared ? qFamilies : null,
            preTransform = caps.currentTransform,
            compositeAlpha = Vk.VK_COMPOSITE_ALPHA_OPAQUE_BIT_KHR,
            presentMode = presentMode,
            clipped = 1,
            oldSwapchain = oldSwapchain
        };

        Vk.Check(Vk.CreateSwapchainKHR(_device.Device, &info, null, out _swapchain), nameof(Vk.CreateSwapchainKHR));

        uint actualCount = 0;
        Vk.Check(Vk.GetSwapchainImagesKHR(_device.Device, _swapchain, ref actualCount, null), nameof(Vk.GetSwapchainImagesKHR));
        _images = new ulong[actualCount];
        fixed (ulong* imgPtr = _images)
        {
            Vk.Check(Vk.GetSwapchainImagesKHR(_device.Device, _swapchain, ref actualCount, imgPtr), nameof(Vk.GetSwapchainImagesKHR));
        }

        _imageViews = new ulong[actualCount];
        for (int i = 0; i < actualCount; i++)
        {
            var viewInfo = new Vk.VkImageViewCreateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO,
                image = _images[i],
                viewType = Vk.VK_IMAGE_VIEW_TYPE_2D,
                format = chosenFormat.format,
                subresourceRange = new Vk.VkImageSubresourceRange
                {
                    aspectMask = Vk.VK_IMAGE_ASPECT_COLOR_BIT,
                    baseMipLevel = 0,
                    levelCount = 1,
                    baseArrayLayer = 0,
                    layerCount = 1
                }
            };
            Vk.Check(Vk.CreateImageView(_device.Device, &viewInfo, null, out _imageViews[i]), nameof(Vk.CreateImageView));
        }

        Format = (TextureFormat)chosenFormat.format;
        Width = width;
        Height = height;
        Logger.Info("Vulkan", $"Swapchain ready: {Width}x{Height} ({Format}, {actualCount} images, mode={(presentMode == Vk.VK_PRESENT_MODE_MAILBOX_KHR ? "Mailbox" : "FIFO")}).");
    }

    private void DestroyImageViews()
    {
        foreach (ulong view in _imageViews)
        {
            if (view != 0)
            {
                Vk.DestroyImageView(_device.Device, view, null);
            }
        }
        _imageViews = [];
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        DestroyImageViews();
        if (_swapchain != 0)
        {
            Vk.DestroySwapchainKHR(_device.Device, _swapchain, null);
            _swapchain = 0;
        }
    }
}
