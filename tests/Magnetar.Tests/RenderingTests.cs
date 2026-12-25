using System.Buffers.Binary;
using System.Numerics;
using Magnetar.ECS;
using Magnetar.Foundation;
using Magnetar.Graphics.RHI;
using Magnetar.Rendering;
using Xunit;

namespace Magnetar.Tests;

[Collection("NativeMemory")]
public sealed class RenderingTests
{
    [Fact]
    public void Camera2D_ScreenToWorldAndBack_RoundTrips()
    {
        var cam = Camera2D.CreateDefault(1280f, 720f, pixelsPerUnit: 32f);
        cam.Position = new Vector2(10f, -4f);
        cam.Zoom = 2f;

        var screen = new Vector2(960f, 200f);
        Vector2 world = cam.ScreenToWorld(screen);
        Vector2 back = cam.WorldToScreen(world);

        Assert.InRange(MathF.Abs(back.X - screen.X), 0f, 0.01f);
        Assert.InRange(MathF.Abs(back.Y - screen.Y), 0f, 0.01f);
    }

    [Fact]
    public void Camera3D_ReversedZ_MapsNearToOne()
    {
        var cam = Camera3D.CreateDefault(16f / 9f);
        cam.Position = Vector3.Zero;
        cam.Rotation = Quaternion.Identity;

        var nearPoint = new Vector4(0f, 0f, -cam.NearPlane, 1f);
        Vector4 clip = Vector4.Transform(nearPoint, cam.ViewProjectionMatrix);
        float ndcZ = clip.Z / clip.W;

        Assert.InRange(ndcZ, 0.999f, 1.001f);
    }

    [Fact]
    public void DefaultSlangShaders_CompileAndValidateWithSlangc()
    {
        if (!ShaderCompiler.HasSlang)
        {
            return;
        }

        ShaderCompileResult pbrVert = ShaderCompiler.Compile(DefaultShaders.Pbr3DSlang, ShaderStage.Vertex, ShaderSourceLanguage.Slang, entryPoint: "vsMain");
        ShaderCompileResult pbrFrag = ShaderCompiler.Compile(DefaultShaders.Pbr3DSlang, ShaderStage.Fragment, ShaderSourceLanguage.Slang, entryPoint: "fsMain");
        ShaderCompileResult sprVert = ShaderCompiler.Compile(DefaultShaders.Sprite2DSlang, ShaderStage.Vertex, ShaderSourceLanguage.Slang, entryPoint: "vsMain");
        ShaderCompileResult sprFrag = ShaderCompiler.Compile(DefaultShaders.Sprite2DSlang, ShaderStage.Fragment, ShaderSourceLanguage.Slang, entryPoint: "fsMain");

        Assert.True(pbrVert.Success, pbrVert.Diagnostics);
        Assert.True(pbrFrag.Success, pbrFrag.Diagnostics);
        Assert.True(sprVert.Success, sprVert.Diagnostics);
        Assert.True(sprFrag.Success, sprFrag.Diagnostics);
        Assert.Equal(ShaderCompiler.SpirvMagic, BinaryPrimitives.ReadUInt32LittleEndian(pbrFrag.Spirv));
        Assert.Equal(ShaderCompiler.SpirvMagic, BinaryPrimitives.ReadUInt32LittleEndian(sprVert.Spirv));
    }

    [Fact]
    public void RenderSnapshot_Sorts2DSpritesAndAllocatesZeroBytesInSteadyState()
    {
        using var world = new World();
        using var snapshot = new RenderSnapshot();

        // Populate 3D mesh entity.
        Entity meshEntity = world.CreateEntity();
        world.Set(meshEntity, new Transform3D(new Vector3(0, 1, 0)));
        world.Set(meshEntity, new MeshRenderer3D
        {
            Mesh = new Handle<MeshAssetTag>(1, 1),
            Material = new Handle<MaterialAssetTag>(2, 1),
            CastShadows = true,
            Visible = true
        });

        // Populate 2D sprites out of sorting order.
        void SpawnSprite(int layer, int order, float depth, uint tex)
        {
            Entity s = world.CreateEntity();
            world.Set(s, new Transform2D(Vector2.Zero, depth));
            var r = SpriteRenderer2D.Create(tex, new Vector2(16, 16));
            r.SortingLayer = layer;
            r.OrderInLayer = order;
            world.Set(s, r);
        }

        SpawnSprite(layer: 1, order: 0, depth: 0f, tex: 30);
        SpawnSprite(layer: 0, order: 5, depth: 2f, tex: 20);
        SpawnSprite(layer: 0, order: 5, depth: 1f, tex: 10);
        SpawnSprite(layer: -1, order: 99, depth: 9f, tex: 1);

        // Warm up once.
        snapshot.ExtractFromWorld(world);

        Assert.Equal(1, snapshot.Draws3D.Length);
        Assert.Equal(4, snapshot.Sprites2D.Length);
        Assert.Equal(1u, snapshot.Sprites2D[0].TextureIndex);
        Assert.Equal(10u, snapshot.Sprites2D[1].TextureIndex);
        Assert.Equal(20u, snapshot.Sprites2D[2].TextureIndex);
        Assert.Equal(30u, snapshot.Sprites2D[3].TextureIndex);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            snapshot.ExtractFromWorld(world);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
    }

    [Fact]
    public void FramePipeline_CullsBloomWhenDisabledAndShadowWhen3DOff()
    {
        var full = FramePipeline.BuildGraph(new FramePipelineConfig(1280, 720, Enable3D: true, EnableShadows: true, Enable2D: true, EnableBloom: true));
        Assert.Equal(5, full.ExecutedPasses.Count);
        Assert.Empty(full.CulledPassNames);

        var noBloom = FramePipeline.BuildGraph(new FramePipelineConfig(1280, 720, Enable3D: true, EnableShadows: true, Enable2D: true, EnableBloom: false));
        Assert.Contains("PostFX.Bloom", noBloom.CulledPassNames);
        Assert.DoesNotContain(noBloom.ExecutedPasses, p => p.Name == "PostFX.Bloom");

        var pure2D = FramePipeline.BuildGraph(new FramePipelineConfig(1280, 720, Enable3D: false, EnableShadows: true, Enable2D: true, EnableBloom: false));
        Assert.Contains("Shadow.CSM", pure2D.CulledPassNames);
        Assert.Contains("PostFX.Bloom", pure2D.CulledPassNames);
        Assert.Equal(2, pure2D.ExecutedPasses.Count); // Scene2D.SpritesAndTilemaps + ToneMap_AgX
    }
}
