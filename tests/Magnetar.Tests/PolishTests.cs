using Magnetar.Assets;
using Magnetar.ECS;
using Magnetar.Foundation;
using Magnetar.Platform;
using Magnetar.Scripting;
using Magnetar.UI;
using Xunit;

namespace Magnetar.Tests;

public sealed class PolishTests
{
    private sealed class TestScriptContext(World world, CVarRegistry cvars) : IScriptContext
    {
        public World World => world;
        public CVarRegistry CVars => cvars;
    }

    [Fact]
    public void BitmapFont_GeneratesCrispAtlasAndValidUvRects()
    {
        byte[] atlas = BitmapFont.CreateAtlasRgba8();
        Assert.Equal(BitmapFont.AtlasWidth * BitmapFont.AtlasHeight * 4, atlas.Length);

        var uvA = BitmapFont.GetGlyphUvRect('A');
        Assert.InRange(uvA.X, 0f, 1f);
        Assert.InRange(uvA.Z, uvA.X, 1f);
        Assert.InRange(uvA.W, uvA.Y, 1f);

        Assert.True(BitmapFont.MeasureWidth("Magnetar", 2f) > 0f);
    }

    [Fact]
    public void HotReloadHost_LoadsReloadsAndUnloadsRealSandboxGameAssemblyWithoutLeaks()
    {
        // Locate SandboxGame.dll built alongside tests or via relative build output.
        string cfg =
#if DEBUG
            "Debug";
#else
            "Release";
#endif
        string candidate = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "..",
            "samples", "SandboxGame", "bin", cfg, "net11.0", "SandboxGame.dll"));

        if (!File.Exists(candidate))
        {
            return; // Skipped only if test project was built completely standalone without solution.
        }

        using var world = new World();
        var cvars = new CVarRegistry();
        var ctx = new TestScriptContext(world, cvars);
        var host = new HotReloadHost(ctx);

        // Initial load
        host.LoadOrReloadFromFile(candidate, "Magnetar.SandboxGame.SandboxGameModule");
        Assert.Equal("SandboxGame v1", host.ActiveModuleName);
        Assert.Equal(1, host.ReloadCount);

        // Live reload with state snapshot round-trip!
        host.LoadOrReloadFromFile(candidate, "Magnetar.SandboxGame.SandboxGameModule");
        Assert.Equal(2, host.ReloadCount);
        Assert.True(host.VerifyPreviousUnloaded(), "Previous collectible AssemblyLoadContext leaked and was not GC'd!");

        // Final unload check
        host.Unload();
        Assert.True(host.VerifyPreviousUnloaded(), "Unloaded collectible AssemblyLoadContext leaked!");
    }

    [Fact]
    public void ObjMeshLoader_ParsesQuadAndComputesNormals()
    {
        const string quadObj = """
            # Simple quad
            v 0 0 0
            v 1 0 0
            v 1 1 0
            v 0 1 0
            vt 0 0
            vt 1 0
            vt 1 1
            vt 0 1
            f 1/1 2/2 3/3 4/4
            """;

        LoadedMesh mesh = ObjMeshLoader.Parse(quadObj);
        Assert.Equal(4, mesh.Positions.Length);
        Assert.Equal(6, mesh.Indices.Length); // Quad triangulated into 2 triangles!
        Assert.True(mesh.Normals[0].Length() > 0.99f);
    }

    [Fact]
    public void WavAudioLoader_RoundTripsSynthesizedPcmClip()
    {
        byte[] wav = WavAudioLoader.CreateTestToneWav(frequencyHz: 440f, durationSeconds: 0.05f, sampleRate: 16000);
        AudioClipData clip = WavAudioLoader.Parse(wav);

        Assert.Equal(16000, clip.SampleRate);
        Assert.Equal(1, clip.Channels);
        Assert.Equal(800, clip.Samples.Length);
        Assert.Contains(clip.Samples, s => MathF.Abs(s) > 0.01f);
    }

    [Fact]
    public void UiContext_SliderFloatAndScissorClip_EmitExpectedCommands()
    {
        using var ui = new UiContext();
        var input = new InputState();
        input.BeginFrame();
        input.SetMouseMotion(170f, 18f, 0f, 0f);
        input.SetMouseButton(MouseButton.Left, true);

        ui.BeginFrame(input);
        ui.BeginPanel(new UiRect(0f, 0f, 240f, 100f), ColorRgba.Black);
        ui.BeginClip(new UiRect(4f, 4f, 232f, 92f));
        float val = 0.2f;
        bool changed = ui.SliderFloat("Metal", ref val, 0f, 1f);
        ui.EndClip();

        Assert.True(changed);
        Assert.InRange(val, 0.4f, 1.0f);
        Assert.Contains(ui.DrawCommands.ToArray(), c => c.Kind == UiDrawKind.SetScissor);
        Assert.Contains(ui.DrawCommands.ToArray(), c => c.Kind == UiDrawKind.ResetScissor);
    }
}
