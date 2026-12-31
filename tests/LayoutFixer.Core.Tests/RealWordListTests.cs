using LayoutFixer.Core;

namespace LayoutFixer.Core.Tests;

public class RealWordListTests
{
    private static WordList Real(Lang lang, string file)
    {
        using var reader = new StreamReader(Path.Combine(AppContext.BaseDirectory, "data", file));
        return WordList.Load(lang, reader);
    }

    [Fact]
    public void Hebrew_list_has_only_hand_checked_short_words()
    {
        var list = Real(Lang.He, "he_50k.txt");
        Assert.True(list.Count > 40_000);
        Assert.DoesNotContain(list.Entries, e => e.Word.Length == 1);
        Assert.All(list.Entries.Where(e => e.Word.Length == 2), e => Assert.Contains(e.Word, ShortWords.Hebrew));
    }

    [Fact]
    public void English_list_has_no_edge_apostrophes()
    {
        var list = Real(Lang.En, "en_50k.txt");
        Assert.True(list.Count > 40_000);
        Assert.DoesNotContain(list.Entries, e => e.Word.StartsWith('\'') || e.Word.EndsWith('\''));
    }
}
