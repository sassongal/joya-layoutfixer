using LayoutFixer.Core;

namespace LayoutFixer.Core.Tests;

public class DetectorTests
{
    [Theory]
    [InlineData("capv", Lang.En, "בשפה")]
    [InlineData("vpufv", Lang.En, "הפוכה")]
    [InlineData("akuo/", Lang.En, "שלום.")]
    [InlineData("t,", Lang.En, "את")]
    [InlineData("kt", Lang.En, "לא")]
    [InlineData("hello", Lang.He, "hello")]
    [InlineData("yes", Lang.He, "yes")]
    [InlineData("ok", Lang.He, "ok")]
    public void Fixes_words_typed_on_the_wrong_layout(string keys, Lang layout, string expected)
    {
        var verdict = TestData.Detector().Evaluate(TestData.Keys(keys), layout);
        Assert.True(verdict.Fix);
        Assert.Equal(layout.Other(), verdict.Target);
        Assert.Equal(expected, verdict.Replacement);
    }

    [Theory]
    [InlineData("hello", Lang.En)]
    [InlineData("api", Lang.En)]
    [InlineData("ok", Lang.En)]
    [InlineData("npm", Lang.En)]
    [InlineData("abc1", Lang.En)]
    [InlineData("iPhone", Lang.En)]
    [InlineData("foo_bar", Lang.En)]
    [InlineData("a", Lang.En)]
    [InlineData("akuo", Lang.He)]
    [InlineData("vpufv", Lang.He)]
    public void Leaves_correct_or_unclear_words_alone(string keys, Lang layout) =>
        Assert.False(TestData.Detector().Evaluate(TestData.Keys(keys), layout).Fix);

    [Fact]
    public void A_short_word_outside_the_fix_list_is_borderline()
    {
        var verdict = TestData.Detector().Evaluate(TestData.Keys("ct"), Lang.En);
        Assert.False(verdict.Fix);
        Assert.True(verdict.Borderline);
        Assert.Equal("בא", verdict.Replacement);
    }

    [Fact]
    public void A_low_margin_makes_the_word_borderline()
    {
        var verdict = TestData.Detector(margin: double.PositiveInfinity).Evaluate(TestData.Keys("capv"), Lang.En);
        Assert.False(verdict.Fix);
        Assert.True(verdict.Borderline);
    }

    [Fact]
    public void Never_fix_wins()
    {
        var learned = new LearnedWords();
        learned.AddNeverFix(Lang.En, "capv");
        Assert.False(TestData.Detector(learned).Evaluate(TestData.Keys("capv"), Lang.En).Fix);
    }

    [Fact]
    public void Always_fix_works_without_dictionary_evidence()
    {
        var learned = new LearnedWords();
        learned.RecordManualFix(Lang.En, "vbm");
        learned.RecordManualFix(Lang.En, "vbm");
        var verdict = TestData.Detector(learned).Evaluate(TestData.Keys("vbm"), Lang.En);
        Assert.True(verdict.Fix);
        Assert.Equal("הנצ", verdict.Replacement);
    }

    [Theory]
    [InlineData("aku", Lang.En, true, "שלו")]
    [InlineData("hel", Lang.He, true, "hel")]
    [InlineData("hel", Lang.En, false, "")]
    [InlineData("ak", Lang.En, false, "")]
    public void Prefix_check_fixes_only_impossible_starts(string keys, Lang layout, bool fix, string replacement)
    {
        var verdict = TestData.Detector().EvaluatePrefix(TestData.Keys(keys), layout);
        Assert.Equal(fix, verdict.Fix);
        if (fix) Assert.Equal(replacement, verdict.Replacement);
    }

    [Fact]
    public void An_english_word_with_q_typed_on_hebrew_is_fixed()
    {
        var detector = new Detector(TestData.Map, new Lexicon(WordList.FromWords(Lang.En, "question")), TestData.He(),
            new LearnedWords(), double.NegativeInfinity);
        var verdict = detector.Evaluate(TestData.Keys("question"), Lang.He);
        Assert.True(verdict.Fix);
        Assert.Equal("question", verdict.Replacement);
    }

