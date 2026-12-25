using System.Numerics;
using Magnetar.Foundation;
using Xunit;

namespace Magnetar.Tests;

public sealed class MathAndRngTests
{
    [Fact]
    public void Transform3D_TransformsPointAndBuildsMatrix()
    {
        var t = new Transform3D(
            new Vector3(10f, 2f, -3f),
            Quaternion.Identity,
            new Vector3(2f, 2f, 2f));

        Assert.Equal(new Vector3(12f, 4f, -1f), t.TransformPoint(new Vector3(1f, 1f, 1f)));
        Assert.Equal(new Vector3(12f, 4f, -1f), Vector3.Transform(new Vector3(1f, 1f, 1f), t.ToMatrix()));
    }

    [Fact]
    public void Transform2D_PixelSnap_RoundsToWholeUnits()
    {
        var t = new Transform2D(new Vector2(1.4f, 2.7f), depth: 0.5f);
        Assert.Equal(new Vector2(1f, 3f), t.SnappedPosition(1f));
        Assert.Equal(new Vector2(1.375f, 2.6875f), t.SnappedPosition(16f));
    }

    [Fact]
    public void Rng_IsDeterministicForSameSeed()
    {
        var a = new Rng(12345UL);
        var b = new Rng(12345UL);

        for (int i = 0; i < 100; i++)
        {
            Assert.Equal(a.NextUInt(), b.NextUInt());
        }

        float f = a.NextFloat();
        Assert.InRange(f, 0f, 1f);
        Assert.InRange(a.Range(-5, 5), -5, 4);
    }

    [Fact]
    public void ColorRgba_PacksToExpectedRgba8()
    {
        Assert.Equal(0xFF0000FFu, ColorRgba.Red.ToRgba8());
        Assert.Equal(0xFFFFFFFFu, ColorRgba.White.ToRgba8());
        Assert.Equal(0xFF000000u, ColorRgba.Black.ToRgba8());
    }
}
