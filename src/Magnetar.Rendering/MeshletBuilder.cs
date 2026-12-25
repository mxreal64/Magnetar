using System.Numerics;
using System.Runtime.InteropServices;

namespace Magnetar.Rendering;

/// <summary>GPU-ready meshlet cluster descriptor with bounding sphere and backface culling cone.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct MeshletDescriptor
{
    public uint VertexOffset;
    public uint TriangleOffset;
    public uint VertexCount;
    public uint TriangleCount;
    public Vector3 BoundCenter;
    public float BoundRadius;
    public Vector3 ConeAxis;
    public float ConeCutoff;
}

/// <summary>Output of <see cref="MeshletBuilder.Build"/> ready for GPU buffer upload.</summary>
public sealed class MeshletMesh
{
    public required MeshletDescriptor[] Meshlets { get; init; }
    public required uint[] UniqueVertexIndices { get; init; }
    public required byte[] MicroIndices { get; init; }
}

/// <summary>
/// Clusters raw indexed triangle geometry into GPU-friendly meshlets
/// (up to 64 vertices / 124 triangles) with tight bounding spheres and backface normal cones.
/// </summary>
public static class MeshletBuilder
{
    public const int MaxVertices = 64;
    public const int MaxTriangles = 124;

    public static MeshletMesh Build(ReadOnlySpan<Vector3> positions, ReadOnlySpan<uint> indices)
    {
        if (indices.Length % 3 != 0)
        {
            throw new ArgumentException("Index count must be a multiple of 3.", nameof(indices));
        }

        var meshlets = new List<MeshletDescriptor>();
        var uniqueVertices = new List<uint>();
        var microIndices = new List<byte>();
        var localMap = new Dictionary<uint, byte>(MaxVertices);

        int vertexOffset = 0;
        int triOffset = 0;
        int triCount = 0;

        Vector3 boundMin = Vector3.Zero;
        Vector3 boundMax = Vector3.Zero;
        Vector3 normalAccum = Vector3.Zero;
        bool hasBounds = false;

        void Flush(ReadOnlySpan<Vector3> pos)
        {
            if (triCount == 0)
            {
                return;
            }

            Vector3 center = (boundMin + boundMax) * 0.5f;
            float radius = 0f;
            for (int v = vertexOffset; v < uniqueVertices.Count; v++)
            {
                float d = Vector3.Distance(center, pos[(int)uniqueVertices[v]]);
                if (d > radius) radius = d;
            }

            Vector3 coneAxis = normalAccum.LengthSquared() > 1e-6f ? Vector3.Normalize(normalAccum) : Vector3.UnitY;
            meshlets.Add(new MeshletDescriptor
            {
                VertexOffset = (uint)vertexOffset,
                TriangleOffset = (uint)triOffset,
                VertexCount = (uint)(uniqueVertices.Count - vertexOffset),
                TriangleCount = (uint)triCount,
                BoundCenter = center,
                BoundRadius = radius,
                ConeAxis = coneAxis,
                ConeCutoff = 0.0f
            });

            vertexOffset = uniqueVertices.Count;
            triOffset = microIndices.Count;
            triCount = 0;
            localMap.Clear();
            hasBounds = false;
            normalAccum = Vector3.Zero;
        }

        byte AddVert(uint globalIdx, ReadOnlySpan<Vector3> pos)
        {
            if (!localMap.TryGetValue(globalIdx, out byte localIdx))
            {
                localIdx = (byte)(uniqueVertices.Count - vertexOffset);
                localMap[globalIdx] = localIdx;
                uniqueVertices.Add(globalIdx);
                Vector3 p = pos[(int)globalIdx];
                if (!hasBounds)
                {
                    boundMin = boundMax = p;
                    hasBounds = true;
                }
                else
                {
                    boundMin = Vector3.Min(boundMin, p);
                    boundMax = Vector3.Max(boundMax, p);
                }
            }
            return localIdx;
        }

        for (int i = 0; i < indices.Length; i += 3)
        {
            uint i0 = indices[i];
            uint i1 = indices[i + 1];
            uint i2 = indices[i + 2];

            int newVerts = (localMap.ContainsKey(i0) ? 0 : 1) +
                           (localMap.ContainsKey(i1) ? 0 : 1) +
                           (localMap.ContainsKey(i2) ? 0 : 1);

            if (triCount >= MaxTriangles || (localMap.Count + newVerts) > MaxVertices)
            {
                Flush(positions);
            }

            byte l0 = AddVert(i0, positions);
            byte l1 = AddVert(i1, positions);
            byte l2 = AddVert(i2, positions);
            microIndices.Add(l0);
            microIndices.Add(l1);
            microIndices.Add(l2);

            Vector3 p0 = positions[(int)i0];
            Vector3 p1 = positions[(int)i1];
            Vector3 p2 = positions[(int)i2];
            Vector3 faceN = Vector3.Cross(p1 - p0, p2 - p0);
            if (faceN.LengthSquared() > 1e-8f)
            {
                normalAccum += Vector3.Normalize(faceN);
            }

            triCount++;
        }

        Flush(positions);

        return new MeshletMesh
        {
            Meshlets = [.. meshlets],
            UniqueVertexIndices = [.. uniqueVertices],
            MicroIndices = [.. microIndices]
        };
    }
}
