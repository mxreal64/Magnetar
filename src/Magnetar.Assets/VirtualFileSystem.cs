namespace Magnetar.Assets;

/// <summary>
/// Layered Virtual File System mounting loose workspace directories (dev)
/// and binary <see cref="PakArchive"/> bundles (ship) behind one unified API.
/// Higher-priority mounts override lower-priority mounts (ideal for mods/patches).
/// </summary>
public sealed class VirtualFileSystem
{
    private interface IVfsMount
    {
        int Priority { get; }
        bool Exists(string virtualPath);
        byte[] ReadAllBytes(string virtualPath);
    }

    private sealed class DirectoryMount(string rootPath, int priority) : IVfsMount
    {
        public int Priority => priority;
        private string Resolve(string vpath)
        {
            string full = Path.GetFullPath(Path.Combine(rootPath, vpath.Replace('/', Path.DirectorySeparatorChar)));
            string prefix = Path.EndsInDirectorySeparator(rootPath) ? rootPath : rootPath + Path.DirectorySeparatorChar;
            return full.StartsWith(prefix, StringComparison.Ordinal)
                ? full
                : throw new UnauthorizedAccessException($"Asset path '{vpath}' escapes the mounted directory.");
        }

        public bool Exists(string virtualPath) => File.Exists(Resolve(virtualPath));
        public byte[] ReadAllBytes(string virtualPath) => File.ReadAllBytes(Resolve(virtualPath));
    }

    private sealed class PakMount(PakArchive archive, int priority) : IVfsMount
    {
        public int Priority => priority;
        public bool Exists(string virtualPath) => archive.Contains(virtualPath);
        public byte[] ReadAllBytes(string virtualPath) =>
            archive.TryReadAllBytes(virtualPath, out byte[] data)
                ? data
                : throw new FileNotFoundException($"Asset '{virtualPath}' not found in .pak mount.");
    }

    private readonly List<IVfsMount> _mounts = [];

    public void MountDirectory(string rootPath, int priority = 0)
    {
        _mounts.Add(new DirectoryMount(Path.GetFullPath(rootPath), priority));
        _mounts.Sort(static (a, b) => b.Priority.CompareTo(a.Priority));
    }

    public void MountPak(PakArchive archive, int priority = 0)
    {
        ArgumentNullException.ThrowIfNull(archive);
        _mounts.Add(new PakMount(archive, priority));
        _mounts.Sort(static (a, b) => b.Priority.CompareTo(a.Priority));
    }

    public bool Exists(string virtualPath)
    {
        string normalized = PakArchive.NormalizePath(virtualPath);
        for (int i = 0; i < _mounts.Count; i++)
        {
            if (_mounts[i].Exists(normalized))
            {
                return true;
            }
        }
        return false;
    }

    public byte[] ReadAllBytes(string virtualPath)
    {
        string normalized = PakArchive.NormalizePath(virtualPath);
        for (int i = 0; i < _mounts.Count; i++)
        {
            if (_mounts[i].Exists(normalized))
            {
                return _mounts[i].ReadAllBytes(normalized);
            }
        }
        throw new FileNotFoundException($"Virtual asset path not found: '{normalized}'.");
    }
}
