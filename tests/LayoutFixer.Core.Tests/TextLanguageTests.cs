using LayoutFixer.Core;

namespace LayoutFixer.Core.Tests;

public class TextLanguageTests
{
    [Theory]
    [InlineData("יקךךם", Lang.He)]
    [InlineData("akuo nv", Lang.En)]
    [InlineData("שלום world", Lang.En)]
    [InlineData("שלום עולם ok", Lang.He)]
    public void Guesses_the_layout_the_text_was_typed_in(string text, Lang expected) =>
        Assert.Equal(expected, TextLanguage.Guess(text));
}
