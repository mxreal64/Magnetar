using System.Runtime.CompilerServices;

namespace Magnetar.Graphics.RHI.Vulkan;

/// <summary>GPU buffer backed by a dedicated <c>VkDeviceMemory</c> allocation (vertex, index, or staging).</summary>
public sealed unsafe class VulkanBuffer : IDisposable
{
    private readonly VulkanDevice _device;
    private bool _disposed;

    public ulong Handle { get; private set; }
    public ulong Memory { get; private set; }
    public ulong SizeBytes { get; }

    public VulkanBuffer(VulkanDevice device, ulong sizeBytes, uint usageFlags, uint memoryProperties)
    {
        _device = device;
        SizeBytes = Math.Max(16UL, sizeBytes);

        var info = new Vk.VkBufferCreateInfo
        {
            sType = Vk.VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO,
            size = SizeBytes,
            usage = usageFlags,
            sharingMode = Vk.VK_SHARING_MODE_EXCLUSIVE
        };
        Vk.Check(Vk.CreateBuffer(_device.Device, &info, null, out ulong buffer), nameof(Vk.CreateBuffer));
        Handle = buffer;

        try
        {
            Vk.GetBufferMemoryRequirements(_device.Device, Handle, out var reqs);
            var allocInfo = new Vk.VkMemoryAllocateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO,
                allocationSize = reqs.size,
                memoryTypeIndex = _device.FindMemoryType(reqs.memoryTypeBits, memoryProperties)
            };
            Vk.Check(Vk.AllocateMemory(_device.Device, &allocInfo, null, out ulong mem), nameof(Vk.AllocateMemory));
            Memory = mem;

            Vk.Check(Vk.BindBufferMemory(_device.Device, Handle, Memory, 0), nameof(Vk.BindBufferMemory));
        }
        catch
        {
            if (Memory != 0) { Vk.FreeMemory(_device.Device, Memory, null); Memory = 0; }
            if (Handle != 0) { Vk.DestroyBuffer(_device.Device, Handle, null); Handle = 0; }
            throw;
        }
    }

    /// <summary>Creates a fast device-local GPU buffer uploaded via a temporary staging buffer.</summary>
    public static VulkanBuffer CreateDeviceLocal<T>(VulkanDevice device, ReadOnlySpan<T> data, uint usageFlags) where T : unmanaged
    {
        ulong bytes = Math.Max(16UL, (ulong)data.Length * (ulong)sizeof(T));
        using var staging = CreateHostVisible(device, data, Vk.VK_BUFFER_USAGE_TRANSFER_SRC_BIT);
        var gpuBuf = new VulkanBuffer(
            device,
            bytes,
            usageFlags | Vk.VK_BUFFER_USAGE_TRANSFER_DST_BIT,
            Vk.VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT);

        device.SubmitOneTimeCommand(cmd =>
        {
            var copy = new Vk.VkBufferCopy { srcOffset = 0, dstOffset = 0, size = bytes };
            Vk.CmdCopyBuffer(cmd, staging.Handle, gpuBuf.Handle, 1, &copy);
        });

        return gpuBuf;
    }

    public static VulkanBuffer CreateHostVisible<T>(VulkanDevice device, ReadOnlySpan<T> data, uint usageFlags) where T : unmanaged
    {
        ulong bytes = (ulong)data.Length * (ulong)sizeof(T);
        var buf = new VulkanBuffer(
            device,
            bytes,
            usageFlags,
            Vk.VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT | Vk.VK_MEMORY_PROPERTY_HOST_COHERENT_BIT);
        buf.Upload(data);
        return buf;
    }

    public void Upload<T>(ReadOnlySpan<T> data) where T : unmanaged
    {
        if (data.IsEmpty)
        {
            return;
        }

        ulong byteCount = (ulong)data.Length * (ulong)sizeof(T);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(byteCount, SizeBytes, nameof(data));
        Vk.Check(Vk.MapMemory(_device.Device, Memory, 0, byteCount, 0, out void* mapped), nameof(Vk.MapMemory));
        try
        {
            fixed (T* src = data)
            {
                Buffer.MemoryCopy(src, mapped, byteCount, byteCount);
            }
        }
        finally
        {
            Vk.UnmapMemory(_device.Device, Memory);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _device.WaitIdle();
        if (Handle != 0) { Vk.DestroyBuffer(_device.Device, Handle, null); Handle = 0; }
        if (Memory != 0) { Vk.FreeMemory(_device.Device, Memory, null); Memory = 0; }
    }
}

