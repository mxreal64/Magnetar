using System.Runtime.InteropServices;
using Magnetar.Foundation;

namespace Magnetar.Graphics.RHI.Vulkan;

/// <summary>Compiled Vulkan graphics pipeline paired with its layout.</summary>
public sealed unsafe class VulkanPipeline : IDisposable
{
    private readonly VulkanDevice _device;
    private bool _disposed;

    public ulong Pipeline { get; private set; }
    public ulong Layout { get; private set; }

    internal VulkanPipeline(VulkanDevice device, ulong pipeline, ulong layout)
    {
        _device = device;
        Pipeline = pipeline;
        Layout = layout;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _device.WaitIdle();
        if (Pipeline != 0)
        {
            Vk.DestroyPipeline(_device.Device, Pipeline, null);
            Pipeline = 0;
        }

        if (Layout != 0)
        {
            Vk.DestroyPipelineLayout(_device.Device, Layout, null);
            Layout = 0;
        }
    }
}

/// <summary>
/// High-level Vulkan 1.3 frame loop facade managing frames-in-flight sync objects,
/// dynamic rendering passes, pipeline creation, and swapchain present/resize recovery.
/// </summary>
public sealed unsafe class VulkanGraphicsContext : IDisposable
{
    public const int FramesInFlight = 2;

    private readonly VulkanDevice _device;
    private readonly VulkanSwapchain _swapchain;
    private readonly ulong _commandPool;
    private readonly nint[] _commandBuffers = new nint[FramesInFlight];
    private readonly ulong[] _imageAvailable = new ulong[FramesInFlight];
    private ulong[] _renderFinished = [];
    private readonly ulong[] _inFlightFences = new ulong[FramesInFlight];
    private VulkanTexture? _depthTarget;

    private int _frameIndex;
    private uint _currentImageIndex;
    private bool _frameActive;
    private bool _disposed;

    public VulkanGraphicsContext(VulkanDevice device, VulkanSwapchain swapchain)
    {
        _device = device;
        _swapchain = swapchain;

        var poolInfo = new Vk.VkCommandPoolCreateInfo
        {
            sType = Vk.VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO,
            flags = Vk.VK_COMMAND_POOL_CREATE_RESET_COMMAND_BUFFER_BIT,
            queueFamilyIndex = _device.GraphicsQueueFamily
        };
        Vk.Check(Vk.CreateCommandPool(_device.Device, &poolInfo, null, out _commandPool), nameof(Vk.CreateCommandPool));

        var allocInfo = new Vk.VkCommandBufferAllocateInfo
        {
            sType = Vk.VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO,
            commandPool = _commandPool,
            level = Vk.VK_COMMAND_BUFFER_LEVEL_PRIMARY,
            commandBufferCount = FramesInFlight
        };
        fixed (nint* cmdPtr = _commandBuffers)
        {
            Vk.Check(Vk.AllocateCommandBuffers(_device.Device, &allocInfo, cmdPtr), nameof(Vk.AllocateCommandBuffers));
        }

        var semInfo = new Vk.VkSemaphoreCreateInfo { sType = Vk.VK_STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO };
        var fenceInfo = new Vk.VkFenceCreateInfo
        {
            sType = Vk.VK_STRUCTURE_TYPE_FENCE_CREATE_INFO,
            flags = Vk.VK_FENCE_CREATE_SIGNALED_BIT
        };

        for (int i = 0; i < FramesInFlight; i++)
        {
            Vk.Check(Vk.CreateSemaphore(_device.Device, &semInfo, null, out _imageAvailable[i]), nameof(Vk.CreateSemaphore));
            Vk.Check(Vk.CreateFence(_device.Device, &fenceInfo, null, out _inFlightFences[i]), nameof(Vk.CreateFence));
        }

        RecreateRenderFinishedSemaphores();
    }

