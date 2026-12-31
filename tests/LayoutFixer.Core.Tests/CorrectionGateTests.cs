using System.Collections.Concurrent;
using LayoutFixer.Core;

namespace LayoutFixer.Core.Tests;

public class CorrectionGateTests
{
    private long _now;
    private int _seen;
    private readonly List<int> _app = new();
    private readonly List<long> _replayedTimes = new();
    private readonly List<ReleaseBatch<int>> _batches = new();

    /// The fake replay delivers the key to "the app" and counts it as seen at once, like a hook that answered instantly.
    /// The fake release delivers the batch; the test plays the hook and reports its end marker with FinishRelease.
    private CorrectionGate<int> Gate(Action<int>? beforeReplay = null, int hardCapMs = 2000) =>
        new((key, time) =>
            {
                beforeReplay?.Invoke(key);
                _app.Add(key);
                _replayedTimes.Add(time);
                _seen++;
            },
            batch =>
            {
                _batches.Add(batch);
                foreach (var held in batch.Keys) _app.Add(held.Key);
            },
            () => _seen, hardCapMs, clock: () => _now);

    /// The hook reaches the end marker of the latest batch.
    private void FinishLatest(CorrectionGate<int> gate) => gate.FinishRelease(_batches[^1].Id);

    [Fact]
    public void Without_a_correction_keys_are_not_held()
    {
        var gate = Gate();
        Assert.False(gate.TryHold(1, 0));
        Assert.Equal(0, gate.HeldCount);
        Assert.False(gate.IsHolding);
        Assert.Null(gate.HeldSinceMs);
    }

    [Fact]
    public void Held_keys_are_replayed_in_order_with_their_times_when_the_correction_ends()
    {
        var gate = Gate();
        int token = gate.Begin();
        Assert.True(gate.TryHold(1, 10));
        Assert.True(gate.TryHold(2, 20));
        Assert.True(gate.TryHold(3, 30));
        Assert.Empty(_app);

        gate.End(token);

        Assert.Equal([1, 2, 3], _app);
        Assert.Equal([10L, 20L, 30L], _replayedTimes);
        Assert.Equal(0, gate.PendingCorrections);
        Assert.Equal(0, gate.HeldCount);
        Assert.False(gate.TryHold(4, 40));
    }

    [Fact]
    public void A_replay_that_throws_does_not_lose_the_other_keys_or_leave_the_gate_closed()
    {
        var errors = new List<Exception>();
        var gate = new CorrectionGate<int>((key, _) =>
            {
                if (key == 2) throw new InvalidOperationException("blocked");
                _app.Add(key);
                _seen++;
            },
            _ => { }, () => _seen, clock: () => _now, onError: errors.Add);
        int token = gate.Begin();
        gate.TryHold(1, 0);
        gate.TryHold(2, 0);
        gate.TryHold(3, 0);

        gate.End(token);

        Assert.Equal([1, 3], _app);
        Assert.Single(errors);
        Assert.Equal(0, gate.PendingCorrections);

        token = gate.Begin();
        Assert.True(gate.TryHold(4, 0));
        gate.End(token);
        Assert.Equal([1, 3, 4], _app);
        Assert.Equal(0, gate.PendingCorrections);
    }

    [Fact]
    public void A_replayed_key_that_starts_a_new_correction_keeps_the_rest_held_until_that_one_ends()
    {
        CorrectionGate<int>? gate = null;
        int second = -1;
        gate = Gate(beforeReplay: key =>
        {
            if (key == 2) second = gate!.Begin(); // the hook decided a correction while processing replayed key 2
        });
        int first = gate.Begin();
        gate.TryHold(1, 0);
        gate.TryHold(2, 0);
        gate.TryHold(3, 0);
        gate.TryHold(4, 0);

        gate.End(first);

        Assert.Equal([1, 2], _app);
        Assert.Equal(1, gate.PendingCorrections);
        Assert.Equal(2, gate.HeldCount);
        Assert.True(gate.TryHold(5, 0)); // still closed: new keys queue behind 3 and 4

        gate.End(second);

        Assert.Equal([1, 2, 3, 4, 5], _app);
        Assert.Equal(0, gate.PendingCorrections);
        Assert.Equal(0, gate.HeldCount);
    }

    [Fact]
    public void A_key_is_held_for_as_long_as_a_correction_is_outstanding_even_with_an_empty_queue()
    {
        var gate = Gate();
        gate.Begin();
        _now = 1500; // the old soft limit let this key overtake the blocked key the job still owes
        Assert.True(gate.TryHold(1, _now));
    }