    [Fact]
    public void Prefix_check_respects_learned_never_fix_words()
    {
        var learned = new LearnedWords();
        learned.AddNeverFix(Lang.En, "akuox");
        Assert.False(TestData.Detector(learned).EvaluatePrefix(TestData.Keys("aku"), Lang.En).Fix);
        var exact = new LearnedWords();
        exact.AddNeverFix(Lang.He, "יקך");
        Assert.False(TestData.Detector(exact).EvaluatePrefix(TestData.Keys("hel"), Lang.He).Fix);
    }

    [Fact]
    public void A_word_that_renders_the_same_on_both_layouts_is_not_fixed()
    {
        Assert.Equal(TestData.Map.Render(TestData.Keys("HELLO"), Lang.He), TestData.Map.Render(TestData.Keys("HELLO"), Lang.En));
        var verdict = TestData.Detector().Evaluate(TestData.Keys("HELLO"), Lang.He);
        Assert.False(verdict.Fix);
        Assert.False(verdict.Borderline);
    }

    [Theory]
    [InlineData("ch,", Lang.En, true, "בית")]
    [InlineData("hello,", Lang.He, true, "hello,")]
    [InlineData("akuo,", Lang.En, false, "")]
    [InlineData("Hello", Lang.He, true, "Hello")]
    public void Punctuation_and_case_cases(string keys, Lang layout, bool fix, string replacement)
    {
        var verdict = TestData.Detector().Evaluate(TestData.Keys(keys), layout);
        Assert.Equal(fix, verdict.Fix);
        if (fix) Assert.Equal(replacement, verdict.Replacement);
    }

    [Theory]
    [InlineData("qun,", Lang.En)]
    [InlineData("wth,", Lang.En)]
    public void A_word_cannot_start_with_the_punctuation_that_Hebrew_q_and_w_produce(string keys, Lang layout)
    {
        var he = new Lexicon(WordList.FromWords(Lang.He, "ומת", "אית"));
        var detector = new Detector(TestData.Map, TestData.En(), he, new LearnedWords(), double.NegativeInfinity);
        Assert.False(detector.Evaluate(TestData.Keys(keys), layout).Fix);
    }

    private static Detector Tuned(double margin = 0) => TestData.Detector(margin: margin);

    [Fact]
    public void Calibration_knobs_default_to_current_behaviour()
    {
        var d = Tuned();
        Assert.Equal(0, d.ShortWordExtraMargin);
        Assert.Equal(0, d.EdgeLetterExtraMargin);
        Assert.Equal(3, d.MinPrefixKeys);
    }

    [Fact]
    public void Short_word_extra_margin_applies_only_to_words_of_four_letters_or_fewer()
    {
        var d = Tuned();
        d.ShortWordExtraMargin = double.PositiveInfinity;
        Assert.True(d.Evaluate(TestData.Keys("vpufv"), Lang.En).Fix);
        var capv = d.Evaluate(TestData.Keys("capv"), Lang.En);
        Assert.False(capv.Fix);
        Assert.True(capv.Borderline);
        Assert.True(Tuned(double.PositiveInfinity).Evaluate(TestData.Keys("vpufv"), Lang.En).Borderline);
    }

    [Fact]
    public void Edge_letter_extra_margin_applies_when_a_key_is_punctuation_on_one_layout()
    {
        var d = Tuned();
        Assert.True(d.Evaluate(TestData.Keys("t,"), Lang.En).Fix);
        d.EdgeLetterExtraMargin = double.PositiveInfinity;
        var verdict = d.Evaluate(TestData.Keys("t,"), Lang.En);
        Assert.False(verdict.Fix);
        Assert.True(verdict.Borderline);
        Assert.True(d.Evaluate(TestData.Keys("kt"), Lang.En).Fix);
    }

    [Fact]
    public void Min_prefix_keys_controls_the_shortest_checked_prefix()
    {
        var d = Tuned();
        d.MinPrefixKeys = 7;
        Assert.False(d.EvaluatePrefix(TestData.Keys("aku"), Lang.En).Fix);
    }
}
