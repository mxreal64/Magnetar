using System.Numerics;

namespace Magnetar.Rendering;

/// <summary>
/// Hierarchical-Z (Hi-Z) max-depth pyramid for conservative GPU-driven occlusion culling
/// (standard depth: max of 2x2 footprint).
/// </summary>
public sealed class HiZPyramid
{
    private readonly float[][] _mips;

    public int BaseWidth { get; }
    public int BaseHeight { get; }
    public int MipCount => _mips.Length;

    public HiZPyramid(int width, int height, ReadOnlySpan<float> baseDepth)
    {
        BaseWidth = Math.Max(1, width);
        BaseHeight = Math.Max(1, height);

        int levels = 1;
        int w = BaseWidth, h = BaseHeight;
        while (w > 1 || h > 1)
        {
            w = Math.Max(1, w / 2);
            h = Math.Max(1, h / 2);
            levels++;
        }

        _mips = new float[levels][];
        _mips[0] = baseDepth.ToArray();

        int prevW = BaseWidth, prevH = BaseHeight;
        for (int m = 1; m < levels; m++)
        {
            int curW = Math.Max(1, prevW / 2);
            int curH = Math.Max(1, prevH / 2);
            float[] dst = new float[curW * curH];
            float[] src = _mips[m - 1];

            for (int y = 0; y < curH; y++)
            {
                for (int x = 0; x < curW; x++)
                {
                    int sx = Math.Min(x * 2, prevW - 1);
                    int sy = Math.Min(y * 2, prevH - 1);
                    int sx1 = Math.Min(sx + 1, prevW - 1);
                    int sy1 = Math.Min(sy + 1, prevH - 1);

                    float d0 = src[sy * prevW + sx];
                    float d1 = src[sy * prevW + sx1];
                    float d2 = src[sy1 * prevW + sx];
                    float d3 = src[sy1 * prevW + sx1];
                    dst[y * curW + x] = MathF.Max(MathF.Max(d0, d1), MathF.Max(d2, d3));
                }
            }

            _mips[m] = dst;
            prevW = curW;
            prevH = curH;
        }
    }

    public float SampleMaxDepth(int mip, int x, int y)
    {
        int clampedMip = Math.Clamp(mip, 0, MipCount - 1);
        int w = Math.Max(1, BaseWidth >> clampedMip);
        int h = Math.Max(1, BaseHeight >> clampedMip);
        return _mips[clampedMip][Math.Clamp(y, 0, h - 1) * w + Math.Clamp(x, 0, w - 1)];
    }

    /// <summary>Returns <see langword="true"/> if an object at <paramref name="nearestDepth"/> in UV rect is occluded.</summary>
    public bool IsOccluded(Vector2 uvMin, Vector2 uvMax, float nearestDepth)
    {
        float sizePx = MathF.Max((uvMax.X - uvMin.X) * BaseWidth, (uvMax.Y - uvMin.Y) * BaseHeight);
        int mip = Math.Clamp((int)MathF.Ceiling(MathF.Log2(MathF.Max(1f, sizePx))), 0, MipCount - 1);
        int mw = Math.Max(1, BaseWidth >> mip);
        int mh = Math.Max(1, BaseHeight >> mip);

        Vector2 center = (uvMin + uvMax) * 0.5f;
        float occluderDepth = SampleMaxDepth(mip, (int)(center.X * mw), (int)(center.Y * mh));
        return nearestDepth > occluderDepth;
    }
}
