using LayoutFixer.Core;

namespace LayoutFixer.Core.Tests;

public class LearnedWordsTests
{
    [Fact]
    public void Never_fix_ignores_case_for_english_and_is_per_language()
    {
        var learned = new LearnedWords();
        learned.AddNeverFix(Lang.En, "Capv");
        Assert.True(learned.IsNeverFix(Lang.En, "capv"));
        Assert.False(learned.IsNeverFix(Lang.He, "capv"));
    }

    [Fact]
    public void Two_manual_fixes_promote_a_word_to_always_fix()
    {
        var learned = new LearnedWords();
        Assert.False(learned.RecordManualFix(Lang.En, "vbm"));
        Assert.True(learned.RecordManualFix(Lang.En, "vbm"));
        Assert.True(learned.IsAlwaysFix(Lang.En, "vbm"));
    }

    [Fact]
    public void Never_fix_removes_always_fix()
    {
        var learned = new LearnedWords();
        learned.RecordManualFix(Lang.En, "vbm");
        learned.RecordManualFix(Lang.En, "vbm");
        learned.AddNeverFix(Lang.En, "vbm");
        Assert.False(learned.IsAlwaysFix(Lang.En, "vbm"));
        Assert.True(learned.IsNeverFix(Lang.En, "vbm"));
    }

    [Fact]
    public void Raises_changed_on_every_update()
    {
        var learned = new LearnedWords();
        int changes = 0;
        learned.Changed += () => changes++;
        learned.AddNeverFix(Lang.En, "a1");
        learned.RecordManualFix(Lang.He, "בשפה");
        Assert.Equal(2, changes);
    }

    [Fact]
    public void Manual_fix_after_never_fix_clears_never_fix()
    {
        var learned = new LearnedWords();
        learned.AddNeverFix(Lang.En, "vbm");
        learned.RecordManualFix(Lang.En, "vbm");
        Assert.False(learned.IsNeverFix(Lang.En, "vbm"));
    }

    [Fact]
    public void Third_manual_fix_does_not_promote_again()
    {
        var learned = new LearnedWords();
        learned.RecordManualFix(Lang.En, "vbm");
        learned.RecordManualFix(Lang.En, "vbm");
        Assert.False(learned.RecordManualFix(Lang.En, "vbm"));
        Assert.True(learned.IsAlwaysFix(Lang.En, "vbm"));
    }

    [Fact]
    public void Adding_never_fix_twice_raises_changed_once()
    {
        var learned = new LearnedWords();
        int changes = 0;
        learned.Changed += () => changes++;
        learned.AddNeverFix(Lang.En, "capv");
        learned.AddNeverFix(Lang.En, "capv");
        Assert.Equal(1, changes);
    }

    [Fact]
    public void Empty_input_is_ignored()
    {
        var learned = new LearnedWords();
        int changes = 0;
        learned.Changed += () => changes++;
        learned.AddNeverFix(Lang.En, "");
        Assert.False(learned.RecordManualFix(Lang.En, "  "));
        Assert.Equal(0, changes);
        Assert.False(learned.IsNeverFix(Lang.En, ""));
    }

    [Fact]
    public void Json_null_collections_give_a_usable_instance()
    {
        var learned = System.Text.Json.JsonSerializer.Deserialize<LearnedWords>("{\"NeverFix\":null}")!;
        Assert.False(learned.IsNeverFix(Lang.En, "x"));
        learned.AddNeverFix(Lang.En, "x");
        Assert.True(learned.IsNeverFix(Lang.En, "x"));
    }

    [Fact]
    public void Never_fix_prefix_matches_the_start_of_a_never_fix_word_per_language()
    {
        var learned = new LearnedWords();
        learned.AddNeverFix(Lang.En, "kujo");
        Assert.True(learned.IsNeverFixPrefix(Lang.En, "kuj"));
        Assert.False(learned.IsNeverFixPrefix(Lang.En, "kux"));
        Assert.False(learned.IsNeverFixPrefix(Lang.He, "kuj"));
        Assert.False(learned.IsNeverFixPrefix(Lang.En, " "));
    }

    [Fact]
    public void Never_fix_prefix_also_matches_longer_words_that_start_with_a_never_fix_entry()
    {
        var learned = new LearnedWords();
        learned.AddNeverFix(Lang.En, "aku");
        Assert.True(learned.IsNeverFixPrefix(Lang.En, "akuo"));
        Assert.True(learned.IsNeverFixPrefix(Lang.En, "ak"));
        Assert.False(learned.IsNeverFixPrefix(Lang.En, "akx"));
    }

    [Fact]
    public void A_short_never_fix_word_does_not_block_every_longer_prefix()
    {
        var learned = new LearnedWords();
        learned.AddNeverFix(Lang.En, "t");
        learned.AddNeverFix(Lang.En, "ok");
        Assert.False(learned.IsNeverFixPrefix(Lang.En, "tyu"));
        Assert.False(learned.IsNeverFixPrefix(Lang.En, "okx"));
        Assert.True(learned.IsNeverFixPrefix(Lang.En, "o"));
    }
}
