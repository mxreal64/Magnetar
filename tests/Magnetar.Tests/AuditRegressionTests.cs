using System.Numerics;
using Magnetar.Assets;
using Magnetar.ECS;
using Magnetar.Foundation;
using Magnetar.Rendering;
using Xunit;

namespace Magnetar.Tests;

public sealed class AuditRegressionTests
{
    private readonly struct First;
    private readonly struct Second;

    private static void Boom(int start, int end, nint context) => throw new InvalidOperationException("boom");

    [Fact]
    public unsafe void JobScheduler_RethrowsJobFailureAndIgnoresStaleHandle()
    {
        using var jobs = new JobScheduler(2);
        JobHandle handle = jobs.ParallelFor(4, 1, nint.Zero, &Boom);

        Assert.Throws<InvalidOperationException>(() => jobs.Complete(handle));
        jobs.Complete(handle);
    }

    [Fact]
    public void SystemSchedule_KeepsOrderBetweenConflictingSystems()
    {
        var schedule = new SystemSchedule();
        schedule.Add("a", static (_, _) => { }).Write<First>();
        schedule.Add("b", static (_, _) => { }).Read<First>().Write<Second>();
        schedule.Add("c", static (_, _) => { }).Read<Second>();

        var waves = schedule.CompileWaves();

        Assert.Equal(3, waves.Count);
        Assert.Equal("c", waves[2][0].Name);
    }

    [Fact]
    public void NativeList_AddOfOwnElement_SurvivesGrowth()
    {
        using var list = new NativeList<int>(1);
        list.Add(42);
        list.Add(in list[0]);

        Assert.Equal(42, list[1]);
    }

    [Fact]
    public void Vfs_RejectsPathsOutsideTheMount()
    {
        var vfs = new VirtualFileSystem();
        vfs.MountDirectory(Path.GetTempPath());

        Assert.Throws<UnauthorizedAccessException>(() => vfs.Exists("../outside.txt"));
    }

    [Fact]
    public void HiZPyramid_KeepsFarTexelOnOddSizedEdge()
    {
        var pyramid = new HiZPyramid(3, 1, [0.1f, 0.1f, 0.9f]);

        Assert.False(pyramid.IsOccluded(Vector2.Zero, Vector2.One, 0.5f));
    }
}
