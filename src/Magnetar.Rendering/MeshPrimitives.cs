using System.Numerics;
using System.Runtime.InteropServices;

namespace Magnetar.Rendering;

/// <summary>Standard interleaved 3D mesh vertex (32 bytes: Position + Normal + UV).</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Vertex3D
{
    public Vector3 Position;
    public Vector3 Normal;
    public Vector2 Uv;

    public const uint StrideBytes = 32;

    public Vertex3D(Vector3 position, Vector3 normal, Vector2 uv)
    {
        Position = position;
        Normal = normal;
        Uv = uv;
    }
}

/// <summary>Simple colored line vertex for debug grids, axes, and wireframes (28 bytes).</summary>
[StructLayout(LayoutKind.Sequential)]
public struct LineVertex
{
    public Vector3 Position;
    public Vector4 Color;

    public const uint StrideBytes = 28;

    public LineVertex(Vector3 position, Vector4 color)
    {
        Position = position;
        Color = color;
    }
}

public sealed record MeshData(Vertex3D[] Vertices, uint[] Indices);

/// <summary>
/// Procedural 3D mesh &amp; debug geometry generators so Magnetar renders rich lit scenes out of the box.
/// </summary>
public static class MeshPrimitives
{
    public static MeshData CreateCube(float size = 1f)
    {
        float h = size * 0.5f;
        var verts = new List<Vertex3D>(24);
        var indices = new List<uint>(36);

        void Face(Vector3 normal, Vector3 right, Vector3 up)
        {
            uint baseIdx = (uint)verts.Count;
            Vector3 center = normal * h;
            verts.Add(new Vertex3D(center - right * h - up * h, normal, new Vector2(0f, 1f)));
            verts.Add(new Vertex3D(center + right * h - up * h, normal, new Vector2(1f, 1f)));
            verts.Add(new Vertex3D(center + right * h + up * h, normal, new Vector2(1f, 0f)));
            verts.Add(new Vertex3D(center - right * h + up * h, normal, new Vector2(0f, 0f)));
            indices.AddRange([baseIdx, baseIdx + 1, baseIdx + 2, baseIdx, baseIdx + 2, baseIdx + 3]);
        }

        Face(Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY);
        Face(-Vector3.UnitZ, -Vector3.UnitX, Vector3.UnitY);
        Face(Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitY);
        Face(-Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY);
        Face(Vector3.UnitY, Vector3.UnitX, -Vector3.UnitZ);
        Face(-Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ);

        return new MeshData([.. verts], [.. indices]);
    }

    public static MeshData CreatePlane(float width = 20f, float depth = 20f, float uvScale = 8f)
    {
        float hw = width * 0.5f;
        float hd = depth * 0.5f;
        Vertex3D[] verts =
        [
            new(new Vector3(-hw, 0f, -hd), Vector3.UnitY, new Vector2(0f, 0f)),
            new(new Vector3( hw, 0f, -hd), Vector3.UnitY, new Vector2(uvScale, 0f)),
            new(new Vector3( hw, 0f,  hd), Vector3.UnitY, new Vector2(uvScale, uvScale)),
            new(new Vector3(-hw, 0f,  hd), Vector3.UnitY, new Vector2(0f, uvScale))
        ];
        uint[] indices = [0, 2, 1, 0, 3, 2];
        return new MeshData(verts, indices);
    }

    public static MeshData CreateSphere(float radius = 0.5f, int segments = 28, int rings = 18)
    {
        var verts = new List<Vertex3D>((segments + 1) * (rings + 1));
        var indices = new List<uint>(segments * rings * 6);

        for (int r = 0; r <= rings; r++)
        {
            float v = r / (float)rings;
            float phi = v * MathF.PI;
            float sinPhi = MathF.Sin(phi);
            float cosPhi = MathF.Cos(phi);

            for (int s = 0; s <= segments; s++)
            {
                float u = s / (float)segments;
                float theta = u * MathF.Tau;
                var normal = new Vector3(
                    sinPhi * MathF.Cos(theta),
                    cosPhi,
                    sinPhi * MathF.Sin(theta));
                verts.Add(new Vertex3D(normal * radius, normal, new Vector2(u, v)));
            }
        }

        int stride = segments + 1;
        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < segments; s++)
            {
                uint a = (uint)(r * stride + s);
                uint b = a + 1;
                uint c = (uint)((r + 1) * stride + s);
                uint d = c + 1;
                indices.AddRange([a, b, c, b, d, c]);
            }
        }

        return new MeshData([.. verts], [.. indices]);
    }

    public static LineVertex[] CreateDebugGrid(int halfExtent = 12, float spacing = 1f)
    {
        var lines = new List<LineVertex>((halfExtent * 2 + 1) * 4 + 6);
        float max = halfExtent * spacing;
        var minor = new Vector4(0.28f, 0.34f, 0.44f, 0.45f);
        var major = new Vector4(0.42f, 0.50f, 0.65f, 0.72f);

        for (int i = -halfExtent; i <= halfExtent; i++)
        {
            float p = i * spacing;
            if (i == 0)
            {
                continue;
            }

            Vector4 col = (i % 4 == 0) ? major : minor;
            lines.Add(new LineVertex(new Vector3(p, 0.002f, -max), col));
            lines.Add(new LineVertex(new Vector3(p, 0.002f, max), col));
            lines.Add(new LineVertex(new Vector3(-max, 0.002f, p), col));
            lines.Add(new LineVertex(new Vector3(max, 0.002f, p), col));
        }

        // World axes at origin
        lines.Add(new LineVertex(new Vector3(-max, 0.004f, 0f), new Vector4(0.95f, 0.25f, 0.30f, 0.9f)));
        lines.Add(new LineVertex(new Vector3(max, 0.004f, 0f), new Vector4(0.95f, 0.25f, 0.30f, 0.9f)));
        lines.Add(new LineVertex(new Vector3(0f, 0.004f, -max), new Vector4(0.25f, 0.55f, 0.98f, 0.9f)));
        lines.Add(new LineVertex(new Vector3(0f, 0.004f, max), new Vector4(0.25f, 0.55f, 0.98f, 0.9f)));
        lines.Add(new LineVertex(new Vector3(0f, 0f, 0f), new Vector4(0.30f, 0.92f, 0.45f, 0.9f)));
        lines.Add(new LineVertex(new Vector3(0f, 2.5f, 0f), new Vector4(0.30f, 0.92f, 0.45f, 0.9f)));

        return [.. lines];
    }
}
