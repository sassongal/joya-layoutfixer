using LayoutFixer.Core;

namespace LayoutFixer.Core.Tests;

public class TrigramModelTests
{
    private static readonly TrigramModel Model =
        TrigramModel.Train(new (string, long)[] { ("hello", 100), ("help", 50), ("world", 80) });

    [Fact]
    public void Leave_one_out_lowers_the_score_of_a_trained_word() =>
        Assert.True(Model.Score("hello", Math.Log(101)) < Model.Score("hello"));

    [Fact]
    public void Zero_self_weight_is_the_default() =>
        Assert.Equal(Model.Score("xyz"), Model.Score("xyz", 0));
}
