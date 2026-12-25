using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Magnetar.Foundation;

/// <summary>A single timing sample recorded by <see cref="Profiler"/>.</summary>
public readonly struct ProfileSample
{
    public readonly string Name;
    public readonly long StartTicks;
    public readonly long EndTicks;
    public readonly int Depth;

    public ProfileSample(string name, long startTicks, long endTicks, int depth)
    {
        Name = name;
        StartTicks = startTicks;
        EndTicks = endTicks;
        Depth = depth;
    }

    public double DurationMilliseconds =>
        (EndTicks - StartTicks) * 1000.0 / Stopwatch.Frequency;
}

/// <summary>
/// Zero-allocation per-thread ring-buffer CPU profiler.
/// Feeds both the in-editor flamegraph and optional external profilers.
/// </summary>
public static class Profiler
{
    public const int RingCapacity = 4096;

    [ThreadStatic]
    private static ProfileSample[]? _samples;

    [ThreadStatic]
    private static int _writeIndex;

    [ThreadStatic]
    private static int _depth;

    [ThreadStatic]
    private static int _totalRecorded;

    /// <summary>Begins a scoped profiling zone. Dispose at scope exit (use <c>using var _ = Profiler.Scope(...);</c>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ProfilerScope Scope(string name)
    {
#if MAGNETAR_PROFILING
        EnsureThreadBuffer();
        int depth = _depth++;
        return new ProfilerScope(name, Stopwatch.GetTimestamp(), depth);
#else
        return default;
#endif
    }

    /// <summary>Copies recent samples recorded on the current thread into <paramref name="destination"/>.</summary>
    public static int CopyCurrentThreadSamples(Span<ProfileSample> destination)
    {
        if (_samples is null || _totalRecorded == 0)
        {
            return 0;
        }

        int available = Math.Min(_totalRecorded, RingCapacity);
        int toCopy = Math.Min(available, destination.Length);
        int start = (_writeIndex - toCopy + RingCapacity) % RingCapacity;

        for (int i = 0; i < toCopy; i++)
        {
            destination[i] = _samples[(start + i) % RingCapacity];
        }

        return toCopy;
    }

    /// <summary>Resets samples recorded on the current thread.</summary>
    public static void ResetCurrentThread()
    {
        _writeIndex = 0;
        _totalRecorded = 0;
        _depth = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Record(string name, long startTicks, int depth)
    {
        long endTicks = Stopwatch.GetTimestamp();
        ProfileSample[] buffer = _samples!;
        buffer[_writeIndex] = new ProfileSample(name, startTicks, endTicks, depth);
        _writeIndex = (_writeIndex + 1) & (RingCapacity - 1);
        _totalRecorded++;
        _depth--;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EnsureThreadBuffer()
    {
        _samples ??= new ProfileSample[RingCapacity];
    }

    /// <summary>Stack-only disposable profiling scope (zero heap allocation).</summary>
    public readonly ref struct ProfilerScope
    {
        private readonly string _name;
        private readonly long _startTicks;
        private readonly int _depth;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal ProfilerScope(string name, long startTicks, int depth)
        {
            _name = name;
            _startTicks = startTicks;
            _depth = depth;
        }

#pragma warning disable CA1822 // Dispose must remain instance method for `using` when MAGNETAR_PROFILING is disabled.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose()
        {
#if MAGNETAR_PROFILING
            Record(_name, _startTicks, _depth);
#endif
        }
#pragma warning restore CA1822
    }
}
