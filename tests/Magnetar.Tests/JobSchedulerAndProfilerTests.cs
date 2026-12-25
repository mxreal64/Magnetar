using Magnetar.Foundation;
using Xunit;

namespace Magnetar.Tests;

[Collection("NativeMemory")]
public sealed unsafe class JobSchedulerAndProfilerTests
{
    private static void DoubleValues(int start, int end, nint context)
    {
        int* data = (int*)context;
        for (int i = start; i < end; i++)
        {
            data[i] = i * 2 + 1;
        }
    }

    [Fact]
    public void JobScheduler_ParallelForComplete_ProcessesAllIndices()
    {
        const int count = 10_000;
        using var arena = new NativeArena((nuint)(count * sizeof(int)));
        Span<int> values = arena.Alloc<int>(count, zeroInit: true);

        using var scheduler = new JobScheduler(workerCount: 4);
        fixed (int* ptr = values)
        {
            scheduler.ParallelForComplete(count, batchSize: 128, (nint)ptr, &DoubleValues);
        }

        for (int i = 0; i < count; i++)
        {
            Assert.Equal(i * 2 + 1, values[i]);
        }
    }

    [Fact]
    public void JobScheduler_ZeroAllocationInSteadyState()
    {
        const int count = 4096;
        using var arena = new NativeArena((nuint)(count * sizeof(int)));
        Span<int> values = arena.Alloc<int>(count, zeroInit: true);
        using var scheduler = new JobScheduler(workerCount: 2);

        fixed (int* ptr = values)
        {
            // Warm up workers, counters, and lock state.
            for (int w = 0; w < 10; w++)
            {
                scheduler.ParallelForComplete(count, batchSize: 256, (nint)ptr, &DoubleValues);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int iter = 0; iter < 50; iter++)
            {
                scheduler.ParallelForComplete(count, batchSize: 256, (nint)ptr, &DoubleValues);
            }
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.Equal(0, after - before);
        }
    }

    [Fact]
    public void Profiler_RecordsNestedScopesWithoutAllocating()
    {
        Profiler.ResetCurrentThread();
        // Warm up thread-static buffer once.
        using (Profiler.Scope("Warmup"))
        {
        }
        Profiler.ResetCurrentThread();

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            using (Profiler.Scope("Outer"))
            {
                using (Profiler.Scope("Inner"))
                {
                }
            }
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);

        var samples = new ProfileSample[16];
        int copied = Profiler.CopyCurrentThreadSamples(samples);
        Assert.Equal(16, copied);
        Assert.Equal("Inner", samples[0].Name);
        Assert.Equal(1, samples[0].Depth);
        Assert.Equal("Outer", samples[1].Name);
        Assert.Equal(0, samples[1].Depth);
    }
}
