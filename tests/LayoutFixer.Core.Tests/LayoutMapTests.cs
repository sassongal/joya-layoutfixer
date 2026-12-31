using LayoutFixer.Core;

namespace LayoutFixer.Core.Tests;

public class LayoutMapTests
{
    private readonly LayoutMap _map = LayoutMap.CreateStandard();

    [Theory]
    [InlineData("capv", "בשפה")]
    [InlineData("vpufv", "הפוכה")]
    [InlineData("akuo/", "שלום.")]
    [InlineData("t,", "את")]
    public void Renders_english_keys_on_the_hebrew_layout(string keysAsEnglish, string expected) =>
        Assert.Equal(expected, _map.Render(_map.ToKeys(keysAsEnglish, Lang.En), Lang.He));

    [Fact]
    public void Converts_text_in_both_directions()
    {
        Assert.Equal("שלום מה", _map.ConvertText("akuo nv", Lang.En, Lang.He));
        Assert.Equal("hello", _map.ConvertText("יקךךם", Lang.He, Lang.En));
    }

    [Fact]
    public void Shifted_letters_render_as_capital_latin_on_both_layouts()
    {
        var keys = _map.ToKeys("Hi", Lang.En);
        Assert.Equal(new KeyStroke(0x48, true), keys[0]);
        Assert.Equal("Hן", _map.Render(keys, Lang.He));
    }

    [Fact]
    public void ToKeys_rejects_characters_the_layout_cannot_type() =>
        Assert.Throws<ArgumentException>(() => _map.ToKeys("é", Lang.En));

    [Fact]
    public void Other_flips_the_language()
    {
        Assert.Equal(Lang.He, Lang.En.Other());
        Assert.Equal(Lang.En, Lang.He.Other());
    }

    [Fact]
    public void Every_english_key_round_trips_through_hebrew()
    {
        const string chars = "abcdefghijklmnopqrstuvwxyz;=,-./`[\\]'0123456789";
        foreach (var c in chars)
        {
            var he = _map.ConvertText(c.ToString(), Lang.En, Lang.He);
            Assert.Equal(c.ToString(), _map.ConvertText(he, Lang.He, Lang.En));
        }
    }

    [Fact]
    public void First_added_key_wins_for_a_character()
    {
        var map = new LayoutMap();
        map.Add(Lang.En, new(0x41, false), 'x');
        map.Add(Lang.En, new(0x60, false), 'x');
        Assert.True(map.TryGetKey(Lang.En, 'x', out var k));
        Assert.Equal(new KeyStroke(0x41, false), k);
    }
}