    [Fact]
    public void At_the_hard_cap_the_hook_releases_inline_with_the_current_key_last_and_nothing_overtakes()
    {
        var gate = Gate(hardCapMs: 2000);
        int stuck = gate.Begin();
        gate.TryHold(1, 0);
        gate.TryHold(2, 0);
        gate.TryHold(3, 0);

        _now = 2000;
        Assert.True(gate.TryHold(4, _now)); // blocked: it goes out in the release batch, after 1–3

        var batch = Assert.Single(_batches);
        Assert.Equal([1, 2, 3, 4], batch.Keys.Select(k => k.Key));
        Assert.True(batch.HardCap);
        Assert.True(batch.AbandonedCorrections);
        Assert.Equal(0, gate.PendingCorrections);
        Assert.False(gate.IsCurrent(stuck));

        // Until the hook reaches the batch's end marker, new keys queue behind it.
        Assert.True(gate.IsReleasing);
        Assert.True(gate.TryHold(5, _now));
        FinishLatest(gate);
        Assert.Equal([5], _batches[^1].Keys.Select(k => k.Key));
        Assert.False(_batches[^1].HardCap);
        Assert.True(gate.IsReleasing);
        FinishLatest(gate);

        Assert.False(gate.IsHolding);
        Assert.False(gate.TryHold(6, _now));
        Assert.Equal([1, 2, 3, 4, 5], _app);

        gate.End(stuck); // the worker wakes up much later: no effect
        Assert.Equal(0, gate.PendingCorrections);
        Assert.Equal([1, 2, 3, 4, 5], _app);
    }

    [Fact]
    public void The_timer_releases_an_idle_stuck_gate_and_an_old_end_marker_is_ignored()
    {
        var gate = Gate(hardCapMs: 2000);
        int stuck = gate.Begin();
        gate.TryHold(1, 0);
        gate.TryHold(2, 0);
        Assert.Equal(0L, gate.HeldSinceMs);

        _now = 1999;
        Assert.Equal(-1, gate.ReleaseIfPastHardCap());
        _now = 2000;
        Assert.Equal(2, gate.ReleaseIfPastHardCap());
        Assert.Equal([1, 2], _app);

        int releaseId = _batches[^1].Id;
        gate.FinishRelease(releaseId + 1); // not the latest batch: ignored
        Assert.True(gate.IsReleasing);
        gate.FinishRelease(releaseId);
        Assert.False(gate.IsHolding);
        Assert.False(gate.IsCurrent(stuck));
        Assert.Equal(-1, gate.ReleaseIfPastHardCap());
    }

    [Fact]
    public void After_a_forced_release_new_corrections_work_and_a_stale_end_cannot_close_them_early()
    {
        var gate = Gate();
        int stuck = gate.Begin();
        gate.TryHold(1, 0);
        gate.ForceRelease();
        FinishLatest(gate);

        int fresh = gate.Begin();
        Assert.True(gate.IsCurrent(fresh));
        Assert.True(gate.TryHold(2, 0));
        gate.End(stuck); // stale: must not count as the end of the fresh correction
        Assert.Equal(1, gate.PendingCorrections);
        Assert.True(gate.TryHold(3, 0));

        gate.End(fresh);

        Assert.Equal([1, 2, 3], _app);
        Assert.Equal(0, gate.PendingCorrections);
    }

    [Fact]
    public void The_hard_cap_counts_from_the_last_progress_not_from_the_latest_begin()
    {
        var gate = Gate(hardCapMs: 2000);
        gate.Begin();
        gate.TryHold(1, 0);
        _now = 1500;
        gate.Begin(); // a second correction queued behind the stuck one is no progress
        _now = 2000;
        Assert.Equal(1, gate.ReleaseIfPastHardCap());
        Assert.Equal(0, gate.PendingCorrections);
    }

    [Fact]
    public void A_forced_release_can_use_its_own_delivery_for_example_to_append_a_click()
    {
        var gate = Gate();
        gate.Begin();
        gate.TryHold(1, 10);
        gate.TryHold(2, 20);
        ReleaseBatch<int>? custom = null;

        Assert.Equal(2, gate.ForceRelease(batch => custom = batch));

        Assert.Equal([new HeldKey<int>(1, 10), new HeldKey<int>(2, 20)], custom!.Value.Keys);
        Assert.False(custom.Value.HardCap);
        Assert.Empty(_app); // the custom delivery handled them
        Assert.True(gate.IsReleasing);
        gate.FinishRelease(custom.Value.Id);
        Assert.False(gate.IsHolding);
    }

    [Fact]
    public void An_end_during_a_release_leaves_the_queue_to_the_release()
    {
        var gate = Gate();
        int stuck = gate.Begin();
        gate.TryHold(1, 0);
        gate.ForceRelease();          // say, a click
        int fresh = gate.Begin();     // the replayed key that was in flight starts a correction
        gate.TryHold(2, 0);
        gate.End(fresh);              // done before the hook reached the end marker
        Assert.Equal(0, gate.PendingCorrections);
        Assert.Equal(1, gate.HeldCount);

        FinishLatest(gate);           // the hook reaches the end marker: key 2 goes out as the next batch
        FinishLatest(gate);

        Assert.Equal([1, 2], _app);
        Assert.False(gate.IsHolding);
        gate.End(stuck);
        Assert.Equal(0, gate.PendingCorrections);
    }

