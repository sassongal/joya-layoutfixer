using LayoutFixer.Core;

namespace LayoutFixer.Core.Tests;

public class WordListTests
{
    [Theory]
    [InlineData("שלום", true)]
    [InlineData("םלש", false)]
    [InlineData("abc", false)]
    [InlineData("צ'יפס", false)]
    [InlineData("ג", false)]
    [InlineData("בא", true)]
    [InlineData("יי", false)]
    [InlineData("ולא", true)]
    public void Validates_hebrew_entries(string word, bool valid) =>
        Assert.Equal(valid, WordList.IsValid(Lang.He, word));

    [Theory]
    [InlineData("hello", true)]
    [InlineData("ok", true)]
    [InlineData("xq", false)]
    [InlineData("don't", true)]
    [InlineData("שלום", false)]
    [InlineData("'the", false)]
    [InlineData("dogs'", false)]
    public void Validates_english_entries(string word, bool valid) =>
        Assert.Equal(valid, WordList.IsValid(Lang.En, word));

    [Fact]
    public void Loads_frequency_lines_and_normalizes_case()
    {
        var list = WordList.Load(Lang.En, new StringReader("Hello 120\nworld 45\nbad-line\nxq 3\n"));
        Assert.True(list.Contains("hello"));
        Assert.True(list.Contains("world"));
        Assert.False(list.Contains("xq"));
        Assert.Equal(2, list.Count);
    }

    [Fact]
    public void Loads_lines_with_trailing_spaces()
    {
        var list = WordList.Load(Lang.En, new StringReader("hello 5 \n"));
        Assert.True(list.Contains("hello"));
    }

    [Fact]
    public void Tracks_prefixes_and_common_prefixes_from_the_top_words()
    {
        var list = new WordList(Lang.En, new (string, long)[] { ("hello", 10), ("world", 5) }, commonTopN: 1);
        Assert.True(list.IsPrefix("hel"));
        Assert.True(list.IsPrefix("wor"));
        Assert.True(list.IsCommonPrefix("hel"));
        Assert.False(list.IsCommonPrefix("wor"));
    }
}
