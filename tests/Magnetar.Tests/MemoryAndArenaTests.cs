using System.Numerics;
using Magnetar.Foundation;
using Xunit;

namespace Magnetar.Tests;

[Collection("NativeMemory")]
public sealed unsafe class MemoryAndArenaTests
{
    [Fact]
    public void NativeArena_AllocatesAligned_RewindsAndResets()
    {
        long baseline = NativeMemoryTracker.TotalAllocatedBytes;
        using (var arena = new NativeArena(4096, "TestArena"))
        {
            Assert.True(NativeMemoryTracker.TotalAllocatedBytes >= baseline + 4096);

            Span<Vector4> vectors = arena.Alloc<Vector4>(8, zeroInit: true);
            Assert.Equal(8, vectors.Length);
            Assert.Equal(Vector4.Zero, vectors[0]);

            var mark = arena.Mark();
            Span<int> ints = arena.Alloc<int>(16);
            for (int i = 0; i < ints.Length; i++)
            {
                ints[i] = i;
            }

            Assert.True(arena.Used > mark.Offset);
            arena.Rewind(mark);
            Assert.Equal(mark.Offset, arena.Used);

            arena.Reset();
            Assert.Equal((nuint)0, arena.Used);
        }

        Assert.Equal(baseline, NativeMemoryTracker.TotalAllocatedBytes);
    }

    [Fact]
    public void NativeArena_ZeroAllocationInSteadyState()
    {
        using var arena = new NativeArena(8192);
        // Warm up once.
        _ = arena.Alloc<int>(64);
        arena.Reset();

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int frame = 0; frame < 500; frame++)
        {
            Span<int> buf = arena.Alloc<int>(128);
            buf[0] = frame;
            buf[^1] = frame * 2;
            arena.Reset();
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
    }

    [Fact]
    public void NativeList_AddGrowSwapBack_DisposesCleanly()
    {
        long baseline = NativeMemoryTracker.TotalAllocatedBytes;
        using (var list = new NativeList<int>(4, "TestList"))
        {
            for (int i = 0; i < 64; i++)
            {
                list.Add(i);
            }

            Assert.Equal(64, list.Count);
            Assert.Equal(63, list[63]);

            list.RemoveAtSwapBack(5);
            Assert.Equal(63, list.Count);
            Assert.Equal(63, list[5]);
        }

        Assert.Equal(baseline, NativeMemoryTracker.TotalAllocatedBytes);
    }
}
