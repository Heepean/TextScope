namespace TextScope.Core.Models;

/// <summary>Immutable result of one analysis run.</summary>
public sealed record TextAnalysisResult
{
    public int SchemaVersion { get; init; } = AnalysisRules.NativeSchemaVersion;

    public required TextStatistics Statistics { get; init; }

    public required IReadOnlyList<WordFrequency> TopWords { get; init; }

    public required AnalysisOptions Options { get; init; }

    public required NativeEngineInfo Engine { get; init; }

    public long FrequencyDenominator { get; init; }

    public DateTimeOffset AnalyzedAt { get; init; }

    public TimeSpan Duration { get; init; }

    public string? DocumentName { get; init; }

    public string? DocumentPath { get; init; }

    /// <summary>Words removed by the stop word filter: total words minus the denominator.</summary>
    public long ExcludedStopWordOccurrences =>
        Math.Max(0, Statistics.Words - FrequencyDenominator);
}
