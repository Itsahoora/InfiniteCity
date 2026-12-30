using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Godot;
using InfiniteCity.Gen;

namespace InfiniteCity.Stream;

/// <summary>
/// Background chunk generation scheduler.
/// - Priority queue (nearest + direction-of-travel first)
/// - Job cancellation (stale requests never produce applied results)
/// - Immutable results delivered to a thread-safe queue for main-thread pickup
/// - Clean worker shutdown
/// No SceneTree access ever happens on worker threads.
/// </summary>
public sealed class ChunkScheduler : IDisposable
{
    private sealed class Job
    {
        public long Cx, Cz;
        public int Lod;          // immutable once claimed by a worker
        public double Priority;
        public bool Canceled;
        public bool Running;
        public bool InReady;
    }

    private readonly WorldStructure _structure;
    private readonly WorldMaps _maps;
    private readonly Thread[] _workers;
    private readonly object _lock = new();
    private readonly Dictionary<long, Job> _jobs = new(512);
    private readonly Dictionary<long, ChunkRequest> _desired = new(512);
    private readonly List<Job> _ready = new(512);
    private readonly ConcurrentQueue<ChunkResult> _completed = new();
    private bool _shutdown;

    // stats (interlocked where cross-thread)
    private int _activeCount;
    public int QueuedCount { get { lock (_lock) { int n = 0; foreach (var j in _ready) if (!j.Canceled) n++; return n; } } }
    public int JobCount { get { lock (_lock) { return _jobs.Count; } } }
    public int CompletedCount;
    public int CanceledCount;
    public int FailedCount;
    private double _genMsAvg = 3.0;
    public double GenMsAvg => _genMsAvg;

    public ChunkScheduler(WorldStructure structure, WorldMaps maps, int workerCount)
    {
        _structure = structure;
        _maps = maps;
        workerCount = Math.Clamp(workerCount, 1, 8);
        _workers = new Thread[workerCount];
        for (int i = 0; i < workerCount; i++)
        {
            _workers[i] = new Thread(WorkerLoop)
            {
                Name = $"IC-Gen-{i}",
                IsBackground = false // explicit shutdown required (we join on dispose)
            };
            _workers[i].Start();
        }
    }

    private static long Key(long cx, long cz) => (cx << 32) ^ (cz & 0xFFFFFFFFL);

    /// <summary>
    /// Set the exact set of wanted chunks (with priorities). Jobs not in the set are
    /// canceled; pending new entries are enqueued. Called from the main thread.
    /// </summary>
    public void SetDesired(List<ChunkRequest> requests)
    {
        lock (_lock)
        {
            _desired.Clear();
            foreach (var req in requests) _desired[Key(req.Cx, req.Cz)] = req;

            // Cancel everything no longer wanted.
            var drop = new List<long>();
            foreach (var kv in _jobs)
            {
                if (_desired.ContainsKey(kv.Key)) continue;
                if (!kv.Value.Running)
                {
                    if (kv.Value.InReady) _ready.Remove(kv.Value);
                    drop.Add(kv.Key);
                }
                else
                {
                    kv.Value.Canceled = true; // running: result will be dropped on completion
                }
            }
            foreach (long k in drop) _jobs.Remove(k);

            foreach (var req in requests)
            {
                long key = Key(req.Cx, req.Cz);
                if (_jobs.TryGetValue(key, out Job job))
                {
                    if (job.Running)
                    {
                        // A running job whose generation LOD still matches the request can
                        // be revived (e.g. canceled by a brief camera move and then wanted
                        // again); otherwise its result is stale and will be re-queued on
                        // completion at the currently desired LOD.
                        job.Canceled = job.Lod != req.Lod;
                        job.Priority = req.Priority;
                    }
                    else
                    {
                        if (job.Lod != req.Lod && job.InReady)
                        {
                            _ready.Remove(job);
                            job.InReady = false;
                        }
                        if (!job.InReady)
                        {
                            job.Lod = req.Lod;
                            _ready.Add(job);
                            job.InReady = true;
                        }
                        job.Canceled = false;
                        job.Priority = req.Priority;
                    }
                    continue;
                }
                var nj = new Job { Cx = req.Cx, Cz = req.Cz, Lod = req.Lod, Priority = req.Priority, InReady = true };
                _jobs[key] = nj;
                _ready.Add(nj);
            }
            Monitor.PulseAll(_lock);
        }
    }

    public bool HasCompleted => !_completed.IsEmpty;

    /// <summary>Take one completed result (or null). Main thread only.</summary>
    public ChunkResult PollResult()
    {
        return _completed.TryDequeue(out ChunkResult r) ? r : null;
    }

    private void WorkerLoop()
    {
        while (true)
        {
            long cx = 0, cz = 0;
            int lod = 0;
            Job job = null;
            lock (_lock)
            {
                while (job == null)
                {
                    if (_shutdown) return;
                    // Linear scan for the highest priority ready job (queue is small, <600).
                    Job best = null;
                    for (int i = 0; i < _ready.Count; i++)
                    {
                        var j = _ready[i];
                        if (!j.Canceled && (best == null || j.Priority > best.Priority)) best = j;
                    }
                    if (best != null)
                    {
                        _ready.Remove(best);
                        best.InReady = false;
                        best.Running = true;
                        job = best;
                        // Capture immutable job parameters so SetDesired can never mutate
                        // the values a worker is generating from.
                        cx = best.Cx; cz = best.Cz; lod = best.Lod;
                        break;
                    }
                    Monitor.Wait(_lock, 100);
                }
            }

            Interlocked.Increment(ref _activeCount);
            ChunkResult result = null;
            try
            {
                result = ChunkGen.Generate(_structure, _maps, cx, cz, lod);
            }
            catch (Exception e)
            {
                Interlocked.Increment(ref FailedCount);
                GD.PushError($"InfiniteCity: chunk gen failed ({cx},{cz}): {e}");
            }
            finally
            {
                Interlocked.Decrement(ref _activeCount);
            }

            lock (_lock)
            {
                long key = Key(cx, cz);
                bool stale = job.Canceled;
                _jobs.Remove(key);
                if (result != null)
                {
                    if (stale)
                    {
                        Interlocked.Increment(ref CanceledCount);
                    }
                    else
                    {
                        _completed.Enqueue(result);
                        Interlocked.Increment(ref CompletedCount);
                        _genMsAvg = _genMsAvg * 0.9 + result.GenMs * 0.1;
                    }
                }
                // If the desired LOD changed while this job was running, queue a
                // replacement so the chunk is never permanently missing.
                if (_desired.TryGetValue(key, out var want) && want.Lod != lod && !_jobs.ContainsKey(key))
                {
                    var nj = new Job { Cx = want.Cx, Cz = want.Cz, Lod = want.Lod, Priority = want.Priority, InReady = true };
                    _jobs[key] = nj;
                    _ready.Add(nj);
                }
                Monitor.PulseAll(_lock);
            }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _shutdown = true;
            foreach (var j in _jobs.Values) j.Canceled = true;
            _desired.Clear();
            _ready.Clear();
            Monitor.PulseAll(_lock);
        }
        foreach (var t in _workers)
        {
            if (t.IsAlive) t.Join(10000);
        }
    }
}

/// <summary>A wanted chunk request.</summary>
public readonly struct ChunkRequest
{
    public readonly long Cx, Cz;
    public readonly int Lod;
    public readonly double Priority;
    public ChunkRequest(long cx, long cz, int lod, double priority)
    { Cx = cx; Cz = cz; Lod = lod; Priority = priority; }
}
