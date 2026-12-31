using System.Collections.Concurrent;
using System.Text;

namespace LayoutFixer.App;

/// Timings, warnings and exceptions only. Never typed text: exceptions are logged by type and stack trace,
/// because their messages can carry text.
/// Callers only enqueue (safe on the hook thread); a background thread does rotation and file I/O.
/// When the queue is full, new lines are dropped.
internal static class Log
{
    private const int MaxQueuedLines = 1000;
    private const long MaxFileBytes = 1_000_000;

    private static readonly BlockingCollection<string> Lines = new(new ConcurrentQueue<string>(), MaxQueuedLines);
    private static readonly Lazy<Thread> Writer = new(StartWriter, LazyThreadSafetyMode.ExecutionAndPublication);
    private static int _pending;
    private static int _dropped;

    public static string FilePath { get; set; } = "";

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);

    public static void Error(Exception ex, string context)
    {
        try
        {
            var text = new StringBuilder(context);
            for (var e = ex; e is not null; e = e.InnerException)
            {
                text.Append(e == ex ? ": " : " <- inner: ")
                    .Append(e.GetType().FullName)
                    .Append(" (0x").Append(e.HResult.ToString("X8")).Append(')')
                    .Append(Environment.NewLine).Append(e.StackTrace);
            }
            Write("ERROR", text.ToString());
        }
        catch (Exception)
        {
            // logging must never break typing
        }
    }

    /// Waits up to <paramref name="timeoutMs"/> for queued lines to reach the file. For shutdown.
    public static void Flush(int timeoutMs = 500)
    {
        try
        {
            var deadline = Environment.TickCount64 + timeoutMs;
            while (Volatile.Read(ref _pending) > 0 && Environment.TickCount64 < deadline) Thread.Sleep(10);
        }
        catch (Exception)
        {
            // never throws
        }
    }

    private static void Write(string level, string message)
    {
        try
        {
            if (FilePath.Length == 0) return;
            _ = Writer.Value;
            Interlocked.Increment(ref _pending);
            if (!Lines.TryAdd($"{DateTime.Now:O} {level} {message}"))
            {
                Interlocked.Decrement(ref _pending);
                Interlocked.Increment(ref _dropped);
            }
        }
        catch (Exception)
        {
            // logging must never break typing
        }
    }

    private static Thread StartWriter()
    {
        var thread = new Thread(WriterLoop) { IsBackground = true, Name = "LayoutFixer log", Priority = ThreadPriority.BelowNormal };
        thread.Start();
        return thread;
    }

    private static void WriterLoop()
    {
        var batch = new StringBuilder();
        while (true)
        {
            int count = 0;
            try
            {
                string line = Lines.Take();
                batch.Clear().Append(line).Append(Environment.NewLine);
                count = 1;
                while (count < 200 && Lines.TryTake(out var more))
                {
                    batch.Append(more).Append(Environment.NewLine);
                    count++;
                }
                int dropped = Interlocked.Exchange(ref _dropped, 0);
                if (dropped > 0) batch.Append($"{DateTime.Now:O} WARN log queue full; {dropped} lines dropped{Environment.NewLine}");
                Append(batch.ToString());
            }
            catch (Exception)
            {
                // file locked, disk full, ...: lose this batch, keep the thread alive
                Thread.Sleep(100);
            }
            finally
            {
                Interlocked.Add(ref _pending, -count);
            }
        }
    }

    private static void Append(string text)
    {
        string path = FilePath;
        if (path.Length == 0) return;
        var file = new FileInfo(path);
        if (file.Exists && file.Length > MaxFileBytes) File.Move(path, path + ".old", overwrite: true);
        File.AppendAllText(path, text);
    }
}
