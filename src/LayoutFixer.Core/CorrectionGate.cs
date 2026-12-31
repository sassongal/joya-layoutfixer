using System.Diagnostics;

namespace LayoutFixer.Core;

/// A user key held back while a correction runs, with the time it was typed.
public readonly record struct HeldKey<TKey>(TKey Key, long TimeMs);

/// Held keys handed out in one piece. The receiver must send them, in order, followed by an end marker that carries
/// <see cref="Id"/>; when the hook reaches that marker it calls <see cref="CorrectionGate{TKey}.FinishRelease"/>.
/// <see cref="HardCap"/>: released because the hard cap expired. <see cref="AbandonedCorrections"/>: corrections were
/// still outstanding and their tokens are now stale (their jobs must not type anything).
public readonly record struct ReleaseBatch<TKey>(IReadOnlyList<HeldKey<TKey>> Keys, int Id, bool HardCap,
    bool AbandonedCorrections);

/// Holds the user's keys while corrections are queued or running, then replays them in their original order.
///
/// Protocol:
/// - <see cref="Begin"/> on the hook thread, before the correction job is posted.
/// - <see cref="TryHold"/> on the hook thread for every user key (not for replayed or own keys). True: block the key.
/// - <see cref="End"/> on the worker thread, exactly once per <see cref="Begin"/>, after the correction is done.
///   It replays held keys one at a time and waits until the hook has processed each (<c>replaysSeen</c> changes),
///   so a replayed key that starts a new correction stops the drain before the next key can overtake that correction.
/// - <see cref="FinishRelease"/> on the hook thread when it reaches the end marker of a release batch.
///
/// Invariant: while anything is outstanding (a correction, a queued key, a key being replayed, or a release whose end
/// marker the hook has not reached yet) every new key is queued. A key therefore never overtakes an earlier one.
///
/// Hard cap: a worker that makes no progress for <c>hardCapMs</c> must never freeze typing. Then the gate releases
/// everything held as one batch (from <see cref="TryHold"/> on the hook thread with the current key last, from
/// <see cref="ReleaseIfPastHardCap"/> on a timer when the user stopped typing, or from <see cref="End"/> when a
/// replay is never seen) and starts a new generation: tokens from older <see cref="Begin"/> calls go stale.
public sealed class CorrectionGate<TKey>
{
    private const int InHandWaitMs = 100;

    private readonly object _lock = new();
    private readonly Queue<HeldKey<TKey>> _queue = new();
    private readonly Action<TKey, long> _replay;
    private readonly Action<ReleaseBatch<TKey>> _release;
    private readonly Func<int> _replaysSeen;
    private readonly int _hardCapMs;
    private readonly Func<long> _clock;
    private readonly Action<Exception>? _onError;
    private int _corrections;
    private int _generation;
    private bool _releasing;
    private int _releaseId;
    private bool _inHand;       // End took a key from the queue and is replaying it
    private long _lastProgress; // gate closed, End called, a key replayed or a release started

    /// <paramref name="replay"/> sends one held key (with the time it was typed) so that the hook sees it as a replay.
    /// <paramref name="release"/> sends a batch and its end marker (see <see cref="ReleaseBatch{TKey}"/>).
    public CorrectionGate(Action<TKey, long> replay, Action<ReleaseBatch<TKey>> release, Func<int> replaysSeen,
        int hardCapMs = 2000, Func<long>? clock = null, Action<Exception>? onError = null)
    {
        _replay = replay;
        _release = release;
        _replaysSeen = replaysSeen;
        _hardCapMs = hardCapMs;
        _clock = clock ?? (() => Environment.TickCount64);
        _onError = onError;
    }

    /// Corrections queued or running.
    public int PendingCorrections
    {
        get { lock (_lock) return _corrections; }
    }

    public int HeldCount
    {
        get { lock (_lock) return _queue.Count; }
    }

    /// True while new keys would be held.
    public bool IsHolding
    {
        get { lock (_lock) return Holding; }
    }

    /// True between handing out a release batch and the hook reaching its end marker.
    public bool IsReleasing
    {
        get { lock (_lock) return _releasing; }
    }

    /// While holding: clock time of the last progress. Null while open.
    public long? HeldSinceMs
    {
        get { lock (_lock) return Holding ? _lastProgress : null; }
    }

    /// False once a forced release made the token stale: its job must not type anything.
    public bool IsCurrent(int token)
    {
        lock (_lock) return token == _generation;
    }

    private bool Holding => _corrections > 0 || _releasing || _inHand || _queue.Count > 0;

    /// Hook thread, before posting a correction or manual job. Pass the returned token to <see cref="End"/>.
    public int Begin()
    {
        lock (_lock)
        {
            if (!Holding) _lastProgress = _clock();
            _corrections++;
            return _generation;
        }
    }

    /// Hook thread. True: the key was taken and must be blocked. It is either queued, or, when the hard cap expired,
    /// released at once as the last key of a batch (on this thread, through the release callback).
    public bool TryHold(TKey key, long timeMs)
    {
        ReleaseBatch<TKey> batch;
        lock (_lock)
        {
            if (!Holding) return false;
            _queue.Enqueue(new HeldKey<TKey>(key, timeMs));
            long now = _clock();
            if (now - _lastProgress < _hardCapMs) return true;
            batch = TakeRelease(now, hardCap: true);
        }
        Deliver(batch, null);
        return true;
    }

