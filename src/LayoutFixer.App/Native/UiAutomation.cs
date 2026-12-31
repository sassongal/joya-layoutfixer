using System.Runtime.InteropServices;

namespace LayoutFixer.App.Native;

/// The one question we ask UI Automation: is the focused element a password field? Second opinion for windows whose
/// MSAA answer says nothing (browsers and Electron apps right after a window switch). Only the vtable slots up to the
/// methods we call are declared, in SDK order.
internal static class UiAutomation
{
    private const int ProcessIdProperty = 30002, ControlTypeProperty = 30003, IsPasswordProperty = 30019;
    private const int ComboBox = 50003, Edit = 50004;
    private const int AutomationIdProperty = 30011, ClassNameProperty = 30012;

    private static IUIAutomation? _automation;
    private static IUIAutomation Automation =>
        _automation ??= (IUIAutomation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("ff48dba4-60ef-4201-aa87-54103eef594e"))!)!;

    /// True: password field. False: not one. Null: cannot tell. An answer that is not about a text field is weak,
    /// because a page that is still building its accessibility tree reports itself instead of its focused field;
    /// it is only trusted when <paramref name="acceptAnyElement"/> is set (the last retry). Call off the hook thread.
    /// Right after a window switch Windows can still name the previous window's field, so an answer about a process that
    /// is not part of the foreground window (<paramref name="inForeground"/>) is no answer.
    public static bool? FocusIsPassword(bool acceptAnyElement, Func<uint, bool> inForeground)
    {
        if (Automation.GetFocusedElement(out var element) != 0 || element is null) return null;
        try
        {
            if (element.GetCurrentPropertyValue(ProcessIdProperty, out var pid) != 0 || pid is not int id || !inForeground((uint)id)) return null;
            if (element.GetCurrentPropertyValue(IsPasswordProperty, out var password) != 0 || password is not bool isPassword) return null;
            if (isPassword) return true;
            if (acceptAnyElement) return false;
            return element.GetCurrentPropertyValue(ControlTypeProperty, out var type) == 0 && type is Edit or ComboBox ? false : null;
        }
        finally
        {
            Marshal.ReleaseComObject(element);
        }
    }

    /// The focused field is the address bar of a browser. Call off the hook thread.
    public static bool FocusIsAddressBar()
    {
        if (Automation.GetFocusedElement(out var element) != 0 || element is null) return false;
        try
        {
            return element.GetCurrentPropertyValue(ClassNameProperty, out var type) == 0 && type is "OmniboxViewViews"   // Chrome, Edge, Brave
                || element.GetCurrentPropertyValue(AutomationIdProperty, out var id) == 0 && id is "urlbar-input";       // Firefox
        }
        finally
        {
            Marshal.ReleaseComObject(element);
        }
    }

    [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomation
    {
        void CompareElements();
        void CompareRuntimeIds();
        void GetRootElement();
        void ElementFromHandle();
        void ElementFromPoint();
        [PreserveSig] int GetFocusedElement(out IUIAutomationElement? element);
    }

    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationElement
    {
        void SetFocus();
        void GetRuntimeId();
        void FindFirst();
        void FindAll();
        void FindFirstBuildCache();
        void FindAllBuildCache();
        void BuildUpdatedCache();
        [PreserveSig] int GetCurrentPropertyValue(int propertyId, out object? value);
    }
}
