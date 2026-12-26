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
                    // The last row/column also absorbs the leftover texel of an odd-sized level.
                    int ex = x == curW - 1 ? prevW - 1 : x * 2 + 1;
                    int ey = y == curH - 1 ? prevH - 1 : y * 2 + 1;
                    float max = float.MinValue;
                    for (int sy = y * 2; sy <= ey; sy++)
                    {
                        for (int sx = x * 2; sx <= ex; sx++)
                        {
                            max = MathF.Max(max, src[sy * prevW + sx]);
                        }
                    }

                    dst[y * curW + x] = max;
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

        // Test every texel the rectangle touches, not only the one under its centre.
        int x0 = Math.Clamp((int)MathF.Floor(uvMin.X * BaseWidth), 0, BaseWidth - 1);
        int y0 = Math.Clamp((int)MathF.Floor(uvMin.Y * BaseHeight), 0, BaseHeight - 1);
        int x1 = Math.Clamp((int)MathF.Ceiling(uvMax.X * BaseWidth) - 1, x0, BaseWidth - 1);
        int y1 = Math.Clamp((int)MathF.Ceiling(uvMax.Y * BaseHeight) - 1, y0, BaseHeight - 1);

        float occluderDepth = float.MinValue;
        for (int y = Math.Min(y0 >> mip, mh - 1); y <= Math.Min(y1 >> mip, mh - 1); y++)
        {
            for (int x = Math.Min(x0 >> mip, mw - 1); x <= Math.Min(x1 >> mip, mw - 1); x++)
            {
                occluderDepth = MathF.Max(occluderDepth, SampleMaxDepth(mip, x, y));
            }
        }

        return nearestDepth > occluderDepth;
    }
}
