namespace Magnetar.Rendering;

/// <summary>Procedural RGBA8 texture generators for default materials, checkerboards, and 2D sprites.</summary>
public static class TextureFactory
{
    public static byte[] CreateSolidWhite(int size = 1)
    {
        byte[] data = new byte[size * size * 4];
        Array.Fill(data, (byte)255);
        return data;
    }

    public static byte[] CreateCheckerboard(int size = 128, int tileSize = 16, uint colorA = 0xFFE6E9F0u, uint colorB = 0xFF333C4Du)
    {
        byte[] data = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool even = (((x / tileSize) + (y / tileSize)) & 1) == 0;
                uint c = even ? colorA : colorB;
                int idx = (y * size + x) * 4;
                data[idx + 0] = (byte)(c & 0xFFu);
                data[idx + 1] = (byte)((c >> 8) & 0xFFu);
                data[idx + 2] = (byte)((c >> 16) & 0xFFu);
                data[idx + 3] = (byte)((c >> 24) & 0xFFu);
            }
        }
        return data;
    }

    /// <summary>Generates a soft glowing radial sprite badge (ideal for 2D particle/sprite demos).</summary>
    public static byte[] CreateGlowSprite(int size = 64)
    {
        byte[] data = new byte[size * size * 4];
        float inv = 1f / (size - 1);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x * inv * 2f - 1f;
                float dy = y * inv * 2f - 1f;
                float r = MathF.Sqrt(dx * dx + dy * dy);
                float ring = MathF.Exp(-MathF.Pow((r - 0.55f) * 5.0f, 2f));
                float core = MathF.Max(0f, 1f - r * 1.15f);
                float alpha = Math.Clamp(core * core + ring * 0.75f, 0f, 1f);
                float bright = Math.Clamp(0.6f + core * 0.6f, 0f, 1f);

                int idx = (y * size + x) * 4;
                data[idx + 0] = (byte)(bright * 255f);
                data[idx + 1] = (byte)(Math.Clamp(bright * 0.95f + ring * 0.25f, 0f, 1f) * 255f);
                data[idx + 2] = 255;
                data[idx + 3] = (byte)(alpha * 255f);
            }
        }
        return data;
    }
}