/// <summary>GPU 2D image texture with its <c>VkImageView</c> (color sampled or depth attachment).</summary>
public sealed unsafe class VulkanTexture : IDisposable
{
    private readonly VulkanDevice _device;
    private bool _disposed;

    public ulong Image { get; private set; }
    public ulong Memory { get; private set; }
    public ulong View { get; private set; }
    public uint Width { get; }
    public uint Height { get; }
    public TextureFormat Format { get; }

    public VulkanTexture(VulkanDevice device, uint width, uint height, TextureFormat format, uint usage, uint aspectMask)
    {
        _device = device;
        Width = Math.Max(1u, width);
        Height = Math.Max(1u, height);
        Format = format;

        var imgInfo = new Vk.VkImageCreateInfo
        {
            sType = Vk.VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO,
            imageType = Vk.VK_IMAGE_TYPE_2D,
            format = (uint)format,
            extent = new Vk.VkExtent3D { width = Width, height = Height, depth = 1 },
            mipLevels = 1,
            arrayLayers = 1,
            samples = Vk.VK_SAMPLE_COUNT_1_BIT,
            tiling = Vk.VK_IMAGE_TILING_OPTIMAL,
            usage = usage,
            sharingMode = Vk.VK_SHARING_MODE_EXCLUSIVE,
            initialLayout = Vk.VK_IMAGE_LAYOUT_UNDEFINED
        };
        Vk.Check(Vk.CreateImage(_device.Device, &imgInfo, null, out ulong image), nameof(Vk.CreateImage));
        Image = image;

        try
        {
            Vk.GetImageMemoryRequirements(_device.Device, Image, out var reqs);
            var allocInfo = new Vk.VkMemoryAllocateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO,
                allocationSize = reqs.size,
                memoryTypeIndex = _device.FindMemoryType(reqs.memoryTypeBits, Vk.VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT)
            };
            Vk.Check(Vk.AllocateMemory(_device.Device, &allocInfo, null, out ulong mem), nameof(Vk.AllocateMemory));
            Memory = mem;

            Vk.Check(Vk.BindImageMemory(_device.Device, Image, Memory, 0), nameof(Vk.BindImageMemory));

            var viewInfo = new Vk.VkImageViewCreateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO,
                image = Image,
                viewType = Vk.VK_IMAGE_VIEW_TYPE_2D,
                format = (uint)format,
                subresourceRange = new Vk.VkImageSubresourceRange
                {
                    aspectMask = aspectMask,
                    baseMipLevel = 0,
                    levelCount = 1,
                    baseArrayLayer = 0,
                    layerCount = 1
                }
            };
            Vk.Check(Vk.CreateImageView(_device.Device, &viewInfo, null, out ulong view), nameof(Vk.CreateImageView));
            View = view;
        }
        catch
        {
            if (View != 0) { Vk.DestroyImageView(_device.Device, View, null); View = 0; }
            if (Image != 0) { Vk.DestroyImage(_device.Device, Image, null); Image = 0; }
            if (Memory != 0) { Vk.FreeMemory(_device.Device, Memory, null); Memory = 0; }
            throw;
        }
    }

    public static VulkanTexture CreateDepthTarget(VulkanDevice device, uint width, uint height) =>
        new(
            device,
            width,
            height,
            TextureFormat.D32_SFloat,
            Vk.VK_IMAGE_USAGE_DEPTH_STENCIL_ATTACHMENT_BIT,
            Vk.VK_IMAGE_ASPECT_DEPTH_BIT);

    public static VulkanTexture CreateRgba8(VulkanDevice device, uint width, uint height, ReadOnlySpan<byte> rgbaPixels, bool srgb = true)
    {
        if ((ulong)rgbaPixels.Length != (ulong)width * height * 4)
        {
            throw new ArgumentException("RGBA data length must be width * height * 4.", nameof(rgbaPixels));
        }

        var tex = new VulkanTexture(
            device,
            width,
            height,
            srgb ? TextureFormat.R8G8B8A8_SRgb : TextureFormat.R8G8B8A8_UNorm,
            Vk.VK_IMAGE_USAGE_TRANSFER_DST_BIT | Vk.VK_IMAGE_USAGE_SAMPLED_BIT,
            Vk.VK_IMAGE_ASPECT_COLOR_BIT);

        using var staging = VulkanBuffer.CreateHostVisible(device, rgbaPixels, Vk.VK_BUFFER_USAGE_TRANSFER_SRC_BIT);

        device.SubmitOneTimeCommand(cmd =>
        {
            var toTransfer = new Vk.VkImageMemoryBarrier2
            {
                sType = Vk.VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER_2,
                srcStageMask = Vk.VK_PIPELINE_STAGE_2_TOP_OF_PIPE_BIT,
                srcAccessMask = Vk.VK_ACCESS_2_NONE,
                dstStageMask = Vk.VK_PIPELINE_STAGE_2_TRANSFER_BIT,
                dstAccessMask = Vk.VK_ACCESS_2_TRANSFER_WRITE_BIT,
                oldLayout = Vk.VK_IMAGE_LAYOUT_UNDEFINED,
                newLayout = Vk.VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL,
                srcQueueFamilyIndex = Vk.VK_QUEUE_FAMILY_IGNORED,
                dstQueueFamilyIndex = Vk.VK_QUEUE_FAMILY_IGNORED,
                image = tex.Image,
                subresourceRange = new Vk.VkImageSubresourceRange
                {
                    aspectMask = Vk.VK_IMAGE_ASPECT_COLOR_BIT,
                    baseMipLevel = 0,
                    levelCount = 1,
                    baseArrayLayer = 0,
                    layerCount = 1
                }
            };
            var dep1 = new Vk.VkDependencyInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_DEPENDENCY_INFO,
                imageMemoryBarrierCount = 1,
                pImageMemoryBarriers = &toTransfer
            };
            Vk.CmdPipelineBarrier2(cmd, &dep1);

            var region = new Vk.VkBufferImageCopy
            {
                imageSubresource = new Vk.VkImageSubresourceLayers
                {
                    aspectMask = Vk.VK_IMAGE_ASPECT_COLOR_BIT,
                    mipLevel = 0,
                    baseArrayLayer = 0,
                    layerCount = 1
                },
                imageExtent = new Vk.VkExtent3D { width = width, height = height, depth = 1 }
            };
            Vk.CmdCopyBufferToImage(cmd, staging.Handle, tex.Image, Vk.VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, 1, &region);

            var toShaderRead = new Vk.VkImageMemoryBarrier2
            {
                sType = Vk.VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER_2,
                srcStageMask = Vk.VK_PIPELINE_STAGE_2_TRANSFER_BIT,
                srcAccessMask = Vk.VK_ACCESS_2_TRANSFER_WRITE_BIT,
                dstStageMask = Vk.VK_PIPELINE_STAGE_2_FRAGMENT_SHADER_BIT,
                dstAccessMask = Vk.VK_ACCESS_2_SHADER_READ_BIT,
                oldLayout = Vk.VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL,
                newLayout = Vk.VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL,
                srcQueueFamilyIndex = Vk.VK_QUEUE_FAMILY_IGNORED,
                dstQueueFamilyIndex = Vk.VK_QUEUE_FAMILY_IGNORED,
                image = tex.Image,
                subresourceRange = new Vk.VkImageSubresourceRange
                {
                    aspectMask = Vk.VK_IMAGE_ASPECT_COLOR_BIT,
                    baseMipLevel = 0,
                    levelCount = 1,
                    baseArrayLayer = 0,
                    layerCount = 1
                }
            };
            var dep2 = new Vk.VkDependencyInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_DEPENDENCY_INFO,
                imageMemoryBarrierCount = 1,
                pImageMemoryBarriers = &toShaderRead
            };
            Vk.CmdPipelineBarrier2(cmd, &dep2);
        });

        return tex;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _device.WaitIdle();
        if (View != 0) { Vk.DestroyImageView(_device.Device, View, null); View = 0; }
        if (Image != 0) { Vk.DestroyImage(_device.Device, Image, null); Image = 0; }
        if (Memory != 0) { Vk.FreeMemory(_device.Device, Memory, null); Memory = 0; }
    }
}

