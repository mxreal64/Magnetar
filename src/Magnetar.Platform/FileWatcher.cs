using Magnetar.Foundation;

namespace Magnetar.Platform;

/// <summary>
/// Debounced file watcher used for live shader, asset, and gameplay hot-reload.
/// </summary>
public sealed class FileWatcher : IDisposable
{
    private readonly FileSystemWatcher _watcher;
    private readonly Action<string> _onChanged;
    private readonly Dictionary<string, long> _lastEventTicks = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private readonly long _debounceTicks;

    public FileWatcher(string directoryPath, string filter, Action<string> onChanged, int debounceMs = 150)
    {
        ArgumentNullException.ThrowIfNull(onChanged);
        _onChanged = onChanged;
        _debounceTicks = TimeSpan.FromMilliseconds(debounceMs).Ticks;

        _watcher = new FileSystemWatcher(directoryPath, filter)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size
        };
        _watcher.Changed += HandleEvent;
        _watcher.Created += HandleEvent;
        _watcher.Renamed += HandleEvent;
        _watcher.EnableRaisingEvents = true;
    }

    private void HandleEvent(object sender, FileSystemEventArgs e)
    {
        long now = Environment.TickCount64 * TimeSpan.TicksPerMillisecond;
        lock (_gate)
        {
            if (_lastEventTicks.TryGetValue(e.FullPath, out long last) && (now - last) < _debounceTicks)
            {
                return;
            }

            _lastEventTicks[e.FullPath] = now;
        }

        try
        {
            _onChanged(e.FullPath);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Error("FileWatcher", $"Callback failed for '{e.FullPath}': {ex.Message}");
        }
    }

    public void Dispose()
    {
        _watcher.EnableRaisingEvents = false;
        _watcher.Dispose();
    }
}
