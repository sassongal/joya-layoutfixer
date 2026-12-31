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
    byte[] LogoPng(string name, int size);
    void Apply();
    void SetStartup(bool enabled);
    WordTest Test(string word);
    string Describe(string learnedKey);
}