    /// Hook thread, on reaching the end marker of release <paramref name="id"/>. Older markers are ignored. Keys queued
    /// meanwhile go out as the next batch (the gate stays releasing), unless a correction is outstanding: then its
    /// <see cref="End"/> replays them.
    public void FinishRelease(int id)
    {
        ReleaseBatch<TKey> batch;
        lock (_lock)
        {
            if (!_releasing || id != _releaseId) return;
            if (_corrections > 0 || _queue.Count == 0)
            {
                _releasing = false;
                _lastProgress = _clock();
                return;
            }
            batch = TakeRelease(_clock(), hardCap: false);
        }
        Deliver(batch, null);
    }

    /// Timer thread (neither the hook nor the worker): the idle case, when no key arrives to trigger the release in
    /// <see cref="TryHold"/>. If the gate has held without progress for the hard cap, releases and returns the number of
    /// keys released; otherwise -1.
    public int ReleaseIfPastHardCap()
    {
        ReleaseBatch<TKey> batch;
        lock (_lock)
        {
            long now = _clock();
            if (!Holding || now - _lastProgress < _hardCapMs) return -1;
            batch = TakeRelease(now, hardCap: true);
        }
        Deliver(batch, null);
        return batch.Keys.Count;
    }

    /// Releases everything held now (for example before a click goes through), makes all earlier tokens stale and
    /// delivers the batch on the calling thread, through <paramref name="deliver"/> if given, else the release callback.
    /// Returns the number of keys released, or -1 when nothing was held.
    public int ForceRelease(Action<ReleaseBatch<TKey>>? deliver = null)
    {
        ReleaseBatch<TKey> batch;
        lock (_lock)
        {
            if (!Holding) return -1;
            batch = TakeRelease(_clock(), hardCap: false);
        }
        Deliver(batch, deliver);
        return batch.Keys.Count;
    }

    /// Worker thread, once per <see cref="Begin"/>, with its token. Never throws because of a failing replay.
    /// A stale token (a forced release happened) does nothing.
    public void End(int token)
    {
        while (true)
        {
            HeldKey<TKey> item;
            lock (_lock)
            {
                if (token != _generation) return; // released by force, possibly in the middle of this drain
                _lastProgress = _clock();
                if (_corrections > 1 || _releasing || !_queue.TryDequeue(out item))
                {
                    _corrections--;
                    return;
                }
                _inHand = true;
            }

            int seen = _replaysSeen();
            bool sent;
            try
            {
                _replay(item.Key, item.TimeMs);
                sent = true;
            }
            catch (Exception ex)
            {
                Report(ex);
                sent = false;
            }
            finally
            {
                lock (_lock) _inHand = false;
            }
            if (sent && !WaitUntilSeen(seen, token)) return;
        }
    }

    /// Shutdown, after the hooks are gone: deliver everything still held and open the gate. No end marker is needed.
    public void Drain(Action<ReleaseBatch<TKey>>? deliver = null)
    {
        ReleaseBatch<TKey> batch;
        lock (_lock)
        {
            batch = TakeRelease(_clock(), hardCap: false);
            _releasing = false;
        }
        Deliver(batch, deliver);
    }

    private ReleaseBatch<TKey> TakeRelease(long now, bool hardCap)
    {
        var items = _queue.ToArray();
        _queue.Clear();
        bool abandoned = _corrections > 0;
        _corrections = 0;
        _generation++;
        _releasing = true;
        _releaseId = (_releaseId + 1) & 0xFFFF;
        _lastProgress = now;
        return new ReleaseBatch<TKey>(items, _releaseId, hardCap, abandoned);
    }

    private void Deliver(ReleaseBatch<TKey> batch, Action<ReleaseBatch<TKey>>? deliver)
    {
        // A key End took from the queue just before the release must be sent before the batch.
        long start = Stopwatch.GetTimestamp();
        var spinner = new SpinWait();
        while (Volatile.Read(ref _inHand) && Stopwatch.GetElapsedTime(start).TotalMilliseconds < InHandWaitMs)
            spinner.SpinOnce();
        try { (deliver ?? _release)(batch); }
        catch (Exception ex) { Report(ex); }
    }

    /// Waits until the hook has seen the replayed key. False: stop draining (the token went stale, or the hard cap
    /// passed without the hook seeing it and everything still held was released).
    private bool WaitUntilSeen(int seen, int token)
    {
        long start = Stopwatch.GetTimestamp();
        var spinner = new SpinWait();
        while (_replaysSeen() == seen)
        {
            double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (elapsed >= _hardCapMs)
            {
                ReleaseBatch<TKey> batch;
                lock (_lock)
                {
                    if (token != _generation) return false;
                    batch = TakeRelease(_clock(), hardCap: true);
                }
                Deliver(batch, null);
                return false;
            }
            if (elapsed < 20) spinner.SpinOnce(sleep1Threshold: -1);
            else
            {
                if (!IsCurrent(token)) return false;
                Thread.Sleep(1);
            }
        }
        return true;
    }

    private void Report(Exception ex)
    {
        try { _onError?.Invoke(ex); }
        catch (Exception)
        {
            // the error sink must not break the drain
        }
    }
}