    [Fact]
    public void Keys_flowing_across_the_hard_cap_reach_the_app_in_the_order_typed()
    {
        // One key every 100 ms; the worker hangs on the first correction and never ends it.
        // The hook reaches each end marker just before the next physical key, as in the real input stream.
        int? pendingMarker = null;
        var delivered = new List<int>();
        var g = new CorrectionGate<int>((key, _) => { delivered.Add(key); _seen++; },
            batch =>
            {
                delivered.AddRange(batch.Keys.Select(k => k.Key));
                pendingMarker = batch.Id;
            },
            () => _seen, 2000, clock: () => _now);

        for (int key = 0; key < 60; key++)
        {
            _now += 100;
            if (pendingMarker is { } id)
            {
                pendingMarker = null;
                g.FinishRelease(id);
            }
            if (key == 3) g.Begin(); // never ended
            if (!g.TryHold(key, _now)) delivered.Add(key);
        }
        if (pendingMarker is { } last) g.FinishRelease(last);

        Assert.Equal(Enumerable.Range(0, 60), delivered);
        Assert.False(g.IsHolding);
    }

    [Fact]
    public void A_replay_that_the_hook_sees_late_stops_the_drain_until_it_is_seen()
    {
        var log = new ConcurrentQueue<string>();
        int seen = 0;
        var gate = new CorrectionGate<int>((key, _) =>
            {
                log.Enqueue($"replay {key}");
                Task.Delay(80).ContinueWith(_ =>
                {
                    log.Enqueue($"seen {key}");
                    Interlocked.Increment(ref seen);
                });
            },
            _ => { }, () => Volatile.Read(ref seen), hardCapMs: 5000);
        int token = gate.Begin();
        gate.TryHold(1, 0);
        gate.TryHold(2, 0);
        gate.TryHold(3, 0);

        gate.End(token);

        Assert.Equal(["replay 1", "seen 1", "replay 2", "seen 2", "replay 3", "seen 3"], log);
        Assert.Equal(0, gate.PendingCorrections);
    }

    [Fact]
    public void A_replay_that_is_never_seen_releases_the_rest_after_the_hard_cap()
    {
        var released = new List<ReleaseBatch<int>>();
        var gate = new CorrectionGate<int>((_, _) => { }, released.Add, () => 0, hardCapMs: 100);
        int token = gate.Begin();
        gate.TryHold(1, 0);
        gate.TryHold(2, 0);
        gate.TryHold(3, 0);

        gate.End(token); // replays 1, waits ~100 ms for the hook, then gives up

        var batch = Assert.Single(released);
        Assert.Equal([2, 3], batch.Keys.Select(k => k.Key));
        Assert.True(batch.HardCap);
        Assert.False(gate.IsCurrent(token));
    }

    [Fact]
    public void A_forced_release_in_the_middle_of_a_drain_waits_for_the_key_in_hand_and_stops_the_drain()
    {
        var app = new List<int>();
        var batches = new List<ReleaseBatch<int>>();
        int seen = 0;
        Thread? clicker = null;
        CorrectionGate<int>? gate = null;
        gate = new CorrectionGate<int>((key, _) =>
            {
                if (key == 2)
                {
                    // A click on the hook thread forces a release while key 2 is being sent.
                    clicker = new Thread(() => gate!.ForceRelease());
                    clicker.Start();
                    Thread.Sleep(30);
                }
                lock (app) app.Add(key);
                Interlocked.Increment(ref seen);
            },
            batch =>
            {
                lock (app)
                {
                    batches.Add(batch);
                    foreach (var held in batch.Keys) app.Add(held.Key);
                }
            },
            () => Volatile.Read(ref seen), clock: () => 0);
        int token = gate.Begin();
        gate.TryHold(1, 0);
        gate.TryHold(2, 0);
        gate.TryHold(3, 0);
        gate.TryHold(4, 0);

        gate.End(token);
        clicker!.Join();
        gate.FinishRelease(batches[^1].Id);

        Assert.Equal([1, 2, 3, 4], app);
        Assert.Equal([3, 4], batches[^1].Keys.Select(k => k.Key));
        Assert.Equal(0, gate.PendingCorrections);
        Assert.False(gate.IsHolding);
    }

    [Fact]
    public void Drain_delivers_everything_still_held_and_opens_the_gate()
    {
        var gate = Gate();
        gate.Begin();
        gate.Begin();
        gate.TryHold(1, 0);
        gate.TryHold(2, 0);

        gate.Drain();

        Assert.Equal([1, 2], _app);
        Assert.Equal(0, gate.PendingCorrections);
        Assert.False(gate.IsHolding);
        Assert.False(gate.TryHold(3, 0));
    }

