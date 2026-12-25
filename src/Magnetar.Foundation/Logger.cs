namespace Magnetar.Foundation;

public enum LogLevel
{
    Trace = 0,
    Debug = 1,
    Info = 2,
    Warn = 3,
    Error = 4,
    Fatal = 5
}

public interface ILogSink
{
    void Write(LogLevel level, string category, string message);
}

/// <summary>Simple thread-safe console sink used by default until editor/file sinks attach.</summary>
public sealed class ConsoleLogSink : ILogSink
{
    private readonly Lock _gate = new();

    public void Write(LogLevel level, string category, string message)
    {
        lock (_gate)
        {
            Console.WriteLine($"[{level}] [{category}] {message}");
        }
    }
}

/// <summary>Lightweight engine logger with pluggable sinks and minimum severity filtering.</summary>
public static class Logger
{
    private static ILogSink _sink = new ConsoleLogSink();
    private static LogLevel _minLevel =
#if MAGNETAR_DEBUG
        LogLevel.Debug;
#else
        LogLevel.Info;
#endif

    public static LogLevel MinLevel
    {
        get => _minLevel;
        set => _minLevel = value;
    }

    public static void SetSink(ILogSink sink)
    {
        ArgumentNullException.ThrowIfNull(sink);
        _sink = sink;
    }

    public static void Log(LogLevel level, string category, string message)
    {
        if (level < _minLevel)
        {
            return;
        }

        _sink.Write(level, category, message);
    }

    public static void Info(string category, string message) => Log(LogLevel.Info, category, message);
    public static void Warn(string category, string message) => Log(LogLevel.Warn, category, message);
    public static void Error(string category, string message) => Log(LogLevel.Error, category, message);
}
