using System.Diagnostics;
using System.Runtime.InteropServices;
using Magnetar.Foundation;
using Magnetar.Graphics.RHI;
using Magnetar.Graphics.RHI.Vulkan;
using Magnetar.Platform;

namespace Magnetar.Phase1Demo;

[StructLayout(LayoutKind.Sequential)]
internal struct DemoPushConstants
{
    public float Time;
    public float Aspect;
}

public static class Program
{
    private const string VertexGlsl = """
        #version 460
        layout(push_constant) uniform Push {
            float time;
            float aspect;
        } pc;

        layout(location = 0) out vec3 vColor;

        void main() {
            const vec2 basePos[3] = vec2[3](
                vec2( 0.0, -0.6),
                vec2( 0.6,  0.5),
                vec2(-0.6,  0.5)
            );
            const vec3 colors[3] = vec3[3](
                vec3(0.15, 0.85, 1.0),
                vec3(0.95, 0.25, 0.65),
                vec3(0.55, 0.35, 1.0)
            );

            float c = cos(pc.time * 0.8);
            float s = sin(pc.time * 0.8);
            vec2 p = basePos[gl_VertexIndex];
            vec2 rot = vec2(p.x * c - p.y * s, p.x * s + p.y * c);
            rot.x /= max(pc.aspect, 0.1);

            gl_Position = vec4(rot, 0.0, 1.0);
            vColor = colors[gl_VertexIndex];
        }
        """;

    private const string FragmentGlsl = """
        #version 460
        layout(location = 0) in vec3 vColor;
        layout(location = 0) out vec4 outColor;

        void main() {
            outColor = vec4(vColor, 1.0);
        }
        """;

    public static int Main(string[] args)
    {
        int maxFrames = ParseMaxFrames(args);

        ShaderCompileResult vert = ShaderCompiler.Compile(VertexGlsl, ShaderStage.Vertex, ShaderSourceLanguage.Glsl);
        ShaderCompileResult frag = ShaderCompiler.Compile(FragmentGlsl, ShaderStage.Fragment, ShaderSourceLanguage.Glsl);
        if (!vert.Success || !frag.Success)
        {
            Logger.Error("Phase1Demo", $"Shader compile failed.\nVert: {vert.Diagnostics}\nFrag: {frag.Diagnostics}");
            return 1;
        }

        using var window = new PlatformWindow("Magnetar Engine — Phase 1 (Vulkan 1.3)", 1280, 720);
        using var device = new VulkanDevice("Magnetar.Phase1Demo", window, enableValidation: true);
        using var swapchain = new VulkanSwapchain(device, window.PixelWidth, window.PixelHeight);
        using var gfx = new VulkanGraphicsContext(device, swapchain);

        using VulkanPipeline pipeline = gfx.CreateGraphicsPipeline(new GraphicsPipelineDesc(
            VertexSpirv: vert.Spirv,
            FragmentSpirv: frag.Spirv,
            ColorFormat: swapchain.Format,
            PushConstantBytes: 8));

        var clock = Stopwatch.StartNew();
        int frameCount = 0;

        while (!window.ShouldClose && (maxFrames <= 0 || frameCount < maxFrames))
        {
            window.PumpEvents();
            if (window.Input.IsKeyPressed(KeyCode.Escape))
            {
                break;
            }

            if (window.WasResized && window.PixelWidth > 0 && window.PixelHeight > 0)
            {
                swapchain.Recreate(window.PixelWidth, window.PixelHeight);
            }

            if (window.PixelWidth == 0 || window.PixelHeight == 0)
            {
                continue;
            }

            if (!gfx.BeginFrame(new ColorRgba(0.03f, 0.04f, 0.08f, 1.0f)))
            {
                swapchain.Recreate(window.PixelWidth, window.PixelHeight);
                continue;
            }

            gfx.BindPipeline(pipeline);
            var pc = new DemoPushConstants
            {
                Time = (float)clock.Elapsed.TotalSeconds,
                Aspect = swapchain.Width / (float)Math.Max(1u, swapchain.Height)
            };
            gfx.PushConstants(pipeline, in pc);
            gfx.Draw(vertexCount: 3);

            if (!gfx.EndFrameAndPresent())
            {
                swapchain.Recreate(window.PixelWidth, window.PixelHeight);
            }

            frameCount++;
        }

        Logger.Info("Phase1Demo", $"Exited cleanly after {frameCount} frames ({clock.Elapsed.TotalSeconds:F2}s).");
        return 0;
    }

    private static int ParseMaxFrames(string[] args)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--frames" && int.TryParse(args[i + 1], out int n))
            {
                return n;
            }
        }

        return 0;
    }
}
