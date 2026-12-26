using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Magnetar.Foundation;

/// <summary>Obfuscated token representing a batch of scheduled jobs.</summary>
public readonly record struct JobHandle(int CounterIndex, int Generation)
{
    public static readonly JobHandle Completed = new(-1, 0);
    public bool IsValid => CounterIndex >= 0;
}

/// <summary>
/// Fiberless, allocation-free job scheduler built around unmanaged function pointers
/// and pre-allocated atomic completion counters.
/// Calling threads assist with queued work while waiting, preventing thread-pool starvation.
/// </summary>
public sealed unsafe class JobScheduler : IDisposable
{
    private const int QueueCapacity = 4096;
    private const int CounterPoolSize = 512;

    private struct JobEntry
    {
        public delegate*<int, int, nint, void> Function;
        public int Start;
        public int End;
        public nint Context;
        public int CounterIndex;
        public int CounterGeneration;
    }

    private struct CounterSlot
    {
        public int Remaining;
        public int Generation;
        public int InUse;
    }

    private readonly JobEntry[] _queue = new JobEntry[QueueCapacity];
    private readonly CounterSlot[] _counters = new CounterSlot[CounterPoolSize];
    private readonly Exception?[] _errors = new Exception?[CounterPoolSize];
    private int _queueSpinLock;
    private readonly Semaphore _workAvailable = new(0, int.MaxValue);
    private readonly Thread[] _workers;

    private int _head;
    private int _tail;
    private int _count;
    private int _counterCursor;
    private volatile bool _shutdown;
    private bool _disposed;

    public JobScheduler(int workerCount = 0)
    {
        int resolved = workerCount > 0 ? workerCount : Math.Max(1, Environment.ProcessorCount - 1);
        WorkerCount = resolved;
        _workers = new Thread[resolved];

        for (int i = 0; i < resolved; i++)
        {
            var thread = new Thread(WorkerLoop)
            {
                Name = $"Magnetar.Worker.{i}",
                IsBackground = true,
                Priority = ThreadPriority.AboveNormal
            };
            _workers[i] = thread;
            thread.Start();
        }
    }

    /// <summary>Number of background worker threads (excludes the calling thread).</summary>
    public int WorkerCount { get; }

    /// <summary>Schedules a single range job across the scheduler.</summary>
    public JobHandle Schedule(int start, int end, nint context, delegate*<int, int, nint, void> function)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (function == null)
        {
            throw new ArgumentNullException(nameof(function));
        }

        if (end <= start)
        {
            return JobHandle.Completed;
        }

