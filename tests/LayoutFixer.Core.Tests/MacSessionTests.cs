using LayoutFixer.Bridge;

namespace LayoutFixer.Core.Tests;

/// The engine as the Mac app sees it: Mac key codes in, edits out, with the real word lists.
public sealed class MacSessionTests : IDisposable
{
    private const int Space = 49, Return = 36, Delete = 51, ShiftKey = 56, V = 9, LeftArrow = 123;
    private readonly string _folder = Directory.CreateTempSubdirectory("joya-mac").FullName;
    private readonly MacSession _mac;
    private Lang _lang = Lang.En;
    private string _screen = "";
    private long _time;

    public MacSessionTests() => _mac = Open();

    public void Dispose()
    {
        _mac.Flush();
        Directory.Delete(_folder, recursive: true);
    }

    private string SettingsFile => Path.Combine(_folder, "settings.json");

    private MacSession Open()
    {
        var mac = new MacSession(SettingsFile, file => new StreamReader(Path.Combine(AppContext.BaseDirectory, "data", file)));
        var standard = LayoutMap.CreateStandard();
        foreach (var mods in new[] { MacModifiers.None, MacModifiers.Shift, MacModifiers.CapsLock, MacModifiers.Shift | MacModifiers.CapsLock })
            foreach (var lang in new[] { Lang.En, Lang.He })
                for (int code = 0; code < 51; code++)
                    if (standard.TryGetChar(lang, new KeyStroke(MacKeys.ToVk(code), mods.HasFlag(MacModifiers.Shift), mods.HasFlag(MacModifiers.CapsLock)), out char ch))
                        mac.AddKey(lang, code, mods, ch);
        return mac;
    }

    private MacAction Press(int code, MacModifiers mods = MacModifiers.None, bool paused = false)
    {
        var action = _mac.Key(code, true, mods, _lang, paused, _time += 40);
        if (action is MacAction.EditThenKey or MacAction.EditInsteadOfKey) TypeEdit();
        if (action is MacAction.Pass or MacAction.EditThenKey) Print(code, mods);
        _mac.Key(code, false, mods, _lang, paused, _time += 40);
        return action;
    }

    private void Print(int code, MacModifiers mods)
    {
        if (code == Delete) _screen = _screen.Length > 0 ? _screen[..^1] : "";
        else if (code is Space or Return) _screen += code == Space ? " " : "\n";
        else if (_mac.CharFor(_lang, code, mods.HasFlag(MacModifiers.Shift)) is var ch and not '\0') _screen += ch;
    }

    private void TypeEdit()
    {
        var edit = _mac.Edit!;
        _screen = _screen[..^edit.Backspaces] + edit.Text;
        _lang = edit.SwitchTo;
        _mac.Applied();
    }

    /// Presses the keys that print <paramref name="text"/> on the US layout, whatever layout is active.
    private void TypeKeys(string text)
    {
        foreach (char c in text)
            Press(c == ' ' ? Space : c == '\n' ? Return : Enumerable.Range(0, 51).First(code => _mac.CharFor(Lang.En, code, false) == c));
    }

    [Theory]
    [InlineData(Lang.En, "akuo nv akunl ", "שלום מה שלומך ")]
    [InlineData(Lang.He, "hello world ", "hello world ")]
    [InlineData(Lang.En, "the quick brown fox ", "the quick brown fox ")]
    [InlineData(Lang.He, "akuo nv akunl ", "שלום מה שלומך ")]
    [InlineData(Lang.En, "akuo\n", "שלום\n")]
    public void Types_what_was_meant(Lang active, string keys, string expected)
    {
        _lang = active;
        TypeKeys(keys);
        Assert.Equal(expected, _screen);
    }

    [Fact]
    public void Delete_undoes_a_fix_and_the_second_undo_is_remembered()
    {
        for (int i = 0; i < 2; i++)
        {
            _screen = "";
            _lang = Lang.En;
            TypeKeys("akuo ");
            Assert.Equal("שלום ", _screen);
            Assert.Equal(MacAction.EditInsteadOfKey, Press(Delete));
            Assert.Equal("akuo ", _screen);
            Assert.Equal(Lang.En, _lang);
        }
        _screen = "";
        TypeKeys("akuo ");
        Assert.Equal("akuo ", _screen);
        _mac.Flush();
        Assert.Contains("en:akuo", File.ReadAllText(SettingsFile));
    }