    private void RecreateRenderFinishedSemaphores()
    {
        foreach (ulong sem in _renderFinished)
        {
            if (sem != 0) Vk.DestroySemaphore(_device.Device, sem, null);
        }

        _renderFinished = new ulong[_swapchain.ImageCount];
        var semInfo = new Vk.VkSemaphoreCreateInfo { sType = Vk.VK_STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO };
        for (int i = 0; i < _renderFinished.Length; i++)
        {
            Vk.Check(Vk.CreateSemaphore(_device.Device, &semInfo, null, out _renderFinished[i]), nameof(Vk.CreateSemaphore));
        }
    }

    public nint CurrentCommandBuffer => _commandBuffers[_frameIndex];
    public uint Width => _swapchain.Width;
    public uint Height => _swapchain.Height;
    public TextureFormat SwapchainFormat => _swapchain.Format;
    public TextureFormat DepthFormat => _depthTarget?.Format ?? TextureFormat.D32_SFloat;

    private void EnsureDepthTarget()
    {
        if (_depthTarget is not null && _depthTarget.Width == _swapchain.Width && _depthTarget.Height == _swapchain.Height)
        {
            return;
        }

        _depthTarget?.Dispose();
        _depthTarget = VulkanTexture.CreateDepthTarget(_device, _swapchain.Width, _swapchain.Height);
    }

