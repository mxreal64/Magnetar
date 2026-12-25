using System.Buffers.Binary;
using Magnetar.Graphics.RHI;
using Magnetar.Graphics.RHI.Vulkan;
using Xunit;

namespace Magnetar.Tests;

public sealed class ShaderAndVulkanTests
{
    private const string SimpleVertGlsl = """
        #version 460
        void main() {
            const vec2 p[3] = vec2[3](vec2(0.0, -0.5), vec2(0.5, 0.5), vec2(-0.5, 0.5));
            gl_Position = vec4(p[gl_VertexIndex], 0.0, 1.0);
        }
        """;

    private const string SimpleFragGlsl = """
        #version 460
        layout(location = 0) out vec4 outColor;
        void main() {
            outColor = vec4(0.2, 0.7, 1.0, 1.0);
        }
        """;

    private const string SimpleSlang = """
        struct VsOut {
            float4 pos : SV_Position;
            float3 col : COLOR0;
        };

        [shader("vertex")]
        VsOut vsMain(uint vid : SV_VertexID) {
            static const float2 p[3] = { float2(0.0, -0.5), float2(0.5, 0.5), float2(-0.5, 0.5) };
            static const float3 c[3] = { float3(0.1, 0.8, 1.0), float3(1.0, 0.2, 0.6), float3(0.5, 0.3, 1.0) };
            VsOut o;
            o.pos = float4(p[vid], 0.0, 1.0);
            o.col = c[vid];
            return o;
        }

        [shader("fragment")]
        float4 fsMain(VsOut input) : SV_Target {
            return float4(input.col, 1.0);
        }
        """;

    [Fact]
    public void ShaderCompiler_CompilesAndValidatesSlangToSpirv()
    {
        if (!ShaderCompiler.HasSlang)
        {
            return;
        }

        ShaderCompileResult vert = ShaderCompiler.Compile(SimpleSlang, ShaderStage.Vertex, ShaderSourceLanguage.Slang, entryPoint: "vsMain");
        Assert.True(vert.Success, vert.Diagnostics);
        Assert.Equal("slangc", vert.CompilerUsed);
        Assert.Equal(ShaderCompiler.SpirvMagic, BinaryPrimitives.ReadUInt32LittleEndian(vert.Spirv));

        ShaderCompileResult frag = ShaderCompiler.Compile(SimpleSlang, ShaderStage.Fragment, ShaderSourceLanguage.Slang, entryPoint: "fsMain");
        Assert.True(frag.Success, frag.Diagnostics);
        Assert.Equal("slangc", frag.CompilerUsed);
        Assert.Equal(ShaderCompiler.SpirvMagic, BinaryPrimitives.ReadUInt32LittleEndian(frag.Spirv));
    }

    [Fact]
    public void ShaderCompiler_CompilesAndValidatesGlslToSpirv()
    {
        ShaderCompileResult vert = ShaderCompiler.Compile(SimpleVertGlsl, ShaderStage.Vertex, ShaderSourceLanguage.Glsl);
        Assert.True(vert.Success, vert.Diagnostics);
        Assert.True(vert.Spirv.Length >= 20);
        Assert.Equal(ShaderCompiler.SpirvMagic, BinaryPrimitives.ReadUInt32LittleEndian(vert.Spirv));

        ShaderCompileResult frag = ShaderCompiler.Compile(SimpleFragGlsl, ShaderStage.Fragment, ShaderSourceLanguage.Glsl);
        Assert.True(frag.Success, frag.Diagnostics);
        Assert.Equal(ShaderCompiler.SpirvMagic, BinaryPrimitives.ReadUInt32LittleEndian(frag.Spirv));
    }

    [Fact]
    public void VulkanDevice_HeadlessInitAndShaderModuleCreation_Succeeds()
    {
        using var device = new VulkanDevice("Magnetar.HeadlessTest", window: null, enableValidation: true);
        Assert.True(device.Capabilities.DynamicRendering);
        Assert.True(device.Capabilities.Synchronization2);
        Assert.True(device.Capabilities.ApiVersionMajor > 1 || device.Capabilities.ApiVersionMinor >= 3);

        ShaderCompileResult vert = ShaderCompiler.Compile(SimpleVertGlsl, ShaderStage.Vertex, ShaderSourceLanguage.Glsl);
        Assert.True(vert.Success, vert.Diagnostics);

        ulong module = device.CreateShaderModule(vert.Spirv);
        Assert.NotEqual(0UL, module);
        device.DestroyShaderModule(module);
    }
}