/// <summary>Manages a single-combined-image-sampler descriptor layout, pool, and sampler for textures.</summary>
public sealed unsafe class VulkanTextureDescriptors : IDisposable
{
    private readonly VulkanDevice _device;
    private bool _disposed;

    public ulong SetLayout { get; private set; }
    public ulong Pool { get; private set; }
    public ulong LinearSampler { get; private set; }
    public ulong NearestSampler { get; private set; }

    public VulkanTextureDescriptors(VulkanDevice device, uint maxTextures = 64)
    {
        _device = device;

        var binding = new Vk.VkDescriptorSetLayoutBinding
        {
            binding = 0,
            descriptorType = Vk.VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER,
            descriptorCount = 1,
            stageFlags = Vk.VK_SHADER_STAGE_FRAGMENT_BIT
        };
        var layoutInfo = new Vk.VkDescriptorSetLayoutCreateInfo
        {
            sType = Vk.VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_CREATE_INFO,
            bindingCount = 1,
            pBindings = &binding
        };
        Vk.Check(Vk.CreateDescriptorSetLayout(_device.Device, &layoutInfo, null, out ulong setLayout), nameof(Vk.CreateDescriptorSetLayout));
        SetLayout = setLayout;

        var poolSize = new Vk.VkDescriptorPoolSize
        {
            type = Vk.VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER,
            descriptorCount = maxTextures
        };
        var poolInfo = new Vk.VkDescriptorPoolCreateInfo
        {
            sType = Vk.VK_STRUCTURE_TYPE_DESCRIPTOR_POOL_CREATE_INFO,
            maxSets = maxTextures,
            poolSizeCount = 1,
            pPoolSizes = &poolSize
        };
        Vk.Check(Vk.CreateDescriptorPool(_device.Device, &poolInfo, null, out ulong pool), nameof(Vk.CreateDescriptorPool));
        Pool = pool;

        LinearSampler = CreateSampler(Vk.VK_FILTER_LINEAR, Vk.VK_SAMPLER_ADDRESS_MODE_REPEAT);
        NearestSampler = CreateSampler(Vk.VK_FILTER_NEAREST, Vk.VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_EDGE);
    }

