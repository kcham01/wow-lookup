using WowLookup.Core.Search;

namespace WowLookup.Core.Tests;

public class SearchRankerTests
{
    [Theory]
    [InlineData("  Hello   World ", "hello world")]
    [InlineData("Rágnaros", "ragnaros")]
    [InlineData("", "")]
    public void Normalize_lowercases_trims_and_strips_accents(string input, string expected)
    {
        Assert.Equal(expected, SearchRanker.Normalize(input));
    }

    [Theory]
    [InlineData("thunder", "thunder", 0)]
    [InlineData("thundr", "thunder", 1)]
    [InlineData("ragnarso", "ragnaros", 1)]
    [InlineData("abc", "", 3)]
    public void Distance_counts_mistakes(string a, string b, int expected)
    {
        Assert.Equal(expected, SearchRanker.Distance(a, b));
    }

    [Fact]
    public void Words_split_on_punctuation_but_keep_apostrophes()
    {
        Assert.Equal(new[] { "kel'thuzad", "s", "phylactery" }, SearchRanker.Words("kel'thuzad-s phylactery"));
    }

    [Fact]
    public void Match_qualities_are_ordered_best_first()
    {
        var exact = SearchRanker.Rate("linen cloth", "Linen Cloth")!.Value;
        var prefix = SearchRanker.Rate("linen", "Linen Cloth")!.Value;
        var wordPrefix = SearchRanker.Rate("cloth", "Linen Cloth")!.Value;
        var substring = SearchRanker.Rate("inen", "Linen Cloth")!.Value;

        Assert.True(exact.Score > prefix.Score);
        Assert.True(prefix.Score > wordPrefix.Score);
        Assert.True(wordPrefix.Score > substring.Score);
    }

    [Fact]
    public void Far_off_text_is_rejected()
    {
        Assert.Null(SearchRanker.Rate("dragon", "Linen Cloth"));
    }

    [Fact]
    public void Trigrams_skip_spaces_and_duplicates()
    {
        Assert.Equal(new[] { "aba", "bab" }, SearchRanker.Trigrams("ababa"));
        Assert.Empty(SearchRanker.Trigrams("a b"));
    }
}
