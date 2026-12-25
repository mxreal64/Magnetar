using System.Numerics;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using Magnetar.Foundation;

namespace Magnetar.Benchmarks;

[MemoryDiagnoser]
public unsafe class FoundationBenchmarks
{
    private const int EntityCount = 16_384;
    private NativeArena _arena = null!;
    private JobScheduler _scheduler = null!;
    private Transform3D[] _transforms = null!;
    private Matrix4x4[] _matrices = null!;

    [GlobalSetup]
    public void Setup()
    {
        _arena = new NativeArena(1024 * 1024);
        _scheduler = new JobScheduler();
        _transforms = new Transform3D[EntityCount];
        _matrices = new Matrix4x4[EntityCount];
        var rng = new Rng(42);
        for (int i = 0; i < EntityCount; i++)
        {
            _transforms[i] = new Transform3D(
                new Vector3(rng.Range(-100f, 100f), rng.Range(-100f, 100f), rng.Range(-100f, 100f)),
                Quaternion.Identity,
                Vector3.One);
        }
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _scheduler.Dispose();
        _arena.Dispose();
    }

    [Benchmark]
    public int NativeArena_AllocAndReset()
    {
        Span<int> span = _arena.Alloc<int>(1024);
        span[0] = 42;
        int value = span[0];
        _arena.Reset();
        return value;
    }

    [Benchmark]
    public void Transform3D_ToMatrix_SingleThread()
    {
        for (int i = 0; i < EntityCount; i++)
        {
            _matrices[i] = _transforms[i].ToMatrix();
        }
    }

    private struct BatchContext
    {
        public Transform3D* Src;
        public Matrix4x4* Dst;
    }

    private static void ComputeMatrices(int start, int end, nint ctxPtr)
    {
        BatchContext* ctx = (BatchContext*)ctxPtr;
        for (int i = start; i < end; i++)
        {
            ctx->Dst[i] = ctx->Src[i].ToMatrix();
        }
    }

    [Benchmark]
    public void Transform3D_ToMatrix_Parallel()
    {
        fixed (Transform3D* src = _transforms)
        fixed (Matrix4x4* dst = _matrices)
        {
            var ctx = new BatchContext { Src = src, Dst = dst };
            _scheduler.ParallelForComplete(EntityCount, 512, (nint)(&ctx), &ComputeMatrices);
        }
    }
}

public static class Program
{
    public static void Main(string[] args) => BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
}