    /// <summary>Builds a Vulkan 1.3 dynamic-rendering graphics pipeline from SPIR-V bytecode.</summary>
    public VulkanPipeline CreateGraphicsPipeline(in GraphicsPipelineDesc desc)
    {
        ulong vertModule = _device.CreateShaderModule(desc.VertexSpirv);
        ulong fragModule = _device.CreateShaderModule(desc.FragmentSpirv);
        byte* vertEntry = (byte*)Marshal.StringToCoTaskMemUTF8(desc.VertexEntryPoint);
        byte* fragEntry = (byte*)Marshal.StringToCoTaskMemUTF8(desc.FragmentEntryPoint);

        try
        {
            var pushRange = new Vk.VkPushConstantRange
            {
                stageFlags = Vk.VK_SHADER_STAGE_ALL_GRAPHICS,
                offset = 0,
                size = desc.PushConstantBytes
            };
            ulong setLayout = desc.DescriptorSetLayout;
            var layoutInfo = new Vk.VkPipelineLayoutCreateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO,
                setLayoutCount = setLayout != 0 ? 1u : 0u,
                pSetLayouts = setLayout != 0 ? &setLayout : null,
                pushConstantRangeCount = desc.PushConstantBytes > 0 ? 1u : 0u,
                pPushConstantRanges = desc.PushConstantBytes > 0 ? &pushRange : null
            };
            Vk.Check(Vk.CreatePipelineLayout(_device.Device, &layoutInfo, null, out ulong layout), nameof(Vk.CreatePipelineLayout));

            var stages = stackalloc Vk.VkPipelineShaderStageCreateInfo[2];
            stages[0] = new Vk.VkPipelineShaderStageCreateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO,
                stage = Vk.VK_SHADER_STAGE_VERTEX_BIT,
                module = vertModule,
                pName = vertEntry
            };
            stages[1] = new Vk.VkPipelineShaderStageCreateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO,
                stage = Vk.VK_SHADER_STAGE_FRAGMENT_BIT,
                module = fragModule,
                pName = fragEntry
            };

            bool hasVertexInput = desc.VertexStride > 0 && desc.VertexAttributes is { Length: > 0 };
            var bindingDesc = new Vk.VkVertexInputBindingDescription
            {
                binding = 0,
                stride = desc.VertexStride,
                inputRate = 0
            };
            int attrCount = hasVertexInput ? desc.VertexAttributes!.Length : 0;
            Vk.VkVertexInputAttributeDescription* attrDescs = stackalloc Vk.VkVertexInputAttributeDescription[Math.Max(1, attrCount)];
            if (hasVertexInput)
            {
                for (int i = 0; i < attrCount; i++)
                {
                    VertexAttributeDesc a = desc.VertexAttributes![i];
                    attrDescs[i] = new Vk.VkVertexInputAttributeDescription
                    {
                        location = a.Location,
                        binding = 0,
                        format = (uint)a.Format,
                        offset = a.Offset
                    };
                }
            }

            var vertexInput = new Vk.VkPipelineVertexInputStateCreateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_PIPELINE_VERTEX_INPUT_STATE_CREATE_INFO,
                vertexBindingDescriptionCount = hasVertexInput ? 1u : 0u,
                pVertexBindingDescriptions = hasVertexInput ? &bindingDesc : null,
                vertexAttributeDescriptionCount = (uint)attrCount,
                pVertexAttributeDescriptions = hasVertexInput ? attrDescs : null
            };
            var inputAssembly = new Vk.VkPipelineInputAssemblyStateCreateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_PIPELINE_INPUT_ASSEMBLY_STATE_CREATE_INFO,
                topology = (uint)desc.Topology
            };
            var viewportState = new Vk.VkPipelineViewportStateCreateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_STATE_CREATE_INFO,
                viewportCount = 1,
                scissorCount = 1
            };
            var raster = new Vk.VkPipelineRasterizationStateCreateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_STATE_CREATE_INFO,
                polygonMode = Vk.VK_POLYGON_MODE_FILL,
                cullMode = desc.CullBackFace ? Vk.VK_CULL_MODE_BACK_BIT : Vk.VK_CULL_MODE_NONE,
                frontFace = Vk.VK_FRONT_FACE_COUNTER_CLOCKWISE,
                lineWidth = 1.0f
            };
            var multisample = new Vk.VkPipelineMultisampleStateCreateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_PIPELINE_MULTISAMPLE_STATE_CREATE_INFO,
                rasterizationSamples = Vk.VK_SAMPLE_COUNT_1_BIT
            };
            var depthStencil = new Vk.VkPipelineDepthStencilStateCreateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_PIPELINE_DEPTH_STENCIL_STATE_CREATE_INFO,
                depthTestEnable = desc.EnableDepthTest ? 1u : 0u,
                depthWriteEnable = desc.EnableDepthWrite ? 1u : 0u,
                depthCompareOp = desc.ReversedZ ? Vk.VK_COMPARE_OP_GREATER_OR_EQUAL : Vk.VK_COMPARE_OP_LESS_OR_EQUAL
            };
            var blendAttachment = new Vk.VkPipelineColorBlendAttachmentState
            {
                blendEnable = desc.EnableAlphaBlend ? 1u : 0u,
                srcColorBlendFactor = Vk.VK_BLEND_FACTOR_SRC_ALPHA,
                dstColorBlendFactor = Vk.VK_BLEND_FACTOR_ONE_MINUS_SRC_ALPHA,
                colorBlendOp = Vk.VK_BLEND_OP_ADD,
                srcAlphaBlendFactor = Vk.VK_BLEND_FACTOR_ONE,
                dstAlphaBlendFactor = Vk.VK_BLEND_FACTOR_ONE_MINUS_SRC_ALPHA,
                alphaBlendOp = Vk.VK_BLEND_OP_ADD,
                colorWriteMask = Vk.VK_COLOR_COMPONENT_RGBA_BITS
            };
            var colorBlend = new Vk.VkPipelineColorBlendStateCreateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_PIPELINE_COLOR_BLEND_STATE_CREATE_INFO,
                attachmentCount = 1,
                pAttachments = &blendAttachment
            };
            uint* dynamicStates = stackalloc uint[2] { Vk.VK_DYNAMIC_STATE_VIEWPORT, Vk.VK_DYNAMIC_STATE_SCISSOR };
            var dynamicState = new Vk.VkPipelineDynamicStateCreateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_PIPELINE_DYNAMIC_STATE_CREATE_INFO,
                dynamicStateCount = 2,
                pDynamicStates = dynamicStates
            };
            uint colorFormat = (uint)desc.ColorFormat;
            var renderingInfo = new Vk.VkPipelineRenderingCreateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_PIPELINE_RENDERING_CREATE_INFO,
                colorAttachmentCount = 1,
                pColorAttachmentFormats = &colorFormat,
                depthAttachmentFormat = (uint)desc.DepthFormat
            };

            var pipelineInfo = new Vk.VkGraphicsPipelineCreateInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_CREATE_INFO,
                pNext = &renderingInfo,
                stageCount = 2,
                pStages = stages,
                pVertexInputState = &vertexInput,
                pInputAssemblyState = &inputAssembly,
                pViewportState = &viewportState,
                pRasterizationState = &raster,
                pMultisampleState = &multisample,
                pDepthStencilState = &depthStencil,
                pColorBlendState = &colorBlend,
                pDynamicState = &dynamicState,
                layout = layout
            };

            ulong pipeline = 0;
            Vk.Check(
                Vk.CreateGraphicsPipelines(_device.Device, 0, 1, &pipelineInfo, null, &pipeline),
                nameof(Vk.CreateGraphicsPipelines));

            return new VulkanPipeline(_device, pipeline, layout);
        }
        finally
        {
            Marshal.FreeCoTaskMem((nint)vertEntry);
            Marshal.FreeCoTaskMem((nint)fragEntry);
            _device.DestroyShaderModule(vertModule);
            _device.DestroyShaderModule(fragModule);
        }
    }

    /// <summary>
    /// Acquires the next swapchain image and begins a Vulkan 1.3 dynamic rendering pass.
    /// Returns <see langword="false"/> if the swapchain needs resizing.
    /// </summary>
    public bool BeginFrame(ColorRgba clearColor, bool withDepth = false, bool reversedZ = false)
    {
        ulong fence = _inFlightFences[_frameIndex];
        Vk.Check(Vk.WaitForFences(_device.Device, 1, &fence, 1, ulong.MaxValue), nameof(Vk.WaitForFences));

        int acquireResult = Vk.AcquireNextImageKHR(
            _device.Device,
            _swapchain.Handle,
            ulong.MaxValue,
            _imageAvailable[_frameIndex],
            0,
            out _currentImageIndex);

        if (acquireResult == Vk.VK_ERROR_OUT_OF_DATE_KHR)
        {
            return false;
        }

        if (acquireResult != Vk.VK_SUCCESS && acquireResult != Vk.VK_SUBOPTIMAL_KHR)
        {
            Vk.Check(acquireResult, nameof(Vk.AcquireNextImageKHR));
        }

        Vk.Check(Vk.ResetFences(_device.Device, 1, &fence), nameof(Vk.ResetFences));

        nint cmd = _commandBuffers[_frameIndex];
        Vk.Check(Vk.ResetCommandBuffer(cmd, 0), nameof(Vk.ResetCommandBuffer));

        var beginInfo = new Vk.VkCommandBufferBeginInfo
        {
            sType = Vk.VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO,
            flags = Vk.VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT
        };
        Vk.Check(Vk.BeginCommandBuffer(cmd, &beginInfo), nameof(Vk.BeginCommandBuffer));

        // Transition swapchain image -> COLOR_ATTACHMENT_OPTIMAL via Synchronization2.
        TransitionImageLayout(
            cmd,
            _swapchain.GetImage(_currentImageIndex),
            Vk.VK_IMAGE_LAYOUT_UNDEFINED,
            Vk.VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL,
            Vk.VK_PIPELINE_STAGE_2_COLOR_ATTACHMENT_OUTPUT_BIT, // chains with the acquire semaphore wait
            Vk.VK_ACCESS_2_NONE,
            Vk.VK_PIPELINE_STAGE_2_COLOR_ATTACHMENT_OUTPUT_BIT,
            Vk.VK_ACCESS_2_COLOR_ATTACHMENT_WRITE_BIT);

        Vk.VkRenderingAttachmentInfo depthAttachment = default;
        if (withDepth)
        {
            EnsureDepthTarget();
            TransitionImageLayout(
                cmd,
                _depthTarget!.Image,
                Vk.VK_IMAGE_LAYOUT_UNDEFINED,
                Vk.VK_IMAGE_LAYOUT_DEPTH_ATTACHMENT_OPTIMAL,
                Vk.VK_PIPELINE_STAGE_2_EARLY_FRAGMENT_TESTS_BIT | Vk.VK_PIPELINE_STAGE_2_LATE_FRAGMENT_TESTS_BIT,
                Vk.VK_ACCESS_2_DEPTH_STENCIL_ATTACHMENT_WRITE_BIT,
                Vk.VK_PIPELINE_STAGE_2_EARLY_FRAGMENT_TESTS_BIT | Vk.VK_PIPELINE_STAGE_2_LATE_FRAGMENT_TESTS_BIT,
                Vk.VK_ACCESS_2_DEPTH_STENCIL_ATTACHMENT_READ_BIT | Vk.VK_ACCESS_2_DEPTH_STENCIL_ATTACHMENT_WRITE_BIT,
                Vk.VK_IMAGE_ASPECT_DEPTH_BIT);

            depthAttachment = new Vk.VkRenderingAttachmentInfo
            {
                sType = Vk.VK_STRUCTURE_TYPE_RENDERING_ATTACHMENT_INFO,
                imageView = _depthTarget.View,
                imageLayout = Vk.VK_IMAGE_LAYOUT_DEPTH_ATTACHMENT_OPTIMAL,
                loadOp = Vk.VK_ATTACHMENT_LOAD_OP_CLEAR,
                storeOp = Vk.VK_ATTACHMENT_STORE_OP_STORE,
                clearValue = new Vk.VkClearValue { r = reversedZ ? 0f : 1f }
            };
        }

        var attachment = new Vk.VkRenderingAttachmentInfo
        {
            sType = Vk.VK_STRUCTURE_TYPE_RENDERING_ATTACHMENT_INFO,
            imageView = _swapchain.GetImageView(_currentImageIndex),
            imageLayout = Vk.VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL,
            loadOp = Vk.VK_ATTACHMENT_LOAD_OP_CLEAR,
            storeOp = Vk.VK_ATTACHMENT_STORE_OP_STORE,
            clearValue = new Vk.VkClearValue { r = clearColor.R, g = clearColor.G, b = clearColor.B, a = clearColor.A }
        };

        var renderInfo = new Vk.VkRenderingInfo
        {
            sType = Vk.VK_STRUCTURE_TYPE_RENDERING_INFO,
            renderArea = new Vk.VkRect2D { extent = new Vk.VkExtent2D { width = _swapchain.Width, height = _swapchain.Height } },
            layerCount = 1,
            colorAttachmentCount = 1,
            pColorAttachments = &attachment,
            pDepthAttachment = withDepth ? &depthAttachment : null
        };

        Vk.CmdBeginRendering(cmd, &renderInfo);

        var viewport = new Vk.VkViewport
        {
            x = 0,
            y = 0,
            width = _swapchain.Width,
            height = _swapchain.Height,
            minDepth = 0f,
            maxDepth = 1f
        };
        var scissor = new Vk.VkRect2D { extent = new Vk.VkExtent2D { width = _swapchain.Width, height = _swapchain.Height } };
        Vk.CmdSetViewport(cmd, 0, 1, &viewport);
        Vk.CmdSetScissor(cmd, 0, 1, &scissor);

        _frameActive = true;
        return true;
    }

    public void BindPipeline(VulkanPipeline pipeline) =>
        Vk.CmdBindPipeline(CurrentCommandBuffer, Vk.VK_PIPELINE_BIND_POINT_GRAPHICS, pipeline.Pipeline);

    public void PushConstants<T>(VulkanPipeline pipeline, in T data) where T : unmanaged
    {
        fixed (T* ptr = &data)
        {
            Vk.CmdPushConstants(
                CurrentCommandBuffer,
                pipeline.Layout,
                Vk.VK_SHADER_STAGE_ALL_GRAPHICS,
                0,
                (uint)sizeof(T),
                ptr);
        }
    }

    public void BindVertexBuffer(VulkanBuffer buffer, ulong offset = 0)
    {
        ulong handle = buffer.Handle;
        Vk.CmdBindVertexBuffers(CurrentCommandBuffer, 0, 1, &handle, &offset);
    }

    public void BindIndexBuffer(VulkanBuffer buffer, ulong offset = 0) =>
        Vk.CmdBindIndexBuffer(CurrentCommandBuffer, buffer.Handle, offset, Vk.VK_INDEX_TYPE_UINT32);

    public void BindDescriptorSet(VulkanPipeline pipeline, ulong descriptorSet) =>
        Vk.CmdBindDescriptorSets(CurrentCommandBuffer, Vk.VK_PIPELINE_BIND_POINT_GRAPHICS, pipeline.Layout, 0, 1, &descriptorSet, 0, null);

    public void DrawIndexed(uint indexCount, uint instanceCount = 1, uint firstIndex = 0, int vertexOffset = 0, uint firstInstance = 0) =>
        Vk.CmdDrawIndexed(CurrentCommandBuffer, indexCount, instanceCount, firstIndex, vertexOffset, firstInstance);

    public void SetScissor(int x, int y, uint width, uint height)
    {
        var scissor = new Vk.VkRect2D
        {
            offset = new Vk.VkOffset2D { x = Math.Max(0, x), y = Math.Max(0, y) },
            extent = new Vk.VkExtent2D { width = Math.Max(1u, width), height = Math.Max(1u, height) }
        };
        Vk.CmdSetScissor(CurrentCommandBuffer, 0, 1, &scissor);
    }

    public void ResetScissor() => SetScissor(0, 0, _swapchain.Width, _swapchain.Height);

    public void DispatchCompute(uint groupX, uint groupY = 1, uint groupZ = 1) =>
        Vk.CmdDispatch(CurrentCommandBuffer, groupX, groupY, groupZ);

    public void Draw(uint vertexCount, uint instanceCount = 1, uint firstVertex = 0, uint firstInstance = 0) =>
        Vk.CmdDraw(CurrentCommandBuffer, vertexCount, instanceCount, firstVertex, firstInstance);

    /// <summary>Ends dynamic rendering, transitions swapchain image to present, submits, and presents.</summary>
    public bool EndFrameAndPresent()
    {
        if (!_frameActive)
        {
            return true;
        }

        _frameActive = false;
        nint cmd = _commandBuffers[_frameIndex];
        Vk.CmdEndRendering(cmd);

        TransitionImageLayout(
            cmd,
            _swapchain.GetImage(_currentImageIndex),
            Vk.VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL,
            Vk.VK_IMAGE_LAYOUT_PRESENT_SRC_KHR,
            Vk.VK_PIPELINE_STAGE_2_COLOR_ATTACHMENT_OUTPUT_BIT,
            Vk.VK_ACCESS_2_COLOR_ATTACHMENT_WRITE_BIT,
            Vk.VK_PIPELINE_STAGE_2_BOTTOM_OF_PIPE_BIT,
            Vk.VK_ACCESS_2_NONE);

        Vk.Check(Vk.EndCommandBuffer(cmd), nameof(Vk.EndCommandBuffer));

        if (_renderFinished.Length != _swapchain.ImageCount)
        {
            RecreateRenderFinishedSemaphores();
        }

        ulong waitSem = _imageAvailable[_frameIndex];
        ulong signalSem = _renderFinished[_currentImageIndex];
        uint waitStage = Vk.VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT;
        nint cmdHandle = cmd;

        var submit = new Vk.VkSubmitInfo
        {
            sType = Vk.VK_STRUCTURE_TYPE_SUBMIT_INFO,
            waitSemaphoreCount = 1,
            pWaitSemaphores = &waitSem,
            pWaitDstStageMask = &waitStage,
            commandBufferCount = 1,
            pCommandBuffers = &cmdHandle,
            signalSemaphoreCount = 1,
            pSignalSemaphores = &signalSem
        };
        Vk.Check(Vk.QueueSubmit(_device.GraphicsQueue, 1, &submit, _inFlightFences[_frameIndex]), nameof(Vk.QueueSubmit));

        ulong swapchainHandle = _swapchain.Handle;
        uint imageIndex = _currentImageIndex;
        var presentInfo = new Vk.VkPresentInfoKHR
        {
            sType = Vk.VK_STRUCTURE_TYPE_PRESENT_INFO_KHR,
            waitSemaphoreCount = 1,
            pWaitSemaphores = &signalSem,
            swapchainCount = 1,
            pSwapchains = &swapchainHandle,
            pImageIndices = &imageIndex
        };

        int presentResult = Vk.QueuePresentKHR(_device.PresentQueue, &presentInfo);
        _frameIndex = (_frameIndex + 1) % FramesInFlight;

        if (presentResult == Vk.VK_ERROR_OUT_OF_DATE_KHR || presentResult == Vk.VK_SUBOPTIMAL_KHR)
        {
            return false;
        }

        Vk.Check(presentResult, nameof(Vk.QueuePresentKHR));
        return true;
    }

    private static void TransitionImageLayout(
        nint cmd,
        ulong image,
        uint oldLayout,
        uint newLayout,
        ulong srcStage,
        ulong srcAccess,
        ulong dstStage,
        ulong dstAccess,
        uint aspectMask = Vk.VK_IMAGE_ASPECT_COLOR_BIT)
    {
        var barrier = new Vk.VkImageMemoryBarrier2
        {
            sType = Vk.VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER_2,
            srcStageMask = srcStage,
            srcAccessMask = srcAccess,
            dstStageMask = dstStage,
            dstAccessMask = dstAccess,
            oldLayout = oldLayout,
            newLayout = newLayout,
            srcQueueFamilyIndex = Vk.VK_QUEUE_FAMILY_IGNORED,
            dstQueueFamilyIndex = Vk.VK_QUEUE_FAMILY_IGNORED,
            image = image,
            subresourceRange = new Vk.VkImageSubresourceRange
            {
                aspectMask = aspectMask,
                baseMipLevel = 0,
                levelCount = 1,
                baseArrayLayer = 0,
                layerCount = 1
            }
        };

        var dep = new Vk.VkDependencyInfo
        {
            sType = Vk.VK_STRUCTURE_TYPE_DEPENDENCY_INFO,
            imageMemoryBarrierCount = 1,
            pImageMemoryBarriers = &barrier
        };

        Vk.CmdPipelineBarrier2(cmd, &dep);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _device.WaitIdle();
        _depthTarget?.Dispose();
        _depthTarget = null;

        for (int i = 0; i < FramesInFlight; i++)
        {
            if (_imageAvailable[i] != 0) Vk.DestroySemaphore(_device.Device, _imageAvailable[i], null);
            if (_inFlightFences[i] != 0) Vk.DestroyFence(_device.Device, _inFlightFences[i], null);
        }

        foreach (ulong sem in _renderFinished)
        {
            if (sem != 0) Vk.DestroySemaphore(_device.Device, sem, null);
        }
        _renderFinished = [];

        if (_commandPool != 0)
        {
            Vk.DestroyCommandPool(_device.Device, _commandPool, null);
        }
    }
}
