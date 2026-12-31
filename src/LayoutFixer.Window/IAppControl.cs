using LayoutFixer.Core;

namespace LayoutFixer.Window;

/// What would happen to a word: Fixed is its text on the other layout, WithNext that it waits for the next word.
public sealed record WordTest(string Fixed, bool Fix, bool WithNext, bool FixInCode, bool Blocked);

/// What the window may ask of the running app. Everything here is safe to call from the window's thread.
public interface IAppControl
{
    Settings Settings { get; }
    Activity Activity { get; }
    string? OffReason { get; }
    string AppName { get; }
    bool IsCareful { get; }
    IReadOnlyCollection<string> SeenApps { get; }
    DateTime? PausedUntil { get; set; }
    string Version { get; }
    byte[] LogoPng(int size);

    /// Installed from the Microsoft Store: Windows then controls updates and starting with the computer.
    bool FromStore { get; }
    void Apply();
    void SetStartup(bool enabled);
    WordTest Test(string word);
    string Describe(string learnedKey);

    /// Learns the words of a text the user picked; returns the new ones.
    IReadOnlyList<string> Learn(string text);
}
