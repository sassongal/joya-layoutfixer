using LayoutFixer.Core;

namespace LayoutFixer.Core.Tests;

public class TokenFilterTests
{
    [Theory]
    [InlineData("hello,", "hello")]
    [InlineData("\"שלום.\"", "שלום")]
    [InlineData("don't", "don't")]
    [InlineData("...", "")]
    public void Core_trims_non_letters_at_the_edges(string rendered, string core) =>
        Assert.Equal(core, TokenFilter.Core(rendered));

    [Theory]
    [InlineData("abc1", true)]
    [InlineData("foo_bar", true)]
    [InlineData("a/b", true)]
    [InlineData("user@mail", true)]
    [InlineData("iPhone", true)]
    [InlineData("akuo/", false)]
    [InlineData("Hello", false)]
    [InlineData("t,", false)]
    [InlineData("question", false)]
    [InlineData("http://x.com", true)]
    [InlineData("123", true)]
    [InlineData("", false)]
    public void Detects_code_and_addresses(string rendered, bool looksLikeCode) =>
        Assert.Equal(looksLikeCode, TokenFilter.LooksLikeCode(rendered));
}
