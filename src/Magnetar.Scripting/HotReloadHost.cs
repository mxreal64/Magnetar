using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Magnetar.Foundation;
using Magnetar.Serialization;

namespace Magnetar.Scripting;

/// <summary>
/// Magnetar's signature CoreCLR JIT live hot-reload host.
/// Loads gameplay assemblies into collectible <see cref="AssemblyLoadContext"/> instances
/// from memory bytes (never locking DLL files on disk), snapshots module state across
/// reloads, and tracks <see cref="WeakReference"/> unload verification to catch leaks.
/// </summary>
public sealed class HotReloadHost
{
    private sealed class CollectiblePluginContext(string name) : AssemblyLoadContext(name, isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName assemblyName) => null;
    }

    private readonly IScriptContext _context;
    private CollectiblePluginContext? _currentAlc;
    private IGameModule? _currentModule;
    private WeakReference? _previousAlcWeakRef;

    public int ReloadCount { get; private set; }
    public string? ActiveModuleName => _currentModule?.Name;
    public WeakReference? PreviousLoadContextWeakRef => _previousAlcWeakRef;

    public HotReloadHost(IScriptContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    /// <summary>Loads or hot-reloads a gameplay assembly from raw bytes (zero disk locking).</summary>
    public void LoadOrReloadFromBytes(ReadOnlySpan<byte> assemblyBytes, string moduleTypeName)
    {
        // Load the new module first, so a bad build leaves the old one running.
        var (alc, module) = LoadModule(assemblyBytes, moduleTypeName);

        var snapshot = new BinaryWriterBuffer();
        bool hasSnapshot = false;

        if (_currentModule is not null)
        {
            _currentModule.OnSaveState(snapshot);
            hasSnapshot = true;
            _currentModule.OnUnload(_context);
        }

        if (_currentAlc is not null)
        {
            _previousAlcWeakRef = new WeakReference(_currentAlc, trackResurrection: true);
            _currentModule = null;
            _currentAlc.Unload();
            _currentAlc = null;
        }

        Activate(alc, module, hasSnapshot ? snapshot.WrittenSpan : ReadOnlySpan<byte>.Empty, hasSnapshot);
        ReloadCount++;
    }

    /// <summary>Loads or hot-reloads a gameplay assembly file from disk via in-memory copy.</summary>
    public void LoadOrReloadFromFile(string dllPath, string moduleTypeName)
    {
        byte[] bytes = File.ReadAllBytes(dllPath);
        LoadOrReloadFromBytes(bytes, moduleTypeName);
    }

    /// <summary>Unloads the currently active gameplay module and clears all strong references.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Unload()
    {
        if (_currentModule is not null)
        {
            _currentModule.OnUnload(_context);
            _currentModule = null;
        }

        if (_currentAlc is not null)
        {
            _previousAlcWeakRef = new WeakReference(_currentAlc, trackResurrection: true);
            _currentAlc.Unload();
            _currentAlc = null;
        }
    }

    /// <summary>
    /// Diagnostic helper (for tests/Debug mode) that forces GC to verify the previous
    /// collectible <see cref="AssemblyLoadContext"/> was fully collected without leaks.
    /// </summary>
    public bool VerifyPreviousUnloaded(int maxAttempts = 10)
    {
        if (_previousAlcWeakRef is null)
        {
            return true;
        }

        for (int i = 0; i < maxAttempts && _previousAlcWeakRef.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        return !_previousAlcWeakRef.IsAlive;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private (CollectiblePluginContext Alc, IGameModule Module) LoadModule(
        ReadOnlySpan<byte> assemblyBytes,
        string moduleTypeName)
    {
        var alc = new CollectiblePluginContext($"Magnetar.GameModule.{ReloadCount + 1}");
        try
        {
            using var stream = new MemoryStream(assemblyBytes.ToArray());
            Assembly asm = alc.LoadFromStream(stream);

            Type? type = asm.GetType(moduleTypeName, throwOnError: true);
            if (type is null || !typeof(IGameModule).IsAssignableFrom(type))
            {
                throw new InvalidOperationException($"Type '{moduleTypeName}' does not implement IGameModule.");
            }

            var module = (IGameModule)(Activator.CreateInstance(type)
                ?? throw new InvalidOperationException($"Failed to instantiate '{moduleTypeName}'."));
            return (alc, module);
        }
        catch
        {
            alc.Unload();
            throw;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Activate(
        CollectiblePluginContext alc,
        IGameModule module,
        ReadOnlySpan<byte> snapshotBytes,
        bool restoreState)
    {
        _currentAlc = alc;
        _currentModule = module;
        _currentModule.OnLoad(_context);

        if (restoreState)
        {
            var reader = new BinaryReaderSpan(snapshotBytes);
            _currentModule.OnRestoreState(reader);
        }

        Logger.Info("HotReload", $"Loaded module '{module.Name}' (reload #{ReloadCount + 1}).");
    }
}
