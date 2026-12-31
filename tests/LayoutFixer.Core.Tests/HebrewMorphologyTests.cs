using LayoutFixer.Core;

namespace LayoutFixer.Core.Tests;

public class HebrewMorphologyTests
{
    [Fact]
    public void Strips_only_legal_prefix_strings() =>
        Assert.Equal(new[] { "ובבית", "בבית", "בית" }, HebrewMorphology.Candidates("ובבית"));

    [Fact]
    public void Strips_three_letter_prefix() =>
        Assert.Equal(new[] { "וכשבא", "כשבא", "שבא", "בא" }, HebrewMorphology.Candidates("וכשבא"));

    [Fact]
    public void Rejects_illegal_prefix_orders() =>
        Assert.Equal(new[] { "הובית", "ובית" }, HebrewMorphology.Candidates("הובית"));

    [Fact]
    public void Stops_at_the_first_letter_that_is_not_a_prefix() =>
        Assert.Equal(new[] { "טוב" }, HebrewMorphology.Candidates("טוב"));

    [Fact]
    public void Keeps_at_least_two_letters() =>
        Assert.Equal(new[] { "של" }, HebrewMorphology.Candidates("של"));

    [Theory]
    [InlineData('ם', true)]
    [InlineData('מ', false)]
    public void Knows_final_letters(char c, bool isFinal) =>
        Assert.Equal(isFinal, HebrewMorphology.IsFinalLetter(c));
}