        JobHandle handle = RentCounter(1);
        Enqueue(new JobEntry
        {
            Function = function,
            Start = start,
            End = end,
            Context = context,
            CounterIndex = handle.CounterIndex,
            CounterGeneration = handle.Generation
        });
        _workAvailable.Release();
        return handle;
    }

    /// <summary>
    /// Schedules a parallel-for loop partitioned into chunks of <paramref name="batchSize"/>
    /// and returns a <see cref="JobHandle"/> to await completion.
    /// Zero heap allocations.
    /// </summary>
    public JobHandle ParallelFor(int count, int batchSize, nint context, delegate*<int, int, nint, void> function)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (function == null)
        {
            throw new ArgumentNullException(nameof(function));
        }

        if (count <= 0)
        {
            return JobHandle.Completed;
        }

        int resolvedBatch = Math.Max(1, batchSize);
        int jobCount = (count + resolvedBatch - 1) / resolvedBatch;
        JobHandle handle = RentCounter(jobCount);

        AcquireQueueLock();
        try
        {
            for (int start = 0; start < count; start += resolvedBatch)
            {
                int end = Math.Min(start + resolvedBatch, count);
                EnqueueLocked(new JobEntry
                {
                    Function = function,
                    Start = start,
                    End = end,
                    Context = context,
                    CounterIndex = handle.CounterIndex,
                    CounterGeneration = handle.Generation
                });
            }
        }
        finally
        {
            ReleaseQueueLock();
        }

        // Wake no more workers than there are batches.
        _workAvailable.Release(Math.Min(jobCount, WorkerCount));
        return handle;
    }

    /// <summary>Executes a parallel-for loop and blocks (helping run jobs) until all batches finish.</summary>
    public void ParallelForComplete(int count, int batchSize, nint context, delegate*<int, int, nint, void> function)
    {
        if (count <= 0)
        {
            return;
        }

        // Fast path: single batch runs directly inline on calling thread.
        if (count <= batchSize)
        {
            function(0, count, context);
            return;
        }

        JobHandle handle = ParallelFor(count, batchSize, context, function);
        Complete(handle);
    }

    /// <summary>Waits until <paramref name="handle"/> finishes, executing queued work inline meanwhile.</summary>
    /// <remarks>Rethrows the first exception thrown by the batch. Completing a stale handle does nothing.</remarks>
    public void Complete(JobHandle handle)
    {
        if (!handle.IsValid)
        {
            return;
        }

        ref CounterSlot counter = ref _counters[handle.CounterIndex];
        int spin = 0;

        while (Volatile.Read(ref counter.Generation) == handle.Generation &&
               Volatile.Read(ref counter.Remaining) > 0)
        {
            if (TryDequeue(out JobEntry entry))
            {
                ExecuteEntry(in entry);
                spin = 0;
            }
            else if (spin < 64)
            {
                Thread.SpinWait(1 << Math.Min(spin, 6));
                spin++;
            }
            else
            {
                Thread.Yield();
            }
        }

        // Only one caller may release a given generation back to the pool.
        if (Interlocked.CompareExchange(ref counter.Generation, handle.Generation + 1, handle.Generation) != handle.Generation)
        {
            return;
        }

        Exception? error = Interlocked.Exchange(ref _errors[handle.CounterIndex], null);
        Volatile.Write(ref counter.InUse, 0);
        if (error is not null)
        {
            ExceptionDispatchInfo.Throw(error);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ExecuteEntry(in JobEntry entry)
    {
        try
        {
            entry.Function(entry.Start, entry.End, entry.Context);
        }
#pragma warning disable CA1031 // A job failure must not kill a worker; Complete rethrows it.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Logger.Error("Jobs", $"Job failed: {ex}");
            Interlocked.CompareExchange(ref _errors[entry.CounterIndex], ex, null);
        }
        finally
        {
            Interlocked.Decrement(ref _counters[entry.CounterIndex].Remaining);
        }
    }

    private void WorkerLoop()
    {
        var spinner = new SpinWait();
        while (!_shutdown)
        {
            if (TryDequeue(out JobEntry entry))
            {
                ExecuteEntry(in entry);
                spinner.Reset();
            }
            else if (spinner.NextSpinWillYield)
            {
                _workAvailable.WaitOne();
                spinner.Reset();
            }
            else
            {
                spinner.SpinOnce();
            }
        }
    }

    private JobHandle RentCounter(int initialCount)
    {
        for (int attempt = 0; attempt < CounterPoolSize * 2; attempt++)
        {
            int idx = (int)((uint)Interlocked.Increment(ref _counterCursor) % CounterPoolSize);
            if (Interlocked.CompareExchange(ref _counters[idx].InUse, 1, 0) == 0)
            {
                Volatile.Write(ref _counters[idx].Remaining, initialCount);
                return new JobHandle(idx, Volatile.Read(ref _counters[idx].Generation));
            }
        }

        throw new InvalidOperationException("JobScheduler counter pool exhausted. Complete pending JobHandles first.");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AcquireQueueLock()
    {
        while (Interlocked.CompareExchange(ref _queueSpinLock, 1, 0) != 0)
        {
            Thread.SpinWait(4);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ReleaseQueueLock() => Volatile.Write(ref _queueSpinLock, 0);

    private void Enqueue(in JobEntry entry)
    {
        AcquireQueueLock();
        try
        {
            EnqueueLocked(in entry);
        }
        finally
        {
            ReleaseQueueLock();
        }
    }

    private void EnqueueLocked(in JobEntry entry)
    {
        while (_count >= QueueCapacity)
        {
            ReleaseQueueLock();
            try
            {
                if (TryDequeue(out JobEntry work))
                {
                    ExecuteEntry(in work);
                }
                else
                {
                    Thread.Yield();
                }
            }
            finally
            {
                AcquireQueueLock();
            }
        }

        _queue[_tail] = entry;
        _tail = (_tail + 1) % QueueCapacity;
        _count++;
    }

    private bool TryDequeue(out JobEntry entry)
    {
        AcquireQueueLock();
        try
        {
            if (_count == 0)
            {
                entry = default;
                return false;
            }

            entry = _queue[_head];
            _head = (_head + 1) % QueueCapacity;
            _count--;
            return true;
        }
        finally
        {
            ReleaseQueueLock();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _shutdown = true;

        _workAvailable.Release(_workers.Length);

        foreach (Thread worker in _workers)
        {
            worker.Join();
        }

        _workAvailable.Dispose();
    }
}
