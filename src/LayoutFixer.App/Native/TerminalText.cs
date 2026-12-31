using System.Runtime.InteropServices;

namespace LayoutFixer.App.Native;

/// Reads what a terminal shows, for one question: does it show what is being typed? A prompt for a password or a
/// passphrase does not, and that is the only sign it gives. Works in Windows Terminal and the classic console, which
/// expose their text to screen readers. The text is compared and dropped: never kept, never logged.
internal static class TerminalText
{
    private const int AutomationIdProperty = 30011, ClassNameProperty = 30012, TextPatternId = 10014, LineUnit = 3;
    private const int MaxVisible = 40_000;

    [ThreadStatic] private static IUIAutomation? _automation; // each worker talks to its own instance

    /// True: the word is on screen. False: it is not, so the input is hidden. Null: this window does not say.
    public static bool? Shows(string word)
    {
        _automation ??= (IUIAutomation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("ff48dba4-60ef-4201-aa87-54103eef594e"))!)!;
        if (_automation.GetFocusedElement(out var element) != 0 || element is null) return null;
        object? pattern = null;
        try
        {
            bool terminal = element.GetCurrentPropertyValue(ClassNameProperty, out var type) == 0 && type is string name
                && name.StartsWith("TermControl", StringComparison.Ordinal);
            bool console = element.GetCurrentPropertyValue(AutomationIdProperty, out var id) == 0 && id is "Text Area";
            if (!terminal && !console) return null;
            if (element.GetCurrentPattern(TextPatternId, out pattern) != 0 || pattern is not ITextPattern text) return null;

            if (text.GetSelection(out var caret) == 0 && Read(caret, expandToLine: true) is { } line)
            {
                if (line.Contains(word, StringComparison.Ordinal)) return true;
                if (LooksLikePasswordPrompt(line)) return false;
            }
            // Programs that draw their own input box leave the caret somewhere else, so look at the whole window.
            if (text.GetVisibleRanges(out var visible) != 0 || Read(visible, expandToLine: false) is not { } screen) return null;
            return screen.Contains(word, StringComparison.Ordinal);
        }
        finally
        {
            if (pattern is not null) Marshal.ReleaseComObject(pattern);
            Marshal.ReleaseComObject(element);
        }
    }

    internal static bool LooksLikePasswordPrompt(string line)
    {
        line = line.TrimEnd().TrimEnd('*', '•').TrimEnd();
        return line.EndsWith(':') && (line.Contains("passw", StringComparison.OrdinalIgnoreCase)
            || line.Contains("passphrase", StringComparison.OrdinalIgnoreCase) || line.Contains("passcode", StringComparison.OrdinalIgnoreCase)
            || line.Contains("סיסמ", StringComparison.Ordinal));
    }

    private static string? Read(ITextRangeArray? ranges, bool expandToLine)
    {
        if (ranges is null) return null;
        try
        {
            if (ranges.GetLength(out int count) != 0 || count == 0) return null;
            var all = new System.Text.StringBuilder();
            for (int i = 0; i < count && all.Length < MaxVisible; i++)
            {
                if (ranges.GetElement(i, out var range) != 0 || range is null) continue;
                if (expandToLine) range.ExpandToEnclosingUnit(LineUnit);
                if (range.GetText(MaxVisible, out var part) == 0) all.Append(part).Append('\n');
                Marshal.ReleaseComObject(range);
            }
            return all.ToString();
        }
        finally
        {
            Marshal.ReleaseComObject(ranges);
        }
    }

    // Only the vtable slots up to the methods we call, in SDK order.

    [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomation
    {
        void CompareElements();
        void CompareRuntimeIds();
        void GetRootElement();
        void ElementFromHandle();
        void ElementFromPoint();
        [PreserveSig] int GetFocusedElement(out IElement? element);
    }

    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IElement
    {
        void SetFocus();
        void GetRuntimeId();
        void FindFirst();
        void FindAll();
        void FindFirstBuildCache();
        void FindAllBuildCache();
        void BuildUpdatedCache();
        [PreserveSig] int GetCurrentPropertyValue(int propertyId, out object? value);
        void GetCurrentPropertyValueEx();
        void GetCachedPropertyValue();
        void GetCachedPropertyValueEx();
        void GetCurrentPatternAs();
        void GetCachedPatternAs();
        [PreserveSig] int GetCurrentPattern(int patternId, [MarshalAs(UnmanagedType.IUnknown)] out object? pattern);
    }

    [ComImport, Guid("32eba289-3583-42c9-9c59-3b6d9a1e9b6a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITextPattern
    {
        void RangeFromPoint();
        void RangeFromChild();
        [PreserveSig] int GetSelection(out ITextRangeArray? ranges);
        [PreserveSig] int GetVisibleRanges(out ITextRangeArray? ranges);
    }

    [ComImport, Guid("ce4ae76a-e717-4c98-81ea-47371d028eb6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITextRangeArray
    {
        [PreserveSig] int GetLength(out int length);
        [PreserveSig] int GetElement(int index, out ITextRange? range);
    }

    [ComImport, Guid("a543cc6a-f4ae-494b-8239-c814481187a8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITextRange
    {
        void Clone();
        void Compare();
        void CompareEndpoints();
        [PreserveSig] int ExpandToEnclosingUnit(int unit);
        void FindAttribute();
        void FindText();
        void GetAttributeValue();
        void GetBoundingRectangles();
        void GetEnclosingElement();
        [PreserveSig] int GetText(int maxLength, [MarshalAs(UnmanagedType.BStr)] out string? text);
    }
}
