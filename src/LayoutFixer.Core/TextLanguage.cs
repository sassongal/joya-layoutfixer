namespace LayoutFixer.Core;

public static class TextLanguage
{
    /// Which layout produced this text: whichever script has more letters (ties go to English).
    public static Lang Guess(string text)
    {
        int hebrew = 0, latin = 0;
        foreach (var c in text)
        {
            if (c is >= 'א' and <= 'ת') hebrew++;
            else if (c is >= 'a' and <= 'z' or >= 'A' and <= 'Z') latin++;
        }
        return hebrew > latin ? Lang.He : Lang.En;
    }
}