    [Fact]
    public void Concurrent_corrections_never_lose_or_reorder_keys()
    {
        // At least this many keys, and more until some were held and some were not: a busy machine may run the threads one after the other.
        const int atLeast = 10_000;
        int keys = 0;
        bool typing = true;
        var limit = System.Diagnostics.Stopwatch.StartNew();
        var app = new List<int>();
        int seen = 0, passed = 0;
        var gate = new CorrectionGate<int>((key, _) =>
            {
                lock (app) app.Add(key);
                Interlocked.Increment(ref seen);
            },
            _ => throw new InvalidOperationException("no release expected"),
            () => Volatile.Read(ref seen), clock: () => 0);
        Exception? failure = null;
        using var start = new Barrier(2);

        var worker = new Thread(() =>
        {
            try
            {
                start.SignalAndWait();
                while (Volatile.Read(ref typing))
                {
                    int token = gate.Begin();
                    Thread.SpinWait(200);
                    gate.End(token);
                    Thread.SpinWait(200);
                }
            }
            catch (Exception ex) { failure = ex; }
        });
        var typist = new Thread(() =>
        {
            try
            {
                start.SignalAndWait();
                while (keys < atLeast || ((passed == 0 || passed == keys) && limit.Elapsed < TimeSpan.FromSeconds(30)))
                {
                    int key = keys++;
                    // The hook: a key that is not held reaches the app directly.
                    if (!gate.TryHold(key, 0))
                    {
                        lock (app) app.Add(key);
                        passed++;
                    }
                    Thread.SpinWait(40);
                }
            }
            catch (Exception ex) { failure = ex; }
            finally { Volatile.Write(ref typing, false); }
        });
        worker.Start();
        typist.Start();
        worker.Join();
        typist.Join();

        Assert.Null(failure);
        Assert.Equal(0, gate.PendingCorrections);
        Assert.Equal(0, gate.HeldCount);
        Assert.Equal(Enumerable.Range(0, keys), app);
        // Both paths were exercised (sanity check that the threads overlapped).
        Assert.InRange(passed, 1, keys - 1);
    }

    [Fact]
    public void Concurrent_corrections_and_forced_releases_never_lose_or_reorder_keys()
    {
        // Worker: Begin/End. Clicker: forced releases. Typist (the hook): reports end markers in stream order, then types.
        const int keys = 5_000;
        var app = new List<int>();
        var markers = new ConcurrentQueue<int>();
        int seen = 0;
        var gate = new CorrectionGate<int>((key, _) =>
            {
                lock (app) app.Add(key);
                Interlocked.Increment(ref seen);
            },
            batch =>
            {
                lock (app)
                {
                    foreach (var held in batch.Keys) app.Add(held.Key);
                    markers.Enqueue(batch.Id);
                }
            },
            () => Volatile.Read(ref seen), clock: () => 0);
        Exception? failure = null;
        bool typing = true;
        using var start = new Barrier(3);

        var worker = new Thread(() =>
        {
            try
            {
                start.SignalAndWait();
                for (int i = 0; i < 500; i++)
                {
                    int token = gate.Begin();
                    Thread.SpinWait(300);
                    gate.End(token);
                    Thread.SpinWait(300);
                }
            }
            catch (Exception ex) { failure = ex; }
        });
        var clicker = new Thread(() =>
        {
            try
            {
                start.SignalAndWait();
                while (Volatile.Read(ref typing))
                {
                    gate.ForceRelease();
                    Thread.SpinWait(5_000);
                }
            }
            catch (Exception ex) { failure = ex; }
        });
        var typist = new Thread(() =>
        {
            try
            {
                start.SignalAndWait();
                for (int key = 0; key < keys; key++)
                {
                    while (markers.TryDequeue(out int id)) gate.FinishRelease(id);
                    lock (app)
                    {
                        // Typing and delivery share the app's input order, so the pass-through append sits under the same lock.
                        if (!gate.TryHold(key, 0)) app.Add(key);
                    }
                    Thread.SpinWait(60);
                }
                Volatile.Write(ref typing, false);
            }
            catch (Exception ex) { failure = ex; }
        });
        worker.Start();
        clicker.Start();
        typist.Start();
        worker.Join();
        clicker.Join();
        typist.Join();
        for (int i = 0; i < 100 && gate.IsHolding; i++)
        {
            while (markers.TryDequeue(out int id)) gate.FinishRelease(id);
            if (gate.IsHolding && markers.IsEmpty) gate.ForceRelease();
        }

        Assert.Null(failure);
        Assert.False(gate.IsHolding);
        Assert.Equal(Enumerable.Range(0, keys), app);
    }
}
