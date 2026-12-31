namespace LayoutFixer.Core;

public sealed record FixRecord(DateTime At, string Before, string After);

/// What the app did since it started, for its window. The words stay in memory only and are never written to disk.
public sealed class Activity
{
    private const int Kept = 30;
    private readonly object _lock = new();
    private readonly LinkedList<FixRecord> _recent = new();

    public int Fixes { get; private set; }
    public int Undone { get; private set; }

    /// <paramref name="before"/> null: count the fix but do not keep its words (terminals and editors, unconfirmed fields).
    public void AddFix(string? before, string after)
    {
        lock (_lock)
        {
            Fixes++;
            if (string.IsNullOrEmpty(before)) return;
            _recent.AddFirst(new FixRecord(DateTime.Now, before, after));
            if (_recent.Count > Kept) _recent.RemoveLast();
        }
    }

    public void AddUndo()
    {
        lock (_lock) Undone++;
    }

    public IReadOnlyList<FixRecord> Recent()
    {
        lock (_lock) return _recent.ToArray();
    }
}
