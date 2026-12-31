using System.Globalization;

namespace LayoutFixer.Core;

/// Text for people, in Hebrew and English side by side, so that one is never changed without the other.
public static class UiText
{
    public static bool IsHebrew { get; private set; } = true;

    /// <paramref name="language"/>: "he", "en", or anything else for the language of the computer.
    public static void Use(string? language) => IsHebrew = (language is "he" or "en" ? language : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) == "he";

    public static string T(string hebrew, string english) => IsHebrew ? hebrew : english;
}