    [Fact]
    public void Two_shift_taps_convert_the_last_word()
    {
        TypeKeys("zzz");
        Assert.Equal(MacAction.Pass, _mac.Key(ShiftKey, true, MacModifiers.Shift, _lang, false, _time += 50));
        Assert.Equal(MacAction.Pass, _mac.Key(ShiftKey, false, MacModifiers.None, _lang, false, _time += 50));
        Assert.Equal(MacAction.Pass, _mac.Key(ShiftKey, true, MacModifiers.Shift, _lang, false, _time += 50));
        Assert.Equal(MacAction.Manual, _mac.Key(ShiftKey, false, MacModifiers.None, _lang, false, _time += 50));
        Assert.True(_mac.Manual(_time));
        TypeEdit();
        Assert.Equal("זזז", _screen);
    }

    [Fact]
    public void Selected_text_is_converted_without_deleting_anything()
    {
        Assert.True(_mac.ConvertSelection("יקךךם"));
        Assert.Equal((0, "hello", Lang.En), (_mac.Edit!.Backspaces, _mac.Edit.Text, _mac.Edit.SwitchTo));
        Assert.False(_mac.ConvertSelection("  "));
    }

    [Fact]
    public void Terminals_are_careful_and_password_apps_are_off()
    {
        Assert.Equal(AppMode.Careful, _mac.SetApp("com.apple.Terminal"));
        TypeKeys("akuo\n");
        Assert.Equal("akuo\n", _screen); // never on Return
        Assert.Equal(AppMode.Off, _mac.SetApp("com.apple.Passwords"));
        _screen = "";
        TypeKeys("akuo ");
        Assert.Equal("akuo ", _screen);
        Assert.Equal(AppMode.Normal, _mac.SetApp("com.apple.TextEdit"));
    }

    [Fact]
    public void What_was_fixed_in_a_terminal_is_counted_but_not_kept()
    {
        _mac.SetApp("com.apple.Terminal");
        TypeKeys("akuo ");
        Assert.Equal("שלום ", _screen);
        Assert.Equal(1, _mac.Activity.Fixes);
        Assert.Empty(_mac.Activity.Recent());
    }

    [Fact]
    public void The_mode_of_an_app_survives_a_restart()
    {
        _mac.SetAppMode("com.example.game", AppMode.Off);
        _mac.SetAppMode("com.apple.Terminal", AppMode.Normal);
        _mac.Flush();
        var again = Open();
        Assert.Equal(AppMode.Off, again.SetApp("com.example.game"));
        Assert.Equal(AppMode.Normal, again.SetApp("com.apple.Terminal"));
        again.Flush();
    }

    [Fact]
    public void Pause_stops_fixing()
    {
        foreach (int code in new[] { 0, 40, 32, 31, Space }) Assert.Equal(MacAction.Pass, Press(code, paused: true));
    }

    [Fact]
    public void Caps_lock_left_on_goes_off_with_the_fix()
    {
        foreach (int code in new[] { 0, 40, 32, 31 }) Press(code, MacModifiers.CapsLock);
        Assert.Equal(MacAction.EditThenKey, _mac.Key(Space, true, MacModifiers.CapsLock, _lang, false, _time += 40));
        Assert.Equal((4, "שלום", true), (_mac.Edit!.Backspaces, _mac.Edit.Text, _mac.Edit.CapsOff));
    }

    [Fact]
    public void Words_of_a_text_are_learned_saved_and_forgotten()
    {
        Assert.Equal(1, _mac.Learn("גרבלונק הגיע. גם גרבלונק"));
        _mac.Flush();
        var again = Open();
        Assert.Equal(1, again.MyWordCount);
        again.ForgetMyWords();
        Assert.Equal(0, again.MyWordCount);
        again.Flush();
    }

    [Theory]
    [InlineData(LeftArrow, MacModifiers.None)]
    [InlineData(V, MacModifiers.Command)]
    public void Moving_the_caret_or_a_shortcut_forgets_the_word(int code, MacModifiers mods)
    {
        TypeKeys("aku");
        Press(code, mods);
        Assert.False(_mac.Manual(_time));
    }

    [Fact]
    public void Every_letter_key_maps_to_its_own_windows_key()
    {
        var letters = Enumerable.Range(0, 51).Select(MacKeys.ToVk).Where(vk => vk is >= 0x41 and <= 0x5A).ToList();
        Assert.Equal(26, letters.Count);
        Assert.Equal(26, letters.Distinct().Count());
        Assert.Equal(MacKeys.Other, MacKeys.ToVk(LeftArrow));
    }
}
