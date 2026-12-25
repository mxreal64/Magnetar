using Magnetar.Graphics.RHI;
using Magnetar.RenderGraph;
using Xunit;

namespace Magnetar.Tests;

public sealed class RenderGraphTests
{
    [Fact]
    public void RenderGraph_CullsDeadPassesAndOrdersDependencies()
    {
        var graph = new Magnetar.RenderGraph.RenderGraph();
        var a = graph.CreateTransientTexture(new RGTextureDesc("A", 1280, 720, TextureFormat.R16G16B16A16_SFloat, 8));
        var b = graph.CreateTransientTexture(new RGTextureDesc("B", 1280, 720, TextureFormat.R16G16B16A16_SFloat, 8));
        var dead = graph.CreateTransientTexture(new RGTextureDesc("Dead", 512, 512, TextureFormat.R8G8B8A8_UNorm, 4));
        var bb = graph.ImportExternalTexture(new RGTextureDesc("Backbuffer", 1280, 720, TextureFormat.B8G8R8A8_SRgb, 4));

        // Intentionally register consumer before producer to test topological sorting.
        graph.AddPass("PresentPass")
            .Read(b, RGResourceUsage.Sampled)
            .Write(bb, RGResourceUsage.Present)
            .MarkSideEffect();

        graph.AddPass("UnusedDebugPass")
            .Write(dead, RGResourceUsage.ColorAttachment);

        graph.AddPass("PassB")
            .Read(a, RGResourceUsage.Sampled)
            .Write(b, RGResourceUsage.ColorAttachment);

        graph.AddPass("PassA")
            .Write(a, RGResourceUsage.ColorAttachment);

        RGCompiledPlan plan = graph.Compile();

        Assert.Equal(3, plan.ExecutedPasses.Count);
        Assert.Equal("PassA", plan.ExecutedPasses[0].Name);
        Assert.Equal("PassB", plan.ExecutedPasses[1].Name);
        Assert.Equal("PresentPass", plan.ExecutedPasses[2].Name);
        Assert.Single(plan.CulledPassNames);
        Assert.Equal("UnusedDebugPass", plan.CulledPassNames[0]);

        // Verify automatic barrier from ColorAttachment -> Sampled on texture A.
        Assert.Contains(
            plan.ExecutedPasses[1].EntryBarriers,
            br => br.TextureName == "A" &&
                  br.FromUsage == RGResourceUsage.ColorAttachment &&
                  br.ToUsage == RGResourceUsage.Sampled);
    }

    [Fact]
    public void RenderGraph_AliasesNonOverlappingTransientTextures()
    {
        var graph = new Magnetar.RenderGraph.RenderGraph();
        var t1 = graph.CreateTransientTexture(new RGTextureDesc("Temp1", 1024, 1024, TextureFormat.R16G16B16A16_SFloat, 8));
        var t2 = graph.CreateTransientTexture(new RGTextureDesc("Temp2", 1024, 1024, TextureFormat.R16G16B16A16_SFloat, 8));
        var t3 = graph.CreateTransientTexture(new RGTextureDesc("Temp3", 1024, 1024, TextureFormat.R16G16B16A16_SFloat, 8));
        var bb = graph.ImportExternalTexture(new RGTextureDesc("Backbuffer", 1024, 1024, TextureFormat.B8G8R8A8_SRgb, 4));

        graph.AddPass("P1").Write(t1, RGResourceUsage.ColorAttachment);
        graph.AddPass("P2").Read(t1, RGResourceUsage.Sampled).Write(t2, RGResourceUsage.ColorAttachment);
        graph.AddPass("P3").Read(t2, RGResourceUsage.Sampled).Write(t3, RGResourceUsage.ColorAttachment);
        graph.AddPass("P4").Read(t3, RGResourceUsage.Sampled).Write(bb, RGResourceUsage.Present).MarkSideEffect();

        RGCompiledPlan plan = graph.Compile();

        // t1 (pass 0..1) and t3 (pass 2..3) never overlap, so 3 textures fit in only 2 heap slots!
        Assert.Equal(2, plan.AliasSlotCount);
        Assert.True(plan.TotalAliasedBytes < plan.TotalUnaliasedBytes);
    }
}
