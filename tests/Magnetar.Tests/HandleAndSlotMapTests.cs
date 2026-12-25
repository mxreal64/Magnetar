using Magnetar.Foundation;
using Xunit;

namespace Magnetar.Tests;

public sealed class HandleAndSlotMapTests
{
    private readonly struct MeshTag;

    [Fact]
    public void Handle_PackUnpack_RoundTrips()
    {
        var original = new Handle<MeshTag>(42, 7);
        Assert.True(original.IsValid);
        Assert.Equal(original, Handle<MeshTag>.Unpack(original.Packed));
        Assert.False(Handle<MeshTag>.Invalid.IsValid);
    }

    [Fact]
    public void SlotMap_AddGetRemove_InvalidatesStaleHandles()
    {
        var map = new SlotMap<string>(4);
        var h1 = map.Add("first");
        var h2 = map.Add("second");

        Assert.Equal(2, map.Count);
        Assert.True(map.TryGet(h1, out string? v1) && v1 == "first");

        Assert.True(map.Remove(h1));
        Assert.False(map.IsAlive(h1));
        Assert.False(map.Remove(h1));
        Assert.Equal(1, map.Count);

        var h3 = map.Add("reused");
        Assert.Equal(h1.Index, h3.Index);
        Assert.NotEqual(h1.Generation, h3.Generation);
        Assert.False(map.IsAlive(h1));
        Assert.Equal("reused", map.GetRef(h3));
        Assert.Equal("second", map.GetRef(h2));
    }

    [Fact]
    public void SlotMap_GrowsBeyondInitialCapacity()
    {
        var map = new SlotMap<int>(2);
        var handles = new Handle<int>[100];
        for (int i = 0; i < handles.Length; i++)
        {
            handles[i] = map.Add(i * 10);
        }

        Assert.Equal(100, map.Count);
        for (int i = 0; i < handles.Length; i++)
        {
            Assert.Equal(i * 10, map.GetRef(handles[i]));
        }
    }
}
