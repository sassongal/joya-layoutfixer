using LayoutFixer.App.Native;

namespace LayoutFixer.App;

/// A clipboard operation on its own short-lived STA thread. The caller waits a limited time; a call that does not
/// finish is abandoned (background thread) and may still finish later, which <see cref="Finished"/> tells.
internal sealed class ClipboardCall<T>
{
    private Thread? _thread;
    private volatile bool _finished;
    private bool _succeeded;
    private T? _result;
    private uint _sequenceAfter;

    private ClipboardCall()
    {
    }

    public bool Finished => _finished;

    /// Finished without throwing.
    public bool Succeeded => _finished && _succeeded;

    public T? Result => _finished ? _result : default;

    /// Clipboard sequence number right after the operation (valid once <see cref="Finished"/>).
    public uint SequenceAfter => _sequenceAfter;

    public static ClipboardCall<T> Start(Func<T> work)
    {
        var call = new ClipboardCall<T>();
        var thread = new Thread(() =>
        {
            try
            {
                call._result = work();
                call._succeeded = true;
            }
            catch (Exception)
            {
                // ExternalException (clipboard busy) and friends: report failure
            }
            finally
            {
                call._sequenceAfter = Win32.GetClipboardSequenceNumber();
                call._finished = true; // volatile write: publishes the fields above
            }
        })
        { IsBackground = true, Name = "LayoutFixer clipboard" };
        thread.SetApartmentState(ApartmentState.STA);
        call._thread = thread;
        thread.Start();
        return call;
    }

    /// True when the call finished within <paramref name="timeoutMs"/>.
    public bool Wait(int timeoutMs) => _thread!.Join(timeoutMs);
}

/// Saves and restores the user's clipboard around a selection conversion.
/// Every clipboard access runs on a short-lived STA thread with a time limit, because another app can hold the
/// clipboard or render its data slowly (or hang): a stuck clipboard owner can never wedge the worker.
internal sealed class ClipboardBackup
{
    public enum RestoreResult
    {
        Restored,
        Skipped, // nothing to do: the backup is invalid or the clipboard changed since (the user copied something newer)
        Failed,  // could not open the clipboard in time; worth trying again
    }

    public const int WriteTimeoutMs = 300;

    private static readonly ClipboardBackup Invalid = new(false, null, 0);

    private readonly DataObject? _data;

    private ClipboardBackup(bool isValid, DataObject? data, uint sequence)
    {
        IsValid = isValid;
        _data = data;
        Sequence = sequence;
    }

    public bool IsValid { get; }

    /// Clipboard sequence number at capture time.
    public uint Sequence { get; }

    public static ClipboardBackup Capture(int timeoutMs = 150)
    {
        uint before = Win32.GetClipboardSequenceNumber();
        var call = ClipboardCall<DataObject?>.Start(Snapshot);
        if (!Completed(call, timeoutMs, "save")) return Invalid;
        uint after = Win32.GetClipboardSequenceNumber();
        return after == before ? new ClipboardBackup(true, call.Result, after) : Invalid; // changed while being copied
    }

    /// Puts the saved content back, unless the backup is invalid or the clipboard changed since
    /// <paramref name="expectedSequence"/> (the user copied something newer). Never throws.
    /// A restore that times out may still complete later; then the clipboard sequence changes and a retry is skipped.
    public RestoreResult Restore(uint expectedSequence, int timeoutMs = WriteTimeoutMs)
    {
        if (!IsValid) return RestoreResult.Skipped;
        if (Win32.GetClipboardSequenceNumber() != expectedSequence)
        {
            Log.Info("clipboard restore skipped: the clipboard changed since");
            return RestoreResult.Skipped;
        }
        var data = _data;
        var call = ClipboardCall<bool>.Start(() =>
        {
            if (Win32.GetClipboardSequenceNumber() != expectedSequence) return false; // checked again, just before writing
            if (data is null) Clipboard.Clear();
            else Clipboard.SetDataObject(data, copy: true, retryTimes: 5, retryDelay: 20);
            return true;
        });
        if (!Completed(call, timeoutMs, "restore")) return RestoreResult.Failed; // timed out or threw
        return call.Result ? RestoreResult.Restored : RestoreResult.Skipped;
    }

    /// The clipboard text, "" when it holds no text, null when it could not be read in time.
    public static string? ReadText(int timeoutMs = 150)
    {
        var call = ClipboardCall<string>.Start(() => Clipboard.ContainsText() ? Clipboard.GetText() : "");
        return Completed(call, timeoutMs, "read") && call.Succeeded ? call.Result : null;
    }

    /// Starts putting converted text on the clipboard, marked so that clipboard history, cloud clipboard and clipboard
    /// managers skip it. The caller waits on the returned call (see <see cref="WriteTimeoutMs"/>).
    public static ClipboardCall<bool> WriteText(string text) => ClipboardCall<bool>.Start(() =>
    {
        var data = new DataObject();
        data.SetText(text, TextDataFormat.UnicodeText);
        data.SetData("ExcludeClipboardContentFromMonitorProcessing", Dword(0));
        data.SetData("CanIncludeInClipboardHistory", Dword(0));
        data.SetData("CanUploadToCloudClipboard", Dword(0));
        Clipboard.SetDataObject(data, copy: true, retryTimes: 2, retryDelay: 20);
        return true;
    });

    private static MemoryStream Dword(int value) => new(BitConverter.GetBytes(value));

    private static DataObject? Snapshot()
    {
        var source = Clipboard.GetDataObject();
        if (source is null) return null;
        var copy = new DataObject();
        int copied = 0;
        foreach (var format in source.GetFormats(false))
        {
            try
            {
                var value = source.GetData(format, false);
                if (value is null) continue;
                copy.SetData(format, value);
                copied++;
            }
            catch (Exception)
            {
                // some formats cannot be copied; skip them
            }
        }
        return copied == 0 ? null : copy; // null: the clipboard was empty, restore clears it
    }

    private static bool Completed<T>(ClipboardCall<T> call, int timeoutMs, string what)
    {
        if (call.Wait(timeoutMs)) return call.Succeeded;
        Log.Warn($"clipboard {what} did not finish within {timeoutMs} ms");
        return false;
    }
}
