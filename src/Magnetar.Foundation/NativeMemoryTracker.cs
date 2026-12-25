using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Magnetar.Foundation;

/// <summary>
/// Tracks aligned unmanaged allocations performed by Magnetar subsystems.
/// In Debug builds, retains allocation metadata so leaks can be reported accurately on shutdown.
/// </summary>
public static unsafe class NativeMemoryTracker
{
    private static long _totalAllocatedBytes;
    private static long _activeAllocations;

#if MAGNETAR_DEBUG
    private readonly record struct AllocationRecord(nuint ByteCount, string Tag);
    private static readonly ConcurrentDictionary<nint, AllocationRecord> Records = new();
#endif

    /// <summary>Total currently live unmanaged bytes allocated through this tracker.</summary>
    public static long TotalAllocatedBytes => Volatile.Read(ref _totalAllocatedBytes);

    /// <summary>Total currently live unmanaged allocation blocks.</summary>
    public static long ActiveAllocations => Volatile.Read(ref _activeAllocations);

    /// <summary>Allocates aligned unmanaged memory and records it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void* AlignedAlloc(nuint byteCount, nuint alignment, string tag = "Unmanaged")
    {
        void* ptr = NativeMemory.AlignedAlloc(byteCount, alignment);
        Interlocked.Add(ref _totalAllocatedBytes, (long)byteCount);
        Interlocked.Increment(ref _activeAllocations);
#if MAGNETAR_DEBUG
        Records[(nint)ptr] = new AllocationRecord(byteCount, tag);
#endif
        return ptr;
    }

    /// <summary>Frees memory previously allocated with <see cref="AlignedAlloc"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void AlignedFree(void* ptr, nuint byteCount)
    {
        if (ptr == null)
        {
            return;
        }

#if MAGNETAR_DEBUG
        Records.TryRemove((nint)ptr, out _);
#endif
        NativeMemory.AlignedFree(ptr);
        Interlocked.Add(ref _totalAllocatedBytes, -(long)byteCount);
        Interlocked.Decrement(ref _activeAllocations);
    }

    /// <summary>Returns a summary of any currently leaked allocations (Debug builds list tags).</summary>
    public static string DumpActiveAllocations()
    {
#if MAGNETAR_DEBUG
        if (Records.IsEmpty)
        {
            return "No active unmanaged allocations.";
        }

        return string.Join(
            Environment.NewLine,
            Records.Select(kvp => $"Leak: 0x{kvp.Key:X} ({kvp.Value.ByteCount} bytes) [{kvp.Value.Tag}]"));
#else
        return $"Active allocations: {ActiveAllocations}, Total bytes: {TotalAllocatedBytes}";
#endif
    }
}
