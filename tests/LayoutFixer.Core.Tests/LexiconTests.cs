using LayoutFixer.Core;

namespace LayoutFixer.Core.Tests;

public class LexiconTests
{
    private static readonly Lexicon En = new(WordList.FromWords(Lang.En, "hello", "world", "the", "ok"));
    private static readonly Lexicon He = new(WordList.FromWords(Lang.He, "שפה", "של", "שלום", "בית"));

    [Theory]
    [InlineData("בשפה", true)]
    [InlineData("שפה", true)]
    [InlineData("ובבית", true)]
    [InlineData("בשפ", false)]
    [InlineData("טוב", false)]
    public void Hebrew_lookup_strips_prefixes(string word, bool known) => Assert.Equal(known, He.IsKnown(word));

    [Theory]
    [InlineData("Hello", true)]
    [InlineData("worlds", true)]
    [InlineData("ok", true)]
    [InlineData("xq", false)]
    [InlineData("hellp", false)]
    public void English_lookup_ignores_case_and_simple_suffixes(string word, bool known) =>
        Assert.Equal(known, En.IsKnown(word));

    [Fact]
    public void Prefix_checks_strip_hebrew_prefixes()
    {
        Assert.True(He.IsPossiblePrefix("ושל"));
        Assert.False(He.IsPossiblePrefix("יקך"));
        Assert.True(En.IsCommonPrefix("hel"));
        Assert.False(En.IsPossiblePrefix("xqz"));
    }

    [Fact]
    public void Real_words_score_higher_than_gibberish()
    {
        // Leave-one-out: a listed word only scores through trigrams it shares with OTHER words, so the list needs relatives.
        var en = new Lexicon(WordList.FromWords(Lang.En, "hello", "hell", "shell", "help", "world"));
        var he = new Lexicon(WordList.FromWords(Lang.He, "שלום", "שלומי", "שלומית", "שלוש"));
        Assert.True(en.Score("hello") > en.Score("xqzv"));
        Assert.True(he.Score("שלום") > he.Score("ץץץ"));
    }

    [Fact]
    public void English_stems_must_be_common_words()
    {
        var lex = new Lexicon(new WordList(Lang.En, new (string, long)[] { ("cat", 9), ("hur", 1) }, commonTopN: 1));
        Assert.True(lex.IsKnown("cats"));
        Assert.False(lex.IsKnown("hurs"));
        Assert.True(new Lexicon(WordList.FromWords(Lang.En, "hello", "world", "cat")).IsKnown("cats"));
    }

    [Fact]
    public void Common_prefix_does_not_strip_but_possible_prefix_does()
    {
        var lex = new Lexicon(WordList.FromWords(Lang.He, "שלום"));
        Assert.False(lex.IsCommonPrefix("ושל"));
        Assert.True(lex.IsCommonPrefix("שלו"));
        Assert.True(lex.IsPossiblePrefix("ושל"));
        Assert.True(lex.IsPossiblePrefix("קקקקקקק"));
    }
}
