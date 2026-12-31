namespace LayoutFixer.Core;

public static class TokenFilter
{
    private const string CodeChars = "_@=+*&|$#%^~\\<>:/";

    /// The word without punctuation at its edges: "hello," gives "hello".
    /// Trims each rendering on its own terms: the core is the word as it appears in that language, so the two
    /// renderings of the same keys can have cores of different lengths (t, -> 't' vs 'את'). That is intended.
    public static string Core(string rendered)
    {
        int start = 0, end = rendered.Length;
        while (start < end && !char.IsLetter(rendered[start])) start++;
        while (end > start && !char.IsLetter(rendered[end - 1])) end--;
        return rendered[start..end];
    }

    /// Digits anywhere, code characters before the last position, or camelCase: never auto-fix.
    /// Pass the ENGLISH rendering of the keys, whatever layout was active: on the Hebrew layout the q key renders '/',
    /// and ת ץ ף render from , . ; so only the English rendering shows real code characters.
    /// The last position is allowed because "/" at the end is "." on the Hebrew layout.
    public static bool LooksLikeCode(string rendered)
    {
        for (int i = 0; i < rendered.Length; i++)
        {
            char c = rendered[i];
            if (char.IsDigit(c)) return true;
            if (i < rendered.Length - 1 && CodeChars.IndexOf(c) >= 0) return true;
            if (i > 0 && char.IsLower(rendered[i - 1]) && char.IsUpper(c)) return true;
        }
        return false;
    }
}
