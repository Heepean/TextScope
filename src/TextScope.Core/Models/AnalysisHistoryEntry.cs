namespace TextScope.Core.Models;

/// <summary>
/// One persisted analysis. By design the document text is never stored: only the name, an
/// optional path (opt-in), the statistics, the options and a compact Top N table.
/// </summary>
public sealed record AnalysisHistoryEntry
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public DateTimeOffset AnalyzedAt { get; init; }

    public string DocumentName { get; init; } = string.Empty;

    public string? DocumentPath { get; init; }

    public TextStatistics Statistics { get; init; } = TextStatistics.Empty;

    public long FrequencyDenominator { get; init; }

    public AnalysisOptions Options { get; init; } = AnalysisOptions.Default;

    public IReadOnlyList<WordFrequency> TopWords { get; init; } = Array.Empty<WordFrequency>();

    public NativeEngineInfo Engine { get; init; } = NativeEngineInfo.Unknown;

    public long DurationMilliseconds { get; init; }

    public static AnalysisHistoryEntry FromResult(TextAnalysisResult result, string? documentPath,
        int maxTopWords)
    {
        var topWords = result.TopWords.Count > maxTopWords
            ? result.TopWords.Take(maxTopWords).ToArray()
            : result.TopWords.ToArray();

        return new AnalysisHistoryEntry
        {
            AnalyzedAt = result.AnalyzedAt,
            DocumentName = result.DocumentName ?? string.Empty,
            DocumentPath = documentPath,
            Statistics = result.Statistics,
            FrequencyDenominator = result.FrequencyDenominator,
            Options = result.Options.ToPersistable(),
            TopWords = topWords,
            Engine = result.Engine,
            DurationMilliseconds = (long)result.Duration.TotalMilliseconds
        };
    }

    public string DisplayDocumentName =>
        string.IsNullOrWhiteSpace(DocumentName) ? "TextScope" : DocumentName;
}
