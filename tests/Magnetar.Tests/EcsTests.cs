using Magnetar.ECS;
using Magnetar.Foundation;
using Xunit;

namespace Magnetar.Tests;

[Collection("NativeMemory")]
public sealed unsafe class EcsTests
{
    private struct Position { public float X, Y, Z; }
    private struct Velocity { public float Vx, Vy, Vz; }
    private struct Health { public int Value; }
    private struct TagEnemy;

    private static void Integrate(Span<Position> positions, Span<Velocity> velocities, nint ctx)
    {
        float dt = *(float*)ctx;
        for (int i = 0; i < positions.Length; i++)
        {
            positions[i].X += velocities[i].Vx * dt;
            positions[i].Y += velocities[i].Vy * dt;
            positions[i].Z += velocities[i].Vz * dt;
        }
    }

    [Fact]
    public void World_CreateDestroyMigrate_MaintainsGenerationalSafety()
    {
        long baseline = NativeMemoryTracker.TotalAllocatedBytes;
        using (var world = new World())
        {
            Entity e1 = world.CreateEntity();
            Entity e2 = world.CreateEntity();

            world.Set(e1, new Position { X = 1, Y = 2, Z = 3 });
            world.Set(e1, new Velocity { Vx = 10, Vy = 0, Vz = 0 });
            world.Set(e1, new Health { Value = 100 });
            world.Set(e1, default(TagEnemy));

            Assert.True(world.Has<Position>(e1));
            Assert.True(world.Has<TagEnemy>(e1));
            Assert.Equal(100, world.GetRef<Health>(e1).Value);

            Assert.True(world.Remove<Velocity>(e1));
            Assert.False(world.Has<Velocity>(e1));
            Assert.Equal(1f, world.GetRef<Position>(e1).X);
            Assert.Equal(100, world.GetRef<Health>(e1).Value);

            Assert.True(world.DestroyEntity(e1));
            Assert.False(world.IsAlive(e1));

            Entity e3 = world.CreateEntity();
            Assert.Equal(e1.Index, e3.Index);
            Assert.NotEqual(e1.Generation, e3.Generation);
            Assert.False(world.IsAlive(e1));
            Assert.True(world.IsAlive(e2));
            Assert.True(world.IsAlive(e3));
        }

        Assert.Equal(baseline, NativeMemoryTracker.TotalAllocatedBytes);
    }

    [Fact]
    public void World_ForEach100kEntities_IsZeroAllocation()
    {
        const int count = 100_000;
        using var world = new World(count);

        for (int i = 0; i < count; i++)
        {
            Entity e = world.CreateEntity();
            world.Set(e, new Position { X = i, Y = 0, Z = 0 });
            world.Set(e, new Velocity { Vx = 2f, Vy = 1f, Vz = -1f });
        }

        float dt = 0.5f;
        // Warm up once.
        world.ForEach<Position, Velocity>((nint)(&dt), &Integrate);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int frame = 0; frame < 20; frame++)
        {
            world.ForEach<Position, Velocity>((nint)(&dt), &Integrate);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
    }

    [Fact]
    public void EntityCommandBuffer_DeferredPlayback_AppliesInFifoOrder()
    {
        using var world = new World();
        using var ecb = new EntityCommandBuffer();

        Entity e = world.CreateEntity();
        ecb.SetComponent(e, new Health { Value = 50 });
        ecb.SetComponent(e, new Health { Value = 75 });
        ecb.SetComponent(e, new Position { X = 9, Y = 8, Z = 7 });

        Assert.False(world.Has<Health>(e));
        ecb.Playback(world);

        Assert.True(world.Has<Health>(e));
        Assert.Equal(75, world.GetRef<Health>(e).Value);
        Assert.Equal(9f, world.GetRef<Position>(e).X);

        ecb.RemoveComponent<Position>(e);
        ecb.DestroyEntity(e);
        ecb.Playback(world);

        Assert.False(world.IsAlive(e));
    }

    [Fact]
    public void SystemSchedule_GroupsNonConflictingSystemsIntoParallelWaves()
    {
        var schedule = new SystemSchedule();
        schedule.Add("Integrate", static (_, _) => { })
            .Read<Velocity>()
            .Write<Position>();
        schedule.Add("RegenHealth", static (_, _) => { })
            .Write<Health>();
        schedule.Add("ApplyBounds", static (_, _) => { })
            .Write<Position>();

        var waves = schedule.CompileWaves();
        Assert.Equal(2, waves.Count);
        Assert.Equal(2, waves[0].Count); // Integrate + RegenHealth run in parallel!
        Assert.Single(waves[1]);         // ApplyBounds waits for Position write!
    }
}
