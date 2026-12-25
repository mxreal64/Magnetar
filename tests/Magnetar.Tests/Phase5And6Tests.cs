using System.Numerics;
using Magnetar.Animation;
using Magnetar.Audio;
using Magnetar.ECS;
using Magnetar.Foundation;
using Magnetar.Graphics.RHI;
using Magnetar.Physics;
using Magnetar.Rendering;
using Xunit;

namespace Magnetar.Tests;

[Collection("NativeMemory")]
public sealed class Phase5And6Tests
{
    [Fact]
    public void PhysicsWorld3D_BepuPhysics_DropsBodyOntoFloorAndSyncsEcs()
    {
        using var world = new World();
        using var physics = new PhysicsWorld3D(new Vector3(0f, -9.81f, 0f), fixedTimestep: 1f / 60f);

        _ = physics.AddStaticBox(new Vector3(0f, -0.5f, 0f), new Vector3(100f, 1f, 100f));
        var boxHandle = physics.AddDynamicBox(new Vector3(0f, 5f, 0f), new Vector3(1f, 1f, 1f), mass: 1f);

        Entity entity = world.CreateEntity();
        world.Set(entity, new Transform3D(new Vector3(0f, 5f, 0f)));
        world.Set(entity, new RigidBody3D { BodyHandle = boxHandle, Mass = 1f, IsDynamic = true });

        for (int i = 0; i < 120; i++)
        {
            physics.Step(1f / 60f);
        }

        physics.SyncToWorld(world);
        float y = world.GetRef<Transform3D>(entity).Position.Y;
        Assert.InRange(y, 0.3f, 0.75f); // Rests cleanly on floor surface at y=0.5!
    }

    [Fact]
    public void PhysicsWorld2D_ResolvesHeadOnBounce()
    {
        var phys2d = new PhysicsWorld2D { Gravity = Vector2.Zero };
        var a = phys2d.AddBody(new Vector2(-1f, 0f), radius: 1f, mass: 1f, restitution: 1f);
        var b = phys2d.AddBody(new Vector2(1f, 0f), radius: 1f, mass: 1f, restitution: 1f);
        phys2d.SetVelocity(a, new Vector2(5f, 0f));
        phys2d.SetVelocity(b, new Vector2(-5f, 0f));

        for (int i = 0; i < 20; i++)
        {
            phys2d.Step(1f / 60f);
        }

        Assert.True(phys2d.GetVelocity(a).X < 0f);
        Assert.True(phys2d.GetVelocity(b).X > 0f);
    }

    [Fact]
    public void AudioEngine_ComputesSpatialGainAndPan()
    {
        var audio = new AudioEngine { ListenerPosition = Vector3.Zero, ListenerRight = Vector3.UnitX };
        audio.SetBusVolume(AudioBus.Sfx, 0.5f);

        SpatialMix rightMix = audio.ComputeSpatialMix(new Vector3(10f, 0f, 0f), AudioBus.Sfx);
        Assert.InRange(rightMix.Pan, 0.99f, 1.01f);
        Assert.InRange(rightMix.Gain, 0.04f, 0.06f);

        var voice = audio.Play("jump.wav", AudioBus.Sfx);
        Assert.True(audio.IsPlaying(voice));
        audio.Stop(voice);
        Assert.False(audio.IsPlaying(voice));
    }

    [Fact]
    public void Animation_TwoBoneIkAndSpriteAnimator_WorkAccurately()
    {
        var ik = TwoBoneIk.Solve(Vector3.Zero, new Vector3(0f, 1.4f, 0f), lengthA: 1f, lengthB: 1f, poleVector: Vector3.UnitZ);
        Assert.InRange(Vector3.Distance(Vector3.Zero, ik.MidJoint), 0.99f, 1.01f);
        Assert.InRange(Vector3.Distance(ik.MidJoint, ik.EndEffector), 0.99f, 1.01f);

        var anim = SpriteAnimator2D.Create(frameCount: 4, fps: 10f, loop: true);
        anim.Tick(0.25f);
        Assert.Equal(2, anim.CurrentFrame);
        anim.Tick(0.25f);
        Assert.Equal(1, anim.CurrentFrame); // 0.50s @ 10fps = 5 frames -> 5 % 4 = 1!
    }

    [Fact]
    public void MeshletBuilder_SplitsLargeMeshIntoBoundedClusters()
    {
        // Build a 10x10 grid = 200 triangles (exceeds single meshlet max of 124).
        const int side = 11;
        var positions = new Vector3[side * side];
        for (int z = 0; z < side; z++)
        {
            for (int x = 0; x < side; x++)
            {
                positions[z * side + x] = new Vector3(x, 0f, z);
            }
        }

        var indices = new List<uint>();
        for (int z = 0; z < side - 1; z++)
        {
            for (int x = 0; x < side - 1; x++)
            {
                uint i0 = (uint)(z * side + x);
                uint i1 = i0 + 1;
                uint i2 = i0 + side;
                uint i3 = i2 + 1;
                indices.AddRange([i0, i2, i1, i1, i2, i3]);
            }
        }

        MeshletMesh mesh = MeshletBuilder.Build(positions, [.. indices]);
        Assert.True(mesh.Meshlets.Length >= 2);
        foreach (MeshletDescriptor m in mesh.Meshlets)
        {
            Assert.InRange((int)m.VertexCount, 3, MeshletBuilder.MaxVertices);
            Assert.InRange((int)m.TriangleCount, 1, MeshletBuilder.MaxTriangles);
            Assert.True(m.BoundRadius > 0f);
        }
    }

    [Fact]
    public void HiZPyramid_OccludesBehindMaxDepth()
    {
        float[] depth = new float[64];
        Array.Fill(depth, 0.5f);
        var hiz = new HiZPyramid(8, 8, depth);

        Assert.True(hiz.IsOccluded(new Vector2(0.2f, 0.2f), new Vector2(0.4f, 0.4f), nearestDepth: 0.8f));
        Assert.False(hiz.IsOccluded(new Vector2(0.2f, 0.2f), new Vector2(0.4f, 0.4f), nearestDepth: 0.2f));
    }

    [Fact]
    public void Phase6AdvancedSlangShaders_CompileAndValidateWithSlangc()
    {
        if (!ShaderCompiler.HasSlang)
        {
            return;
        }

        ShaderCompileResult cull = ShaderCompiler.Compile(AdvancedShaders.HiZCullComputeSlang, ShaderStage.Compute, ShaderSourceLanguage.Slang, "csMain");
        ShaderCompileResult rc2d = ShaderCompiler.Compile(AdvancedShaders.RadianceCascades2DComputeSlang, ShaderStage.Compute, ShaderSourceLanguage.Slang, "csMain");
        ShaderCompileResult visV = ShaderCompiler.Compile(AdvancedShaders.VisibilityBufferSlang, ShaderStage.Vertex, ShaderSourceLanguage.Slang, "vsMain");
        ShaderCompileResult visF = ShaderCompiler.Compile(AdvancedShaders.VisibilityBufferSlang, ShaderStage.Fragment, ShaderSourceLanguage.Slang, "fsMain");

        Assert.True(cull.Success, cull.Diagnostics);
        Assert.True(rc2d.Success, rc2d.Diagnostics);
        Assert.True(visV.Success, visV.Diagnostics);
        Assert.True(visF.Success, visF.Diagnostics);
    }
}
