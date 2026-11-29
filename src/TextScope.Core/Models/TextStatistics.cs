namespace TextScope.Core.Models;

/// <summary>
/// Statistics produced by the native engine. Counts are 64-bit because a 50 MiB document
/// can contain tens of millions of characters.
/// </summary>
public sealed record TextStatistics
{
    public long Characters { get; init; }

    public long CharactersWithoutWhitespace { get; init; }

    public long Words { get; init; }

    public long Lines { get; init; }

    public long Paragraphs { get; init; }

    public long SentencesEstimate { get; init; }

    public double AverageWordLength { get; init; }

    public long ReadingTimeMinutes { get; init; }

    public static TextStatistics Empty { get; } = new();
}
