using System.Buffers.Binary;
using System.Text;

namespace Magnetar.Assets;

/// <summary>
/// Simple, fast binary <c>.pak</c> archive writer &amp; reader (<c>MAGPAK01</c>).
/// Supports deterministic bundling for shipped games while sharing the same VFS API as loose folders.
/// </summary>
public sealed class PakArchive
{
    private const uint Magic0 = 0x5047414Du; // "MAGP"
    private const uint Magic1 = 0x31304B41u; // "AK01"

    private readonly Dictionary<string, byte[]> _entries = new(StringComparer.OrdinalIgnoreCase);

    public int EntryCount => _entries.Count;
    public IEnumerable<string> Keys => _entries.Keys;

    public void Add(string virtualPath, ReadOnlySpan<byte> data)
    {
        string normalized = NormalizePath(virtualPath);
        _entries[normalized] = data.ToArray();
    }

    public bool Contains(string virtualPath) => _entries.ContainsKey(NormalizePath(virtualPath));

    public bool TryReadAllBytes(string virtualPath, out byte[] data) =>
        _entries.TryGetValue(NormalizePath(virtualPath), out data!);

    public byte[] ToBytes()
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);

        bw.Write(Magic0);
        bw.Write(Magic1);
        bw.Write(_entries.Count);

        // Deterministic ordering by virtual path.
        foreach (string key in _entries.Keys.OrderBy(static k => k, StringComparer.Ordinal))
        {
            byte[] keyBytes = Encoding.UTF8.GetBytes(key);
            byte[] payload = _entries[key];
            bw.Write(keyBytes.Length);
            bw.Write(keyBytes);
            bw.Write(payload.Length);
            bw.Write(Fnv1a64(payload));
            bw.Write(payload);
        }

        bw.Flush();
        return ms.ToArray();
    }

    public static PakArchive FromBytes(ReadOnlySpan<byte> bytes)
    {
        var archive = new PakArchive();
        int offset = 0;

        uint m0 = BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]); offset += 4;
        uint m1 = BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]); offset += 4;
        if (m0 != Magic0 || m1 != Magic1)
        {
            throw new InvalidDataException("Invalid Magnetar .pak archive magic header.");
        }

        int count = BinaryPrimitives.ReadInt32LittleEndian(bytes[offset..]); offset += 4;
        for (int i = 0; i < count; i++)
        {
            int keyLen = BinaryPrimitives.ReadInt32LittleEndian(bytes[offset..]); offset += 4;
            string key = Encoding.UTF8.GetString(bytes.Slice(offset, keyLen)); offset += keyLen;
            int dataLen = BinaryPrimitives.ReadInt32LittleEndian(bytes[offset..]); offset += 4;
            ulong expectedHash = BinaryPrimitives.ReadUInt64LittleEndian(bytes[offset..]); offset += 8;
            ReadOnlySpan<byte> payload = bytes.Slice(offset, dataLen); offset += dataLen;

            ulong actualHash = Fnv1a64(payload);
            if (actualHash != expectedHash)
            {
                throw new InvalidDataException($"Checksum mismatch in .pak entry '{key}'.");
            }

            archive._entries[key] = payload.ToArray();
        }

        return archive;
    }

    public static string NormalizePath(string path) =>
        path.Replace('\\', '/').TrimStart('/');

    private static ulong Fnv1a64(ReadOnlySpan<byte> data)
    {
        const ulong offsetBasis = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;
        ulong hash = offsetBasis;
        for (int i = 0; i < data.Length; i++)
        {
            hash ^= data[i];
            hash *= prime;
        }
        return hash;
    }
}