    public ulong AllocateTextureSet(VulkanTexture texture, bool nearest = false)
    {
        ulong layout = SetLayout;
        var allocInfo = new Vk.VkDescriptorSetAllocateInfo
        {
            sType = Vk.VK_STRUCTURE_TYPE_DESCRIPTOR_SET_ALLOCATE_INFO,
            descriptorPool = Pool,
            descriptorSetCount = 1,
            pSetLayouts = &layout
        };
        ulong set = 0;
        Vk.Check(Vk.AllocateDescriptorSets(_device.Device, &allocInfo, &set), nameof(Vk.AllocateDescriptorSets));

        var imageInfo = new Vk.VkDescriptorImageInfo
        {
            sampler = nearest ? NearestSampler : LinearSampler,
            imageView = texture.View,
            imageLayout = Vk.VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL
        };
        var write = new Vk.VkWriteDescriptorSet
        {
            sType = Vk.VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET,
            dstSet = set,
            dstBinding = 0,
            descriptorCount = 1,
            descriptorType = Vk.VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER,
            pImageInfo = &imageInfo
        };
        Vk.UpdateDescriptorSets(_device.Device, 1, &write, 0, null);
        return set;
    }

    private ulong CreateSampler(uint filter, uint addressMode)
    {
        var info = new Vk.VkSamplerCreateInfo
        {
            sType = Vk.VK_STRUCTURE_TYPE_SAMPLER_CREATE_INFO,
            magFilter = filter,
            minFilter = filter,
            mipmapMode = filter == Vk.VK_FILTER_LINEAR ? Vk.VK_SAMPLER_MIPMAP_MODE_LINEAR : Vk.VK_SAMPLER_MIPMAP_MODE_NEAREST,
            addressModeU = addressMode,
            addressModeV = addressMode,
            addressModeW = addressMode,
            maxLod = 1f
        };
        Vk.Check(Vk.CreateSampler(_device.Device, &info, null, out ulong sampler), nameof(Vk.CreateSampler));
        return sampler;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _device.WaitIdle();
        if (LinearSampler != 0) { Vk.DestroySampler(_device.Device, LinearSampler, null); LinearSampler = 0; }
        if (NearestSampler != 0) { Vk.DestroySampler(_device.Device, NearestSampler, null); NearestSampler = 0; }
        if (Pool != 0) { Vk.DestroyDescriptorPool(_device.Device, Pool, null); Pool = 0; }
        if (SetLayout != 0) { Vk.DestroyDescriptorSetLayout(_device.Device, SetLayout, null); SetLayout = 0; }
    }
}
