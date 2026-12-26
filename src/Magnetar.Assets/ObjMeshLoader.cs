using System.Globalization;
using System.Numerics;

namespace Magnetar.Assets;

/// <summary>Decoded indexed triangle mesh produced by <see cref="ObjMeshLoader"/>.</summary>
public sealed record LoadedMesh(Vector3[] Positions, Vector3[] Normals, Vector2[] Uvs, uint[] Indices);

/// <summary>
/// Clean, zero-dependency Wavefront <c>.obj</c> mesh loader supporting positions, normals, UVs,
/// negative relative indices, and automatic triangle-fan triangulation for quads/n-gons.
/// </summary>
public static class ObjMeshLoader
{
    public static LoadedMesh Parse(string objText)
    {
        var rawPos = new List<Vector3>();
        var rawNorm = new List<Vector3>();
        var rawUv = new List<Vector2>();

        var outPos = new List<Vector3>();
        var outNorm = new List<Vector3>();
        var outUv = new List<Vector2>();
        var outIndices = new List<uint>();
        var vertexCache = new Dictionary<(int P, int T, int N), uint>();

        using var reader = new StringReader(objText);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed[0] == '#')
            {
                continue;
            }

            string[] parts = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            switch (parts[0])
            {
                case "v" when parts.Length >= 4:
                    rawPos.Add(new Vector3(ParseF(parts[1]), ParseF(parts[2]), ParseF(parts[3])));
                    break;
                case "vn" when parts.Length >= 4:
                    rawNorm.Add(Vector3.Normalize(new Vector3(ParseF(parts[1]), ParseF(parts[2]), ParseF(parts[3]))));
                    break;
                case "vt" when parts.Length >= 3:
                    rawUv.Add(new Vector2(ParseF(parts[1]), ParseF(parts[2])));
                    break;
                case "f" when parts.Length >= 4:
                    int polyCount = parts.Length - 1;
                    uint[] polyIndices = new uint[polyCount];
                    for (int i = 0; i < polyCount; i++)
                    {
                        (int pIdx, int tIdx, int nIdx) = ParseFaceVertex(parts[i + 1], rawPos.Count, rawUv.Count, rawNorm.Count);
                        if (!vertexCache.TryGetValue((pIdx, tIdx, nIdx), out uint vIdx))
                        {
                            vIdx = (uint)outPos.Count;
                            vertexCache[(pIdx, tIdx, nIdx)] = vIdx;
                            outPos.Add(rawPos[pIdx]);
                            outUv.Add(tIdx >= 0 ? rawUv[tIdx] : Vector2.Zero);
                            outNorm.Add(nIdx >= 0 ? rawNorm[nIdx] : Vector3.UnitY);
                        }
                        polyIndices[i] = vIdx;
                    }

                    // Triangle fan triangulation for quads and n-gons.
                    for (int i = 1; i + 1 < polyCount; i++)
                    {
                        outIndices.Add(polyIndices[0]);
                        outIndices.Add(polyIndices[i]);
                        outIndices.Add(polyIndices[i + 1]);
                    }
                    break;
            }
        }

        // Compute smooth face normals if file omitted `vn`.
        if (rawNorm.Count == 0 && outIndices.Count >= 3)
        {
            var accum = new Vector3[outPos.Count];
            for (int i = 0; i < outIndices.Count; i += 3)
            {
                uint a = outIndices[i], b = outIndices[i + 1], c = outIndices[i + 2];
                Vector3 n = Vector3.Cross(outPos[(int)b] - outPos[(int)a], outPos[(int)c] - outPos[(int)a]);
                accum[a] += n;
                accum[b] += n;
                accum[c] += n;
            }
            for (int i = 0; i < outNorm.Count; i++)
            {
                outNorm[i] = accum[i].LengthSquared() > 1e-8f ? Vector3.Normalize(accum[i]) : Vector3.UnitY;
            }
        }

        return new LoadedMesh([.. outPos], [.. outNorm], [.. outUv], [.. outIndices]);
    }

    public static LoadedMesh LoadFile(string path) => Parse(File.ReadAllText(path));

    private static float ParseF(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    private static (int P, int T, int N) ParseFaceVertex(string token, int posCount, int uvCount, int normCount)
    {
        string[] segs = token.Split('/');
        int p = ResolveIndex(int.Parse(segs[0], CultureInfo.InvariantCulture), posCount);
        int t = (segs.Length > 1 && segs[1].Length > 0) ? ResolveIndex(int.Parse(segs[1], CultureInfo.InvariantCulture), uvCount) : -1;
        int n = (segs.Length > 2 && segs[2].Length > 0) ? ResolveIndex(int.Parse(segs[2], CultureInfo.InvariantCulture), normCount) : -1;
        return (p, t, n);
    }

    private static int ResolveIndex(int objIndex, int count) =>
        objIndex > 0 ? objIndex - 1 : count + objIndex;
}
