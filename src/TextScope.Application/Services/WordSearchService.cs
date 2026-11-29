using System.Text;
using TextScope.Core.Enums;
using TextScope.Core.Models;

namespace TextScope.Application.Services;

/// <summary>
/// Document search with documented, intentionally simple semantics.
/// <para>
/// This is <b>not</b> the frequency analyser: it searches the raw editor text for a literal
/// substring (optionally whole word) instead of tokenising with ICU. Counts therefore differ
/// from the frequency table by design — for example "cat" as a substring also matches
/// "concatenate" when the whole word mode is off, and astral characters count as one match
/// but two UTF-16 code units in the returned span.
/// </para>
/// <para>
/// Canonical equivalence: the query is also searched in its NFC and NFD forms so that
/// precomposed and decomposed spellings of the same grapheme both match without changing the
/// document. Matches are non overlapping and returned in document order.
/// </para>
/// </summary>
public sealed class WordSearchService
{
    public static WordSearchResult Search(string? text, WordSearchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        text ??= string.Empty;

        if (request.IsEmpty || text.Length == 0)
        {
            return new WordSearchResult
            {
                Request = request,
                Matches = Array.Empty<WordSearchMatch>(),
                DocumentLength = text.Length
            };
        }

        var comparison = request.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var candidates = BuildCandidates(request.Query);
        var found = new List<WordSearchMatch>();

        foreach (var candidate in candidates)
        {
            var index = 0;
            while (index <= text.Length - candidate.Length)
            {
                var matchIndex = text.IndexOf(candidate, index, comparison);
                if (matchIndex < 0)
                {
                    break;
                }

                var end = matchIndex + candidate.Length;
                if (request.MatchMode == SearchMatchMode.WholeWord && !IsWholeWord(text, matchIndex, end))
                {
                    index = matchIndex + 1;
                    continue;
                }

                found.Add(new WordSearchMatch(matchIndex, candidate.Length));
                index = end;
            }
        }

        found.Sort(static (left, right) =>
        {
            var byStart = left.Start.CompareTo(right.Start);
            return byStart != 0 ? byStart : right.Length.CompareTo(left.Length);
        });

        var merged = new List<WordSearchMatch>(found.Count);
        var lastEnd = -1;
        foreach (var match in found)
        {
            if (match.Start < lastEnd)
            {
                continue;
            }

            merged.Add(match);
            lastEnd = match.Start + match.Length;
        }

        return new WordSearchResult
        {
            Request = request,
            Matches = merged,
            DocumentLength = text.Length
        };
    }

    /// <summary>
    /// Returns the index of the match to select for "find next": the first match that starts
    /// after <paramref name="caretPosition"/>, wrapping to the first match.
    /// </summary>
    public static int FindNextIndex(WordSearchResult result, int caretPosition)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Matches.Count == 0)
        {
            return -1;
        }

        for (var i = 0; i < result.Matches.Count; i++)
        {
            if (result.Matches[i].Start > caretPosition)
            {
                return i;
            }
        }

        return 0;
    }

    /// <summary>Same as <see cref="FindNextIndex"/> but walking backwards.</summary>
    public static int FindPreviousIndex(WordSearchResult result, int caretPosition)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Matches.Count == 0)
        {
            return -1;
        }

        for (var i = result.Matches.Count - 1; i >= 0; i--)
        {
            if (result.Matches[i].Start < caretPosition)
            {
                return i;
            }
        }

        return result.Matches.Count - 1;
    }

    private static List<string> BuildCandidates(string query)
    {
        var candidates = new List<string>(3) { query };
        try
        {
            var nfc = query.Normalize(NormalizationForm.FormC);
            if (!string.Equals(nfc, query, StringComparison.Ordinal))
            {
                candidates.Add(nfc);
            }

            var nfd = query.Normalize(NormalizationForm.FormD);
            if (!string.Equals(nfd, query, StringComparison.Ordinal) &&
                !candidates.Contains(nfd, StringComparer.Ordinal))
            {
                candidates.Add(nfd);
            }
        }
        catch (ArgumentException)
        {
            /* Invalid surrogate pairs: search the literal query only. */
        }

        return candidates;
    }

    private static bool IsWholeWord(string text, int start, int end)
    {
        if (start > 0 && IsWordCharacterBefore(text, start))
        {
            return false;
        }

        return end >= text.Length || !IsWordCharacterAt(text, end);
    }

    private static bool IsWordCharacterBefore(string text, int index)
    {
        if (index >= 2 && char.IsLowSurrogate(text[index - 1]) && char.IsHighSurrogate(text[index - 2]))
        {
            var rune = new Rune(text[index - 2], text[index - 1]);
            return Rune.IsLetterOrDigit(rune);
        }

        return char.IsLetterOrDigit(text[index - 1]);
    }

    private static bool IsWordCharacterAt(string text, int index)
    {
        if (index + 1 < text.Length && char.IsHighSurrogate(text[index]) && char.IsLowSurrogate(text[index + 1]))
        {
            var rune = new Rune(text[index], text[index + 1]);
            return Rune.IsLetterOrDigit(rune);
        }

        return char.IsLetterOrDigit(text[index]);
    }
}
