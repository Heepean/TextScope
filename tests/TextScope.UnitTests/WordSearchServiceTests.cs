using TextScope.Application.Services;
using TextScope.Core.Enums;
using TextScope.Core.Models;
using Xunit;

namespace TextScope.UnitTests;

public sealed class WordSearchServiceTests
{
    private const string Text = "The cat sat on the concatenate. Another CAT here.";

    [Fact]
    public void Substring_FindsEveryOccurrence()
    {
        var result = WordSearchService.Search(Text,
            new WordSearchRequest { Query = "cat", MatchMode = SearchMatchMode.Substring });

        Assert.Equal(3, result.Matches.Count); /* cat, concatenate, CAT */
        Assert.Equal(4, result.Matches[0].Start);
        Assert.Equal(3, result.Matches[0].Length);
    }

    [Fact]
    public void WholeWord_IgnoresSubstringsInsideOtherWords()
    {
        var result = WordSearchService.Search(Text,
            new WordSearchRequest { Query = "cat", MatchMode = SearchMatchMode.WholeWord });

        Assert.Equal(2, result.Matches.Count);
        Assert.All(result.Matches, match =>
            Assert.False(char.IsLetter(Text[match.Start - 1]) || char.IsLetter(Text[match.Start + match.Length])));
    }

    [Fact]
    public void MatchCase_IsRespected()
    {
        var sensitive = WordSearchService.Search(Text,
            new WordSearchRequest { Query = "CAT", MatchCase = true, MatchMode = SearchMatchMode.WholeWord });
        var insensitive = WordSearchService.Search(Text,
            new WordSearchRequest { Query = "CAT", MatchCase = false, MatchMode = SearchMatchMode.WholeWord });

        Assert.Single(sensitive.Matches);
        Assert.Equal(2, insensitive.Matches.Count);
    }

    [Fact]
    public void PrecomposedAndDecomposedQueries_BothMatch()
    {
        const string composed = "caf\u00e9 time";
        const string decomposed = "cafe\u0301 time";

        var fromComposedQuery = WordSearchService.Search(decomposed,
            new WordSearchRequest { Query = "caf\u00e9" });
        var fromDecomposedQuery = WordSearchService.Search(composed,
            new WordSearchRequest { Query = "cafe\u0301" });

        Assert.Single(fromComposedQuery.Matches);
        Assert.Single(fromDecomposedQuery.Matches);
    }

    [Fact]
    public void EmptyQueryAndEmptyText_ReturnNoMatches()
    {
        Assert.True(WordSearchService.Search(Text, new WordSearchRequest { Query = string.Empty }).IsEmpty);
        Assert.True(WordSearchService.Search(string.Empty, new WordSearchRequest { Query = "a" }).IsEmpty);
        Assert.True(WordSearchService.Search(null, new WordSearchRequest { Query = "a" }).IsEmpty);
    }

    [Fact]
    public void Matches_AreNonOverlappingAndOrdered()
    {
        var result = WordSearchService.Search("aaaa",
            new WordSearchRequest { Query = "aa", MatchMode = SearchMatchMode.Substring });
        Assert.Equal(2, result.Matches.Count);
        Assert.Equal(0, result.Matches[0].Start);
        Assert.Equal(2, result.Matches[1].Start);
    }

    [Fact]
    public void FindNext_WalksForwardAndWraps()
    {
        var result = WordSearchService.Search(Text,
            new WordSearchRequest { Query = "a", MatchMode = SearchMatchMode.Substring });

        Assert.True(result.Matches.Count > 2);
        Assert.Equal(0, WordSearchService.FindNextIndex(result, -1));
        Assert.Equal(1, WordSearchService.FindNextIndex(result, result.Matches[0].Start));
        Assert.Equal(0, WordSearchService.FindNextIndex(result, Text.Length));
    }

    [Fact]
    public void FindPrevious_WalksBackwardAndWraps()
    {
        var result = WordSearchService.Search(Text,
            new WordSearchRequest { Query = "a", MatchMode = SearchMatchMode.Substring });

        var last = result.Matches.Count - 1;
        Assert.Equal(last, WordSearchService.FindPreviousIndex(result, Text.Length + 10));
        Assert.Equal(last, WordSearchService.FindPreviousIndex(result, result.Matches[0].Start));
        Assert.Equal(-1, WordSearchService.FindNextIndex(
            WordSearchService.Search("abc", new WordSearchRequest { Query = "zz" }), 0));
    }

    [Fact]
    public void AstralCharacters_AreMatchedOnce()
    {
        const string text = "a\uD83D\uDE00b \uD83D\uDE00";
        var result = WordSearchService.Search(text,
            new WordSearchRequest { Query = "\uD83D\uDE00", MatchMode = SearchMatchMode.Substring });

        Assert.Equal(2, result.Matches.Count);
        Assert.Equal(1, result.Matches[0].Start);
        Assert.Equal(2, result.Matches[0].Length); /* one grapheme, two UTF-16 code units */
    }

    [Fact]
    public void CyrillicSearch_IsCaseInsensitiveByDefault()
    {
        var result = WordSearchService.Search("Привет, ПРИВЕТ и привет",
            new WordSearchRequest { Query = "привет", MatchMode = SearchMatchMode.WholeWord });

        Assert.Equal(3, result.Matches.Count);
    }
}
