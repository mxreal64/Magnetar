using Magnetar.Graphics.RHI;
using Magnetar.RenderGraph;

namespace Magnetar.Rendering;

/// <summary>Configuration flags for Magnetar's unified 3D + 2D + PostFX frame graph.</summary>
public readonly record struct FramePipelineConfig(
    uint Width,
    uint Height,
    bool Enable3D = true,
    bool EnableShadows = true,
    bool Enable2D = true,
    bool EnableBloom = true);

/// <summary>
/// Builds the canonical Magnetar RenderGraph combining 3D PBR, CSM shadows,
/// first-class 2D sprites/tilemaps, optional HDR Bloom, and AgX tone mapping.
/// </summary>
public static class FramePipeline
{
    public static RGCompiledPlan BuildGraph(in FramePipelineConfig config)
    {
        var graph = new Magnetar.RenderGraph.RenderGraph();

        RGTextureHandle backbuffer = graph.ImportExternalTexture(new RGTextureDesc(
            "Swapchain.Backbuffer", config.Width, config.Height, TextureFormat.B8G8R8A8_SRgb));

        RGTextureHandle hdrColor = graph.CreateTransientTexture(new RGTextureDesc(
            "Scene.HdrColor", config.Width, config.Height, TextureFormat.R16G16B16A16_SFloat, BytesPerPixel: 8));

        RGTextureHandle depth = graph.CreateTransientTexture(new RGTextureDesc(
            "Scene.Depth", config.Width, config.Height, TextureFormat.D32_SFloat, BytesPerPixel: 4));

        RGTextureHandle shadowMap = graph.CreateTransientTexture(new RGTextureDesc(
            "Shadow.CSM", 2048, 2048, TextureFormat.D32_SFloat, BytesPerPixel: 4));

        RGTextureHandle bloomTex = graph.CreateTransientTexture(new RGTextureDesc(
            "PostFX.Bloom", Math.Max(1u, config.Width / 2), Math.Max(1u, config.Height / 2),
            TextureFormat.R16G16B16A16_SFloat, BytesPerPixel: 8));

        // Always declare ShadowCSM when 3D shadows are enabled; automatically culled if 3D is off!
        if (config.EnableShadows)
        {
            graph.AddPass("Shadow.CSM")
                .Write(shadowMap, RGResourceUsage.DepthAttachment);
        }

        if (config.Enable3D)
        {
            RGPassBuilder pbr = graph.AddPass("Scene3D.PBR")
                .Write(hdrColor, RGResourceUsage.ColorAttachment)
                .Write(depth, RGResourceUsage.DepthAttachment);

            if (config.EnableShadows)
            {
                pbr.Read(shadowMap, RGResourceUsage.Sampled);
            }
        }

        if (config.Enable2D)
        {
            graph.AddPass("Scene2D.SpritesAndTilemaps")
                .Write(hdrColor, RGResourceUsage.ColorAttachment);
        }

        // Bloom compute pass runs asynchronously; culled automatically if ToneMap does not read it.
        graph.AddPass("PostFX.Bloom", isAsyncCompute: true)
            .Read(hdrColor, RGResourceUsage.Sampled)
            .Write(bloomTex, RGResourceUsage.StorageWrite);

        RGPassBuilder toneMap = graph.AddPass("PostFX.ToneMap_AgX")
            .Read(hdrColor, RGResourceUsage.Sampled)
            .Write(backbuffer, RGResourceUsage.Present)
            .MarkSideEffect();

        if (config.EnableBloom)
        {
            toneMap.Read(bloomTex, RGResourceUsage.Sampled);
        }

        return graph.Compile();
    }
}
