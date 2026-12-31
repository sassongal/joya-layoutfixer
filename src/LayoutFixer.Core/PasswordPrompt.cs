namespace LayoutFixer.Core;

/// Recognises a terminal line that asks for a password, such as "[sudo] password for gal:". What is typed after it does not
/// show, so a word that happens to be visible higher up on the screen proves nothing there.
public static class PasswordPrompt
{
    private static readonly string[] Words = ["passw", "passphrase", "passcode", "סיסמ"];

    public static bool Matches(string line)
    {
        line = line.TrimEnd().TrimEnd('*', '•').TrimEnd();
        return line.EndsWith(':') && Words.Any(word => line.Contains(word, StringComparison.OrdinalIgnoreCase));
    }
}
