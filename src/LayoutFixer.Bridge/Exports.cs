using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using LayoutFixer.Core;

namespace LayoutFixer.Bridge;

/// The C functions the Swift app calls; mac/Sources/CJoya/include/joyacore.h must match. An exception must never cross into
/// Swift, so every function catches and answers "nothing to do": the key then goes through unchanged.
internal static unsafe class Exports
{
    private static MacSession? _session;

    [UnmanagedCallersOnly(EntryPoint = "joya_start", CallConvs = [typeof(CallConvCdecl)])]
    private static int Start(byte* settingsFile)
    {
        try
        {
            _session = new MacSession(Marshal.PtrToStringUTF8((nint)settingsFile)!, Open);
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"joyacore: {ex.GetType().Name}: {ex.Message}"); // startup only, no typed text exists yet
            return 0;
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "joya_add_key", CallConvs = [typeof(CallConvCdecl)])]
    private static void AddKey(int hebrew, int keyCode, int modifiers, ushort ch) =>
        Do(s => s.AddKey(hebrew != 0 ? Lang.He : Lang.En, keyCode, (MacModifiers)modifiers, (char)ch));

    [UnmanagedCallersOnly(EntryPoint = "joya_char", CallConvs = [typeof(CallConvCdecl)])]
    private static ushort CharFor(int hebrew, int keyCode, int shift) =>
        Ask(s => s.CharFor(hebrew != 0 ? Lang.He : Lang.En, keyCode, shift != 0), '\0');

    [UnmanagedCallersOnly(EntryPoint = "joya_key", CallConvs = [typeof(CallConvCdecl)])]
    private static int Key(int keyCode, int isDown, int modifiers, int hebrew, int paused, long timeMs) =>
        (int)Ask(s => s.Key(keyCode, isDown != 0, (MacModifiers)modifiers, hebrew != 0 ? Lang.He : Lang.En, paused != 0, timeMs), MacAction.Pass);

    [UnmanagedCallersOnly(EntryPoint = "joya_manual", CallConvs = [typeof(CallConvCdecl)])]
    private static int Manual(long timeMs) => Ask(s => s.Manual(timeMs), false) ? 1 : 0;

    [UnmanagedCallersOnly(EntryPoint = "joya_convert", CallConvs = [typeof(CallConvCdecl)])]
    private static int Convert(char* text, int length)
    {
        string value = new(text, 0, length);
        return Ask(s => s.ConvertSelection(value), false) ? 1 : 0;
    }

    /// The pending edit: how many characters to delete, the layout to switch to, and the text (length returned).
    [UnmanagedCallersOnly(EntryPoint = "joya_edit", CallConvs = [typeof(CallConvCdecl)])]
    private static int Edit(int* backspaces, int* hebrew, char* text, int capacity)
    {
        if (_session?.Edit is not { } edit) return -1;
        *backspaces = edit.Backspaces;
        *hebrew = edit.SwitchTo == Lang.He ? 1 : 0;
        return Copy(edit.Text, text, capacity);
    }

    /// What was on screen before the pending edit, for the check that a terminal shows it.
    /// 1: Caps Lock is on by mistake and has to go off with the pending edit.
    [UnmanagedCallersOnly(EntryPoint = "joya_edit_caps_off", CallConvs = [typeof(CallConvCdecl)])]
    private static int EditCapsOff() => _session?.Edit is { CapsOff: true } ? 1 : 0;

    [UnmanagedCallersOnly(EntryPoint = "joya_edit_before", CallConvs = [typeof(CallConvCdecl)])]
    private static int EditBefore(char* text, int capacity) => Copy(_session?.Edit?.Before ?? "", text, capacity);

    [UnmanagedCallersOnly(EntryPoint = "joya_applied", CallConvs = [typeof(CallConvCdecl)])]
    private static void Applied() => Do(s => s.Applied());

    [UnmanagedCallersOnly(EntryPoint = "joya_declined", CallConvs = [typeof(CallConvCdecl)])]
    private static void Declined() => Do(s => s.Declined());

    [UnmanagedCallersOnly(EntryPoint = "joya_reset", CallConvs = [typeof(CallConvCdecl)])]
    private static void Reset() => Do(s => s.Reset());

    [UnmanagedCallersOnly(EntryPoint = "joya_enabled", CallConvs = [typeof(CallConvCdecl)])]
    private static int Enabled() => Ask(s => s.Enabled, false) ? 1 : 0;

    [UnmanagedCallersOnly(EntryPoint = "joya_set_enabled", CallConvs = [typeof(CallConvCdecl)])]
    private static void SetEnabled(int enabled) => Do(s => s.Enabled = enabled != 0);

    [UnmanagedCallersOnly(EntryPoint = "joya_set_app", CallConvs = [typeof(CallConvCdecl)])]
    private static int SetApp(byte* bundleId)
    {
        string id = Marshal.PtrToStringUTF8((nint)bundleId) ?? "";
        return (int)Ask(s => s.SetApp(id), AppMode.Off);
    }

    [UnmanagedCallersOnly(EntryPoint = "joya_set_app_mode", CallConvs = [typeof(CallConvCdecl)])]
    private static void SetAppMode(byte* bundleId, int mode)
    {
        string id = Marshal.PtrToStringUTF8((nint)bundleId) ?? "";
        Do(s => s.SetAppMode(id, (AppMode)mode));
    }

    [UnmanagedCallersOnly(EntryPoint = "joya_fix_count", CallConvs = [typeof(CallConvCdecl)])]
    private static int FixCount() => Ask(s => s.Activity.Fixes, 0);

    /// Recent fix number <paramref name="index"/> as "before → after", newest first. 0: there is none.
    [UnmanagedCallersOnly(EntryPoint = "joya_recent", CallConvs = [typeof(CallConvCdecl)])]
    private static int Recent(int index, char* text, int capacity)
    {
        var recent = Ask(s => s.Activity.Recent(), []);
        return index < recent.Count ? Copy($"{recent[index].Before} → {recent[index].After}", text, capacity) : 0;
    }

    [UnmanagedCallersOnly(EntryPoint = "joya_learn", CallConvs = [typeof(CallConvCdecl)])]
    private static int Learn(char* text, int length)
    {
        string value = new(text, 0, length);
        return Ask(s => s.Learn(value), 0);
    }

    [UnmanagedCallersOnly(EntryPoint = "joya_my_words", CallConvs = [typeof(CallConvCdecl)])]
    private static int MyWordCount() => Ask(s => s.MyWordCount, 0);

    [UnmanagedCallersOnly(EntryPoint = "joya_forget_my_words", CallConvs = [typeof(CallConvCdecl)])]
    private static void ForgetMyWords() => Do(s => s.ForgetMyWords());

    [UnmanagedCallersOnly(EntryPoint = "joya_password_prompt", CallConvs = [typeof(CallConvCdecl)])]
    private static int IsPasswordPrompt(char* line, int length) => PasswordPrompt.Matches(new string(line, 0, length)) ? 1 : 0;

    [UnmanagedCallersOnly(EntryPoint = "joya_flush", CallConvs = [typeof(CallConvCdecl)])]
    private static void Flush() => Do(s => s.Flush());

    private static int Copy(string value, char* target, int capacity)
    {
        int length = Math.Min(value.Length, capacity);
        value.AsSpan(0, length).CopyTo(new Span<char>(target, capacity));
        return length;
    }

    private static void Do(Action<MacSession> action) => Ask(s => { action(s); return 0; }, 0);

    private static T Ask<T>(Func<MacSession, T> question, T otherwise)
    {
        try { return _session is { } session ? question(session) : otherwise; }
        catch (Exception) { return otherwise; }
    }

    private static TextReader Open(string file) => new StreamReader(typeof(Exports).Assembly.GetManifestResourceStream(file)
        ?? throw new InvalidOperationException($"missing word list {file}"), Encoding.UTF8);
}
