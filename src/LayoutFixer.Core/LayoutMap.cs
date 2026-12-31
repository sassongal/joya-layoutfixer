using System.Text;

namespace LayoutFixer.Core;

/// Which character each physical key produces on the English and Hebrew layouts, in both directions.
/// The app fills it from Windows (ToUnicodeEx). Tests use <see cref="CreateStandard"/>.
/// Filled once at startup (or by CreateStandard), read-only afterwards; safe to read from the keyboard-hook thread once filled.
public sealed class LayoutMap
{
    private readonly Dictionary<KeyStroke, char>[] _toChar = [new(), new()];
    private readonly Dictionary<char, KeyStroke>[] _toKey = [new(), new()];

    /// For char→key lookups the first key added for a character wins, so add the preferred key first
    /// (unshifted main-row keys before others). Adding the same key twice is not supported.
    public void Add(Lang lang, KeyStroke key, char ch)
    {
        _toChar[(int)lang][key] = ch;
        if (!key.Caps) _toKey[(int)lang].TryAdd(ch, key);
    }

    public bool TryGetChar(Lang lang, KeyStroke key, out char ch) => _toChar[(int)lang].TryGetValue(key, out ch);

    public bool TryGetKey(Lang lang, char ch, out KeyStroke key) => _toKey[(int)lang].TryGetValue(ch, out key);

    /// True when the key prints a character on at least one of the two layouts.
    public bool IsPrintable(KeyStroke key) => _toChar[0].ContainsKey(key) || _toChar[1].ContainsKey(key);

    /// Keys that print nothing on that layout are skipped, so the result can be shorter than the key list;
    /// it is exactly what appears on screen.
    public string Render(IEnumerable<KeyStroke> keys, Lang lang)
    {
        var sb = new StringBuilder();
        foreach (var key in keys)
            if (TryGetChar(lang, key, out var c)) sb.Append(c);
        return sb.ToString();
    }

    /// The same keys as if Caps Lock had been off.
    public static List<KeyStroke> WithoutCaps(IEnumerable<KeyStroke> keys) => [.. keys.Select(key => key with { Caps = false })];

    public List<KeyStroke> ToKeys(string text, Lang lang)
    {
        var keys = new List<KeyStroke>(text.Length);
        foreach (var c in text)
        {
            if (!TryGetKey(lang, c, out var key))
                throw new ArgumentException($"'{c}' cannot be typed on the {lang} layout", nameof(text));
            keys.Add(key);
        }
        return keys;
    }

    /// Re-types text as if the same keys had been pressed on the other layout. Unknown characters stay as they are.
    public string ConvertText(string text, Lang from, Lang to)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
            sb.Append(TryGetKey(from, c, out var key) && TryGetChar(to, key, out var converted) ? converted : c);
        return sb.ToString();
    }

    /// US English and Hebrew Standard, for tests. The app reads the real layouts from Windows instead.
    /// Shifted punctuation is only defined for English. Space/Enter/Tab are deliberately absent because they
    /// end a word and are handled by TypingSession.
    public static LayoutMap CreateStandard()
    {
        var map = new LayoutMap();
        const string english = "abcdefghijklmnopqrstuvwxyz";
        const string hebrew = "שנבגקכעיןחלךצמםפ/רדאוה'סטז"; // aligned with a..z
        for (int i = 0; i < 26; i++)
        {
            int vk = 0x41 + i;
            char upper = char.ToUpperInvariant(english[i]);
            map.Add(Lang.En, new(vk, false), english[i]);
            map.Add(Lang.En, new(vk, true), upper);
            map.Add(Lang.He, new(vk, false), hebrew[i]);
            map.Add(Lang.He, new(vk, true), upper);
        }

        const string shiftedDigits = ")!@#$%^&*(";
        for (int d = 0; d < 10; d++)
        {
            foreach (var lang in new[] { Lang.En, Lang.He })
            {
                map.Add(lang, new(0x30 + d, false), (char)('0' + d));
                map.Add(lang, new(0x30 + d, true), shiftedDigits[d]);
            }
        }

        (int Vk, char En, char EnShift, char He)[] oem =
        [
            (0xBA, ';', ':', 'ף'), (0xBB, '=', '+', '='), (0xBC, ',', '<', 'ת'), (0xBD, '-', '_', '-'),
            (0xBE, '.', '>', 'ץ'), (0xBF, '/', '?', '.'), (0xC0, '`', '~', ';'), (0xDB, '[', '{', ']'),
            (0xDC, '\\', '|', '\\'), (0xDD, ']', '}', '['), (0xDE, '\'', '"', ','),
        ];
        foreach (var (vk, en, enShift, he) in oem)
        {
            map.Add(Lang.En, new(vk, false), en);
            map.Add(Lang.En, new(vk, true), enShift);
            map.Add(Lang.He, new(vk, false), he);
        }
        // Caps Lock turns Shift around on letters and changes nothing else. On the Hebrew layout it prints English capitals.
        foreach (var lang in new[] { Lang.En, Lang.He })
            foreach (int vk in Enumerable.Range(0x30, 10).Concat(Enumerable.Range(0x41, 26)).Concat(oem.Select(key => key.Vk)))
                foreach (bool shift in new[] { false, true })
                    if (map.TryGetChar(lang, new(vk, shift ^ vk is >= 0x41 and <= 0x5A), out char ch)) map.Add(lang, new(vk, shift, Caps: true), ch);
        return map;
    }
}
