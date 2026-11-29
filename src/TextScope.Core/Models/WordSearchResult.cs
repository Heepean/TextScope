using TextScope.Core.Enums;

namespace TextScope.Core.Models;

/// <summary>Search request against the current document text.</summary>
public sealed record WordSearchRequest
{
    public string Query { get; init; } = string.Empty;

    public bool MatchCase { get; init; }

    public SearchMatchMode MatchMode { get; init; } = SearchMatchMode.WholeWord;

    public bool IsEmpty => string.IsNullOrEmpty(Query);
}

/// <summary>One match inside the document, expressed in UTF-16 code unit offsets.</summary>
public sealed record WordSearchMatch(int Start, int Length);

/// <summary>
/// Result of a document search. <see cref="Matches"/> contains non overlapping matches in
/// document order, ready to drive "find next" navigation and the match counter.
/// </summary>
public sealed record WordSearchResult
{
    public required WordSearchRequest Request { get; init; }

    public required IReadOnlyList<WordSearchMatch> Matches { get; init; }

    public required int DocumentLength { get; init; }

    public bool IsEmpty => Matches.Count == 0;

    public static WordSearchResult Empty(WordSearchRequest request) => new()
    {
        Request = request,
        Matches = Array.Empty<WordSearchMatch>(),
        DocumentLength = 0
    };
}
